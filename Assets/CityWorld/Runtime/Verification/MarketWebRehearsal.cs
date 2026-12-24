#if UNITY_WEBGL && !UNITY_EDITOR && NEKO_WEB_REHEARSAL
using System;
using System.Linq;
using ShotgunNeko.Contracts;
using ShotgunNeko.Night;
using UnityEngine;

namespace ShotgunNeko.World.Verification
{
    // Deliberately missing from the campaign distribution. A rehearsal receives
    // the same combat clock, damage, layouts and pickups. It can set input and
    // accept a card in the ordinary manner. It cannot skip or end a wave.
    [DefaultExecutionOrder(550)]
    public sealed class MarketWebRehearsal : MonoBehaviour
    {
        CityWorld world;
        AlleyPlayer cat;
        MarketPilot pilot;
        PilotProfile profile;
        RunPhase phase;
        int stage, peak, frameCount;
        bool observe,link;
        float started, sample, chooseAfter;
        int offer;
        float previousLog;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Launch()
        {
            if (!Uri.TryCreate(Application.absoluteURL,UriKind.Absolute,out var url) || !url.IsLoopback) return;
            string mode = url.Query.TrimStart('?').Split('&').FirstOrDefault(p=>p.StartsWith("rehearse=",StringComparison.Ordinal));
            if (mode==null) return;
            var city=FindAnyObjectByType<CityWorld>();
            if (!city) return;
            var test=city.gameObject.AddComponent<MarketWebRehearsal>();
            test.world=city;
            test.cat=(AlleyPlayer)city.Socket.Player;
            test.profile=mode switch
            {
                "rehearse=learning" => MarketPilot.LearningFlight,
                "rehearse=hunt" or "rehearse=link" => MarketPilot.Hunter,
                "rehearse=learnhunt" => MarketPilot.LearningHunter,
                "rehearse=signs" => new PilotProfile("grapple",.10f,.04f,18f,true,true),
                "rehearse=ground" => new PilotProfile("mobile",.15f,.12f,16f,true,false),
                _ => MarketPilot.Flight
            };
            test.observe=mode=="rehearse=observe";
            test.link=mode=="rehearse=link";
            test.phase=city.Flow.Current.Phase;
            Debug.Log($"REHEARSAL_READY {mode} seed={city.Run.SeedOf(1)-431}");
        }

        void OnDestroy() => Release();

        void Release()
        {
            if (pilot == null) return;
            if (cat) { cat.Feedback -= pilot.OnFeedback; cat.Feedback -= Notice; cat.ExternalInput=false; }
            if (world) world.Enemies.StageBossDefeated -= pilot.OnBoss;
            pilot = null;
        }

        void Notice(string cue)
        {
            if (cue is "FishSign" or "공중 폭죽!" or "CloudStep" or "Executed" or "AirRefund" or "Hit" or "GoldenShot" or "BeatReload" or "Spring" or "Kick")
                Debug.Log($"REHEARSAL_EVENT {cue} stage={stage} left={world.Run.TimeRemaining:F2} hp={cat.Health}");
        }

        void LateUpdate()
        {
            if (!world || !cat) return;
            RunState state=world.Run.Current;
            float now=Time.realtimeSinceStartup;
            if (state.Phase!=phase || state.Stage!=stage)
            {
                var previous=phase;
                phase=state.Phase;
                stage=state.Stage;
                Debug.Log($"REHEARSAL_STATE {phase} stage={stage} left={world.Run.TimeRemaining:F2} hp={cat.Health} time={now:F2}");
                if (phase==RunPhase.Combat && previous is RunPhase.Intro or RunPhase.GameOver or RunPhase.Cleared)
                {
                    Release();
                    started=previousLog=sample=now;
                    frameCount=peak=offer=0;
                    pilot=new MarketPilot(world,cat,profile,world.Run.SeedOf(1)-431);
                    pilot.ReadRoofCue=true;
                    pilot.LinkRopes=link;
                    if (!observe) cat.ExternalInput=true;
                    cat.Feedback+=Notice;
                }
                if (phase==RunPhase.Intro) Release();
                if (phase==RunPhase.ChoosingUpgrade) chooseAfter=now+1.05f;
                if (phase is RunPhase.GameOver or RunPhase.Cleared && pilot!=null)
                {
                    string result = phase==RunPhase.Cleared ? "clear" : "death";
                    Debug.Log($"REHEARSAL_DONE {result} real={now-started:F1} peak={peak} offers={offer} {pilot.FlightResults}");
                    Debug.Log("REHEARSAL_CSV "+pilot.Result(1,world.Run.IsSprint ? 1 : world.Run.FinalStage,result));
                    Release();
                }
            }

            if (pilot==null) return;
            if (state.Phase==RunPhase.ChoosingUpgrade)
            {
                if (observe || now<chooseAfter || offer==state.Offer.Id) return;
                offer=state.Offer.Id;
                pilot.Tick(0f);
                sample=now;
                frameCount=0;
                return;
            }
            if (phase!=RunPhase.Combat || Time.deltaTime<=0f) return;
            frameCount++;
            peak=Mathf.Max(peak,world.Enemies.LiveCount);
            if (now-previousLog>=5)
            {
                Debug.Log($"REHEARSAL_PLAY stage={stage} left={world.Run.TimeRemaining:F1} hp={cat.Health} " +
                    $"active={world.Enemies.LiveCount} kills={world.Enemies.Kills} fps={frameCount/Mathf.Max(now-sample,.01f):F1} " +
                    $"boss={world.Registry.IsLive(world.Enemies.StageBossId)} real={now-started:F2} pos={cat.Position:F1} " +
                    $"grounded={cat.Grounded} aim={cat.AimDirection:F2}");
                previousLog=sample=now;
                frameCount=0;
            }
            if (!observe) pilot.Tick(Mathf.Min(Time.deltaTime,.075f));
        }
    }
}
#endif
