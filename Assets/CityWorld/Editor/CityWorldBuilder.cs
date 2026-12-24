using System.Collections.Generic;
using System.IO;
using ShotgunNeko.Night;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ShotgunNeko.World.Editor
{
    /// <summary>
    /// B01·B02·B06. 씬 세 개를 코드로 조립한다.
    /// Test Alley는 임시 플레이어와 고정 골목을 쓰는 B 작업 씬,
    /// Alley Integration은 같은 고정 골목에 A의 실제 플레이어 프리팹을 꽂은 씬,
    /// City Integration은 실제 플레이어와 매 스테이지 새로 생성되는 도시를 쓰는 통합 씬이다.
    /// </summary>
    public static class CityWorldBuilder
    {
        public const string Folder = "Assets/CityWorld/";
        public const string TestAlleyScene = Folder + "Scenes/Test Alley.unity";
        public const string AlleyIntegrationScene = Folder + "Scenes/Alley Integration.unity";
        public const string IntegrationScene = Folder + "Scenes/City Integration.unity";
        const string Pickups = Folder + "Pickups/";
        const string Buildings = "Assets/MapAssets/Buildings/";
        const string Shared = "Assets/MapAssets/Shared/";
        const string Machines = "Assets/NightRun/Enemies/Prefabs/";
        public const string WaveAsset = Folder + "Waves/Stage Waves.asset";
        // 쉬운 적부터 웨이브마다 두 종씩 더해 가는 순서.
        static readonly string[] UnlockOrder =
        {
            "Patrol Drone", "Post Glider", "Sign Mender", "Alarm Beacon", "Cable Reel",
            "Signal Watcher", "Vent Impeller", "Street Sweeper", "Shutter Jack", "Crate Mule"
        };
        const float BuildingScale = .69f;

        [MenuItem("Shotgun Neko/City World/Build Test Alley (stand-in player)")]
        public static void BuildTestAlley() => Build(false, false);
        [MenuItem("Shotgun Neko/City World/Build Alley Integration (real player, fixed alley)")]
        public static void BuildAlleyIntegration() => Build(true, false);
        [MenuItem("Shotgun Neko/City World/Build City Integration (real player, generated city)")]
        public static void BuildIntegration() => Build(true, true);
        public static void BuildAll() { Build(false, false); Build(true, false); Build(true, true); }

        [MenuItem("Shotgun Neko/City World/Rebuild default wave table")]
        public static WaveTable RebuildWaveTable()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(WaveAsset));
            var table = AssetDatabase.LoadAssetAtPath<WaveTable>(WaveAsset);
            if (!table)
            {
                table = ScriptableObject.CreateInstance<WaveTable>();
                AssetDatabase.CreateAsset(table, WaveAsset);
            }
            var boss = Load<GameObject>(Machines + "Compactor Boss.prefab");
            var pacing = new (int duration, int midReward, int bossLead, int maxAlive, float spawnInterval, float bossHealth)[]
            {
                (60,  12, 15, 10, .90f, 1f),
                (85,  20, 18, 13, .82f, 1.15f),
                (95,  25, 22, 15, .73f, 1.30f),
                (100, 29, 24, 17, .66f, 1.55f),
                (135, 49, 43, 28, .42f, 1.80f)
            };
            var specs = new WaveSpec[pacing.Length];
            for (int index = 0; index < specs.Length; index++)
            {
                var pace = pacing[index];
                int species = Mathf.Min(UnlockOrder.Length, (index + 1) * 2);
                var machines = new GameObject[species];
                for (int i = 0; i < species; i++) machines[i] = Load<GameObject>(Machines + UnlockOrder[i] + ".prefab");
                specs[index] = new WaveSpec
                {
                    label = $"Stage {index + 1}", machines = machines, boss = boss,
                    machineUnlockSeconds = index == 1 ? new[] { 0f, 0f, 20f, 40f } : System.Array.Empty<float>(),
                    durationSeconds = pace.duration,
                    midRewardSeconds = pace.midReward,
                    bossLeadSeconds = pace.bossLead,
                    maxAlive = pace.maxAlive,
                    spawnInterval = pace.spawnInterval,
                    bossHealthScale = pace.bossHealth
                };
            }
            table.Replace(specs);
            EditorUtility.SetDirty(table);
            AssetDatabase.SaveAssets();
            return table;
        }

        // 손으로 고친 웨이브 데이터를 덮어쓰지 않도록, 없을 때만 기본 표를 만든다.
        static WaveTable WaveTableOrDefault()
        {
            var table = AssetDatabase.LoadAssetAtPath<WaveTable>(WaveAsset);
            return table ? table : RebuildWaveTable();
        }

        /// <summary>충돌 상자가 있는 건물 프리팹 전부. 경로 순으로 정렬해 시드 결과가 기기마다 같게 한다.</summary>
        public static List<GameObject> BuildingPrefabs()
        {
            var found = new List<GameObject>();
            var paths = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { Buildings.TrimEnd('/') }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetDirectoryName(path)?.Replace('\\', '/') + "/" == Buildings) paths.Add(path);
            }
            paths.Sort(string.CompareOrdinal);
            foreach (string path in paths)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab && prefab.GetComponentInChildren<BoxCollider>(true)) found.Add(prefab);
            }
            if (found.Count == 0) throw new FileNotFoundException("No building prefabs in " + Buildings);
            return found;
        }

        static T Load<T>(string path) where T : Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new FileNotFoundException(path);
        static GameObject FirstExisting(params string[] paths)
        {
            foreach (string path in paths)
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (asset) return asset;
            }
            throw new FileNotFoundException(string.Join(" | ", paths));
        }
        static Transform Marker(string name, Transform parent, Vector3 position, float yaw = 0f)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            return t;
        }
        static void Field(SerializedObject target, string name, Object value)
        {
            var property = target.FindProperty(name) ?? throw new InvalidDataException("Missing field " + name);
            property.objectReferenceValue = value;
        }
        static void ArrayField<T>(SerializedObject target, string name, IReadOnlyList<T> values) where T : Object
        {
            var list = target.FindProperty(name) ?? throw new InvalidDataException("Missing field " + name);
            list.arraySize = values.Count;
            for (int i = 0; i < values.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
        static Material Paint(string name, Color color, float glow)
        {
            string path = Pickups + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", .12f);
            if (glow > 0f)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color * glow);
            }
            EditorUtility.SetDirty(material);
            return material;
        }
        static Transform Block(string name, Transform parent, Vector3 localPosition, Vector3 size, Material material, bool solid)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = localPosition;
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (!solid) Object.DestroyImmediate(box.GetComponent<BoxCollider>());
            return box.transform;
        }

        // 큐브 조합으로 만드는 임시 습득물. 충돌체가 없어 조준·이동을 가리지 않는다.
        static GameObject PickupPrefab(string name, bool catnip)
        {
            var green = Paint("Catnip leaf", new Color(.31f, .85f, .49f), .24f);
            var amber = Paint("Churu packet", new Color(1f, .64f, .21f), .2f);
            var ivory = Paint("Churu label", new Color(.96f, .89f, .66f), 0f);
            var root = new GameObject(name).transform;
            if (catnip)
            {
                Block("Stem", root, Vector3.zero, new Vector3(.035f, .33f, .035f), green, false);
                for (int i = 0; i < 3; i++)
                {
                    float side = i % 2 == 0 ? -1f : 1f;
                    var leaf = Block("Leaf", root, new Vector3(side * .07f, .06f + i * .075f, 0f), new Vector3(.105f, .155f, .047f), green, false);
                    leaf.localRotation = Quaternion.Euler(0f, 0f, side * -40f);
                }
            }
            else
            {
                Block("Packet", root, Vector3.zero, new Vector3(.20f, .36f, .10f), amber, false);
                Block("Paper band", root, new Vector3(0f, .016f, -.005f), new Vector3(.205f, .127f, .112f), ivory, false);
                Block("Crimp", root, new Vector3(0f, .185f, 0f), new Vector3(.235f, .033f, .10f), amber, false);
            }
            var prefab = PrefabUtility.SaveAsPrefabAsset(root.gameObject, Pickups + name + ".prefab");
            Object.DestroyImmediate(root.gameObject);
            return prefab;
        }

        static Transform PlaceBuilding(string name, Transform parent, float x, float z, float yaw)
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(Buildings + name + ".prefab"), parent);
            model.transform.SetPositionAndRotation(new Vector3(x, 0f, z), Quaternion.Euler(0f, yaw, 0f));
            model.transform.localScale = Vector3.one * BuildingScale;
            if (!model.GetComponent<RopeSwingSurface>()) model.AddComponent<RopeSwingSurface>();
            return model.transform;
        }

        static Vector3 RoofPoint(float x, float z)
        {
            if (!Physics.Raycast(new Vector3(x, 40f, z), Vector3.down, out var roof, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                throw new InvalidDataException($"No surface under ({x}, {z})");
            return roof.point;
        }

        static void Build(bool realPlayer, bool generated)
        {
            Directory.CreateDirectory(Folder + "Scenes");
            Directory.CreateDirectory(Pickups);
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            Transform spawn;
            var enemySpawns = new List<Transform>();
            var treatSites = new List<Transform>();
            int buildingCount = 0;
            if (generated)
            {
                // B06: 도시는 실행 중에 만들어진다. 출발 노드가 항상 스테이지 오브젝트의 위치에 오므로 플레이어도 여기에 둔다.
                spawn = Marker("Player start", null, new Vector3(0f, .05f, 0f));
            }
            else
            {
                // B02: 건물 두 채가 마주 보는 골목. 왼쪽은 낮은 창고(받는 옥상), 오른쪽은 높은 빨래방.
                var alley = Marker("Test alley", null, Vector3.zero);
                Block("Street", alley, new Vector3(0f, -.15f, 6f), new Vector3(70f, .30f, 80f), Load<Material>(Shared + "Preview Ground.mat"), true);
                var buildings = Marker("Buildings", alley, Vector3.zero);
                PlaceBuilding("Hardware Warehouse", buildings, -5.65f, 6f, -90f);
                PlaceBuilding("Laundromat", buildings, 5.65f, 6f, 90f);
                buildingCount = 2;
                Physics.SyncTransforms();

                var markers = Marker("Stage markers", alley, Vector3.zero);
                spawn = Marker("Player start", markers, new Vector3(0f, .05f, -3f));
                Vector3 lowRoof = RoofPoint(-5.65f, 6f);
                Marker("Receiving rooftop", markers, lowRoof);
                foreach (var at in new[] { new Vector3(0f, 0f, 13.5f), new Vector3(-2.2f, 0f, 16f), new Vector3(2.2f, 0f, 15f),
                             new Vector3(0f, 0f, 19f), new Vector3(-1.5f, 0f, -11f) })
                    enemySpawns.Add(Marker("Enemy spawn", markers, at));
                treatSites.Add(Marker("Treat site · rooftop", markers, lowRoof));
                treatSites.Add(Marker("Treat site · alley end", markers, new Vector3(0f, 0f, 11f)));
                treatSites.Add(Marker("Treat site · alley mouth", markers, new Vector3(1.6f, 0f, 1f)));
            }

            var sun = new GameObject("Late sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, .86f, .67f);
            sun.intensity = 1.42f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = .62f;
            sun.transform.rotation = Quaternion.Euler(48f, -36f, 0f);
            RenderSettings.sun = sun;
            var sky = AssetDatabase.LoadAssetAtPath<Material>("Assets/NightRun/Street/Sky/Namsan Dusk.mat");
            if (sky) RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.70f, .73f, .79f);
            if (generated)
            {
                // Keep the runtime clock's linear fog variant in the WebGL player.
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.Linear;
                RenderSettings.fogStartDistance = 17f;
                RenderSettings.fogEndDistance = 68f;
                RenderSettings.fogColor = new Color32(133, 118, 153, 255);
            }

            var cam = new GameObject("World camera", typeof(AudioListener)).AddComponent<Camera>();
            cam.gameObject.tag = "MainCamera";
            cam.clearFlags = sky ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.66f, .72f, .74f);
            cam.fieldOfView = 63f;
            cam.nearClipPlane = .055f;
            cam.farClipPlane = 115f;
            cam.allowHDR = false;
            cam.allowMSAA = false;

            PlayerSocket socket;
            if (realPlayer)
            {
                // A의 플레이어 프리팹은 수정하지 않고 인스턴스로만 놓는다.
                var player = ((GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>("Assets/NightRun/Player/Market Player.prefab")))
                    .GetComponent<AlleyPlayer>();
                if (!player) throw new InvalidDataException("Market Player.prefab has no AlleyPlayer.");
                player.transform.SetPositionAndRotation(spawn.position, spawn.rotation);
                cam.transform.SetPositionAndRotation(spawn.position + new Vector3(.07f, 1.1f, -2.35f), spawn.rotation);
                var real = new GameObject("Player socket · A prefab").AddComponent<AlleyPlayerSocket>();
                var s = new SerializedObject(real);
                Field(s, "player", player);
                Field(s, "worldCamera", cam);
                Field(s, "catPrefab", FirstExisting("Assets/NightRun/Player/Market Cat.prefab", "Assets/PlayerAssets/MarmaladeCat/MarmaladeCat.prefab"));
                Field(s, "gunPrefab", FirstExisting("Assets/NightRun/Player/Market M1887.fbx", "Assets/PlayerAssets/M1887/M1887.prefab"));
                s.ApplyModifiedPropertiesWithoutUndo();
                socket = real;
            }
            else
            {
                var stand = new GameObject("Stand-in player").AddComponent<StandInPlayer>();
                stand.transform.SetPositionAndRotation(spawn.position, spawn.rotation);
                var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                body.name = "Capsule 0.24 x 0.92";
                Object.DestroyImmediate(body.GetComponent<Collider>());
                body.transform.SetParent(stand.transform, false);
                body.transform.localPosition = new Vector3(0f, .46f, 0f);
                body.transform.localScale = new Vector3(.48f, .46f, .48f);
                body.GetComponent<MeshRenderer>().sharedMaterial = Paint("Stand-in orange", new Color(.95f, .55f, .18f), 0f);
                cam.transform.position = new Vector3(0f, 8.5f, -13f);
                cam.transform.LookAt(new Vector3(0f, 1.8f, 6f));
                socket = stand;
            }

            StageSource stage;
            if (generated)
            {
                var city = new GameObject("Generated city stage").AddComponent<GeneratedCityStage>();
                var prefabs = BuildingPrefabs();
                var st = new SerializedObject(city);
                ArrayField(st, "buildingPrefabs", prefabs);
                Field(st, "groundMaterial", Load<Material>(Shared + "Preview Ground.mat"));
                st.ApplyModifiedPropertiesWithoutUndo();
                buildingCount = prefabs.Count;
                stage = city;
            }
            else
            {
                var alleyStage = new GameObject("Fixed alley stage").AddComponent<FixedAlleyStage>();
                var st = new SerializedObject(alleyStage);
                Field(st, "spawn", spawn);
                ArrayField(st, "enemySpawns", enemySpawns);
                ArrayField(st, "treatSites", treatSites);
                st.ApplyModifiedPropertiesWithoutUndo();
                stage = alleyStage;
            }

            var world = new GameObject("City world").AddComponent<CityWorld>();
            var w = new SerializedObject(world);
            Field(w, "playerSocket", socket);
            Field(w, "stage", stage);
            Field(w, "enemyPool", Marker("Enemy pool", null, Vector3.zero));
            Field(w, "pickupPool", Marker("Pickup pool", null, Vector3.zero));
            // 일반 적은 비행 드론 1종, 보스는 임시 에셋 1종.
            ArrayField(w, "machinePrefabs", new List<GameObject> { Load<GameObject>(Machines + "Patrol Drone.prefab") });
            Field(w, "bossPrefab", Load<GameObject>(Machines + "Compactor Boss.prefab"));
            // B08: 실제 플레이어 씬은 스테이지별 웨이브 데이터를 쓴다. 임시 플레이어 씬은 드론 1종으로 계약 검증을 단순하게 유지한다.
            if (realPlayer) Field(w, "waves", WaveTableOrDefault());
            Field(w, "catnipPrefab", PickupPrefab("Catnip", true));
            Field(w, "treatPrefab", PickupPrefab("Churu", false));
            w.ApplyModifiedPropertiesWithoutUndo();

            if (realPlayer)
            {
                var prefab = Load<GameObject>("Assets/NightRun/Street/Market Display.prefab");
                var display = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, scene)).GetComponent<MarketDisplay>();
                var h = new SerializedObject(display);
                Field(h, "city", world);
                h.ApplyModifiedPropertiesWithoutUndo();
            }
            else
            {
                var hud = new GameObject("Debug HUD (A06 stand-in)").AddComponent<WorldDebugHud>();
                var h = new SerializedObject(hud);
                Field(h, "world", world);
                h.ApplyModifiedPropertiesWithoutUndo();
            }

            AssetDatabase.SaveAssets();
            string path = generated ? IntegrationScene : realPlayer ? AlleyIntegrationScene : TestAlleyScene;
            if (!EditorSceneManager.SaveScene(scene, path)) throw new IOException(path);
            Debug.Log(generated
                ? $"CITY_WORLD_SCENE saved {path}: generated city from {buildingCount} building prefabs"
                : $"CITY_WORLD_SCENE saved {path}: {buildingCount} buildings, {enemySpawns.Count} enemy spawns, {treatSites.Count} treat sites");
        }
    }
}
