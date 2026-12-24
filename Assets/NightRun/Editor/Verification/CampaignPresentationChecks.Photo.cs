using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ShotgunNeko.Night.Editor
{
    public static partial class CampaignPresentationChecks
    {
        // Inspect the horizon from above the roofline without teleporting the player.
        static void CaptureRoofline(int district)
        {
            var view=Object.FindObjectsByType<Camera>().Single(c=>c.targetTexture==display.WorldTexture);
            var lens=view.transform;
            var start=lens.position;
            var facing=lens.rotation;
            try
            {
                lens.SetPositionAndRotation(start+Vector3.up*13f,Quaternion.Euler(5,9,0));
                view.Render();
                Capture("roofline-"+district);
            }
            finally
            {
                lens.SetPositionAndRotation(start,facing);
                view.Render();
            }
        }

        // A UI-only render of the game's title scene in two storefront aspect ratios.
        // Never changes the scene asset or the source illustration.
        static void CaptureCovers()
        {
            var backdrop = Item("First leap").GetComponent<RawImage>();
            var logo = Item("Shotgun Neko").GetComponent<RawImage>();
            var panel = new GameObject("Title camera card",typeof(RectTransform)).GetComponent<RectTransform>();
            panel.SetParent(canvas.transform,false);
            panel.anchorMin=Vector2.zero;
            panel.anchorMax=Vector2.one;
            panel.offsetMin=panel.offsetMax=Vector2.zero;
            panel.SetAsLastSibling();
            RawImage Place(string label, Texture texture, float x,float y,float w,float h)
            {
                var layer = new GameObject(label,typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
                layer.texture=texture;
                layer.rectTransform.SetParent(panel,false);
                layer.rectTransform.anchorMin=new Vector2(x,y);
                layer.rectTransform.anchorMax=new Vector2(x+w,y+h);
                layer.rectTransform.offsetMin=layer.rectTransform.offsetMax=Vector2.zero;
                return layer;
            }
            try
            {
                var art = Place("Key art",backdrop.texture,0,0,1,1);
                var mark = Place("Logo",logo.texture,.037f,.224f,.33f,.33f*16f/9f);
                var caption = Object.Instantiate(Item("Roman title").GetComponent<Text>(),panel);
                caption.rectTransform.anchorMin=new Vector2(.02f,.155f);
                caption.rectTransform.anchorMax=new Vector2(.384f,.224f);
                caption.rectTransform.offsetMin=caption.rectTransform.offsetMax=Vector2.zero;
                caption.fontSize=30;
                Capture("Shotgun-Neko-16x9",1920,1080,true);
                caption.enabled=false;
                Capture("Shotgun-Neko-card",273,154);
                art.uvRect=new Rect(.282f,0,1.26f*9f/16f,1);
                mark.rectTransform.anchorMin=new Vector2(.014f,.669f);
                mark.rectTransform.anchorMax=new Vector2(.251f,.669f+.237f*1.26f);
                Capture("Shotgun-Neko-itch",1260,1000);
                Capture("Shotgun-Neko-small",315,250);
            }
            finally { Object.DestroyImmediate(panel.gameObject); }
        }

        static void CaptureModel(Transform model,Vector3 center,float height,float angle,float pitch,string label)
        {
            var all=model.GetComponentsInChildren<Renderer>(true)
                .Where(r=>r is MeshRenderer or SkinnedMeshRenderer).Select(r=>r.gameObject).Distinct().ToArray();
            var layers=all.Select(t=>t.layer).ToArray();
            var cam=new GameObject("Fitting room").AddComponent<Camera>();
            cam.enabled=false;
            cam.clearFlags=CameraClearFlags.SolidColor;
            cam.cullingMask=1<<30;
            cam.backgroundColor=new Color(.074f,.15f,.24f);
            cam.orthographic=true;
            cam.orthographicSize=height*.5f;
            cam.allowHDR=false;
            cam.allowMSAA=true;
            cam.transform.rotation=Quaternion.Euler(pitch,angle,0);
            cam.transform.position=center-4f*cam.transform.forward;
            var target=RenderTexture.GetTemporary(512,512,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB,4);
            var resolved=RenderTexture.GetTemporary(512,512,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var pixels=new Texture2D(512,512,TextureFormat.RGB24,false);
            var old=RenderTexture.active;
            try
            {
                for(int i=0;i<all.Length;i++)all[i].layer=30;
                cam.targetTexture=target;
                cam.Render();
                Graphics.Blit(target,resolved);
                RenderTexture.active=resolved;
                pixels.ReadPixels(new Rect(0,0,512,512),0,0);
                pixels.Apply();
                File.WriteAllBytes(Path.Combine(folder,label+".png"),pixels.EncodeToPNG());
            }
            finally
            {
                for(int i=0;i<all.Length;i++)all[i].layer=layers[i];
                cam.targetTexture=null;
                RenderTexture.active=old;
                RenderTexture.ReleaseTemporary(target);
                RenderTexture.ReleaseTemporary(resolved);
                Object.DestroyImmediate(pixels);
                Object.DestroyImmediate(cam.gameObject);
            }
        }

        static void CaptureCast(string suffix)
        {
            float yaw=player.transform.eulerAngles.y;
            var center=player.Position+Vector3.up*.43f+player.transform.forward*.04f;
            CaptureModel(player.transform,center,1.1f,yaw-90,6,suffix+"-side");
            CaptureModel(player.transform,center,1.1f,yaw+150,6,suffix+"-front");
            if(suffix=="drone")
            {
                var drone=LivingMachines().First(m=>m.Kind==MachineKind.Patrol);
                float facing=drone.transform.eulerAngles.y;
                CaptureModel(drone.transform,drone.transform.position+Vector3.up*.24f,1.96f,facing+180,0,"patrol-face");
                CaptureModel(drone.transform,drone.transform.position+Vector3.up*.24f,1.96f,facing-137,26,"patrol-high");
            }
        }
    }
}
