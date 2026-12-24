using System.Collections;
using ShotgunNeko.Contracts;
using ShotgunNeko.World;
using UnityEngine;

namespace ShotgunNeko.Night.Editor
{
    public static partial class CampaignPresentationChecks
    {
        // Play the lesson with the initial camera alone. After the one-time
        // spawn alignment the only inputs are a rope, a spring and one shot.
        static IEnumerator VerifyOpening()
        {
            int paid=0, attempts=0;
            var runDirector=city.Run;
            var camera=System.Array.Find(Object.FindObjectsByType<Camera>(), c=>c.targetTexture) ?? Camera.main;
            foreach(int delay in new[]{10,17,24,31,38,45})
            for(int map=1;map<=RunDirector.RouteCount;map++)
            {
                player.ExternalInput=false;
                bool started=runDirector.Current.Phase==RunPhase.Intro
                    ? runDirector.TryStartRun() : runDirector.TryStartNextRoute();
                Check(started && runDirector.RouteNumber==map,"Start lesson map "+map);
                for(int f=0;f<8;f++) yield return null;
                Check(player.HasAimTarget && player.AimKind==TargetKind.Machine,
                    "Initial line acquired "+map);
                player.ExternalInput=true;
                bool queued=false;
                for(int f=0;f<180 && player.AirChain==0;f++)
                {
                    bool spring=!queued && f>=26 && player.ReelingMachine;
                    queued|=spring;
                    player.SetInput(Vector2.zero,spring,true,false);
                    yield return null;
                }
                player.SetInput(Vector2.zero,false,false,false);
                Check(queued && player.AirChain==1 && player.ComboPoints==2 && city.Enemies.Kills==1,
                    "A02 one spring and one execution on map "+map);
                for(int f=0;f<delay;f++) yield return null;
                bool offered=runDirector.TryGetPracticeTargetPoint(out var point);
                var screen=offered && camera ? camera.WorldToViewportPoint(point) : Vector3.zero;
                if (delay==24) Capture("floater-"+map);
                var cat=player.Position;
                var line=player.AimDirection;
                player.SetInput(Vector2.zero,false,false,true);
                yield return null;
                player.SetInput(Vector2.zero,false,false,false);
                yield return null;
                bool hit=player.GoldenShellReady && player.Ammo==2 && player.AirChain==2 && city.Enemies.Kills==2;
                if(hit)paid++;
                attempts++;
                Debug.Log($"LESSON route={map} at={delay} marked={offered} cat={cat:F2} drone={point:F2} angle={line:F3} viewport={screen:F3} hit={hit}");
                player.TakeDamage(player.Health);
                yield return null;
            }
            Debug.Log($"LESSON_TOTAL {paid}/{attempts}");
            Check(paid==attempts,"A01/B04 opening drill gives the follow-up in every sampled window");
        }
    }
}
