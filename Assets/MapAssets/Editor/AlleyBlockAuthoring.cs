using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ShotgunNeko.ArtStudies
{
    public static partial class AlleyBlockAuthoring
    {
        const string Shared = "Assets/MapAssets/Shared/";
        const string Folder = "Assets/MapAssets/Buildings/";
        const string ScenePath = "Assets/MapAssets/Scenes/Five Building Alley.unity";
        const string CaptureKey = "ShotgunNeko.AlleyBlock.Capture";
        const int Cream = 3, Roof = 6, Trim = 7, Mint = 8, Washers = 9, Orange = 10,
            ShopGlass = 11, Shutter = 12, Olive = 13, Plinth = 14, MetalRoof = 15;
        static Material atlasMaterial;
        static Mesh cube;
        static Transform parent;
        static int warmFrames;

        static Mesh Surface(int face, int side, int top, bool cropWindow = false)
        {
            string name = $"Cube {face}-{side}-{top}" + (cropWindow ? " inset" : "");
            string path = Folder + "Meshes/" + name + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh) return mesh;
            mesh = Object.Instantiate(cube);
            mesh.name = name;
            var uv = mesh.uv;
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            for (int i = 0; i < vertices.Length; i++)
            {
                var n = normals[i];
                var p = vertices[i];
                int cell = side;
                float u, v = p.y + .5f;
                if (Mathf.Abs(n.y) > .5f) { cell = top; u = p.x + .5f; v = p.z + .5f; }
                else if (Mathf.Abs(n.x) > .5f) u = .5f + (n.x > 0 ? p.z : -p.z);
                else if (n.z > 0) u = .5f - p.x;
                else
                {
                    cell = face;
                    u = p.x + .5f;
                    if (cropWindow)
                    {
                        // Keep the aluminium frame; omit the plum plaster around the inn's windows.
                        u = Mathf.Lerp(.135f, .87f, u);
                        v = Mathf.Lerp(.20f, .78f, v);
                    }
                }
                uv[i] = InnAuthoring.AtlasUV(cell, u, v);
            }
            mesh.uv = uv;
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static GameObject Box(string name, Vector3 center, Vector3 size, Mesh mesh, float yaw = 0, bool collidable = true)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = center;
            part.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            part.transform.localScale = size;
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            part.GetComponent<MeshRenderer>().sharedMaterial = atlasMaterial;
            if (!collidable) Object.DestroyImmediate(part.GetComponent<BoxCollider>());
            return part;
        }

        static void Volume(string name, float x, float bottom, float z, float w, float h, float d, int wall, int top = Roof)
        {
            Box(name, new Vector3(x,bottom+h/2,z), new Vector3(w,h,d), Surface(wall, wall, top));
        }

        static void Front(string name, float x, float y, float frontZ, float width, float height, int tile)
        {
            Box(name, new Vector3(x,y,frontZ-.007f), new Vector3(width,height,.014f), Surface(tile,tile,tile), 0, false);
        }

        // Window rectangles lie flush with the facade and have no collision surfaces.
        static void WindowRun(Vector3 center, float wallWidth, int bays, float width, float height, float yaw, int phase)
        {
            Quaternion rotation = Quaternion.Euler(0,yaw,0);
            for (int i = 0; i < bays; i++)
            {
                var at = center + rotation * new Vector3(wallWidth*((i+.5f)/bays-.5f),0,-.009f);
                int tile = (i+phase)%3 == 0 ? 1 : 0;
                Box("Window " + (i+1), at, new Vector3(width,height,.018f), Surface(tile,Cream,Trim,true), yaw, false);
            }
        }

        static void RoofEdges(float x, float y, float z, float w, float d, int tile)
        {
            const float t=.14f, h=.24f;
            foreach (int sign in new[] {-1,1})
            {
                Volume("Roof lip",x,y,z+sign*(d-t)/2,w,h,t,tile);
                Volume("Roof return",x+sign*(w-t)/2,y,z,t,h,d-2*t,tile);
            }
        }

        static void Laundry()
        {
            const float w=9.8f, d=5.7f;
            Volume("Tiled shop",0,0,0,w,3.05f,d,Mint);
            Front("Washer display",-1.3f,1.5f,-d/2,5.35f,2.4f,Washers);
            Front("Shop entrance",2.5f,1.28f,-d/2,1.48f,2.54f,5);
            Volume("Painted olive belt",0,3.05f,0,w,.3f,d,Olive);
            Volume("Upper flat",0,3.35f,0,w,2.85f,d,Cream);
            WindowRun(new Vector3(0,4.8f,-d/2),w,3,2.02f,1.55f,0,1);
            WindowRun(new Vector3(-w/2,4.8f,0),d,2,1.15f,1.5f,90,1);
            RoofEdges(0,6.2f,0,w,d,Trim);
        }

        static void CornerShop()
        {
            const float w=8.1f, d=6.5f;
            Volume("Ground floor",0,0,0,w,3.05f,d,Cream);
            Front("Front glazing",-1.5f,1.45f,-d/2,4.3f,2.5f,ShopGlass);
            Front("Corner entrance",2.15f,1.35f,-d/2,2.0f,2.7f,4);
            Box("Return glazing",new Vector3(w/2+.009f,1.45f,0),new Vector3(5.75f,2.5f,.018f),Surface(ShopGlass,Cream,Trim),-90,false);
            Volume("Street level paint",0,3.05f,0,w,.55f,d,Orange);
            for (int i=0;i<3;i++)
            {
                float y=3.6f+i*2.62f;
                Volume("Storey "+(i+2),0,y,0,w,2.62f,d,Cream);
                WindowRun(new Vector3(0,y+1.25f,-d/2),w-.35f,3,2.39f,1.45f,0,i);
                foreach (int sign in new[] {-1,1})
                    WindowRun(new Vector3(sign*w/2,y+1.25f,0),d,2,2.1f,1.45f,-sign*90,i+1);
            }
            RoofEdges(0,11.46f,0,w,d,Trim);
        }

        static void ApartmentWing(float x, float z, float w, float d, int storeys, bool entry)
        {
            for (int i=0;i<storeys;i++)
            {
                float y=i*2.68f;
                Volume("Plaster storey "+(i+1),x,y,z,w,2.47f,d,Cream);
                Volume("Olive trim",x,y+2.47f,z,w,.21f,d,Olive);
                if (i==0 && entry)
                    Front("Apartment entrance",x,1.20f,z-d/2,1.8f,2.4f,5);
                else
                    WindowRun(new Vector3(x,y+1.33f,z-d/2),w,2,1.42f,1.32f,0,i);
                WindowRun(new Vector3(x-w/2,y+1.33f,z),d,2,1.25f,1.32f,90,i);
                WindowRun(new Vector3(x+w/2,y+1.33f,z),d,2,1.25f,1.32f,-90,i+1);
            }
            RoofEdges(x,storeys*2.68f,z,w,d,Olive);
        }

        static void Apartments()
        {
            ApartmentWing(2.65f,.45f,5.1f,5.8f,4,false);
            ApartmentWing(-2.55f,-.35f,5.3f,6.2f,2,true);
            Box("Stair head",new Vector3(2.85f,11.59f,1.65f),new Vector3(1.8f,1.74f,1.45f),Surface(5,Cream,Roof));
        }

        static void Warehouse()
        {
            const float w=12.4f, d=5.4f;
            Volume("Warehouse shell",0,0,0,w,3.5f,d,Plinth,MetalRoof);
            for(int i=0;i<3;i++) Front("Roller door "+(i+1),-4.55f+i*3.05f,1.48f,-d/2,2.8f,2.95f,Shutter);
            Front("Counter window",4.55f,1.72f,-d/2,1.65f,1.12f,ShopGlass);
            Volume("Painted upper wall",0,3.5f,0,w,.51f,d,Orange,MetalRoof);
            RoofEdges(0,4.01f,0,w,d,Trim);
        }

        static void Make(string name, Action construct, string destination = Folder)
        {
            parent=new GameObject(name).transform;
            construct();
            if (!PrefabUtility.SaveAsPrefabAsset(parent.gameObject,destination+name+".prefab"))
                throw new InvalidOperationException("Could not save "+name);
            Object.DestroyImmediate(parent.gameObject);
        }

        static void Place(string path, Transform group, float x,float z,float yaw)
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var obj=(GameObject)PrefabUtility.InstantiatePrefab(prefab,group);
            obj.transform.SetPositionAndRotation(new Vector3(x,0,z),Quaternion.Euler(0,yaw,0));
            PrefabUtility.RecordPrefabInstancePropertyModifications(obj.transform);
        }

        static void Frame(Camera cam, Vector3 position, Vector3 target, float fov)
        {
            cam.transform.position=position;
            cam.transform.LookAt(target);
            cam.fieldOfView=fov;
        }

        public static void Build()
        {
            Directory.CreateDirectory(Folder+"Meshes");
            AssetDatabase.Refresh();
            atlasMaterial=AssetDatabase.LoadAssetAtPath<Material>(Shared+"Alley Atlas.mat");
            var template=GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube=template.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(template);
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            Make("Laundromat",Laundry);
            Make("Corner Shop",CornerShop);
            Make("Stepped Apartments",Apartments);
            Make("Hardware Warehouse",Warehouse);
            var group=new GameObject("Buildings").transform;
            Place(Folder+"Laundromat.prefab",group,-6.7f,-.8f,-65);
            Place(Folder+"Stepped Apartments.prefab",group,-6.95f,11.4f,-84);
            Place(Folder+"Hardware Warehouse.prefab",group,7.75f,.15f,64);
            Place(Folder+"Corner Shop.prefab",group,7.0f,12.0f,77);
            Place(Folder+"Alley Inn.prefab",group,-.35f,21.1f,9);

            parent=new GameObject("Street").transform;
            var asphalt=Box("Street surface",new Vector3(0,-.18f,0),new Vector3(450,.36f,450),cube);
            asphalt.GetComponent<MeshRenderer>().sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>(Shared+"Preview Ground.mat");
            // Sample the grey center of the plinth swatch for the lane. Mirror alternate
            // patches so adjoining edges match without baking a separate street texture.
            var paving=AssetDatabase.LoadAssetAtPath<Mesh>(Folder+"Meshes/Lane paving.asset");
            if (!paving)
            {
                paving=Object.Instantiate(cube);
                paving.name="Lane paving";
                var vertices=paving.vertices;
                var uv=paving.uv;
                for(int i=0;i<uv.Length;i++)
                    uv[i]=InnAuthoring.AtlasUV(Plinth,.45f+vertices[i].x*.51f,.63f+vertices[i].z*.47f);
                paving.uv=uv;
                AssetDatabase.CreateAsset(paving,Folder+"Meshes/Lane paving.asset");
            }
            for(int row=0;row<8;row++)
                for(int column=0;column<2;column++)
                {
                    var tile=Box("Lane paving",new Vector3((column-.5f)*8,-.0375f,-21f+row*6),new Vector3(8,.09f,6),paving);
                    // A half-turn about a horizontal axis mirrors the projection on the road.
                    tile.transform.localRotation=Quaternion.Euler(row%2*180,0,column%2*180);
                }
            // Continuous low pavement blocks run along the building fronts.
            foreach (Transform b in group)
            {
                Bounds local=default;
                bool first=true;
                foreach (var mf in b.GetComponentsInChildren<MeshFilter>())
                {
                    var s=mf.transform.localScale;
                    var half=mf.transform.localRotation*(s*.5f);
                    var ext=new Vector3(Mathf.Abs(half.x),Mathf.Abs(half.y),Mathf.Abs(half.z));
                    var bounds=new Bounds(mf.transform.localPosition,2*ext);
                    if(first){local=bounds;first=false;}else local.Encapsulate(bounds);
                }
                var w=local.size.x+1f;
                int pieces=Mathf.CeilToInt(w/2.6f);
                float step=w/pieces;
                for(int i=0;i<pieces;i++)
                {
                    var point=b.TransformPoint(new Vector3(local.center.x-w/2+(i+.5f)*step,-.015f,local.min.z-.47f));
                    Box("Pavement",point,new Vector3(step,.16f,1f),Surface(Plinth,Plinth,Roof),b.eulerAngles.y);
                }
            }

            RenderSettings.ambientMode=AmbientMode.Flat;
            RenderSettings.ambientLight=new Color(.75f,.77f,.82f);
            var sun=new GameObject("Late afternoon").AddComponent<Light>();
            sun.type=LightType.Directional;
            sun.transform.rotation=Quaternion.Euler(48,23,0);
            sun.color=new Color(1,.94f,.86f);
            sun.intensity=1.27f;
            sun.shadows=LightShadows.Soft;
            sun.shadowStrength=.58f;
            RenderSettings.sun=sun;
            var cam=new GameObject("Alley camera").AddComponent<Camera>();
            cam.tag="MainCamera";
            cam.clearFlags=CameraClearFlags.SolidColor;
            cam.backgroundColor=new Color(.66f,.72f,.74f);
            cam.allowHDR=false;
            cam.allowMSAA=false;
            Frame(cam,new Vector3(2.6f,16.8f,-28f),new Vector3(0,3.7f,7.5f),41);
            AssetDatabase.SaveAssets();
            if(!EditorSceneManager.SaveScene(scene,ScenePath)) throw new IOException(ScenePath);
            EditorSceneManager.OpenScene(ScenePath);
            SessionState.SetBool(CaptureKey,true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Watch() => EditorApplication.update+=CapturePlay;

        static void CapturePlay()
        {
            if(!SessionState.GetBool(CaptureKey,false) || !EditorApplication.isPlaying || Time.frameCount<6 || warmFrames++<12) return;
            SessionState.SetBool(CaptureKey,false);
            try
            {
                var buildings=GameObject.Find("Buildings").transform;
                var atlas=AssetDatabase.LoadAssetAtPath<Texture2D>(Shared+"AlleyAtlas.png");
                var mat=AssetDatabase.LoadAssetAtPath<Material>(Shared+"Alley Atlas.mat");
                if(buildings.childCount!=5 || atlas.width!=512 || atlas.height!=512 || mat.GetTexture("_BaseMap")!=atlas)
                    throw new InvalidOperationException("Building set or atlas mismatch");
                foreach(Transform b in buildings)
                {
                    var meshes=b.GetComponentsInChildren<MeshFilter>();
                    if(meshes.Length==0 || meshes.Any(f=>f.sharedMesh.vertexCount!=24 || f.sharedMesh.triangles.Length!=36) ||
                       b.GetComponentsInChildren<MeshRenderer>().Any(r=>r.sharedMaterial!=mat))
                        throw new InvalidOperationException("Geometry or material mismatch on "+b.name);
                    Debug.Log("ALLEY_BUILDING "+b.name+" cubes="+meshes.Length);
                }
                var cam=Camera.main;
                InnAuthoring.Capture(cam,640,360,"Five building alley");
                InnAuthoring.Capture(cam,640,360,"Five building alley");
                Frame(cam,new Vector3(-.2f,2.65f,-11.5f),new Vector3(-.1f,4.4f,15),56);
                InnAuthoring.Capture(cam,640,360,"Alley street view");
                Debug.Log("ALLEY_PLAY_OK frame="+Time.frameCount+" five prefabs one shared material and atlas; 640x360");
                EditorApplication.Exit(0);
            }
            catch(Exception e){ Debug.LogException(e); EditorApplication.Exit(1); }
        }
    }
}
