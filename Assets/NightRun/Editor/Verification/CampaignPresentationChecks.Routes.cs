using System.Collections;
using System.Collections.Generic;
using ShotgunNeko.Contracts;
using ShotgunNeko.World;
using UnityEngine;

namespace ShotgunNeko.Night.Editor
{
    public static partial class CampaignPresentationChecks
    {
        // Try the actual receipt buttons. Shorten survival by advancing the
        // combat clock, but retain generation, spawn, card and pickup handling.
        static IEnumerator VerifyRoutes()
        {
            var run=city.Run;
            var source=Object.FindAnyObjectByType<GeneratedCityStage>();
            Check(!run.IsSprint && !run.TryStartNextRoute() && run.RouteNumber==1 &&
                !Item("Next map").gameObject.activeInHierarchy,"B07 no route changes during play");
            int first=source.LastReport.Hash;
            player.TakeDamage(player.Health);
            var resultGroup=Item("Next map").GetComponentInParent<CanvasGroup>();
            Check(resultGroup && !resultGroup.blocksRaycasts && resultGroup.alpha==0f,
                "A06 releasing the pointer on a lethal hit cannot click invisible buttons");
            float readable=Time.unscaledTime+.91f;
            while (Time.unscaledTime<readable) yield return null;
            Check(resultGroup.blocksRaycasts && resultGroup.alpha>.99f,"A06 enable the receipt only after it fades in");
            Check(Item("Next map").gameObject.activeInHierarchy && Read("Next map caption").Contains("1  ›  2"),
                "A06 map change is offered on a campaign defeat");
            int oldOffer=0;
            var seen=new HashSet<int>();
            for(int pass=0;pass<RunDirector.RouteCount;pass++)
            {
                int route=pass+2>RunDirector.RouteCount ? 1 : pass+2;
                int generation=run.Generation;
                player.ExternalInput=false;
                Click("Next map");
                Check(!run.TryStartNextRoute() && run.Generation==generation+1 && run.RouteNumber==route &&
                    run.Current is { Phase: RunPhase.Combat, Stage: 1 } && run.Tickets==0 && city.FishCaught==0 &&
                    (oldOffer==0 || !run.TryChooseUpgrade(oldOffer,1)),"B07 change once and retire all old callbacks "+route);
                for (int i=0;i<6;i++)yield return null;
                var map=source.LastReport;
                Check(run.TryGetPracticeTargetPoint(out _) && player.HasAimTarget &&
                    player.AimKind==TargetKind.Machine && map.Seed==run.SeedOf(1),
                    "A01/B06 alternate route opens facing the training drone "+route);
                player.ExternalInput=true;
                Capture("map-"+route);
                if(route==2)
                {
                    player.TakeDamage(player.Health);
                    // Batch rendering may run at > 500 fps. The defeat
                    // is faded in on unscaled time, never a number of frames.
                    float settled=Time.unscaledTime+.90f;
                    while (Time.unscaledTime<settled) yield return null;
                    Capture("map-loss");
                    Click("Primary action");
                    Check(run.RouteNumber==2 && source.LastReport.Hash==map.Hash,
                        "B07 ordinary retry preserves the current route and spawn");
                }
                for(int district=1;district<=run.FinalStage;district++)
                {
                    var report=source.LastReport;
                    Check(run.Current.Stage==district && report.Stage==district && report.Seed==run.SeedOf(district) &&
                        report.Valid && !report.UsedFallback && seen.Add(report.Hash),
                        $"B06 playable district {district} map {route} hash={report.Hash}");
                    if(district>1)Check(city.TryGetFishSign(out _),"B06 sign placed on map "+route+" district "+district);
                    // Check each route with different starting health, including
                    // a saturated bar. Never let a follow-up tick pay twice.
                    if (district==1 || district==run.FinalStage)
                    {
                        player.Heal(player.MaxHealth);
                        player.TakeDamage(route-1);
                    }
                    int hp=player.Health;
                    run.Tick(run.TimeRemaining+.02f,Time.time);
                    if (district==run.FinalStage)
                    {
                        Check(player.Health==hp,"A05 the final rescue cannot award a transition heal");
                        break;
                    }
                    if (district==1)
                    {
                        run.Tick(.01f,Time.time);
                        Check(player.Health==Mathf.Min(hp+2,player.MaxHealth),"A05/B07 single capped recovery on crossing "+route);
                    }
                    for(int leaf=0;leaf<2;leaf++)
                    {
                        for (int f=0;f<300 && run.Current.Offer==null;f++)run.Tick(1f/60f,Time.time+f/60f);
                        var offer=run.Current.Offer;
                        Check(offer!=null && !run.TryStartNextRoute() && run.TryChooseUpgrade(offer.Id,1) &&
                            !run.TryChooseUpgrade(offer.Id,1),"B05 route keeps the same single-choice rule");
                        oldOffer=offer.Id;
                    }
                    yield return null;
                }
                Check(run.Current.Phase==RunPhase.Cleared && !Item("Next map").gameObject.activeInHierarchy,
                    "A06 the epilogue owns the primary control");
                Click("Primary action");
                yield return null;
                Check(Item("Next map").gameObject.activeInHierarchy,"A06 map change appears on the victory receipt");
            }
            Check(run.RouteNumber==1 && seen.Contains(first) && seen.Count==run.FinalStage*RunDirector.RouteCount,
                "B06 a full circuit returns to the original market");
            Click("Next map");
            player.TakeDamage(player.Health);
            readable=Time.unscaledTime+.90f;
            while (Time.unscaledTime<readable) yield return null;
            Click("Back to title");
            Check(run.RouteNumber==1 && !run.TryStartNextRoute(),"B07 title restores the original map");
            Click("Golden minute");
            yield return null;
            Check(run.IsSprint && source.LastReport.Hash==first,"B07 time attack keeps its fixed layout");
            player.TakeDamage(player.Health);
            readable=Time.unscaledTime+.90f;
            while (Time.unscaledTime<readable) yield return null;
            Check(!run.TryStartNextRoute() && !Item("Next map").gameObject.activeInHierarchy,
                "A06 time attack receipt cannot change its course");
            Click("Back to title");
        }
    }
}
