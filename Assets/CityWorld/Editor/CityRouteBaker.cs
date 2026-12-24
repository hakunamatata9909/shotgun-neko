using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShotgunNeko.World.Editor
{
    /// <summary>Only stores the first valid attempt. No scene or geometry is exported.</summary>
    public static class CityRouteBaker
    {
        [MenuItem("Shotgun Neko/City World/Refresh campaign route hints")]
        public static void Bake()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Stop Play mode before validating city routes.");
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(CityWorldBuilder.IntegrationScene);
            var world = Object.FindAnyObjectByType<CityWorld>();
            var generator = Object.FindAnyObjectByType<GeneratedCityStage>();
            var citySeed = new SerializedObject(world).FindProperty("runTuning").FindPropertyRelative("citySeed").intValue;
            generator.Configure(world.Socket.Rules);
            int count = world.Waves.Count;
            var hints = new CityRouteHints { routes = new CityRouteHints.Hint[count*RunDirector.RouteCount] };
            try
            {
                for (int route=1;route<=RunDirector.RouteCount;route++)
                for (int n = 1; n <= count; n++)
                {
                    int seed = RunDirector.SeedFor(RunDirector.RouteSeed(citySeed,route), n);
                    generator.Build(n, seed);
                    var result = generator.LastReport;
                    if (!result.Valid || result.UsedFallback)
                        throw new InvalidOperationException("Cannot cache route "+route+" district " + n + " (no valid layout within the configured search limit).");
                    hints.routes[(route-1)*count + n - 1] = new CityRouteHints.Hint
                    {
                        stage = n, seed = seed, candidate = result.Attempts - 1, hash = result.Hash
                    };
                }
            }
            finally { generator.Teardown(); }

            string path = "Assets/NightRun/Resources/" + CityRouteHints.ResourceName + ".json";
            File.WriteAllText(path, JsonUtility.ToJson(hints, true) + "\n");
            AssetDatabase.ImportAsset(path);
            Debug.Log("CITY_HINTS saved " + hints.routes.Length + " routes at " + path);
        }

        public static void RunBatch()
        {
            try { Bake(); EditorApplication.Exit(0); }
            catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
        }
    }
}
