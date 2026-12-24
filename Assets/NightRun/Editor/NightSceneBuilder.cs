using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace ShotgunNeko.Night.Editor
{
    public static class NightSceneBuilder
    {
        public const string ScenePath="Assets/NightRun/Scenes/Market After Hours.unity";
        const string Baking="Assets/NightRun/Street/Meshes/";
        const string Shared="Assets/MapAssets/Shared/";
        static readonly string[] buildings={"Cold Store","Laundromat","Hardware Warehouse","Corner Shop","Alley Inn","Watch Repair",
            "Produce Market","Courtyard Flats","Furniture Store","Clinic","Parcel Depot","Bathhouse","Cinema","Print Works",
            "Twin Townhouses","Textile Mill","Boarding House","Neighbourhood Offices","Repair Garage","Stepped Apartments"};
        static T Load<T>(string path) where T:Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new FileNotFoundException(path);
        static GameObject Place(GameObject asset,Transform parent) => (GameObject)PrefabUtility.InstantiatePrefab(asset,parent);
        static Transform Marker(string name,Transform parent,Vector3 position)
        {
            var t=new GameObject(name).transform; t.SetParent(parent,false); t.position=position; return t;
        }
        static void Field(SerializedObject target,string name,Object value) => target.FindProperty(name).objectReferenceValue=value;
        static void ArrayField<T>(SerializedObject target,string name,List<T> values) where T:Object
        {
            var list=target.FindProperty(name); list.arraySize=values.Count;
            for(int i=0;i<values.Count;i++) list.GetArrayElementAtIndex(i).objectReferenceValue=values[i];
        }
        static Material Finish(string name,Color color,float glow=0)
        {
            string path=Baking+name+".mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!material){ material=new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(material,path); }
            material.SetColor("_BaseColor",color); material.SetFloat("_Smoothness",.12f);
            if(glow>0){material.EnableKeyword("_EMISSION"); material.SetColor("_EmissionColor",color*glow);}
            EditorUtility.SetDirty(material);return material;
        }
        static Transform Solid(string name,Transform parent,Vector3 pos,Vector3 size,Material mat,bool solid=false)
        {
            var box=GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name=name; box.transform.SetParent(parent,false); box.transform.localPosition=pos; box.transform.localScale=size;
            box.GetComponent<MeshRenderer>().sharedMaterial=mat;
            if(!solid) Object.DestroyImmediate(box.GetComponent<BoxCollider>());
            return box.transform;
        }
        // Immutable painted cubes share an atlas. Keep original prefab instances/colliders for authoring and comparison.
        static void Bake(Transform root,string name,string childName,Material mat,bool keepSources)
        {
            var inputs=root.GetComponentsInChildren<MeshFilter>().Where(m=>m.GetComponent<MeshRenderer>().sharedMaterial==mat).ToArray();
            var combines=inputs.Select(m=>new CombineInstance{mesh=m.sharedMesh,transform=root.worldToLocalMatrix*m.transform.localToWorldMatrix}).ToArray();
            var mesh=new Mesh { name=name };
            mesh.CombineMeshes(combines,true,true,false);
            string path=Baking+name+".asset";
            var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(existing){EditorUtility.CopySerialized(mesh,existing);Object.DestroyImmediate(mesh);mesh=existing;}
            else AssetDatabase.CreateAsset(mesh,path);
            foreach(var source in inputs)
            {
                if(keepSources) source.GetComponent<MeshRenderer>().enabled=false;
                else Object.DestroyImmediate(source.gameObject);
            }
            var result=new GameObject(childName,typeof(MeshFilter),typeof(MeshRenderer));
            result.transform.SetParent(root,false); result.GetComponent<MeshFilter>().sharedMesh=mesh;
            result.GetComponent<MeshRenderer>().sharedMaterial=mat;
        }
        public static void SetBuildingBatching(bool combined)
        {
            var district=GameObject.Find("Market frontages");
            foreach(Transform block in district.transform)
                foreach(var r in block.GetComponentsInChildren<MeshRenderer>(true))
                    r.enabled=r.name=="Baked frontage"?combined:!combined;
        }
        static GameObject Pickup(string name,bool leaf,Material green,Material amber,Material ivory)
        {
            var root=Marker(name,null,Vector3.zero);
            Solid("Stem",root,Vector3.zero,leaf?new(.035f,.33f,.035f):new(.20f,.36f,.10f),leaf?green:amber);
            if(leaf)
            {
                for(int i=0;i<3;i++)
                {
                    float side=i%2==0?-1:1;
                    var petal=Solid("Leaf",root,new(side*.07f,.06f+i*.075f,0),new(.105f,.155f,.047f),green);
                    petal.localRotation=Quaternion.Euler(0,0,side*-40);
                }
            }
            else
            {
                Solid("Paper band",root,new(0,.016f,-.005f),new(.205f,.127f,.112f),ivory);
                Solid("Crimp",root,new(0,.185f,0),new(.235f,.033f,.10f),amber);
            }
            return root.gameObject;
        }

        // Two continuous skyline mattes give a rising camera a horizon without adding interactive buildings.
        static void Skyline(int layer,Color color)
        {
            var random=new System.Random(169+layer);
            var vertices=new List<Vector3>();var faces=new List<int>();
            float extent=19+layer*13;
            for(int side=0;side<4;side++)
            {
                float from=side<2?-26:-extent;
                float end=side<2?90:extent;
                Vector3 Point(float u,float y) => side switch {
                    0=>new Vector3(-extent,y,u), 1=>new Vector3(extent,y,u),
                    2=>new Vector3(u,y,-26-layer*8), _=>new Vector3(u,y,90+layer*8)
                };
                void Slab(float a,float b,float height)
                {
                    int k=vertices.Count;
                    vertices.Add(Point(a,-2));vertices.Add(Point(b,-2));vertices.Add(Point(b,height));vertices.Add(Point(a,height));
                    bool reverse=side==0 || side==3;
                    foreach(int index in reverse?new[]{0,2,1,0,3,2}:new[]{0,1,2,0,2,3}) faces.Add(k+index);
                }
                while(from<end)
                {
                    float width=2.8f+(float)random.NextDouble()*5.4f;
                    float next=Mathf.Min(end,from+width);
                    float h=3.1f+layer*3.4f+(float)random.NextDouble()*4.6f;
                    float ledge=Mathf.Lerp(from,next,.56f),stack=Mathf.Lerp(from,next,.73f);
                    Slab(from,ledge,h);Slab(ledge,stack,h+(float)random.NextDouble()*1.9f);Slab(stack,next,h);
                    from=next;
                }
            }
            string name="Skyline "+(layer+1);
            var mesh=new Mesh {name=name};mesh.SetVertices(vertices);mesh.SetTriangles(faces,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
            var existing=AssetDatabase.LoadAssetAtPath<Mesh>(Baking+name+".asset");
            if(existing){EditorUtility.CopySerialized(mesh,existing);Object.DestroyImmediate(mesh);mesh=existing;}
            else AssetDatabase.CreateAsset(mesh,Baking+name+".asset");
            var matte=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));matte.GetComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=matte.GetComponent<MeshRenderer>();renderer.sharedMaterial=Finish(name,color);
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
        }
        [MenuItem("Shotgun Neko/Build Market After Hours")]
        public static void Build()
        {
            Directory.CreateDirectory(Baking); Directory.CreateDirectory(Path.GetDirectoryName(ScenePath)); AssetDatabase.Refresh();
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var atlas=Load<Material>(Shared+"Alley Atlas.mat");
            var groundMat=Load<Material>(Shared+"Preview Ground.mat");
            var district=Marker("Market frontages",null,Vector3.zero);
            var blocks=new List<Transform>();
            for(int i=0;i<buildings.Length;i++)
            {
                int side=i%2==0?-1:1;
                var model=Place(Load<GameObject>("Assets/MapAssets/Buildings/"+buildings[i]+".prefab"),district);
                var t=model.transform;
                // Bring the low receiving roof under the downward-shot trajectory at the first crossing.
                float z=i==0?-.15f:1.6f+(i/2)*7.1f;
                t.SetPositionAndRotation(new(side*5.65f,0,z),Quaternion.Euler(0,side*90f,0));
                t.localScale=Vector3.one*(i==0?.60f:.69f);
                Bake(t,"Market "+buildings[i],"Baked frontage",atlas,true);
                blocks.Add(t);
            }
            var street=Marker("Street surface",null,Vector3.zero);
            Solid("Street collision",street,new(0,-.18f,28),new(130,.30f,129),groundMat,true);
            var pavement=Marker("Worn paving",street,Vector3.zero); var tileMesh=Load<Mesh>("Assets/MapAssets/Buildings/Meshes/Lane paving.asset");
            for(int x=-2;x<=2;x++) for(int z=-4;z<=13;z++)
            {
                var tile=Solid("Pavers",pavement,new(x*6,-.066f,z*6),new(6,.10f,6),atlas);
                tile.GetComponent<MeshFilter>().sharedMesh=tileMesh; tile.localRotation=Quaternion.Euler(0,(x+z)%2==0?0:180,0);
            }
            Bake(pavement,"Market street tiles","Painted street",atlas,false);
            var wire=Finish("Market wire",new(.16f,.15f,.13f));
            var light=Finish("Market lamps",new(1,.64f,.21f),.65f);
            var cables=Marker("Overhead lamps",null,Vector3.zero);
            for(int row=0;row<6;row++)
            {
                float z=6+row*11;
                for(int j=-3;j<=3;j++)
                {
                    float curve=.059f*j*j;
                    Solid("Cable",cables,new(j*1.65f,6.4f+curve,z),new(1.7f,.030f,.03f),wire).localRotation=Quaternion.Euler(0,0,j*4);
                    if(j%2==0)
                    {
                        Solid("Socket",cables,new(j*1.65f,6.29f+curve,z),new(.10f,.20f,.10f),wire);
                        Solid("Bulb",cables,new(j*1.65f,6.12f+curve,z),new(.17f,.22f,.17f),light);
                    }
                }
            }
            Bake(cables,"Market cable runs","Wire",wire,false); Bake(cables,"Market bulbs","Amber glass",light,false);
            Skyline(0,new(.43f,.46f,.45f));Skyline(1,new(.55f,.57f,.56f));
            var sun=new GameObject("Late market sun").AddComponent<Light>(); sun.type=LightType.Directional;
            sun.color=new(1,.86f,.67f);sun.intensity=1.42f;sun.shadows=LightShadows.Soft;sun.shadowStrength=.62f;
            sun.transform.rotation=Quaternion.Euler(48,-36,0); RenderSettings.sun=sun;
            RenderSettings.skybox=Load<Material>("Assets/NightRun/Street/Sky/Namsan Dusk.mat");
            RenderSettings.ambientMode=AmbientMode.Flat; RenderSettings.ambientLight=new(.70f,.73f,.79f);
            RenderSettings.fog=true;RenderSettings.fogMode=FogMode.Linear;RenderSettings.fogColor=new(.70f,.68f,.65f);
            RenderSettings.fogStartDistance=24;RenderSettings.fogEndDistance=85;
            var cam=new GameObject("Shoulder camera",typeof(AudioListener)).AddComponent<Camera>();
            cam.gameObject.tag="MainCamera";cam.clearFlags=CameraClearFlags.Skybox;
            cam.fieldOfView=63;cam.nearClipPlane=.055f;cam.farClipPlane=115;cam.allowHDR=false;cam.allowMSAA=false;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing=false;
            var back=new GameObject("Letterbox",typeof(Camera)).GetComponent<Camera>();
            back.depth=-10;back.cullingMask=0;back.clearFlags=CameraClearFlags.SolidColor;back.backgroundColor=new(.035f,.05f,.055f);
            back.allowHDR=false;back.allowMSAA=false;back.GetUniversalAdditionalCameraData().renderShadows=false;
            var spawn=Marker("Player start",null,new(0,.045f,-6));spawn.rotation=Quaternion.Euler(0,11,0);
            cam.transform.SetPositionAndRotation(new(.07f,1.15f,-8.35f),Quaternion.Euler(0,11,0));
            var roofPoint=new Vector3(-4.5f,0,.15f);
            Physics.SyncTransforms();
            if(Physics.Raycast(roofPoint+Vector3.up*9,Vector3.down,out var roof,15)) roofPoint=roof.point;
            var landing=Marker("Receiving rooftop",null,roofPoint+Vector3.up*.055f);
            var playerTemplate=new GameObject("Market Player");
            playerTemplate.AddComponent<AlleyPlayer>();
            var capsule=playerTemplate.GetComponent<CharacterController>();
            capsule.height=.92f;capsule.radius=.24f;capsule.center=new(0,.46f,0);capsule.stepOffset=.22f;
            var playerPrefab=PrefabUtility.SaveAsPrefabAsset(playerTemplate,"Assets/NightRun/Player/Market Player.prefab");
            Object.DestroyImmediate(playerTemplate);
            var player=Place(playerPrefab,null).GetComponent<AlleyPlayer>();
            player.transform.SetPositionAndRotation(spawn.position,spawn.rotation);
            var arena=new GameObject("Market after hours").AddComponent<NightArena>();
            var green=Finish("Catnip leaf",new(.31f,.85f,.49f),.24f);var ivory=Finish("Paper label",new(.96f,.89f,.66f));
            var a=new SerializedObject(arena);
            Field(a,"player",player);Field(a,"worldCamera",cam); Field(a,"spawn",spawn);Field(a,"landing",landing);
            Field(a,"machinePen",Marker("Machine pool",null,Vector3.zero));
            var catPrefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/NightRun/Player/Market Cat.prefab");
            Field(a,"cat",catPrefab?catPrefab:Load<GameObject>("Assets/PlayerAssets/MarmaladeCat/MarmaladeCat.prefab"));
            var animatedGun=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/NightRun/Player/Market M1887.fbx");
            Field(a,"gun",animatedGun?animatedGun:Load<GameObject>("Assets/PlayerAssets/M1887/M1887.prefab"));
            Field(a,"catnipVisual",Pickup("Dropped catnip",true,green,light,ivory));
            Field(a,"treatVisual",Pickup("Churu packet",false,green,light,ivory));
            var mobs=new List<GameObject>();
            for(int i=0;i<=10;i++)
            {
                var asset=Load<GameObject>(MachineAuthoring.PrefabPath(i));
                if(!asset.GetComponent<AlleyMachine>()) throw new InvalidDataException("Missing AlleyMachine on "+AssetDatabase.GetAssetPath(asset));
                mobs.Add(asset);
            }
            ArrayField(a,"roster",mobs);ArrayField(a,"districtBlocks",blocks);
            var spots=new List<Transform>();
            foreach(var pos in new[]{new Vector3(-1.5f,0,1),new Vector3(1.7f,0,4),new Vector3(-1.6f,0,8)}) spots.Add(Marker("Treat site",null,pos));
            ArrayField(a,"feedingSpots",spots);a.ApplyModifiedPropertiesWithoutUndo();
            var displayTemplate=new GameObject("Market Display",typeof(MarketDisplay));
            var style=new SerializedObject(displayTemplate.GetComponent<MarketDisplay>());
            MarketArtBuild.Pack();
            var icons=new List<Sprite>();
            foreach(var name in new[]{"magazine","kick-pump","air-fireworks","scrap-domino","last-shell","roof-landing","double-clack","nine-lives","alley-billiards","wall-kick",
                "cloud-step","kick-ripple","fish-stamp","beat-reload"})
                icons.Add(Load<Sprite>($"Assets/NightRun/UpgradeIcons/{name}.png"));
            ArrayField(style,"upgradeIcons",icons);
            style.ApplyModifiedPropertiesWithoutUndo();
            var hudPrefab=PrefabUtility.SaveAsPrefabAsset(displayTemplate,"Assets/NightRun/Street/Market Display.prefab");
            Object.DestroyImmediate(displayTemplate);
            var hud=Place(hudPrefab,null).GetComponent<MarketDisplay>();
            var hudInstance=new SerializedObject(hud);Field(hudInstance,"arena",arena);hudInstance.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.RecordPrefabInstancePropertyModifications(hud);
            AssetDatabase.SaveAssets();
            if(!EditorSceneManager.SaveScene(scene,ScenePath)) throw new IOException(ScenePath);
            Debug.Log($"MARKET_SCENE saved {ScenePath}, {blocks.Count} frontages and {mobs.Count} machines");
            EditorSceneManager.OpenScene(ScenePath);
            var loaded=new SerializedObject(Object.FindAnyObjectByType<NightArena>());
            var refs=loaded.FindProperty("roster");
            for(int i=0;i<11;i++)
                if(!(refs.GetArrayElementAtIndex(i).objectReferenceValue is GameObject prefab) || !prefab.GetComponent<AlleyMachine>())
                    throw new InvalidDataException("Saved scene lost machine "+i);
        }
    }
}
