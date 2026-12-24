using ShotgunNeko.Night;
using UnityEngine;

namespace ShotgunNeko.World
{
    public sealed partial class EnemyDirector
    {
        // One visible cable at a time. The registration is saved as well as the
        // pooled slot so a respawn can never inherit a pending repair.
        const float RepairReach = 5.9f;
        Slot repairer, patient;
        int repairerId, patientId;
        float repairScan, repairTime, repairCooldown;

        void TickRepair(float dt)
        {
            if (repairer != null)
            {
                if (repairer.id != repairerId || patient.id != patientId ||
                    repairer.actor.Phase != MachinePhase.Mending || !InRange(patient,repairer,RepairReach+1.1f))
                {
                    StopRepair();
                    return;
                }

                repairTime += Mathf.Min(dt,.25f);
                if (repairTime < AlleyMachine.RepairSeconds) return;
                patient.hp = Mathf.Min(patient.actor.FullHealth,patient.hp+2);
                patient.repaired = true;
                patient.actor.Repaired(patient.hp);
                StopRepair();
                return;
            }

            repairCooldown -= dt;
            repairScan -= dt;
            if (district<2 || repairCooldown>0 || repairScan>0 || bossThreatening) return;
            repairScan=.21f;
            float best = 0;
            Slot source=null, target=null;
            foreach (var helper in slots)
            {
                if (helper.id==0 || helper.Boss || helper.repairUsed || helper.actor.Kind!=MachineKind.Mender ||
                    helper.actor.Phase!=MachinePhase.Tracking || (helper.Anchor-player.Position).sqrMagnitude<2f*2f) continue;
                foreach (var other in slots)
                {
                    if (other==helper || other.id==0 || other.Boss || other.repaired || other.actor.Kind==MachineKind.Mender ||
                        other.hp>=other.actor.FullHealth || other.actor.Phase==MachinePhase.Appearing) continue;
                    int missing = other.actor.FullHealth-other.hp;
                    float score = 1f+Mathf.Min(2,missing)-(helper.Anchor-other.Anchor).sqrMagnitude*.022f;
                    if (score<=best || !InRange(other,helper,RepairReach)) continue;
                    best=score;
                    target=other;
                    source=helper;
                }
            }
            if (source==null) return;

            repairer=source;
            patient=target;
            repairerId=source.id;
            patientId=target.id;
            repairTime=0;
            repairer.repairUsed=true;
            patient.actor.ServiceTarget=true;
            repairer.actor.StartRepair(patient.actor);
        }

        bool InRange(Slot receiver, Slot helper, float range) =>
            registry.BlastReaches(helper.Anchor,receiver.Anchor,range,receiver.id);

        void StopRepair()
        {
            if (repairer!=null && repairer.id==repairerId && repairer.actor)
                repairer.actor.StopRepair();
            if (patient!=null && patient.id==patientId && patient.actor)
                patient.actor.ServiceTarget=false;
            repairer=patient=null;
            repairerId=patientId=0;
            repairCooldown=2.4f;
        }
    }
}
