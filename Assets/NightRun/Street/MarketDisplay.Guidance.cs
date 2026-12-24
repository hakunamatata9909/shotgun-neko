using ShotgunNeko.Contracts;
using UnityEngine;
using UnityEngine.UI;

namespace ShotgunNeko.Night
{
    // Context-sensitive hints. The opening is playable throughout and never waits
    // for a specific input. A hint covers at most one action at a time.
    public sealed partial class MarketDisplay
    {
        RectTransform prompt, airRibbon;
        Text airCount;
        float airRibbonAt=float.NegativeInfinity;
        int displayedChain;
        Text promptKey, promptLine;
        Image keyPlate;
        HuntReticle reticle;
        DamageCompass damageCompass;
        float firstGoldAt = float.NegativeInfinity;
        float guideChangeAt;
        string shownAction;
        bool shownSpring, shownGold;

        void BuildGuidance()
        {
            damageCompass = Rect("Direction of damage",combat,BL,TR,BL,BL).gameObject.AddComponent<DamageCompass>();
            damageCompass.raycastTarget=false;
            if (!city) return;
            airRibbon=Panel("Air chain",combat,TL,18,-105,159,31,new Color32(10,31,50,234));
            Panel("Air accent",airRibbon,BL,0,0,4,31,mint);
            airCount=Label("Air total",airRibbon,BL,8,0,146,31,"",16,TextAnchor.MiddleCenter);
            airCount.color=mint;
            airRibbon.gameObject.SetActive(false);
            prompt=Panel("Move hint",combat,new Vector2(.5f,0f),-159,33,318,40,new Color32(9,27,41,236));
            var key=Panel("Action badge",prompt,BL,6,6,78,28,Toasted);
            keyPlate=key.GetComponent<Image>();
            promptKey=Label("Action key",key,MID,-39,-14,78,28,"",16,TextAnchor.MiddleCenter);
            promptKey.color=Midnight;
            promptLine=Label("Action hint",prompt,BL,96,6,213,28,"",16,TextAnchor.MiddleLeft);
            promptLine.color=Paper;
            prompt.gameObject.SetActive(false);
        }

        void RecordGuidance(string action)
        {
            if (action=="Hit" || action=="아홉 목숨!")
            {
                var actor = city ? city.Enemies.DamagingMachine : null;
                Vector3 from = actor ? actor.Anchor - player.Position : Vector3.zero;
                damageCompass.Show(from);
            }
            if (!city) return;
            if (action == "Spring") shownSpring = true;
            if ((action is "AirRefund" or "Spring") && player.AirChain>=2)
            {
                airRibbonAt=Time.time;
                displayedChain=player.AirChain;
                airCount.text=$"공중 {displayedChain}연계!";
                airCount.color=displayedChain>=3 ? Toasted : mint;
            }
            if (action == "Combo" && player.GoldenShellReady && !shownGold)
            {
                firstGoldAt = Time.time;
                shownGold = true;
            }
        }

        void UpdateGuidance()
        {
            damageCompass.Track(player.AimDirection);
            if (!city) return;
            float age=Time.time-airRibbonAt;
            bool airborne=age<1.45f && displayedChain>=2 && (player.AirChain>=2 || age<.60f);
            if (airRibbon.gameObject.activeSelf!=airborne) airRibbon.gameObject.SetActive(airborne);
            if (airborne)
            {
                float arrival=1-Mathf.Clamp01(age/.15f);
                airRibbon.anchoredPosition=new(97-19*arrival*arrival,-90);
            }
            bool show = ShowHint();
            if (prompt.gameObject.activeSelf != show) prompt.gameObject.SetActive(show);
            if (show)
            {
                // Keep the lower edge free for reward arrows.
                float arrival = 1f - Mathf.Clamp01((Time.time-guideChangeAt)/.14f);
                prompt.anchoredPosition = new Vector2(0,53-4f*arrival*arrival);
            }
            else shownAction=null;
            if (tip.enabled==show) tip.enabled=!show;
        }

        string FireHint => player.PointerLocked || player.ExternalInput ? "좌클릭" : "클릭 · E";

        bool ShowHint()
        {
            if (!preferences.hints || (warningPlate && warningPlate.gameObject.activeSelf)) return false;
            if (city.Run.Current.Stage>1)
            {
                if (city.Run.WaveDuration-city.Run.TimeRemaining>5f || player.GoldenShellReady ||
                    !city.TryGetFishSign(out var sign)) return false;
                var screen=worldCamera.WorldToViewportPoint(sign);
                if (screen.z<=0f || screen.x<.01f || screen.x>.99f || screen.y<.05f || screen.y>.95f) return false;
                return Hint("Shift 꾹","물고기 간판에 닿으면 황금탄",Toasted);
            }
            if (city.Run.TimeRemaining<=0f) return false;
            if (city.Enemies.BossScheduled) return false;
            float elapsed=city.Run.WaveDuration-city.Run.TimeRemaining;
            bool practice = city.Run.OpeningPractice;
            if (!shownSpring && (player.ReelingMachine || player.SpringRemaining>0f))
                return Hint("Space","지금 누르면 발차기 후 도약",mint);
            if (player.GoldenShellReady && Time.time-firstGoldAt<3.2f)
                return Hint("황금탄","다음 한 발은 피해 2배",Toasted);
            if (city.Run.IsSprint && elapsed >= 9f && elapsed < 13f)
                return Hint("60초", "황금탄을 쏜 횟수로 승부", Toasted);
            if (!city.Run.IsSprint && elapsed >= 12f && elapsed < 16f && city.Run.CatnipRewardsChosen==0)
                return Hint("캣닢","초록 기둥에서 증강 선택",mint);
            if (!practice && (elapsed>10.5f || journal.GoldenShots>0)) return false;
            if (player.AirShotWindow>0f && !player.GoldenShellReady && player.Ammo>0)
                return Hint(FireHint,"공중 처치로 한 발 회수",mint);
            if (player.Swinging)
                return Hint("Shift 떼기","줄을 놓고 멀리 날기",mint);
            if (player.Roped || player.Kicking) return false;
            if (player.ComboPoints==2 && journal.GoldenShots==0)
                return Hint(FireHint,"한 기 더 잡으면 황금탄",Toasted);
            if (practice && journal.Kills==0)
            {
                if (player.HasAimTarget && player.AimKind==TargetKind.Machine)
                    return Hint("Shift 꾹","드론에 매달려 날아차기",mint);
                return player.PointerLocked || player.ExternalInput ?
                    Hint("마우스","드론에 조준점 맞추기",mint) :
                    Hint("방향키","마우스나 방향키로 조준",mint);
            }
            if (practice)
                return Hint("WASD","골목을 움직이며 자리 잡기",mint);
            if (journal.GoldenShots==0 && journal.Kicks==0)
                return Hint(FireHint,"기계를 쏘며 골목에서 생존",Toasted);
            return false;
        }

        bool Hint(string key, string message, Color color)
        {
            if (shownAction==message && promptKey.text==key) return true;
            shownAction=message;
            guideChangeAt=Time.time;
            promptLine.text=message;
            promptKey.text=key;
            keyPlate.color=color;
            return true;
        }
    }
}
