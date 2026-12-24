#if UNITY_EDITOR || NEKO_WEB_REHEARSAL
using ShotgunNeko.Contracts;
using ShotgunNeko.Night;
using UnityEngine;

namespace ShotgunNeko.World.Verification
{
    public sealed partial class MarketPilot
    {
        // A distinct control policy. Grapple in the older set of benchmarks
        // refers to swinging from scenery, not going in for machine executions.
        public static PilotProfile Flight => new("flight",.125f,.065f,18f,true,true);
        public static PilotProfile LearningFlight => new("learningFlight",.265f,.9f,13f,true,true,85f);
        public static PilotProfile Hunter => new("hunter",.125f,.065f,18f,true,true);
        public static PilotProfile LearningHunter => new("learningHunter",.265f,.9f,13f,true,true,85f);
        bool Hunting => profile.Name is "hunter" or "learningHunter";
        bool PursueKicks => Hunting || profile.Name is "flight" or "learningFlight";
        public bool LinkRopes { get; set; }
        int swaps;
        bool acrobatic, springSent;
        float composeShot;
        int springs, refunds, onBeat, clouds;
        int fireworks, splash, timedJumps;
        public string FlightResults => $"kicks={executions} springs={springs} air={refunds} beats={onBeat} clouds={clouds} swaps={swaps} fireworks={fireworks} splash={splash} roof={timedJumps} chain={player.BestAirChain} fish={world.FishCaught}";

        void WatchChain(string cue)
        {
            if (!PursueKicks) return;
            switch (cue)
            {
                case "Executed":
                    ropeFor=0;
                    acrobatic=false;
                    composeShot=.21f;
                    untilDecision=.22f;
                    nextJump=1.25f;
                    break;
                case "Spring": springs++; break;
                case "AirRefund": refunds++; break;
                case "공중 폭죽!": fireworks++; splash+=player.LastFireworkHits; break;
                case "BeatReload": onBeat++; break;
                case "CloudStep": clouds++; break;
            }
        }

        void Fly(float dt)
        {
            composeShot=Mathf.Max(0,composeShot-dt);
            if (player.BeatReady && player.ReloadProgress>.56f) topUp=true;
            if (acrobatic && !springSent && (player.ReelingMachine || player.Kicking))
            {
                springSent=true;
                jump=true;
            }
            if (acrobatic && ropeFor<=0) acrobatic=false;
            // A pulse calls for a jump a few steps before the visible front
            // reaches the cat. The agent can still mistime it or hit a ceiling.
            foreach (var opponent in foes)
            {
                if (ReadRoofCue && opponent && opponent.Phase==MachinePhase.RoofWarning &&
                    !player.Kicking && !player.ReelingMachine && player.Grounded && nextJump<=0)
                {
                    float delay=opponent.MarkRemaining;
                    var drift=Flat(opponent.MarkPosition-player.Position-player.Velocity*delay);
                    if (delay<=.58f-profile.Reaction && delay>=.21f && drift.sqrMagnitude<4.08f)
                    {
                        jump=true;
                        nextJump=.75f;
                        timedJumps++;
                    }
                }
                if (opponent && opponent.IsBoss && opponent.BossMove==CompactorMove.DoublePulse &&
                    opponent.Phase==MachinePhase.Acting && nextJump<=0 && player.Grounded)
                {
                    float t=opponent.PulseArrival(player.Position);
                    if (t>=.21f && t<.53f-profile.Reaction)
                    {
                        jump=true;
                        nextJump=.8f;
                    }
                }
                if (!opponent || !opponent.gameObject.activeInHierarchy || !opponent.IsBoss ||
                    opponent.BossMove!=CompactorMove.Pulse || opponent.Phase!=MachinePhase.Acting) continue;
                float gap=Flat(opponent.transform.position-player.Position).magnitude;
                var front=opponent.GetComponentsInChildren<LineRenderer>();
                foreach (var line in front)
                {
                    if (line.name!="Attack front" || !line.enabled || line.positionCount==0) continue;
                    float radius=Flat(line.GetPosition(0)-opponent.transform.position).magnitude;
                    if (gap-radius < 2.95f && gap>radius+.08f && nextJump<=0 &&
                        (player.Grounded || (player.CloudAvailable && player.Velocity.y<-.5f)))
                    {
                        jump=true;
                        nextJump=.7f;
                    }
                }
            }
        }

        bool TryFlight(Vector3 here, Vector3? objective)
        {
            if (composeShot>0 || player.Kicking) return true;
            if (world.Run.OpeningPractice && executions==0)
            {
                movement=Vector3.zero;
                if (foes.Count==0 || !player.Grounded) return true;
            }
            bool connect=LinkRopes && !player.Grounded && player.AirChain>=2 && !player.Roped &&
                !player.RecoilingShot && !world.Run.OpeningPractice;
            if ((!connect && (player.GoldenShellReady || !player.Grounded || nextRope>0)) ||
                player.RopeCooldownRemaining>.01f || player.RecoilingShot || (objective.HasValue && Flat(objective.Value-here).sqrMagnitude<15f) ||
                world.Run.TimeRemaining<2) return false;

            bool opening=world.Run.OpeningPractice;
            float best=opening ? 15f : 9.25f;
            AlleyMachine choice=null;
            foreach (var enemy in foes)
            {
                if (enemy.IsBoss || enemy.Phase is MachinePhase.Acting or MachinePhase.Retiring) continue;
                var to=enemy.Anchor-player.RopeOrigin;
                float d=to.magnitude;
                if (d<2.1f || d>player.MaxRopeRange-.2f || (!opening && d>10.5f)) continue;
                if (!opening && Vector3.Angle(to,player.AimDirection)>112f) continue;
                float score=d - Vector3.Dot(movement,Flat(to).normalized)*2.7f;
                if (enemy.Phase is MachinePhase.Mending or MachinePhase.Warning) score-=1.3f;
                if (score>=best || Physics.Raycast(player.RopeOrigin,to/d,out var hit,d,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                    !hit.collider.transform.IsChildOf(enemy.transform)) continue;
                best=score;
                choice=enemy;
            }
            if (!choice) return false;
            var look=choice.Anchor-player.RopeOrigin;
            if (Vector3.Angle(look,player.AimDirection)>profile.Turn)
            {
                var turn = Vector3.RotateTowards(player.AimDirection, look.normalized, profile.Turn*Mathf.Deg2Rad,0);
                player.AimAt(player.RopeOrigin+turn*8f);
                return true;
            }
            acrobatic=true;
            springSent=false;
            player.AimAt(choice.Anchor);
            ropeFor=1.46f;
            nextRope=opening ? 2.55f : 4.6f;
            return true;
        }
    }
}
#endif
