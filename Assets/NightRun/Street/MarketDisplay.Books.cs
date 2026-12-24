using System.Collections;
using UnityEngine;
#if !UNITY_EDITOR
using UnityEngine.Networking;
#endif

namespace ShotgunNeko.Night
{
    // Every panel is available locally at launch. Higher-detail strips are optional,
    // and can arrive after a panel has already been displayed without replaying its sound.
    public sealed partial class MarketDisplay
    {
        static readonly string[] Chapters = { "Closing Time", "Last Supper", "After Hours" };
        static readonly string[] Files = { "closing.jpg", "supper.jpg", "extra.jpg" };
        readonly Texture2D[] books = new Texture2D[3];
        readonly byte[][] received = new byte[3][];
        Texture2D menuTexture;
        Texture2D Closing => OpenBook(0);
        Texture2D Supper => OpenBook(1);
        Texture2D Extra => OpenBook(2);

        Texture2D OpenBook(int id)
        {
            if (books[id]) return books[id];
            byte[] bytes = received[id];
            received[id] = null;
#if UNITY_EDITOR
            string path = System.IO.Path.Combine(Application.streamingAssetsPath, "Story", Files[id]);
            if (System.IO.File.Exists(path)) bytes = System.IO.File.ReadAllBytes(path);
#endif
            if (bytes != null) books[id] = Decode(Chapters[id], bytes);
            if (!books[id]) books[id] = Unpack(Chapters[id]);
            return books[id];
        }

        static Texture2D Unpack(string key)
        {
            var packed = Resources.Load<TextAsset>("Daybreak/" + key);
            if (!packed) { Debug.LogError("Missing " + key + ". Run Shotgun Neko/Art/Pack illustrations."); return null; }
            var image = Decode(key, packed.bytes);
            Resources.UnloadAsset(packed);
            if (!image) Debug.LogError("Unreadable illustration " + key);
            return image;
        }

        static Texture2D Decode(string key, byte[] bytes)
        {
            if (bytes.Length < 512 || bytes[0] != 0xff || bytes[1] != 0xd8 ||
                bytes[bytes.Length-2] != 0xff || bytes[bytes.Length-1] != 0xd9) return null;
            var image = new Texture2D(2, 2, TextureFormat.RGB24, true)
            {
                name = key, filterMode = FilterMode.Trilinear, mipMapBias = -.14f,
                wrapMode = TextureWrapMode.Clamp
            };
            if (ImageConversion.LoadImage(image, bytes, true)) return image;
            Destroy(image);
            return null;
        }

        IEnumerator PrefetchBooks()
        {
#if !UNITY_EDITOR
            // Let the first playable screen and the first musical cue through first.
            yield return new WaitForSecondsRealtime(.65f);
            for (int i = 0; i < Files.Length; i++)
            {
                if (i == 1) yield return new WaitForSecondsRealtime(.85f);
                if (i == 2) yield return new WaitForSecondsRealtime(2f);
                string uri = Application.streamingAssetsPath.TrimEnd('/') + "/Story/" + Files[i];
                if (!uri.Contains("://")) uri = new System.Uri(uri).AbsoluteUri;
                using var request = UnityWebRequest.Get(uri);
                request.timeout = 12;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success) continue;
                var data = request.downloadHandler.data;
                var previous = books[i];
                // A page turning away may still be visible for a fraction of a second.
                while (UsingPreviousPanel(previous)) yield return null;
                // Delay decoding unused full-size panels until the story/scorecard is shown.
                if (!previous || !pageImage || previous != pageImage.texture || !pageImage.gameObject.activeInHierarchy)
                {
                    if (previous) Destroy(previous);
                    books[i] = null;
                    received[i] = data;
                    continue;
                }
                var next = Decode(Chapters[i], data);
                if (!next) continue;
                pageImage.texture = books[i] = next;
                if(postcardPhoto && postcardPhoto.texture==previous)postcardPhoto.texture=next;
                Destroy(previous);
            }
#endif
            yield break;
        }
    }
}
