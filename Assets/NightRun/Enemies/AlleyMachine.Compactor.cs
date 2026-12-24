using UnityEngine;

namespace ShotgunNeko.Night
{
    public enum CompactorMove { None, Pulse, Rush, Seals, DoublePulse }

    public sealed partial class AlleyMachine
    {
        const float SealRadius = 1.16f;
        readonly Vector3[] sealPoints = new Vector3[3];
        CompactorArea pressureArea;
        CompactorArmor armor;
        int district, sealCount;
        bool charged;
        float attackTell, attackTime, recoveryTime;
        bool Signature => IsBoss && district > 0;
        public CompactorMove BossMove { get; private set; }
        public bool Exposed => Signature && BossMove != CompactorMove.None && Phase == MachinePhase.Recovering;
        public bool SecondPhase => Signature && HealthFraction <= .5f;
        internal int CurrentHealth => displayHealth;
        internal int FullHealth => displayMaxHealth;
        internal float Windup => Phase == MachinePhase.Warning ? Mathf.Clamp01(clock / attackTell) : 0f;
        internal float Opening => Exposed ? Mathf.Clamp01(1f - clock / recoveryTime) : 0f;
        internal float ApproachRadius => Signature ? 7.6f + district * .35f : tuning.attackRange;

        internal void ConfigureCompactor(int stage)
        {
            if (!IsBoss) return;
            district = Mathf.Max(1, stage);
            pressureArea ??= new CompactorArea(transform);
            if (armor == null)
            {
                armor = new CompactorArmor(housing, jointA);
                bodyRenderers = housing.GetComponentsInChildren<MeshRenderer>(true);
            }
            armor.Pose(BossMove, Phase, 0f, 0f, 0f, SecondPhase);
        }

        void ResetSignature()
        {
            district = sealCount = 0;
            charged = false;
            BossMove = CompactorMove.None;
            pressureArea?.Hide();
            attackTell = Mathf.Max(.01f, tuning.warning);
            attackTime = Mathf.Max(.01f, tuning.action);
            recoveryTime = tuning.recovery;
        }

        void StartPressure(Vector3 player, Vector3 forward)
        {
            // Snapshot the phase and trajectory. A hit during an orange tell cannot
            // speed up, redirect, or replace an already advertised pattern.
            charged = SecondPhase;
            int sequence = district < 2 ? attacksStarted % 2 : attacksStarted % 3;
            BossMove = sequence switch
            {
                0 when LastCompactor => CompactorMove.DoublePulse,
                0 => CompactorMove.Pulse,
                1 => CompactorMove.Rush,
                _ => CompactorMove.Seals
            };
            ++attacksStarted;
            delivered = false;
            launchPoint = transform.position;
            attackDirection = forward;
            attackTell = charged ? 1.04f : 1.24f;
            recoveryTime = charged ? 1.42f : 1.65f;
            sealCount = 0;
            switch (BossMove)
            {
                case CompactorMove.DoublePulse:
                    PrepareDoublePulse(player,forward);
                    break;
                case CompactorMove.Pulse:
                    attackShape = MachineAttackShape.Ring;
                    reach = ApproachRadius + (charged ? 2.8f : 1.25f);
                    width = .34f;
                    attackTime = charged ? 1.05f : 1.21f;
                    break;
                case CompactorMove.Rush:
                    attackShape = MachineAttackShape.Rush;
                    attackDirection = ReadAdvance(player, forward);
                    reach = Mathf.Clamp(Vector3.Distance(player,launchPoint) + 2.15f, 4.3f, ApproachRadius + 1.3f);
                    width = .97f;
                    attackTime = Mathf.Clamp(reach / (charged ? 14.5f : 12f), .52f, .94f);
                    break;
                case CompactorMove.Seals:
                    attackShape = MachineAttackShape.Seals;
                    attackTell = charged ? 1.17f : 1.43f;
                    attackTime = .39f;
                    reach = SealRadius;
                    width = 0;
                    Vector3 center = player;
                    center.y = floorHome.y + .07f;
                    sealPoints[sealCount++] = center;
                    Vector3 right = Vector3.Cross(Vector3.up, forward);
                    if (district >= 4 || charged)
                    {
                        TrySeal(center + right * 2.58f);
                        TrySeal(center - right * 2.58f);
                    }
                    break;
            }
            Enter(MachinePhase.Warning);
        }

        void TrySeal(Vector3 point)
        {
            if (!HasSight(point)) return;
            if (Physics.Raycast(point + Vector3.up * .8f, Vector3.down, out var floor, 1.05f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && floor.normal.y > .8f &&
                Mathf.Abs(floor.point.y - floorHome.y) < .22f)
                sealPoints[sealCount++] = floor.point + Vector3.up * .07f;
        }

        bool InsideSeal(Vector3 pos, float progress)
        {
            if (progress > .43f) return false;
            for (int i=0; i<sealCount; i++)
            {
                Vector3 gap = pos - sealPoints[i];
                if (Mathf.Abs(gap.y) < .72f && gap.x * gap.x + gap.z * gap.z <= SealRadius * SealRadius) return true;
            }
            return false;
        }

        void DrawPressure(Vector3 floor, float front, float progress, bool warning)
        {
            if (BossMove==CompactorMove.DoublePulse)
            {
                pressureArea.Begin(BossMove,progress,warning,charged,warning ? -1f : GateFront(clock));
                pressureArea.SetOpening(GateSpread,width/reach);
                pressureArea.Show(0,floor,attackDirection,reach,reach);
                pressureArea.End();
                return;
            }
            pressureArea.Begin(BossMove, progress, warning, charged, front / Mathf.Max(reach,.1f));
            switch (BossMove)
            {
                case CompactorMove.Pulse:
                    pressureArea.Show(0, floor, Vector3.forward, reach, reach);
                    break;
                case CompactorMove.Rush:
                    pressureArea.Show(0, floor + attackDirection * (reach * .5f), attackDirection, width, reach * .5f);
                    break;
                case CompactorMove.Seals:
                    for (int i = 0; i < sealCount; i++)
                        pressureArea.Show(i, sealPoints[i], attackDirection, SealRadius, SealRadius);
                    break;
            }
            pressureArea.End();
        }
    }
}
