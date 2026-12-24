using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShotgunNeko.Night.Editor
{
    public static class MarketArtBuild
    {
        public const string Master = "Assets/NightRun/Artwork/First Leap.png";
        const string DirectoryName = "Assets/NightRun/Resources/Daybreak/";
        const string Streamed = "Assets/StreamingAssets/Story/";

        [MenuItem("Shotgun Neko/Art/Pack illustrations")]
        public static void Pack()
        {
            Directory.CreateDirectory(Streamed);
            PackOne(Master, null);
            PackOne("Assets/NightRun/Artwork/Closing Time.png", "closing.jpg");
            PackOne("Assets/NightRun/Artwork/After Hours.png", "extra.jpg");
            PackOne("Assets/NightRun/Story/Last Supper.png", "supper.jpg");
        }

        static int Encode(Texture2D source, int quality, string path)
        {
            var bytes = ImageConversion.EncodeToJPG(source, quality);
            if (bytes == null || bytes.Length == 0) throw new InvalidDataException("Image encoding failed for " + path);
            if (!File.Exists(path) || !bytes.AsSpan().SequenceEqual(File.ReadAllBytes(path)))
            {
                File.WriteAllBytes(path, bytes);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }
            return bytes.Length;
        }

        static void PackOne(string master, string external)
        {
            string key = Path.GetFileNameWithoutExtension(master);
            string packed = DirectoryName + key + ".bytes";
            if (!File.Exists(master)) throw new FileNotFoundException("Missing illustration", master);
            var source = new Texture2D(2, 2, TextureFormat.RGB24, external != null);
            Texture2D preview = null;
            try
            {
                if (!ImageConversion.LoadImage(source, File.ReadAllBytes(master)))
                    throw new InvalidDataException("Cannot read " + master);
                int core, extra = 0;
                if (external != null)
                {
                    // Unity's first filtered mip is the fallback if a host omits
                    // StreamingAssets or the player opens the prologue immediately.
                    preview = new Texture2D(source.width / 2, source.height / 2, source.format, false);
                    preview.SetPixelData(source.GetPixelData<byte>(1), 0);
                    preview.Apply(false);
                    core = Encode(preview, 94, packed);
                    extra = Encode(source, 98, Streamed + external);
                }
                else core = Encode(source, 96, packed);
                Debug.Log($"NEKO_MENU_ART {key} {source.width}x{source.height} bytes={core} streamed={extra}");
            }
            finally
            {
                if (preview) Object.DestroyImmediate(preview);
                Object.DestroyImmediate(source);
            }
        }

        public static void RunBatch()
        {
            try { Pack(); EditorApplication.Exit(0); }
            catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
        }
    }
}
