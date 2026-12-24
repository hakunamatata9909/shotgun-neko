using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ShotgunNeko.Night.Editor
{
    public static class NightWebBuild
    {
        public const string ArenaScene = "Assets/NightRun/Scenes/Market After Hours.unity";
        public const string CampaignScene = "Assets/CityWorld/Scenes/City Integration.unity";

        [MenuItem("Shotgun Neko/Build local WebGL campaign")]
        public static void BuildCampaign() => BuildWeb(CampaignScene,
            Path.GetFullPath("Builds/ShotgunNekoWeb/dist"), false);

        [MenuItem("Shotgun Neko/Verification/Build market for WebGL")]
        public static void Build()
        {
            var output = Environment.GetEnvironmentVariable("NEKO_WEB_OUTPUT");
            if (string.IsNullOrWhiteSpace(output)) output = Path.GetFullPath("Builds/MarketWeb");
            var scene = Environment.GetEnvironmentVariable("NEKO_WEB_SCENE") ?? ArenaScene;
            BuildWeb(scene,output,true);
        }

        static void BuildWeb(string scene, string output, bool allowChecks)
        {
            var oldCompression = PlayerSettings.WebGL.compressionFormat;
            var oldFallback = PlayerSettings.WebGL.decompressionFallback;
            var oldSplash = PlayerSettings.SplashScreen.show;
            var oldWidth = PlayerSettings.defaultWebScreenWidth;
            var oldHeight = PlayerSettings.defaultWebScreenHeight;
#if UNITY_WEBGL
            var oldOptimizer = UnityEditor.WebGL.UserBuildSettings.codeOptimization;
            var web = UnityEditor.Build.NamedBuildTarget.WebGL;
            var oldGeneration = PlayerSettings.GetIl2CppCodeGeneration(web);
#endif
            try
            {
                if (scene == CampaignScene)
                {
                    MarketArtBuild.Pack();
#if UNITY_WEBGL
                    // Size builds use the same scene, art and gameplay as normal releases.
                    // A local verification job can compare the original compiler settings.
                    if (!allowChecks || Environment.GetEnvironmentVariable("NEKO_WEB_REFERENCE") != "1")
                    {
                        UnityEditor.WebGL.UserBuildSettings.codeOptimization = UnityEditor.WebGL.WasmCodeOptimization.DiskSizeLTO;
                        PlayerSettings.SetIl2CppCodeGeneration(web,UnityEditor.Build.Il2CppCodeGeneration.OptimizeSize);
                    }
                    Debug.Log($"NEKO_WEB_OPTIMIZER {oldOptimizer} to {UnityEditor.WebGL.UserBuildSettings.codeOptimization}, " +
                        $"{oldGeneration} to {PlayerSettings.GetIl2CppCodeGeneration(web)}");
#endif
                }
                PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
                PlayerSettings.WebGL.decompressionFallback = true;
                PlayerSettings.SplashScreen.show = false;
                PlayerSettings.defaultWebScreenWidth = 960;
                PlayerSettings.defaultWebScreenHeight = 540;
                var defines = new List<string>();
                if (allowChecks)
                {
                    if (scene == ArenaScene || Environment.GetEnvironmentVariable("NEKO_WEB_OBSERVE") == "1")
                        defines.Add("NEKO_WEB_OBSERVE");
                    if (Environment.GetEnvironmentVariable("NEKO_WEB_VERIFY_ENDING")=="1") defines.Add("NEKO_WEB_VERIFY_ENDING");
                    if (Environment.GetEnvironmentVariable("NEKO_WEB_CITY_REVIEW") == "1") defines.Add("NEKO_WEB_CITY_REVIEW");
                    if (scene == CampaignScene && Environment.GetEnvironmentVariable("NEKO_WEB_REHEARSAL") == "1")
                        defines.Add("NEKO_WEB_REHEARSAL");
                }
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { scene },
                    locationPathName = output,
                    target = BuildTarget.WebGL,
                    options = BuildOptions.None,
                    extraScriptingDefines = defines.ToArray()
                });
                if (report.summary.result != BuildResult.Succeeded)
                    throw new InvalidOperationException("Web build " + report.summary.result + " with " + report.summary.totalErrors + " errors.");
                File.Copy("Assets/NightRun/Street/FontLicense/OFL.txt", Path.Combine(output, "Market-Gothic-OFL.txt"), true);
                if (allowChecks && Environment.GetEnvironmentVariable("NEKO_REPORT_ASSETS") == "1")
                {
                    // Keep diagnostics entirely outside the directory that is packaged.
                    using var listing = new StreamWriter(output.TrimEnd('/','\\') + ".assets.tsv");
                    listing.WriteLine("bytes\ttype\tpath");
                    foreach (var group in report.packedAssets)
                    foreach (var item in group.contents)
                        listing.WriteLine($"{item.packedSize}\t{item.type?.Name}\t{item.sourceAssetPath}");
                }
                Debug.Log($"NEKO_WEB_BUILD {report.summary.totalSize} bytes in {report.summary.totalTime} at {output}");
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                else throw;
            }
            finally
            {
                PlayerSettings.WebGL.compressionFormat = oldCompression;
                PlayerSettings.WebGL.decompressionFallback = oldFallback;
                PlayerSettings.SplashScreen.show = oldSplash;
                PlayerSettings.defaultWebScreenWidth = oldWidth;
                PlayerSettings.defaultWebScreenHeight = oldHeight;
#if UNITY_WEBGL
                if (scene == CampaignScene)
                {
                    UnityEditor.WebGL.UserBuildSettings.codeOptimization = oldOptimizer;
                    PlayerSettings.SetIl2CppCodeGeneration(web,oldGeneration);
                }
#endif
            }
        }
    }
}
