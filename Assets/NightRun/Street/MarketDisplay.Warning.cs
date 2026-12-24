using UnityEngine;
using UnityEngine.UI;

namespace ShotgunNeko.Night
{
    public sealed partial class MarketDisplay
    {
        RectTransform warningPlate, warningTime;
        Text warningCue, warningInstruction;
        Image warningFill;

        void BuildWarningHud()
        {
            warningPlate=Panel("Street warning",combat,new(.5f,1),-124,-63,248,42,new Color32(32,20,35,237));
            warningCue=Label("Street hazard",warningPlate,BL,9,7,91,27,"",16,TextAnchor.MiddleCenter);
            warningInstruction=Label("Street response",warningPlate,BL,102,7,139,27,"",16,TextAnchor.MiddleCenter);
            warningInstruction.color=Paper;
            Panel("Warning divider",warningPlate,BL,100,12,1,18,new Color32(191,149,121,135));
            warningTime=Panel("Impact clock",warningPlate,BL,0,0,248,4,Toasted);
            warningTime.anchoredPosition = new(0,2);
            warningTime.pivot=new(0,.5f);
            warningFill=warningTime.GetComponent<Image>();
            warningPlate.gameObject.SetActive(false);
        }

        void RenderStreetWarnings()
        {
            // Some attacks are locked onto the street behind the shoulder camera.
            // Only the most imminent marker gets text, including its real countdown.
            AlleyMachine source = null;
            float progress = -1f;
            foreach (var enemy in presentedMachines)
            {
                if (!enemy.ReadingMark || enemy.MarkProgress <= progress) continue;
                Vector3 gap = enemy.MarkPosition - player.Position;
                if (gap.sqrMagnitude>85f) continue;
                source=enemy;
                progress=source.MarkProgress;
            }
            if (warningPlate.gameObject.activeSelf != (bool)source)
                warningPlate.gameObject.SetActive(source);
            if (!source) return;
            bool roof=source.Phase==MachinePhase.RoofWarning;
            warningPlate.anchoredPosition = new(0,pressureHud.gameObject.activeSelf ? -99 : -42);
            warningCue.text=roof ? "옥상 경보" : "길목 차단";
            // The mark is fixed when the attack starts. A skater moving
            // away should never be asked to stop inside the impact radius.
            float time = source.MarkRemaining;
            var offset = source.MarkPosition - player.Position;
            offset.y = 0;
            var motion = player.Velocity;
            motion.y = 0;
            float radius = source.MarkRadius + .12f;
            bool inside = offset.sqrMagnitude < radius*radius;
            bool headingIn = (offset-motion*time).sqrMagnitude < radius*radius;
            bool jump = headingIn && time >= .21f && time <= .58f && player.Grounded &&
                !player.Kicking && !player.ReelingMachine;
            bool intercept=roof && source.Peeking && player.AimCollider &&
                player.AimCollider.transform.IsChildOf(source.transform) && player.Ammo>0 && !player.CyclingShot;
            warningInstruction.text=jump ? "SPACE  점프!" : inside && !headingIn ? "그대로 이탈" :
                intercept ? "떠오른 적 맞히기" :
                inside || roof ? "원 밖으로 이동" : headingIn ? "방향 꺾기" : "원 피하기";
            warningInstruction.color=jump ? mint : Paper;
            warningTime.localScale=new(progress,1,1);
            warningCue.color=warningFill.color=Color.Lerp(Toasted,new Color32(255,103,88,255),progress);
        }
    }
}
