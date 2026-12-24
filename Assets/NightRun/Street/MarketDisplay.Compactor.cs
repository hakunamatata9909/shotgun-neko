using ShotgunNeko.Contracts;
using UnityEngine;
using UnityEngine.UI;

namespace ShotgunNeko.Night
{
    public sealed partial class MarketDisplay
    {
        RectTransform pressureHud, pressureHealth, pressureTimer;
        Image pressureBar, pressureBeat;
        CompactorBearing bossCompass;
        Text compactorRange;
        int lastRange=-1;
        Text pressureName, pressureCounter, pressureHint;
        AlleyMachine lastCompactor;
        int oldPressureHP = -1, oldPressureId;
        bool oldPressureTier;
        float newBossAt;

        void BuildBossHud()
        {
            if (!city) return;
            pressureHud = Panel("Compactor status", combat, new Vector2(.5f,1), -160, -71, 320, 54,
                new Color32(10, 25, 39, 236));
            var dial=Panel("Boss compass",pressureHud,BL,-57,0,52,54,new Color32(10,25,39,236));
            bossCompass=Rect("Boss bearing",dial,BL,BL,new(10,20),new(42,52)).gameObject.AddComponent<CompactorBearing>();
            bossCompass.raycastTarget=false;
            compactorRange=Label("Boss distance",dial,BL,0,0,52,21,"",14,TextAnchor.MiddleCenter);
            compactorRange.color=Paper;
            pressureName = Label("Compactor name", pressureHud, BL, 10, 30, 186, 22, "", 15);
            pressureCounter = Label("Compactor HP", pressureHud, BL, 208, 30, 102, 22, "", 14, TextAnchor.MiddleRight);
            pressureCounter.color = Paper;
            var track = Panel("Compactor HP rail", pressureHud, BL, 10, 24, 300, 5, new Color32(79,53,62,255));
            pressureHealth = Panel("Compactor armor", track, BL, 0, 0, 300, 5, Color.white);
            pressureHealth.pivot = new Vector2(0, .5f);
            pressureHealth.anchoredPosition = new Vector2(0,2.5f);
            pressureBar = pressureHealth.GetComponent<Image>();
            pressureHint = Label("Compactor timing",pressureHud,BL,10,3,298,20,"",14,TextAnchor.MiddleLeft);
            pressureTimer = Panel("Compactor meter",pressureHud,BL,0,0,320,3,Toasted);
            pressureTimer.pivot = new Vector2(0,.5f);
            pressureTimer.anchoredPosition = new Vector2(0,1.5f);
            pressureBeat = pressureTimer.GetComponent<Image>();
            pressureHud.gameObject.SetActive(false);
        }

        void RenderBoss(AlleyMachine boss)
        {
            if (!pressureHud) return;
            bool live = boss && !boss.IsRetiring && boss.FullHealth > 0 && displayed == RunPhase.Combat;
            if (pressureHud.gameObject.activeSelf != live) pressureHud.gameObject.SetActive(live);
            if (!live) { lastCompactor = null; return; }
            // The pool can recycle the same component between two rendered frames.
            int id = city.Enemies.StageBossId;
            bool changed = lastCompactor != boss || oldPressureId != id;
            if (changed) { newBossAt = Time.time; lastCompactor = boss; oldPressureId = id; }
            if (changed || oldPressureHP != boss.CurrentHealth)
            {
                oldPressureHP = boss.CurrentHealth;
                pressureCounter.text = $"{oldPressureHP} / {boss.FullHealth}";
                pressureHealth.localScale = new Vector3(boss.HealthFraction,1f,1f);
            }
            if (changed || oldPressureTier != boss.SecondPhase)
            {
                oldPressureTier = boss.SecondPhase;
                pressureName.text = boss.LastCompactor ?
                    (oldPressureTier ? "최종 압축기   /   과부하" : "최종 압축기") :
                    (oldPressureTier ? "골목 압축기   /   과부하" : "골목 압축기");
                pressureName.color = oldPressureTier ? new Color32(255,145,134,255) : Paper;
            }
            bool warn = boss.Phase == MachinePhase.Warning;
            bool attack = boss.Phase == MachinePhase.Acting;
            string hint = boss.Exposed ? "방열 중    지금 쏘면 피해 1.5배" : "줄로 접근 가능   ·   날아차기 면역";
            if (city && !city.Run.IsSprint && !boss.Exposed && Time.time - newBossAt < 2.65f)
                hint = city.Run.LastStand ? "격파 보상    체력 +2  ·  금메달" : "격파 보상    체력 +2  ·  증강 교환권";
            bool gate = boss.BossMove == CompactorMove.DoublePulse && (warn || attack);
            bool safe = gate && boss.ClearGate(player.Position);
            bool second = gate && boss.ExpectsSecondAt(player.Position);
            float arrivalTime = boss.PulseArrival(player.Position);
            bool sheltered = (boss.BossMove==CompactorMove.Pulse || gate) &&
                (attack || warn) && float.IsPositiveInfinity(arrivalTime) && !safe;
            if (attack || warn)
            {
                hint = boss.BossMove switch
                {
                    _ when sheltered => "파동 피해 없음    방열 때를 노리기",
                    CompactorMove.DoublePulse when safe => "파동 두 번    민트색 안은 안전!",
                    CompactorMove.DoublePulse => second ? "두 번째 파동    민트색으로!" : "파동 두 번    민트색 틈으로!",
                    CompactorMove.Pulse => "충격파    파동이 닿기 전에 점프",
                    CompactorMove.Rush => "돌진    양옆으로 피하기",
                    CompactorMove.Seals => "압착    바닥의 원에서 이탈",
                    _ => "압축기 접근 중"
                };
            }
            bool jump = arrivalTime >= .14f && arrivalTime <= .53f && player.Grounded &&
                !player.Kicking && !player.ReelingMachine;
            if (jump) hint = boss.BossMove==CompactorMove.DoublePulse ?
                (second ? "SPACE    두 번째 점프!" : "SPACE    첫 번째 점프!") : "SPACE    지금 점프!";
            if (pressureHint.text != hint) pressureHint.text = hint;
            pressureBar.color = boss.Exposed ? mint : oldPressureTier ? new Color32(255,78,99,255) : new Color32(255,121,79,255);
            pressureHint.color = boss.Exposed || jump || safe || sheltered ? mint : (warn || attack) ? Toasted : SkyInk;
            pressureBeat.color = boss.Exposed || jump || safe || sheltered ? mint : Toasted;
            Vector3 gap=boss.Anchor-player.Position;
            bossCompass.SetBearing(player.AimDirection,gap,boss.Exposed ? mint : pressureBar.color);
            int meters=Mathf.RoundToInt(gap.magnitude);
            if(lastRange!=meters)
            {
                lastRange=meters;
                compactorRange.text=meters+"m";
            }
            float bar = boss.Exposed ? boss.Opening : warn ? boss.Windup : attack ? 1f : 0f;
            pressureTimer.localScale = new Vector3(bar,1,1);
            float arrival = Mathf.Clamp01(1f - (Time.time-newBossAt)*4f);
            pressureHud.anchoredPosition = new Vector2(0,-44 + arrival * arrival * 14f);
        }
    }
}
