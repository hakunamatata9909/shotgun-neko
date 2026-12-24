using System.Collections;
using ShotgunNeko.Contracts;
using UnityEngine;

namespace ShotgunNeko.Night.Editor
{
    public static partial class CampaignPresentationChecks
    {
        static IEnumerator VerifyLastStamps()
        {
            Check(city.Flow.Current.Phase==RunPhase.Intro,"A06 passport test enters from title");
            Click("Primary action");
            city.enabled=false;
            player.ExternalInput=true;
            var floor=Box("Album test floor",Vector3.down*.5f,new Vector3(80,1,80));
            var triplet=VerifyFirework(false);
            while(triplet.MoveNext()) yield return triplet.Current;
            player.TakeDamage(player.Health);
            float readable=Time.unscaledTime+.91f;
            while(Time.unscaledTime<readable)yield return null;
            Click("View stamps");
            Check(Read("Seal 1")!="도전 중" && (!Application.isBatchMode || Read("Book count")=="5 / 6"),
                "A02 three confirmed airborne actions unlock the cloud badge");
            Click("Close passport");
            Click("Back to title");
            Click("Golden minute");
            yield return null;
            ClearLane();
            // Supply just the meter in this isolated trial. A real fire cycle,
            // ammo, reload, HUD and the end-of-minute check must all agree.
            var grant=typeof(AlleyPlayer).GetMethod("AwardCombo",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            for (int i=0;i<3;i++)
            {
                for (int f=0; f<210 && (player.CyclingShot || player.Ammo==0); f++) yield return null;
                city.Run.Tick(i==0?4f:20f,Time.time);
                grant.Invoke(player,new object[]{3,"test"});
                player.SetInput(Vector2.zero,false,false,true);
                yield return null;
                player.SetInput(Vector2.zero,false,false,false);
                yield return null;
                Check(!player.GoldenShellReady && Read("Wave").Contains("황금탄 "+(i+1)+"발"),
                    "A06 sprint counts a real golden discharge "+(i+1));
            }
            city.Run.Tick(60.1f,Time.time);
            yield return null;
            Check(city.Flow.Current.Phase==RunPhase.Cleared,"B07 survive to cash in the sprint goal");
            Check(Read("Time 0").Contains("1발") && Read("Time 1").Contains("2발") &&
                Read("Time 2").Contains("3발"),"A06 first completed minute has three cumulative splits");
            Capture("splits-first");
            Click("View postcard");
            yield return null;
            Check(Read("Postcard value 0")=="3발" && Read("Market nickname")=="황금빛 질주" &&
                Read("Run outcome").Contains("60초 완주") && Read("Route detail").Contains("40초  2발"),
                "A06 completed sprint keeps the minute splits on its own card");
            Capture("postcard-sprint");
            Click("Close postcard");
            Click("View stamps");
            yield return null;
            Check(Read("Book count")=="6 / 6" && Read("Seal 3")!="도전 중",
                "A07 all six distinct stamps available together");
            Click("Dye 3");
            Check(Read("Dye 3 caption").Contains("착용 중"),"A07 final scarf selectable");
            Capture("collection");
            Click("Close passport");
            // Replay the same rules as a new attempt, then fail with a higher
            // count. The previous completed record must remain the opponent.
            if (Application.isBatchMode)
            {
                Click("Learn again");
                yield return null;
                Click("Try controls");
                yield return null;
                Check(city.Run.IsSprint && !Item("Control lesson").gameObject.activeSelf &&
                    !Item("Learn again").gameObject.activeInHierarchy,"A06 replaying from help preserves the sprint");
                Check(Read("Live pace")=="동률" && Read("District").Contains("최고 3발") &&
                    !Item("Minute splits").gameObject.activeInHierarchy,"A06 saved opponent starts at zero");
                for (int i=0;i<4;i++)
                {
                    for (int f=0; f<210 && (player.CyclingShot || player.Ammo==0); f++) yield return null;
                    grant.Invoke(player,new object[]{3,"test"});
                    player.SetInput(Vector2.zero,false,false,true);
                    yield return null;
                    player.SetInput(Vector2.zero,false,false,false);
                    yield return null;
                    if(i==0)
                    {
                        Check(Read("Live pace")=="1발 앞섬","A06 ahead of the recorded first shot");
                        Capture("ahead");
                        city.Run.Tick(4.25f,Time.time);
                        yield return null;
                        Check(Read("Live pace")=="동률","A06 previous first shot catches up without firing");
                        city.Run.Tick(20f,Time.time);
                        yield return null;
                        Check(Read("Live pace").Contains("뒤처짐"),"A06 old split passes the current score");
                        Capture("behind");
                    }
                }
                player.TakeDamage(player.Health);
                readable=Time.unscaledTime+.92f;
                while(Time.unscaledTime<readable)yield return null;
                Check(Read("First district best").Contains("4발") && Read("First district best").Contains("최고 3발") &&
                    Read("Time 0").Contains("1발") && Read("Time 1").Contains("—"),
                    "A06 failed sprint cannot replace a completed record or invent late splits");
                Capture("splits-fail");
                Click("View postcard");
                yield return null;
                Check(Read("Postcard value 0")=="4발" && Read("Market nickname")!="황금빛 질주" &&
                    Read("Run outcome").Contains("도전 종료") && Read("Route detail").Contains("60초  —"),
                    "A06 failed sprint never claims the previous record or a complete minute");
                Click("Close postcard");
                Click("Primary action");
                city.Run.Tick(26f,Time.time);
                yield return null;
                Check(Read("Live pace").Contains("2발") && Read("District").Contains("최고 3발"),
                    "A06 retained opponent after a failed run");
                city.Run.Tick(35f,Time.time);
                yield return null;
                Check(Read("Time 0").Contains("-1") && Read("Time 1").Contains("-2") && Read("Time 2").Contains("-3"),
                    "A06 cumulative differences shown against original full minute");
                Capture("splits-compare");
            }
            Click("Back to title");
            Click("Stamp book");
            Check(Read("Book count")=="6 / 6" && Read("Seal 3")=="획득" &&
                Read("Dye 3 caption").Contains("착용 중"),"A06 title keeps earned colours without a false new badge");
            Click("Close passport");
            Object.Destroy(floor);
            Click("Primary action");
            player.ExternalInput=false;
            city.enabled=true;
            for(int i=0;i<8;i++)yield return null;
            Check(Read("Live pace")=="" && !Item("Minute splits").gameObject.activeInHierarchy,
                "A06 campaign clears the time attack comparison");
            Capture("midnight");
        }
    }
}
