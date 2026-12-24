using System.Collections;
using System.Linq;
using UnityEngine;

namespace ShotgunNeko.Night.Editor
{
    public static partial class CampaignPresentationChecks
    {
        // Use the real press, surface cast, swing and arrival. No moving the cat to the sign.
        static IEnumerator VerifyCatch(int wave)
        {
            if (wave == 1)
            {
                Check(!city.TryGetFishSign(out _) && city.FishCaught == 0,
                    "B06 no competing objective during the first kick");
                yield break;
            }
            int before=city.FishCaught, receipts=0;
            Check(city.TryGetFishSign(out var sign) && !player.GoldenShellReady && player.ExternalInput,
                "B06 one fresh wall sign in district "+wave);
            var camera = Camera.allCameras.First(c=>c.targetTexture == display.WorldTexture);
            var frame = camera.WorldToViewportPoint(sign);
            Debug.Log($"FISH_SIGN stage={wave} screen={frame:F3} origin={player.RopeOrigin} sign={sign}");
            bool hintOnEntry = Item("Move hint").gameObject.activeInHierarchy && Read("Action hint").Contains("물고기");
            bool latched=false;
            float gap=float.MaxValue;
            void Earn(string key){ if(key=="FishSign") receipts++; }
            player.Feedback+=Earn;
            try
            {
                player.AimAt(sign);
                for (int tick=0;tick<105 && receipts==0;tick++)
                {
                    player.SetInput(Vector2.zero,false,true,false);
                    yield return null;
                    latched|=player.SurfaceSwing;
                    gap=Mathf.Min(gap,Vector3.Distance(sign,player.RopeOrigin));
                    if(tick==15 && wave==2) Capture("fish-cast");
                    if(tick==26 && wave==2) Capture("fish-close");
                }
                player.SetInput(Vector2.zero,false,false,false);
                Debug.Log($"FISH_CATCH stage={wave} latch={latched} closest={gap:F2} fish={receipts} golden={player.GoldenShellReady}");
                if(wave==2 || !player.GoldenShellReady) Capture("fish-result-"+wave);
                yield return null;
                Check(latched && gap<=1.46f && player.GoldenShellReady && player.LastComboAction=="황금 물고기" &&
                    !city.TryGetFishSign(out _) && receipts==1 && city.FishCaught==before+1,
                    $"A02/A05 wall cast reaches the fish and grants a single golden round in {wave}");
                Check(frame.z>0 && frame.x>.04f && frame.x<.96f && frame.y>.1f && frame.y<.9f &&
                    hintOnEntry,"A06 sign and hint visible on entry "+wave);
            }
            finally { player.Feedback-=Earn; }
            player.MoveToSpawn(city.Run.Layout.Spawn);
            yield return null;
        }
    }
}

