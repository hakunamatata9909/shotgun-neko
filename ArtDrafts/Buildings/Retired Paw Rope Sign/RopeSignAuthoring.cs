using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShotgunNeko.ArtStudies
{
    public static class RopeSignAuthoring
    {
        const string Folder = "Assets/MapAssets/RopeSign/";
        const string Prefab = Folder + "Paw Rope Sign.prefab";
        const string Scene = "Assets/MapAssets/Scenes/Twenty Building Quarter.unity";
        const string Captures = "ArtDrafts/Buildings/UnityPreview/RopeSigns";
        const string TestKey = "ShotgunNeko.RopeSign.Capture";
        const float Width = 1.48f, Thickness = .16f, Offset = 1.23f;
        static readonly (string building, float x, float height)[] Sites =
        {
            ("Furniture Store", 3.9f, 4.15f), ("Alley Inn", -2.45f, 6.05f),
            ("Clinic", 2.9f, 4.6f), ("Print Works", -3.7f, 3.42f),
            ("Textile Mill", 4.6f, 3.35f), ("Boarding House", -2.15f, 5.55f),
            ("Bathhouse", 3.1f, 2.7f)
        };

        static Mesh Panel()
        {
            string path = Folder + "Bevelled enamel panel.asset";
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh) return mesh;
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var faces = new List<int>();
            var edges = new List<int>();
            const float r = Width / 2, chamfer = .105f;
            Vector2[] outline = {
                new(-r+chamfer,-r), new(r-chamfer,-r), new(r,-r+chamfer), new(r,r-chamfer),
                new(r-chamfer,r), new(-r+chamfer,r), new(-r,r-chamfer), new(-r,-r+chamfer)
            };
            Vector3 Point(int side, Vector2 p) => new(side*Thickness/2,p.y,p.x);
            void Triangle(List<int> indices,int a,int b,int c,Vector3 normal)
            {
                if(Vector3.Dot(Vector3.Cross(vertices[b]-vertices[a],vertices[c]-vertices[a]),normal)<0)
                    (b,c)=(c,b);
                indices.Add(a); indices.Add(b); indices.Add(c);
            }
            foreach(int side in new[]{-1,1})
            {
                int start=vertices.Count;
                foreach (var p in outline)
                {
                    vertices.Add(Point(side,p));
                    uv.Add(new Vector2(.5f-side*p.x/Width,.5f+p.y/Width));
                }
                for(int i=1;i<outline.Length-1;i++)
                    Triangle(faces,start,start+i,start+i+1,side*Vector3.right);
            }
            for(int i=0;i<outline.Length;i++)
            {
                Vector2 a=outline[i], b=outline[(i+1)%outline.Length];
                int start=vertices.Count;
                vertices.AddRange(new[]{Point(-1,a),Point(-1,b),Point(1,b),Point(1,a)});
                uv.AddRange(new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up});
                Vector3 outward=new Vector3(0,(a.y+b.y)/2,(a.x+b.x)/2);
                Triangle(edges,start,start+1,start+2,outward);
                Triangle(edges,start,start+2,start+3,outward);
            }
            mesh=new Mesh {name="Double sided enamel panel",subMeshCount=2};
            mesh.SetVertices(vertices);mesh.SetUVs(0,uv);
            mesh.SetTriangles(faces,0);mesh.SetTriangles(edges,1);
            mesh.RecalculateNormals();mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh,path);
            return mesh;
        }

        static Material MaterialAsset(string name, Color color)
        {
            string path=Folder+name+".mat";
            var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!mat)
            {
                mat=new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat,path);
            }
            mat.SetColor("_BaseColor",color);
            mat.SetFloat("_Smoothness",.16f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void Bracket(Transform root,string name,Vector3 position,Vector3 size,Material metal)
        {
            var part=GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name=name;
            part.transform.SetParent(root,false);
            part.transform.localPosition=position;
            part.transform.localScale=size;
            part.GetComponent<MeshRenderer>().sharedMaterial=metal;
            Object.DestroyImmediate(part.GetComponent<BoxCollider>());
        }

        static GameObject MakePrefab()
        {
            string texturePath=Folder+"Paw Enamel.png";
            var importer=(TextureImporter)AssetImporter.GetAtPath(texturePath);
            importer.maxTextureSize=128;
            importer.alphaSource=TextureImporterAlphaSource.None;
            importer.mipmapEnabled=true;
            importer.anisoLevel=4;
            importer.wrapMode=TextureWrapMode.Clamp;
            importer.filterMode=FilterMode.Trilinear;
            importer.textureCompression=TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
            var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            var enamel=MaterialAsset("Ivory on petrol enamel",Color.white);
            enamel.SetTexture("_BaseMap",tex);
            enamel.EnableKeyword("_EMISSION");
            enamel.SetTexture("_EmissionMap",tex);
            enamel.SetColor("_EmissionColor",Color.white*.24f);
            var metal=MaterialAsset("Bracket metal",new Color(.24f,.24f,.21f));
            var root=new GameObject("Paw Rope Sign");
            Bracket(root.transform,"Wall plate",new Vector3(0,0,.035f),new Vector3(.24f,.91f,.08f),metal);
            foreach(int sign in new[]{-1,1})
                Bracket(root.transform,sign>0?"Upper arm":"Lower arm",new Vector3(0,sign*.31f,.31f),
                    new Vector3(.095f,.095f,.53f),metal);
            var board=new GameObject("Enamel blade",typeof(MeshFilter),typeof(MeshRenderer),typeof(BoxCollider));
            board.transform.SetParent(root.transform,false);
            board.transform.localPosition=Vector3.forward*Offset;
            board.GetComponent<MeshFilter>().sharedMesh=Panel();
            board.GetComponent<MeshRenderer>().sharedMaterials=new[]{enamel,metal};
            var collider=board.GetComponent<BoxCollider>();
            collider.center=Vector3.zero;
            collider.size=new Vector3(Thickness,Width,Width);
            var anchor=new GameObject("Rope Anchor").transform;
            anchor.SetParent(board.transform,false);
            var serialized=new SerializedObject(root.AddComponent<RopeSign>());
            serialized.FindProperty("ropeAnchor").objectReferenceValue=anchor;
            serialized.FindProperty("targetCollider").objectReferenceValue=collider;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            var prefab=PrefabUtility.SaveAsPrefabAsset(root,Prefab);
            Object.DestroyImmediate(root);
            return prefab;
        }

        internal static void MountQuarterSigns(Transform buildings)
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            if(!prefab) prefab=MakePrefab();
            Physics.SyncTransforms();
            foreach(var site in Sites)
            {
                var building=buildings.Find(site.building);
                // Probe this building's solid cubes at the chosen height; setbacks can change the wall depth.
                var ray=new Ray(building.TransformPoint(new Vector3(site.x,site.height,-12)),building.forward);
                var hits=new List<RaycastHit>();
                foreach(var wall in building.GetComponentsInChildren<BoxCollider>())
                    if(!wall.GetComponentInParent<RopeSign>() && wall.Raycast(ray,out var hit,24)) hits.Add(hit);
                if(hits.Count==0) throw new InvalidOperationException("No wall at sign socket on "+site.building);
                var best=hits.OrderBy(h=>h.distance).First();
                var socket=building.Find("Rope Sign Socket");
                if(!socket)
                {
                    socket=new GameObject("Rope Sign Socket").transform;
                    socket.SetParent(building,false);
                }
                socket.SetPositionAndRotation(best.point,Quaternion.LookRotation(best.normal,Vector3.up));
                var instance=socket.GetComponentInChildren<RopeSign>();
                if(!instance) PrefabUtility.InstantiatePrefab(prefab,socket);
            }
        }

        public static void BuildAndCapture()
        {
            Directory.CreateDirectory(Captures);
            var scene=EditorSceneManager.OpenScene(Scene);
            MakePrefab();
            MountQuarterSigns(GameObject.Find("Buildings").transform);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            if(!EditorSceneManager.SaveScene(scene)) throw new IOException(Scene);
            VerifySavedScene();
        }

        public static void VerifySavedScene()
        {
            EditorSceneManager.OpenScene(Scene);
            var signs=Object.FindObjectsByType<RopeSign>();
            if(signs.Length!=Sites.Length || signs.Any(s=>PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(s.gameObject)!=Prefab))
                throw new InvalidOperationException("Saved sign instances did not round trip");
            SessionState.SetBool(TestKey,true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Watch() => EditorApplication.update+=VerifyPlay;

        static void View(Camera camera,Vector3 position,Vector3 target)
        {
            camera.orthographic=false;
            camera.aspect=640f/360;
            camera.fieldOfView=56;
            camera.transform.position=position;
            camera.transform.LookAt(target,Vector3.up);
        }

        static void Take(Camera camera,string name)
        {
            InnAuthoring.Capture(camera,640,360,name,Captures);
        }

        static void Probe(Camera camera,RopeSign sign,float distance,int direction,string name)
        {
            var tr=sign.transform;
            var center=sign.RopeAnchor.position;
            Vector3 across=tr.right*(Vector3.Dot(tr.right,Vector3.right)>0?direction:-direction);
            const float lateral=2.85f, down=2.10f;
            float along=Mathf.Sqrt(distance*distance-lateral*lateral-down*down);
            var position=center+across*along+tr.forward*lateral-Vector3.up*down;
            View(camera,position,center);
            if(!Physics.Linecast(position,center,out var hit) || hit.collider!=sign.TargetCollider)
                throw new InvalidOperationException("Sign is occluded in the "+name+" view: "+hit.collider);
            int faceSide=Vector3.Dot(position-center,tr.right)>0?1:-1;
            float minX=1,minY=1,maxX=0,maxY=0;
            foreach(int u in new[]{-1,1}) foreach(int v in new[]{-1,1})
            {
                var w=center+tr.right*(faceSide*Thickness/2)+tr.forward*(u*Width/2)+tr.up*(v*Width/2);
                var point=camera.WorldToViewportPoint(w);
                minX=Mathf.Min(minX,point.x);maxX=Mathf.Max(maxX,point.x);
                minY=Mathf.Min(minY,point.y);maxY=Mathf.Max(maxY,point.y);
            }
            Debug.Log($"PAW_VIEW {name} distance={Vector3.Distance(position,center):F1} face={faceSide} board={Mathf.RoundToInt((maxX-minX)*640)}x{Mathf.RoundToInt((maxY-minY)*360)} px");
            Take(camera,name);
        }

        static void VerifyPlay()
        {
            if(!SessionState.GetBool(TestKey,false)||!EditorApplication.isPlaying||Time.frameCount<18) return;
            SessionState.SetBool(TestKey,false);
            try
            {
                var signs=Object.FindObjectsByType<RopeSign>();
                foreach(var sign in signs)
                {
                    if(sign.TargetCollider==null || !sign.RopeAnchor ||
                        sign.GetComponentsInChildren<Collider>().Length!=1) throw new InvalidOperationException("Sign binding");
                    foreach(int dir in new[]{-1,1})
                    {
                        var toFace=sign.transform.right*dir;
                        if(!Physics.Raycast(sign.RopeAnchor.position+toFace, -toFace,out var hit,1.1f) ||
                            hit.collider!=sign.TargetCollider) throw new InvalidOperationException("Two-sided collider check");
                    }
                }
                var sample=signs.Single(s=>s.transform.parent.parent.name=="Furniture Store");
                var cam=Camera.main;
                View(cam,new Vector3(34.5f,2.6f,13.0f),new Vector3(5f,4.5f,13.5f));
                Take(cam,"Market lane"); Take(cam,"Market lane");
                Probe(cam,sample,9,1,"East 09");
                Probe(cam,sample,9,-1,"West 09");
                Probe(cam,sample,18,1,"East 18");
                Probe(cam,sample,30,-1,"West 30");
                Debug.Log($"PAW_PLAY_OK instances={signs.Length} face raycasts={2*signs.Length}");
                EditorApplication.Exit(0);
            }
            catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
        }
    }
}
