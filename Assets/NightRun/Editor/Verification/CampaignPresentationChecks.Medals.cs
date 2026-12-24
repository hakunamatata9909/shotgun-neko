using System.Collections;
using System.Linq;
using ShotgunNeko.Contracts;
using UnityEngine;
using UnityEngine.UI;

namespace ShotgunNeko.Night.Editor
{
    public static partial class CampaignPresentationChecks
    {
        // Fast-forward the survival clock. Boss registration, defeat, healing,
        // delivery, the actual buttons and all invalidated IDs remain live.
        static IEnumerator VerifyMedal(bool all)
        {
            Check(city.Run.TryStartRun() && city.Run.Tickets == 0, "B07 fresh run starts without exchange tickets");
            int earned = 0;
            for (int stage = 1; stage <= city.Run.FinalStage; stage++)
            {
                bool last = stage == city.Run.FinalStage;
                city.Run.Tick(city.Run.BossStartSeconds + .02f, Time.time);
                int id = city.Enemies.StageBossId;
                Check(city.Registry.IsLive(id), "B04 scheduled boss is alive in district " + stage);
                if (last || all)
                {
                    int lost = player.TakeDamage(3);
                    int before = player.Health;
                    if (!last) earned++;
                    Check(lost > 0 && city.Registry.ApplyShotgunHit(id, 999) == HitResult.Killed &&
                        player.Health == before + 2 && city.Run.Tickets == earned,
                        "B04 boss healing and ticket delivered once " + stage);
                    Check(city.Registry.ApplyShotgunHit(id, 999) == HitResult.Rejected && city.Run.Tickets == earned,
                        "B03 repeated hit on retired boss cannot grant a second ticket");
                }
                city.Run.Tick(city.Run.TimeRemaining + .02f, Time.time);
                if (last) break;
                for (int i = 0; i < 2; i++)
                {
                    for (int frame=0;frame<320 && city.Run.Current.Offer==null;frame++)
                        city.Run.Tick(1f/60f,Time.time + frame/60f);
                    var offer = city.Run.Current.Offer;
                    Check(offer != null && city.Run.CanExchange == (earned>0), "B05 ticket persists until it is spent");
                    if (all && i==0 && stage!=2)
                    {
                        int taken = city.Run.CatnipRewardsChosen;
                        if (stage == 1) Capture("voucher");
                        Click("Swap offer");
                        earned--;
                        var next = city.Run.Current.Offer;
                        Check(next.Id != offer.Id && city.Run.CatnipRewardsChosen == taken && city.Run.Tickets == earned &&
                            next.Options.Select(o=>o.Group).Distinct().Count()==3 &&
                            next.Options.Any(x=>!offer.Options.Any(y=>x.Kind==y.Kind)) &&
                            next.Options.All(x=>x.CanStack || player.GetUpgradeLevel(x.Kind)==0),
                            "B05 the ticket exchanges one hand without advancing the wave");
                        if (stage==1)
                            Check(!next.Options.Any(x=>offer.Options.Any(y=>x.Kind==y.Kind)), "B05 all three change when possible");
                        Check(!city.Run.TryChooseUpgrade(offer.Id,0) && !city.Run.TryExchangeOffer(offer.Id) &&
                            !city.Run.TryExchangeOffer(next.Id) && !Item("Swap offer").gameObject.activeInHierarchy,
                            "B05 stale click and a second exchange of the same leaf are rejected");
                        offer = next;
                        if (stage == 1) Capture("voucher-spent");
                    }
                    else if (earned==0)
                        Check(!city.Run.TryExchangeOffer(offer.Id), "B05 no ticket, no exchange");
                    Check(city.Run.TryChooseUpgrade(offer.Id, 0) && !city.Run.TryChooseUpgrade(offer.Id,1),
                        "B05 only the live offer can be spent once");
                }
            }
            Check(city.Run.Current.Phase==RunPhase.Cleared, "A07 reach a medal ending");
            yield return null;
            Click("Primary action");
            yield return null;
            var card=Item("Comic frame").GetComponent<RawImage>();
            Check(card.texture.name=="After Hours" && card.uvRect.y<.1f && (card.uvRect.x>.5f)==all &&
                Read("Scene").Contains(all?"5회":"1회") && Read("Next idea").Contains(all?"통생선":"금메달"),
                "A07 confirmed boss count selects the matching reward image");
            Capture(all?"feast":"medal");
        }
    }
}
