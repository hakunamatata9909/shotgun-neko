using UnityEngine;

namespace ShotgunNeko.Night
{
    public sealed partial class AlleyMachine
    {
        // A flying attacker stays on its own vertical line. An open shaft
        // beside the building and a clear sight line at the top are required.
        // It rises into view during the same warning that the player can dodge.
        readonly Collider[] roofColumn=new Collider[16];
        float streetY, highY, dropFrom;
        internal bool Peeking { get; private set; }

        internal bool CanPeek(Vector3 mark)
        {
            if (Phase!=MachinePhase.Tracking || Kind is not (MachineKind.Patrol or MachineKind.Post)) return false;
            Vector3 from=transform.position;
            float rise=mark.y+1.05f-from.y;
            if(rise<1f || rise>12f) return false;
            Vector3 point=from+Vector3.up*rise;
            Vector3 extent=hitBox.size*.5f;
            float spread=new Vector2(extent.x,extent.z).magnitude;
            Vector3 middle=from+Vector3.up*(rise*.5f+hitBox.center.y);
            int count=Physics.OverlapBoxNonAlloc(middle,new Vector3(spread,rise*.5f+extent.y,spread),
                roofColumn,Quaternion.identity,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if(count>=roofColumn.Length) return false;
            for(int i=0;i<count;i++)
                if(AlleyCameraOcclusion.IsWorldSurface(roofColumn[i])) return false;
            Vector3 eye=mark+Vector3.up*.7f;
            Vector3 line=point+Vector3.up*hitBox.center.y-eye;
            count=Physics.RaycastNonAlloc(eye,line.normalized,sweepHits,line.magnitude,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if(count>=sweepHits.Length) return false;
            for(int i=0;i<count;i++)
                if(AlleyCameraOcclusion.IsWorldSurface(sweepHits[i].collider))return false;
            return true;
        }

        internal void RiseAtRoof(Vector3 mark)
        {
            streetY=transform.position.y;
            highY=dropFrom=mark.y+1.05f;
            Peeking=true;
            StartRoofStrike(mark);
        }

        void TrackRoofFlight(float dt)
        {
            Vector3 pos=transform.position;
            if (Phase==MachinePhase.RoofWarning)
            {
                float rise=Mathf.Clamp((highY-streetY)*.054f,.32f,.65f);
                pos.y=Mathf.SmoothStep(streetY,highY,clock/rise);
            }
            else if (Phase==MachinePhase.Recovering || Phase==MachinePhase.Staggered)
            {
                float t=Phase==MachinePhase.Recovering ?
                    Mathf.InverseLerp(.16f,recoveryTime,clock) : clock/.60f;
                pos.y=Mathf.SmoothStep(dropFrom,streetY,t);
                if(t>=1f) Peeking=false;
            }
            Vector3 to=Vector3.ProjectOnPlane(strikeMark-pos,Vector3.up);
            Face(to,dt);
            transform.position=pos;
        }

        internal void InterruptPeek()
        {
            if(Peeking && Phase==MachinePhase.RoofWarning) Stagger(.72f);
        }
    }
}
