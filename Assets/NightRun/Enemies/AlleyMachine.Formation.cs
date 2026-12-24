using UnityEngine;

namespace ShotgunNeko.Night
{
    public sealed partial class AlleyMachine
    {
        Vector3? corner;
        Vector3 spacing, targetVelocity;
        bool attackWindow = true;

        internal void AssignApproach(Vector3? waypoint, Vector3 separation, Vector3 observedVelocity, bool canAttack)
        {
            corner = waypoint;
            spacing = Vector3.ClampMagnitude(separation, 1.7f);
            targetVelocity = Vector3.ClampMagnitude(observedVelocity, 7.25f);
            attackWindow = canAttack;
        }

        // A courier or carrier chooses a lane ahead of a moving cat. Only the wind-up
        // uses this observation. The warned direction never tracks a later dodge.
        Vector3 ReadAdvance(Vector3 player, Vector3 straight)
        {
            float lookAhead = Kind switch
            {
                MachineKind.Post => .145f,
                MachineKind.Mule => .255f,
                MachineKind.Signal => .225f,
                MachineKind.Reel => .125f,
                MachineKind.Compactor => .17f,
                _ => 0f
            };
            if (lookAhead == 0f || targetVelocity.sqrMagnitude < 3f) return straight;
            Vector3 next = player + targetVelocity * lookAhead;
            Vector3 delta = next - transform.position;
            delta.y = 0f;
            if (delta.sqrMagnitude < .25f || !HasSight(next)) return straight;
            return Vector3.RotateTowards(straight, delta.normalized, .38f, 0f);
        }

        Vector3 FormationMove(Vector3 heading, Vector3 tangent, float distance)
        {
            if (corner.HasValue)
            {
                Vector3 turn = corner.Value - transform.position;
                turn.y = 0f;
                if (turn.sqrMagnitude > .15f) heading = turn.normalized;
            }
            else if (distance > tuning.attackRange && distance < tuning.attackRange + 5f)
            {
                float side = Mathf.Sign(Mathf.Cos(noise * 2.7f));
                float offset = Kind switch
                {
                    MachineKind.Sweeper => .34f,
                    MachineKind.Post => .25f,
                    MachineKind.Mender => -.29f,
                    MachineKind.Shutter => -.22f,
                    _ => 0f
                };
                // The lane choice replaces the idle sway. Combining both used to
                // slow a lone courier's closing speed below its pursuit contract.
                if (offset != 0f)
                {
                    Vector3 forward = heading - tangent * Vector3.Dot(tangent, heading);
                    heading = (forward.normalized + tangent * (side * Mathf.Clamp(offset, -.25f, .25f))).normalized;
                }
            }
            return Vector3.ClampMagnitude(heading + spacing, 1f);
        }
    }
}
