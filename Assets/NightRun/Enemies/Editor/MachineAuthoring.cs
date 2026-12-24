using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ShotgunNeko.Night.Editor
{
    public static class MachineAuthoring
    {
        public const string Folder = "Assets/NightRun/Enemies";
        public const string Evidence = "ArtDrafts/NightRun/Enemies";
        public static readonly string[] Names = { "Patrol Drone","Post Glider","Street Sweeper","Vent Impeller",
            "Sign Mender","Signal Watcher","Crate Mule","Cable Reel","Alarm Beacon","Shutter Jack","Compactor Boss" };
        public static string PrefabPath(int index) => Folder + "/Prefabs/" + Names[index] + ".prefab";

        [MenuItem("Shotgun Neko/Night Run/Rebuild Machine Prefabs")]
        public static void Build()
        {
            EnsureFolder(Folder,"Meshes");
            EnsureFolder(Folder,"Prefabs");
            Directory.CreateDirectory(Evidence);
            var report=new StringBuilder("species,sourceTriangles,optimizedTriangles,sourceVertices,optimizedVertices,sourceRenderers,optimizedRenderers,sourceMaterialSlots,optimizedMaterialSlots,sharedMaterials\n");
            for(int i=0;i<Names.Length;i++)
            {
                GameObject baseline=null,optimized=null;
                try
                {
                    var shape=MachineShapes.For(i);
                    baseline=Assemble(i,shape,false);
                    optimized=Assemble(i,shape,true);
                    var before=Measure(baseline);
                    var after=Measure(optimized);
                    if(after.tris>before.tris||after.renderers>=before.renderers||after.materials!=1)
                        throw new InvalidOperationException("Optimization regression for "+Names[i]);
                    PrefabUtility.SaveAsPrefabAsset(optimized,PrefabPath(i),out bool success);
                    if(!success) throw new IOException("Could not save "+PrefabPath(i));
                    report.AppendLine(string.Join(",", Names[i],before.tris,after.tris,before.vertices,after.vertices,
                        before.renderers,after.renderers,before.slots,after.slots,after.materials));
                }
                finally
                {
                    if(baseline)Object.DestroyImmediate(baseline);
                    if(optimized)Object.DestroyImmediate(optimized);
                }
            }
            AssetDatabase.SaveAssets();
            File.WriteAllText(Path.Combine(Evidence,"Machine Mesh Audit.csv"),report.ToString());
            Debug.Log("MACHINE_PREFABS_READY "+Names.Length+"\n"+report);
        }

        // The original integration prefab is shared with the opening camera tests.
        // Refresh only its visual submeshes, preserving prefab and references.
        public static void BakePatrol()
        {
            GameObject before=null,after=null;
            bool ok=false;
            try
            {
                var path=PrefabPath(0);
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var spec=MachineShapes.For(0);
                var box=prefab.GetComponent<BoxCollider>();
                if((box.size-spec.size).sqrMagnitude>1e-6f || (box.center-spec.center).sqrMagnitude>1e-6f)
                    throw new InvalidOperationException("Patrol collider and baked model differ.");
                var body=prefab.transform.Find("Housing");
                for(int i=0;i<3;i++)
                {
                    var joint=body.Find(spec.jointNames[i]);
                    if(!joint || (joint.localPosition-spec.pivots[i]).sqrMagnitude>1e-6f)
                        throw new InvalidOperationException("Motor axis changed.");
                    if(AssetDatabase.GetAssetPath(joint.GetComponent<MeshFilter>().sharedMesh)!=Folder+"/Meshes/"+Names[0]+" "+i+".asset")
                        throw new InvalidOperationException("Patrol prefab no longer uses the expected mesh.");
                }
                before=Assemble(0,spec,false);
                after=Assemble(0,spec,true);
                var a=Measure(before);
                var b=Measure(after);
                if(b.renderers!=3 || b.materials!=1 || b.tris>a.tris || b.tris>1350)
                    throw new InvalidOperationException("Unexpected patrol cost: "+b);
                foreach(var part in after.GetComponentsInChildren<MeshFilter>()) AssetDatabase.SaveAssetIfDirty(part.sharedMesh);
                string csv=Path.Combine(Evidence,"Machine Mesh Audit.csv");
                var lines=File.ReadAllLines(csv);
                int row=Array.FindIndex(lines,s=>s.StartsWith(Names[0]+",",StringComparison.Ordinal));
                if (row<0) throw new InvalidOperationException("Missing patrol audit row.");
                lines[row]=string.Join(",",Names[0],a.tris,b.tris,a.vertices,b.vertices,a.renderers,b.renderers,a.slots,b.slots,b.materials);
                File.WriteAllLines(csv,lines);
                Debug.Log("NEKO_PATROL "+lines[row]);
                ok=true;
            }
            catch(Exception e) { Debug.LogException(e); }
            finally
            {
                if(before) Object.DestroyImmediate(before);
                if(after) Object.DestroyImmediate(after);
            }
            if(Application.isBatchMode) EditorApplication.Exit(ok?0:1);
        }

        // The baseline is deliberately editor-only. Release builds reference only baked prefab meshes.
        public static GameObject CreateBaseline(int index) => Assemble(index,MachineShapes.For(index),false);

        static void EnsureFolder(string parent,string name)
        {
            if(!AssetDatabase.IsValidFolder(parent+"/"+name)) AssetDatabase.CreateFolder(parent,name);
        }
        static Transform Child(Transform parent,string name)
        {
            Transform child=new GameObject(name).transform;
            child.SetParent(parent,false);
            return child;
        }
        static GameObject Assemble(int index,MachineShapes spec,bool optimized)
        {
            GameObject root=new GameObject(Names[index]);
            try
            {
                var housing=Child(root.transform,"Housing");
                var groups=new[]{Child(housing,spec.jointNames[0]),Child(housing,spec.jointNames[1]),Child(housing,spec.jointNames[2])};
                var mat=AssetDatabase.LoadAssetAtPath<Material>(MachineShapes.Source+"/Shared/Enemy Enamel.mat");
                for(int g=0;g<groups.Length;g++)
                {
                    groups[g].localPosition=spec.pivots[g];
                    if(optimized)
                    {
                        Mesh baked=Bake(spec,g);
                        string path=Folder+"/Meshes/"+Names[index]+" "+g+".asset";
                        baked.name=Names[index]+" - "+spec.jointNames[g];
                        var stored=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                        if(stored)
                        {
                            EditorUtility.CopySerialized(baked,stored);
                            EditorUtility.SetDirty(stored);
                            Object.DestroyImmediate(baked);
                        }
                        else { AssetDatabase.CreateAsset(baked,path); stored=baked; }
                        AddSurface(groups[g],stored,mat);
                    }
                    else
                    {
                        foreach(var p in spec.parts)
                        {
                            if(p.group!=g)continue;
                            var child=Child(groups[g],p.name);
                            child.localPosition=p.position-spec.pivots[g];
                            child.localRotation=p.rotation;
                            child.localScale=p.scale;
                            AddSurface(child,p.mesh,mat);
                        }
                    }
                }
                var box=root.AddComponent<BoxCollider>();
                box.center=spec.center;
                box.size=spec.size;
                root.AddComponent<AlleyMachine>().Configure(spec.tuning,housing,groups[1],groups[2],spec.anchor,box);
                return root;
            }
            catch { Object.DestroyImmediate(root); throw; }
        }
        static void AddSurface(Transform group,Mesh mesh,Material mat)
        {
            group.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=group.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=mat;
            renderer.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
            renderer.lightProbeUsage=LightProbeUsage.Off;
            renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
        }

        // Remove a triangle only when a single convex sibling contains all three vertices
        // just outside its visible face. A gap, an animated neighbour or a partial cover is retained.
        static Mesh Bake(MachineShapes spec,int group)
        {
            var vertices=new List<Vector3>();
            var normals=new List<Vector3>();
            var uv=new List<Vector2>();
            var indices=new List<int>();
            var inv=new Matrix4x4[spec.parts.Count];
            for(int i=0;i<inv.Length;i++) inv[i]=spec.parts[i].Matrix.inverse;
            for(int i=0;i<spec.parts.Count;i++)
            {
                var p=spec.parts[i];
                if(p.group!=group)continue;
                var v=p.mesh.vertices;
                var n=p.mesh.normals;
                var tex=p.mesh.uv;
                var tri=p.mesh.triangles;
                var remap=new int[v.Length];
                var matrix=p.Matrix;
                var normalMatrix=inv[i].transpose;
                for(int j=0;j<v.Length;j++)
                {
                    v[j]=matrix.MultiplyPoint3x4(v[j]);
                    n[j]=normalMatrix.MultiplyVector(n[j]).normalized;
                    remap[j]=-1;
                }
                for(int j=0;j<tri.Length;j+=3)
                {
                    int x=tri[j], y=tri[j+1], z=tri[j+2];
                    Vector3 normal=Vector3.Cross(v[y]-v[x],v[z]-v[x]).normalized;
                    Vector3 skin=normal*.00035f;
                    bool hidden=false;
                    for(int k=0;k<spec.parts.Count&&!hidden;k++)
                    {
                        if(k==i||spec.parts[k].group!=group)continue;
                        bool cylinder=spec.parts[k].mesh.name.StartsWith("Cylinder",StringComparison.Ordinal);
                        hidden=Contains(inv[k].MultiplyPoint3x4(v[x]+skin),cylinder)
                            && Contains(inv[k].MultiplyPoint3x4(v[y]+skin),cylinder)
                            && Contains(inv[k].MultiplyPoint3x4(v[z]+skin),cylinder);
                    }
                    if(hidden)continue;
                    for(int c=0;c<3;c++)
                    {
                        int s=tri[j+c];
                        if(remap[s]<0)
                        {
                            remap[s]=vertices.Count;
                            vertices.Add(v[s]-spec.pivots[group]);
                            normals.Add(n[s]); uv.Add(tex[s]);
                        }
                        indices.Add(remap[s]);
                    }
                }
            }
            Mesh mesh=new Mesh();
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0,uv);
            mesh.SetTriangles(indices,0); mesh.RecalculateBounds();
            return mesh;
        }
        static bool Contains(Vector3 p,bool cylinder)
        {
            if(cylinder)
            {
                // The inscribed circle lies inside every face of the original polygonal cylinder.
                return Mathf.Abs(p.y)<=1.00002f && p.x*p.x+p.z*p.z<.238f;
            }
            return Mathf.Abs(p.x)<=.50002f&&Mathf.Abs(p.y)<=.50002f&&Mathf.Abs(p.z)<=.50002f;
        }
        static (int tris,int vertices,int renderers,int slots,int materials) Measure(GameObject go)
        {
            int tris=0,vertices=0,slots=0;
            var meshes=go.GetComponentsInChildren<MeshFilter>();
            var materials=new HashSet<Material>();
            foreach(var f in meshes)
            {
                var mesh=f.sharedMesh;
                vertices+=mesh.vertexCount;
                for(int s=0;s<mesh.subMeshCount;s++) tris+=(int)mesh.GetIndexCount(s)/3;
                var shared=f.GetComponent<MeshRenderer>().sharedMaterials;
                slots+=shared.Length;
                foreach(var m in shared)materials.Add(m);
            }
            return (tris,vertices,meshes.Length,slots,materials.Count);
        }
    }
}
