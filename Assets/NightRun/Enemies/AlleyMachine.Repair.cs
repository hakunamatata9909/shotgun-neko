using UnityEngine;

namespace ShotgunNeko.Night
{
    public sealed partial class AlleyMachine
    {
        internal const float RepairSeconds = 1.16f;
        AlleyMachine serviceTarget;
        float restoredUntil;
        internal bool ServiceTarget { get; set; }
        internal bool ServiceFlash => ServiceTarget || Time.time < restoredUntil;

        internal void StartRepair(AlleyMachine other)
        {
            serviceTarget=other;
            Enter(MachinePhase.Mending);
            PrepareAttackEffects();
            RenderAttack();
        }

        internal void StopRepair()
        {
            serviceTarget=null;
            if (Phase != MachinePhase.Mending) return;
            attackEffects?.Hide();
            Enter(MachinePhase.Recovering);
        }

        internal void Repaired(int hp)
        {
            displayHealth=Mathf.Clamp(hp,1,displayMaxHealth);
            restoredUntil=Time.time+.6f;
        }

        void ClearRepair()
        {
            ServiceTarget=false;
            serviceTarget=null;
            restoredUntil=0;
        }
    }
}
