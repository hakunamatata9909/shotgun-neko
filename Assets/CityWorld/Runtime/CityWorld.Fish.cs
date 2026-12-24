using ShotgunNeko.Contracts;
using UnityEngine;

namespace ShotgunNeko.World
{
    public sealed partial class CityWorld
    {
        FishSign sign;
        AlleyPlayerSocket climber;
        Vector3 signPoint;
        bool fishReady;
        int signGeneration;
        public int FishCaught { get; private set; }

        public bool TryGetFishSign(out Vector3 at)
        {
            at=signPoint;
            return fishReady && climber && signGeneration == Run.Generation &&
                Run.Current.Phase==RunPhase.Combat && Run.TimeRemaining>0f;
        }

        void ClearFish(RunPhase phase)
        {
            if (phase==RunPhase.ChoosingUpgrade) return;
            HideSign();
            if (phase==RunPhase.Intro) FishCaught=0;
        }

        void HideSign()
        {
            if (climber) climber.SetSignAnchor(null);
            fishReady=false;
            sign?.Hide();
        }

        void PlaceFish(int district)
        {
            HideSign();
            if (district==1) FishCaught=0;
            if (district<2 || !climber || !(stage is GeneratedCityStage generated) || Run.IsSprint ||
                !generated.TryGetFishWall(Run.Layout.Spawn,district,out var wall) || !wall.Surface) return;
            Vector3 normal=(wall.Approach-wall.Point).normalized;
            Vector3 view=Vector3.ProjectOnPlane(Run.Layout.Spawn.position-wall.Point,Vector3.up).normalized;
            Vector3 mount=wall.Point;
            signPoint=mount+normal*.46f;
            climber.SetSignAnchor(wall.Surface,signPoint,mount);
            signGeneration=Run.Generation;
            sign??=new FishSign(transform);
            sign.Hang(signPoint,Vector3.Slerp(normal,view,.42f));
            fishReady=true;
        }

        void TickFish(float dt)
        {
            if (!fishReady) return;
            if (!TryGetFishSign(out var at))
            {
                HideSign();
                return;
            }
            sign.Sway(dt);
            if (!climber.TryCatchFish(at)) return;
            HideSign();
            FishCaught++;
            Run.Notify("황금 물고기!   황금탄 준비");
        }
    }
}
