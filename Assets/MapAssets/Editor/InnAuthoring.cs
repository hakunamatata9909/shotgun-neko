using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using Object = UnityEngine.Object;

namespace ShotgunNeko.ArtStudies
{
    public static class InnAuthoring
    {
        const string Folder = "Assets/MapAssets/Shared/";
        const string AtlasPath = Folder + "AlleyAtlas.png";
        const string Output = "ArtDrafts/Buildings/UnityPreview/";
        static GameObject building;
        static Material surface;
        static Mesh cubeTemplate;
        static int partCount;
        const int Wall = 2, Cream = 3, Door = 4, RoofDoor = 5, Roof = 6, Trim = 7;

        // Cell indices follow image rows from the top left; each cell has a 4 px extruded border.
        internal static Vector2 AtlasUV(int cell, float u, float v)
        {
            float x = (cell % 4) * 128 + 4.5f + u * 119;
            float y = (3 - cell / 4) * 128 + 4.5f + v * 119;
            return new Vector2(x / 512, y / 512);
        }

        static Mesh CubeMesh(string label, int front, int side, int back, int top)
        {
            string path = "Assets/MapAssets/Buildings/Meshes/Inn/" + label + ".asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) return existing;
            Mesh mesh = Object.Instantiate(cubeTemplate);
            mesh.name = label;
            var verts = mesh.vertices;
            var normals = mesh.normals;
            var uv = new Vector2[verts.Length];
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 n = normals[i], p = verts[i];
                if (n.z < -.5f) uv[i] = AtlasUV(front, p.x + .5f, p.y + .5f);
                else if (n.z > .5f) uv[i] = AtlasUV(back, .5f - p.x, p.y + .5f);
                else if (Mathf.Abs(n.x) > .5f) uv[i] = AtlasUV(side, .5f + (n.x > 0 ? p.z : -p.z), p.y + .5f);
                else uv[i] = AtlasUV(top, p.x + .5f, p.z + .5f);
            }
            mesh.uv = uv;
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static void Add(string label, Mesh mesh, Vector3 position, Vector3 size)
        {
            GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = label;
            part.transform.SetParent(building.transform, false);
            part.transform.localPosition = position;
            part.transform.localScale = size;
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            part.GetComponent<MeshRenderer>().sharedMaterial = surface;
            partCount++;
        }

        static void Assemble()
        {
            building = new GameObject("Alley Inn");
            GameObject primitive = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cubeTemplate = primitive.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(primitive);
            Mesh stucco = CubeMesh("Plum wall", Wall, Wall, Wall, Roof);
            Mesh groundDoor = CubeMesh("Inn entrance", Door, Wall, Wall, Roof);
            Mesh curtains = CubeMesh("Curtained bay", 0, Wall, Wall, Roof);
            Mesh blinds = CubeMesh("Shuttered bay", 1, Wall, Wall, Roof);
            Mesh concrete = CubeMesh("Weathered concrete", Trim, Trim, Trim, Roof);
            Mesh head = CubeMesh("Roof access", RoofDoor, Cream, Cream, Roof);
            const float width = 6, depth = 5, baseH = 3.15f, floorH = 2.65f, bandH = .18f;
            Add("Entrance", groundDoor, new Vector3(0, baseH/2, 0), new Vector3(3, baseH, depth));
            for (int sign = -1; sign <= 1; sign += 2)
                Add("Ground wall " + sign, stucco, new Vector3(sign * 2.25f, baseH/2, 0), new Vector3(1.5f, baseH, depth));
            float y = baseH;
            for (int floor = 0; floor < 4; floor++)
            {
                Add("Floor band " + (floor + 2), concrete, new Vector3(0, y + bandH/2, 0), new Vector3(width + .025f, bandH, depth + .025f));
                y += bandH;
                for (int bay = 0; bay < 2; bay++)
                {
                    bool isCurtain = (floor + bay) % 3 != 0;
                    Add("Floor " + (floor + 2) + " bay " + (bay + 1), isCurtain ? curtains : blinds,
                        new Vector3(bay == 0 ? -1.5f : 1.5f, y + floorH/2, 0), new Vector3(3, floorH, depth));
                }
                y += floorH;
            }

            // Four narrow integral parapet pieces enclose the open roof.
            const float h = .33f, t = .18f;
            foreach (int sign in new[] { -1, 1 })
            {
                Add("Roof edge Z " + sign, concrete, new Vector3(0, y + h/2, sign * (depth-t)/2), new Vector3(width, h, t));
                Add("Roof edge X " + sign, concrete, new Vector3(sign * (width-t)/2, y+h/2, 0), new Vector3(t, h, depth-2*t));
            }
            Add("Stair head", head, new Vector3(.85f, y+1.1f, 1.03f), new Vector3(2.3f, 2.2f, 1.65f));
            Add("Stair head coping", concrete, new Vector3(.85f, y+2.26f, 1.03f), new Vector3(2.40f, .12f, 1.75f));
        }

        static Material Solid(string name, Color color)
        {
            string path = Folder + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", 0f);
            m.SetFloat("_SpecularHighlights", 0f);
            m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            return m;
        }

        internal static void Capture(Camera camera, int w, int h, string name, string directory=Output)
        {
            var target = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            var pixels = new Texture2D(w, h, TextureFormat.RGB24, false);
            camera.targetTexture = target;
            try
            {
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                pixels.Apply();
                Directory.CreateDirectory(directory);
                File.WriteAllBytes(Path.Combine(directory,name + ".png"), pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(pixels);
            }
        }

        public static void Build()
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(AtlasPath);
            importer.sRGBTexture = true;
            importer.maxTextureSize = 512;
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
            var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPath);
            if (atlas.width != 512 || atlas.height != 512) throw new Exception("Unexpected atlas dimensions.");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            surface = Solid("Alley Atlas", Color.white);
            surface.SetTexture("_BaseMap", atlas);
            EditorUtility.SetDirty(surface);
            Assemble();
            var prefab = PrefabUtility.SaveAsPrefabAssetAndConnect(building, "Assets/MapAssets/Buildings/Alley Inn.prefab", InteractionMode.AutomatedAction);
            if (!prefab || prefab.GetComponentsInChildren<MeshRenderer>().Any(r => r.sharedMaterial != surface) ||
                prefab.GetComponentsInChildren<MeshFilter>().Any(m => m.sharedMesh.triangles.Length != 36))
                throw new Exception("Prefab verification failed.");

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Preview ground";
            floor.transform.position = new Vector3(0, -.13f, 0);
            floor.transform.localScale = new Vector3(500, .25f, 500);
            floor.GetComponent<Renderer>().sharedMaterial = Solid("Preview Ground", new Color(.53f, .50f, .48f));
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.72f, .73f, .77f);
            var light = new GameObject("Afternoon sun").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(50, 32, 0);
            light.color = new Color(1, .934f, .85f);
            light.intensity = 1.45f;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = .65f;
            RenderSettings.sun = light;
            var cam = new GameObject("Reference camera").AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.48f,.46f,.45f);
            cam.orthographic = true;
            cam.orthographicSize = 9.9f;
            Vector3 center = new Vector3(0, 8.1f, 0);
            cam.transform.position = center + new Vector3(17f, 10.4f, -31f);
            cam.transform.LookAt(center);
            cam.allowHDR = false;
            cam.allowMSAA = false;
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene, "Assets/MapAssets/Scenes/Inn Preview.unity");
            Directory.CreateDirectory(Output);
            Capture(cam, 760, 820, "Inn detail");
            Capture(cam, 640, 360, "Inn 640x360");
            Debug.Log("INN_OK " + partCount + " cube renderers, one building material, atlas " + atlas.width + "x" + atlas.height + "; GPU " + SystemInfo.graphicsDeviceName);
        }

        const string CaptureKey = "AlleyInn.RequestPlayCapture";
        static int warmup;

        public static void PlayCapture()
        {
            EditorSceneManager.OpenScene("Assets/MapAssets/Scenes/Inn Preview.unity");
            SessionState.SetBool(CaptureKey, true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void WatchPlayCapture()
        {
            EditorApplication.update += CaptureWhenReady;
        }

        static void CaptureWhenReady()
        {
            if (!SessionState.GetBool(CaptureKey, false) || !EditorApplication.isPlaying || Time.frameCount < 5 || warmup++ < 15) return;
            SessionState.SetBool(CaptureKey, false);
            try
            {
                var inn = GameObject.Find("Alley Inn");
                var filters = inn.GetComponentsInChildren<MeshFilter>();
                var materials = inn.GetComponentsInChildren<MeshRenderer>().Select(r => r.sharedMaterial).Distinct().ToArray();
                if (filters.Length != 21 || filters.Any(m => m.sharedMesh.vertexCount != 24 || m.sharedMesh.triangles.Length != 36) ||
                    materials.Length != 1 || AssetDatabase.GetAssetPath(materials[0].GetTexture("_BaseMap")) != AtlasPath)
                    throw new Exception("Saved inn failed validation in play mode.");
                // Warm the offscreen render path after loading the saved scene.
                Capture(Camera.main, 760, 820, "Inn detail");
                Capture(Camera.main, 640, 360, "Inn 640x360");
                Capture(Camera.main, 760, 820, "Inn detail");
                Debug.Log("INN_PLAY_OK: " + filters.Length + " cube meshes, shared atlas and material verified. Frame " + Time.frameCount);
                EditorApplication.Exit(0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                EditorApplication.Exit(1);
            }
        }
    }
}
