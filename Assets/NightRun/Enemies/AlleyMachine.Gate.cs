using UnityEngine;

namespace ShotgunNeko.Night
{
    public sealed partial class AlleyMachine
    {
        // The last compactor teaches two beats with a single open wedge.
        // The timer, damage test, signal on the press and floor use this clock.
        const float GateSpread=.425f;
        const float PulseLead=.16f, PulseRun=1.03f, PulseRepeat=1.27f;
        const float DoubleDuration=PulseRepeat*2;
        internal bool RepeatWave => BossMove==CompactorMove.DoublePulse &&
            Phase==MachinePhase.Acting && clock>=PulseRepeat;
        internal bool LastCompactor => Signature && district==5;

        void PrepareDoublePulse(Vector3 player,Vector3 facing)
        {
            attackShape=MachineAttackShape.DoublePulse;
            reach=ApproachRadius+1.55f;
            width=.38f;
            attackTell=1.36f;
            attackTime=DoubleDuration;
            recoveryTime=1.88f;

            // Offer the gap on a reachable side of the street. In a narrow lane
            // fall back to the side already facing the cat rather than a blind alley.
            float angle=(attacksStarted/3)%2==0 ? 35f : -35f;
            Vector3 offset=player-launchPoint;
            offset.y=0;
            float distance=Mathf.Clamp(offset.magnitude,2.4f,reach-.25f);
            for(int i=0;i<4;i++)
            {
                float turn=angle*(i<2 ? 1f : .75f)*(i%2==0 ? 1f : -1f);
                Vector3 direction=Quaternion.Euler(0,turn,0)*facing;
                Vector3 target=launchPoint+direction*distance;
                target.y=floorHome.y;
                if(!HasSight(target)) continue;
                Vector3 walk=target-player;
                walk.y=0;
                if(walk.sqrMagnitude>.10f && Physics.SphereCast(player+Vector3.up*.51f,.24f,
                    walk.normalized,out _,walk.magnitude,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) continue;
                attackDirection=direction;
                return;
            }
        }

        internal bool ClearGate(Vector3 where)
        {
            Vector3 to=where-launchPoint;
            to.y=0;
            float ahead=Vector3.Dot(to,attackDirection);
            return ahead>0 && Mathf.Abs(Vector3.Cross(to,attackDirection).y) < ahead*GateSpread;
        }

        static float GateFront(float time)
        {
            if(time>=PulseRepeat) time-=PulseRepeat;
            return (time-PulseLead)/PulseRun;
        }

        float FirstGateContact(float distance) => PulseLead+Mathf.Max(0,distance-width)*PulseRun/reach;

        internal bool ExpectsSecondAt(Vector3 pos)
        {
            if (Phase!=MachinePhase.Acting) return false;
            Vector3 to=pos-launchPoint;
            to.y=0;
            return clock>FirstGateContact(to.magnitude);
        }

        float GateArrival(Vector3 pos,float distance)
        {
            if(ClearGate(pos)) return float.PositiveInfinity;
            float next=FirstGateContact(distance);
            if(Phase==MachinePhase.Warning) return attackTell-clock+next;
            if(clock>next) next+=PulseRepeat;
            return next-clock;
        }

        bool DoublePulseHits(Vector3 player,float previous,float now)
        {
            if(Mathf.Abs(player.y-floorHome.y)>.54f || ClearGate(player)) return false;
            Vector3 gap=player-launchPoint;
            gap.y=0;
            float d=gap.magnitude;
            if(d>reach) return false;
            // Sweep the interval too, so a long render frame cannot skip the hit.
            float begin=FirstGateContact(d);
            float end=PulseLead+Mathf.Min(reach,d+width)*PulseRun/reach;
            return (now>=begin && previous<=end) ||
                   (now>=begin+PulseRepeat && previous<=end+PulseRepeat);
        }
    }
}

