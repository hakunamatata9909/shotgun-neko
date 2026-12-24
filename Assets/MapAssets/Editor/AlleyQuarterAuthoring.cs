using System;
using System.Collections.Generic;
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
       const string QuarterScene = "Assets/MapAssets/Scenes/Twenty Building Quarter.unity";
        const string QuarterKey = "ShotgunNeko.AlleyQuarter.Capture";
        const int Plum = 2, ShopDoor = 4, ServiceDoor = 5;
        static readonly (string name, Action build)[] NewBuildings =
        {
            ("Bathhouse", Bathhouse), ("Print Works", PrintWorks), ("Twin Townhouses", Townhouses),
            ("Cinema", Cinema), ("Clinic", Clinic), ("Produce Market", Market),
            ("Repair Garage", Garage), ("Boarding House", BoardingHouse), ("Parcel Depot", ParcelDepot),
            ("Textile Mill", TextileMill), ("Watch Repair", WatchRepair), ("Courtyard Flats", Courtyard),
            ("Furniture Store", FurnitureStore), ("Cold Store", ColdStore), ("Neighbourhood Offices", Offices)
        };

        // Bays are plane-thin cube faces sharing the original atlas with the wall behind them.
        static void StreetFloor(string name, float x, float z, float w, float d, float h, int wall, params int[] bays)
        {
            Volume(name,x,0,z,w,h,d,wall);
            float bayWidth = w / bays.Length;
            for (int i = 0; i < bays.Length; i++)
            {
                int tile = bays[i];
                float height = h * (tile == ShopGlass ? .69f : .85f);
                float y = height/2 + (tile == ShopGlass ? .38f : .015f);
                Front("Front bay " + (i+1), x - w/2 + (i+.5f)*bayWidth, y, z-d/2, bayWidth*.86f, height, tile);
            }
        }

        static float WindowStoreys(float x, float z, float y, float w, float d, int count,
            int bays, int wall, int band, float height=2.65f)
        {
            for (int i=0; i<count; i++)
            {
                Volume("Upper storey " + (i+1),x,y,z,w,height-.18f,d,wall);
                Volume("Painted course",x,y+height-.18f,z,w,.18f,d,band);
                float cy=y+height*.47f;
                WindowRun(new Vector3(x,cy,z-d/2), w, bays, Mathf.Min(w/bays*.74f,2.5f),height*.52f,0,i);
                int sideBays=Mathf.Max(1,Mathf.RoundToInt(d/3.2f));
                foreach(int side in new[]{-1,1})
                    WindowRun(new Vector3(x+side*w/2,cy,z),d,sideBays,1.35f,height*.48f,-90*side,i+1);
                WindowRun(new Vector3(x,cy,z+d/2),w,bays,Mathf.Min(w/bays*.56f,1.55f),height*.45f,180,i+1);
                y+=height;
            }
            return y;
        }

        static void Stack(float x,float z,float bottom,float w,float h,int wall)
        {
            Volume("Masonry flue",x,bottom,z,w,h,w,wall);
            Volume("Flue cap",x,bottom+h,z,w+.16f,.22f,w+.16f,Trim);
        }

        static void Bathhouse()
        {
            StreetFloor("Tiled entry hall",0,-1.65f,8.6f,3.4f,3.2f,Mint,ShopGlass,ShopDoor,ShopGlass);
            Volume("Bathing hall",0,0,1.85f,8.6f,4.5f,3.6f,Cream,MetalRoof);
            RoofEdges(0,3.2f,-1.65f,8.6f,3.4f,Olive);
            Stack(3.1f,2.6f,4.5f,1.05f,5.6f,Plum);
        }

        static void PrintWorks()
        {
            StreetFloor("Press room",0,0,9.6f,6,3.7f,Plinth,Shutter,ShopGlass,ServiceDoor);
            Volume("Striped fascia",0,3.7f,0,9.6f,.35f,6,Orange,MetalRoof);
            WindowStoreys(-1.45f,.6f,4.05f,6.4f,4.65f,1,3,Cream,Plinth,2.28f);
            Stack(3.45f,1.5f,4.05f,.72f,2.4f,Plinth);
        }

        static void Townhouses()
        {
            foreach (int side in new[]{-1,1})
            {
                float x=side*2.05f,z=side*.32f;
                int wall=side<0 ? Plum : Olive;
                StreetFloor("Entrance",x,z,4.1f,5.8f,2.8f,wall,ShopDoor,ShopGlass);
                float y=WindowStoreys(x,z,2.8f,4.1f,5.8f,side<0?1:2,2,wall,Trim);
                RoofEdges(x,y,z,4.1f,5.8f,Trim);
            }
        }

        static void Cinema()
        {
            StreetFloor("Cinema vestibule",0,-2.1f,9.4f,2.5f,3.15f,Plum,ShopGlass,ShopDoor,ShopDoor,ShopGlass);
            Volume("Auditorium",0,0,1.55f,9.4f,6.35f,4.8f,Plum,MetalRoof);
            Volume("Entrance crown",0,3.15f,-2.1f,9.4f,.52f,2.5f,Trim);
            // Three steps in the masonry front wall give the hall its skyline.
            Volume("Front gable",0,3.67f,-1.55f,6.8f,1.45f,1.4f,Cream);
            Volume("Gable center",0,5.12f,-1.55f,3.8f,1.65f,1.4f,Orange);
        }

        static void Clinic()
        {
            StreetFloor("Reception",0,0,7.8f,6.5f,3.1f,Mint,ShopGlass,ServiceDoor,ShopGlass);
            float y=WindowStoreys(0,0,3.1f,7.8f,6.5f,1,3,Cream,Olive);
            y=WindowStoreys(1.05f,.85f,y,5.2f,4.65f,1,2,Cream,Olive);
            RoofEdges(1.05f,y,.85f,5.2f,4.65f,Trim);
        }

        static void Market()
        {
            StreetFloor("Market stalls",0,0,12,5.2f,3.3f,Olive,Shutter,ShopGlass,ShopGlass,ShopDoor);
            Volume("High market hall",0,3.3f,.7f,12,1.05f,3.8f,Olive,MetalRoof);
            WindowRun(new Vector3(0,3.85f,-1.2f),12,5,1.7f,.56f,0,1);
        }

        static void Garage()
        {
            StreetFloor("Double garage",-1.55f,0,6.7f,6.3f,4.3f,Plinth,Shutter,Shutter);
            StreetFloor("Mechanic office",3.35f,-.45f,3.1f,5.4f,2.85f,Orange,ServiceDoor);
            RoofEdges(-1.55f,4.3f,0,6.7f,6.3f,Plinth);
            WindowStoreys(3.35f,-.45f,2.85f,3.1f,5.4f,1,1,Orange,Trim,2.15f);
        }

        static void BoardingHouse()
        {
            StreetFloor("Lobby",0,0,5.4f,6,2.9f,Olive,ShopDoor,ShopGlass);
            float y=WindowStoreys(0,0,2.9f,5.4f,6,4,2,Olive,Trim,2.5f);
            WindowStoreys(-.65f,.65f,y,3.6f,4.1f,1,1,Cream,Olive,2.25f);
        }

        static void ParcelDepot()
        {
            StreetFloor("Loading bays",0,0,10.8f,6.4f,3.7f,Plinth,Shutter,Shutter,ServiceDoor);
            Volume("Sorting floor",0,3.7f,0,10.8f,1.1f,6.4f,Cream,MetalRoof);
            WindowRun(new Vector3(0,4.28f,-3.2f),10.8f,5,1.48f,.55f,0,0);
            WindowStoreys(3.15f,.65f,4.8f,3.65f,4.9f,1,1,Plum,Trim);
        }

        static void TextileMill()
        {
            StreetFloor("Factory hall",0,0,11.6f,7.2f,4.1f,Plum,Shutter,ShopGlass,ShopGlass,ServiceDoor);
            for(int i=-1;i<=1;i++)
            {
                float x=i*3.7f;
                Volume("Clerestory",x,4.1f,.2f,2.65f,1.24f,6.3f,Cream,MetalRoof);
                WindowRun(new Vector3(x,4.78f,-2.95f),2.65f,1,1.95f,.67f,0,1);
            }
            Stack(-4.8f,2.55f,4.1f,.82f,3.8f,Plinth);
        }

        static void WatchRepair()
        {
            StreetFloor("Narrow shop",0,0,4.1f,5.4f,3,Orange,ShopGlass,ShopDoor);
            float y=WindowStoreys(0,0,3,4.1f,5.4f,2,1,Cream,Orange,2.48f);
            RoofEdges(0,y,0,4.1f,5.4f,Orange);
        }

        static void Courtyard()
        {
            foreach(int side in new[]{-1,1})
            {
                float x=side*3.87f;
                StreetFloor("Side wing",x,0,3.25f,7,2.7f,Cream,ShopDoor);
                WindowStoreys(x,0,2.7f,3.25f,7,side<0?2:1,1,Cream,Olive);
            }
            StreetFloor("Recessed lobby",0,2.15f,4.5f,2.7f,2.7f,Olive,ShopGlass,ServiceDoor);
            WindowStoreys(0,2.15f,2.7f,4.5f,2.7f,1,2,Olive,Trim);
        }

        static void FurnitureStore()
        {
            StreetFloor("Showroom",0,0,10.2f,6.6f,3.55f,Orange,ShopGlass,ShopGlass,ShopDoor);
            float y=WindowStoreys(0,0,3.55f,10.2f,6.6f,1,4,Plum,Orange);
            WindowStoreys(-1.9f,.65f,y,5.4f,4.8f,1,2,Cream,Plum);
        }

        static void ColdStore()
        {
            StreetFloor("Cold rooms",0,0,8.9f,7.3f,4.65f,Mint,Shutter,ServiceDoor);
            Volume("Insulated roof",0,4.65f,0,8.9f,.35f,7.3f,Plinth,MetalRoof);
            foreach (int side in new[]{-1,1})
                Box("Vent housing",new Vector3(side*1.95f,5.7f,.6f),new Vector3(2.5f,1.4f,2.15f),Surface(Shutter,Plinth,MetalRoof));
        }

        static void Offices()
        {
            StreetFloor("Street lobby",0,0,8,6.2f,3.2f,Plinth,ShopGlass,ShopDoor,ShopGlass);
            float y=WindowStoreys(0,0,3.2f,8,6.2f,2,3,Cream,Plinth);
            y=WindowStoreys(-.7f,.55f,y,6.1f,4.8f,2,2,Cream,Plinth);
            WindowStoreys(-1.35f,1.05f,y,4.1f,3.5f,1,2,Olive,Trim,2.3f);
        }

        static readonly string[] Existing =
            { Folder+"Laundromat.prefab", Folder+"Corner Shop.prefab", Folder+"Alley Inn.prefab",
              Folder+"Stepped Apartments.prefab", Folder+"Hardware Warehouse.prefab" };

        static string[] PrefabPaths() => Existing.Concat(NewBuildings.Select(b=>Folder+b.name+".prefab")).ToArray();

        public static void BuildQuarter()
        {
            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            atlasMaterial=AssetDatabase.LoadAssetAtPath<Material>(Shared+"Alley Atlas.mat");
            var template=GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube=template.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(template);
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            foreach(var design in NewBuildings) Make(design.name,design.build);
            var blocks=new GameObject("Buildings").transform;
            var paths=PrefabPaths();
            int[] order={4,0,10,15,18, 11,7,3,1,13, 5,16,8,14,12, 6,9,2,17,19};
            float[] columns={-29,-16,1,15,29};
            float[] rows={-20,-6.1f,5.4f,19.9f};
            for(int i=0;i<order.Length;i++)
            {
                int row=i/5,col=i%5;
                float yaw=row%2==0 ? 180 : 0;
                if(row==0) yaw=col%2==0 ? -6 : -20;
                if(col==1 && row==2) yaw=-90;
                if(col==2 && row==1) yaw=90;
                Place(paths[order[i]],blocks,columns[col],rows[row]+((col%3)-1)*.55f,yaw);
            }
            parent=new GameObject("Street").transform;
            var ground=Box("District ground",new Vector3(0,-.19f,0),new Vector3(440,.30f,440),cube);
            ground.GetComponent<Renderer>().sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>(Shared+"Preview Ground.mat");
            var paving=AssetDatabase.LoadAssetAtPath<Mesh>(Folder+"Meshes/Lane paving.asset");
            for(int x=0;x<11;x++)
                for(int z=0;z<9;z++)
                {
                    var tile=Box("Worn paving",new Vector3((x-5)*7.5f,-.064f,(z-4)*6),new Vector3(7.5f,.10f,6),paving);
                    tile.transform.rotation=Quaternion.Euler(z%2*180,0,x%2*180);
                }
            // A narrow pavement follows each frontage and visually separates pavement from roadway.
            foreach(Transform b in blocks)
            {
                var renderers=b.GetComponentsInChildren<MeshRenderer>();
                var bounds=renderers[0].bounds;
                foreach(var r in renderers) bounds.Encapsulate(r.bounds);
                bool sideways=Mathf.Abs(b.forward.x)>.5f;
                float width=sideways?bounds.size.z:bounds.size.x;
                float depth=sideways?bounds.size.x:bounds.size.z;
                int count=Mathf.CeilToInt(width/2.8f);
                for(int i=0;i<count;i++)
                {
                    var point=b.position+b.right*(width*((i+.5f)/count-.5f))-b.forward*(depth*.5f+.42f);
                    Box("Kerb",point,new Vector3(width/count,.13f,.84f),Surface(Plinth,Plinth,Roof),b.eulerAngles.y);
                }
            }
            RenderSettings.ambientMode=AmbientMode.Flat;
            RenderSettings.ambientLight=new Color(.74f,.76f,.82f);
            var sun=new GameObject("Afternoon sun").AddComponent<Light>();
            sun.type=LightType.Directional;
            sun.transform.rotation=Quaternion.Euler(46,32,0);
            sun.color=new Color(1,.945f,.87f);
            sun.intensity=1.3f;
            sun.shadows=LightShadows.Soft;
            sun.shadowStrength=.68f;
            RenderSettings.sun=sun;
            var cam=new GameObject("Quarter camera").AddComponent<Camera>();
            cam.tag="MainCamera";
            cam.clearFlags=CameraClearFlags.SolidColor;
            cam.backgroundColor=new Color(.66f,.72f,.75f);
            cam.allowHDR=false;
            cam.allowMSAA=false;
            cam.orthographic=true;
            cam.orthographicSize=29;
            Frame(cam,new Vector3(32,63,-86),new Vector3(0,3.2f,0),46);
            AssetDatabase.SaveAssets();
            if(!EditorSceneManager.SaveScene(scene,QuarterScene)) throw new IOException(QuarterScene);
            EditorSceneManager.OpenScene(QuarterScene);
            var instances=GameObject.Find("Buildings").transform.Cast<Transform>()
                .Select(t=>PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject)).ToArray();
            if(!new HashSet<string>(paths).SetEquals(instances) || instances.Length!=20)
                throw new InvalidOperationException("The saved scene must reference all twenty distinct prefabs.");
            SessionState.SetBool(QuarterKey,true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void WatchQuarter() => EditorApplication.update+=CaptureQuarter;

        static void CaptureQuarter()
        {
            if(!SessionState.GetBool(QuarterKey,false) || !EditorApplication.isPlaying || Time.frameCount<15) return;
            SessionState.SetBool(QuarterKey,false);
            try
            {
                var blocks=GameObject.Find("Buildings").transform;
                var mat=AssetDatabase.LoadAssetAtPath<Material>(Shared+"Alley Atlas.mat");
                var atlas=AssetDatabase.LoadAssetAtPath<Texture2D>(Shared+"AlleyAtlas.png");
                var meshes=blocks.GetComponentsInChildren<MeshFilter>().Where(m=>!m.GetComponentInParent<RopeSign>()).ToArray();
                if(blocks.childCount!=20 || atlas.width!=512 || atlas.height!=512 || mat.GetTexture("_BaseMap")!=atlas ||
                    meshes.Any(m=>m.GetComponent<MeshRenderer>().sharedMaterial!=mat) ||
                    meshes.Any(m=>m.sharedMesh.vertexCount!=24 || m.sharedMesh.triangles.Length!=36))
                    throw new InvalidOperationException("Quarter play mode check failed");
                var cam=Camera.main;
                InnAuthoring.Capture(cam,640,360,"Twenty building quarter");
                InnAuthoring.Capture(cam,640,360,"Twenty building quarter");
                cam.orthographic=false;
                Frame(cam,new Vector3(-8.5f,3.35f,-26f),new Vector3(-6.7f,4.7f,10),59);
                InnAuthoring.Capture(cam,640,360,"Quarter cross lane");
                Frame(cam,new Vector3(35.5f,2.6f,13.2f),new Vector3(2,4.1f,13.1f),61);
                InnAuthoring.Capture(cam,640,360,"Quarter market lane");
                CaptureCatalogue(cam,blocks);
                Debug.Log($"QUARTER_PLAY_OK buildings={blocks.childCount} cubeRenderers={meshes.Length} material=1 atlas=512x512 frame={Time.frameCount}");
                EditorApplication.Exit(0);
            }
            catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
        }

        // Capture each actual prefab from the same local angle without its neighbours.
        static void CaptureCatalogue(Camera cam,Transform blocks)
        {
            string temp="Library/QuarterThumbnails";
            Directory.CreateDirectory(temp);
            cam.orthographic=true;
            cam.backgroundColor=new Color(.66f,.63f,.59f);
            cam.cullingMask=1<<30;
            int i=0;
            foreach(string path in PrefabPaths())
            {
                string name=Path.GetFileNameWithoutExtension(path);
                Transform b=blocks.Find(name);
                var renderers=b.GetComponentsInChildren<MeshRenderer>().Where(r=>!r.GetComponentInParent<RopeSign>()).ToArray();
                var bounds=renderers[0].bounds;
                foreach(var r in renderers){r.gameObject.layer=30;bounds.Encapsulate(r.bounds);}
                cam.transform.position=bounds.center+b.rotation*new Vector3(14,9,-25);
                cam.transform.LookAt(bounds.center);
                float vertical=0,horizontal=0;
                foreach(int sx in new[]{-1,1}) foreach(int sy in new[]{-1,1}) foreach(int sz in new[]{-1,1})
                {
                    var delta=Vector3.Scale(bounds.extents,new Vector3(sx,sy,sz));
                    vertical=Mathf.Max(vertical,Mathf.Abs(Vector3.Dot(delta,cam.transform.up)));
                    horizontal=Mathf.Max(horizontal,Mathf.Abs(Vector3.Dot(delta,cam.transform.right)));
                }
                cam.orthographicSize=Mathf.Max(vertical,horizontal*160/200f)*1.05f;
                InnAuthoring.Capture(cam,200,160,(++i).ToString("00"),temp);
                foreach(var r in renderers) r.gameObject.layer=0;
            }
        }
    }
}
