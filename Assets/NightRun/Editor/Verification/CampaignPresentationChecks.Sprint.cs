using System.Collections;
using ShotgunNeko.Contracts;
using UnityEngine;
using UnityEngine.UI;

namespace ShotgunNeko.Night.Editor
{
    public static partial class CampaignPresentationChecks
    {
        static IEnumerator VerifySprint()
        {
            Click("Back to title");
            Check(city.Run.Current.Phase == RunPhase.Intro && !city.Run.IsSprint && !city.Run.TryReturnToTitle(),
                "A06 return to title after finishing a run, stale exit callback rejected");
            Click("Golden minute");
            var run = city.Run;
            Check(run.IsSprint && run.Current.Phase == RunPhase.Combat && run.TimeRemaining == 60f &&
                !run.TryStartSprint() && !run.TryStartRun() && player.Health == player.MaxHealth,
                "B07 one click starts a time attack with fresh stats");
            yield return null;
            Check(Read("District").Contains("황금탄 도전") && Read("Wave").Contains("황금탄") &&
                !Read("Wave").Contains("캣닢"),"A06 dedicated time attack goal");
            Capture("sprint");
            int target = city.Enemies.SpawnNormalAt(player.Position + Vector3.forward * 4f);
            Check(city.Registry.IsLive(target), "B03 have a live test target before the exit");
            int generation = run.Generation;
            Click("Pause button");
            yield return null;
            Check(Item("First combo").gameObject.activeInHierarchy && Read("Guide goal").Contains("완주 최고") &&
                !Read("No owned upgrades").Contains("캣닢"),"A06 time attack pause reports the score and avoids unavailable rewards");
            Capture("pause-sprint");
            Click("Leave run");
            yield return null;
            Check(Item("Leave confirmation").gameObject.activeInHierarchy && player.InputSuspended &&
                Time.timeScale==0f && AudioListener.pause && run.Current.Phase==RunPhase.Combat,
                "A06 confirmation keeps the run frozen");
            Capture("leave");
            Click("Cancel leaving");
            Check(Item("Resume game").gameObject.activeInHierarchy && Time.timeScale == 0,
                "A06 exit can be cancelled without losing state");
            Click("Leave run");
            Click("Quit to title");
            Check(run.Current.Phase == RunPhase.Intro && !run.IsSprint && generation < run.Generation &&
                !player.InputSuspended && !AudioListener.pause && Time.timeScale == 1 &&
                !city.Registry.IsLive(target) && city.Enemies.LiveCount==0 && city.Rewards.CatnipCount==0,
                "B07 return restores time and clears old targets, sounds and rewards");
            Click("Golden minute");
            yield return null;
            run.Tick(16, Time.time);
            yield return null;
            Check(run.Current.Phase == RunPhase.Combat && city.Rewards.CatnipCount == 0 &&
                !Read("Action hint").Contains("초록"),"B05 no mid-wave pick or leaf hint in time attack");
            run.Tick(run.BossStartSeconds - (run.WaveDuration-run.TimeRemaining)+.01f, Time.time);
            int boss = city.Enemies.StageBossId;
            Check(city.Registry.IsLive(boss) && city.Registry.ApplyShotgunHit(boss, 999)==HitResult.Killed &&
                run.Tickets==0 && run.TimeRemaining>14f,"B05 time attack boss grants no unusable ticket");
            run.Tick(run.TimeRemaining + .1f,Time.time);
            yield return null;
            Check(run.Current.Phase == RunPhase.Cleared && run.Current.Stage == 1 && run.TimeRemaining == 0f &&
                city.Rewards.CatnipCount == 0 && Read("Story headline").Contains("황금탄") &&
                Read("First district best").Contains("완주 최고") && Read("Action") == "다시 도전",
                "A06 sprint skips the rescue epilogue and presents a dedicated record");
            Capture("minute-end");
            Click("View stamps");
            Check(Read("Seal 2")!="도전 중" && (!Application.isBatchMode || Read("Seal 3")=="도전 중"),
                "A06 a defeated compactor is recorded. Survival alone cannot stamp a sprint");
            Click("Close passport");
            Click("Primary action");
            yield return null;
            Check(run.IsSprint && run.Current.Phase == RunPhase.Combat && run.TimeRemaining > 59,
                "A06 time attack retries without a menu detour");
            player.TakeDamage(player.Health);
            float until = Time.unscaledTime + 1f;
            while (Time.unscaledTime < until) yield return null;
            Check(run.IsSprint && run.Current.Phase == RunPhase.GameOver && Read("Action")=="다시 도전",
                "A06 time attack retry stays in time attack on defeat");
            Click("Back to title");
            Click("Primary action");
            run.Tick(run.MidRewardSeconds + .04f, Time.time);
            Check(!run.IsSprint && city.Rewards.CatnipCount == 1 && run.Current.Phase == RunPhase.Combat,
                "A06/B07 campaign rewards return after time attack");
        }
    }
}
