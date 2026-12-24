using ShotgunNeko.Contracts;
using UnityEngine;

namespace ShotgunNeko.Night
{
    public sealed partial class AlleyPlayer
    {
        public const float BeatFrom = .42f, BeatUntil = .87f;
        public const int StampGoal = 3;
        public const float FireworkRadius = 3.4f;
        public const int FireworkDamage = 4;
        public int LastFireworkHits { get; private set; }

        void LaunchFirework()
        {
            if (LastVolleyTargets==0 || !targets.TryGetRopeTarget(struckIds[0], out var impact)) return;
            LastFireworkHits = targets.BurstFireworks(
                new System.ReadOnlySpan<int>(struckIds,0,LastVolleyTargets),FireworkRadius,FireworkDamage);
            Sparks?.Firework(impact.Anchor,FireworkRadius);
        }
        public const float RippleRadius = 3.6f, RippleDuration = 1.05f;
        bool cloudSpent, beatTried;

        public int FishStamps { get; private set; }
        public bool CloudAvailable => !cloudSpent && GetUpgradeLevel(UpgradeKind.CloudStep) != 0;
        public bool CanBeatReload => !beatTried && ShowingReload && GetUpgradeLevel(UpgradeKind.BeatReload) != 0;
        public bool BeatReady => CanBeatReload && ReloadProgress >= BeatFrom && ReloadProgress <= BeatUntil;

        bool TryStepOnCloud()
        {
            // Read a fresh press only. Coyote time, the launch itself and queued
            // kick springs take priority. Holding Space never spends both jumps.
            if (!jumpEdge || Grounded || jumpWindup > 0 || Roped || Kicking ||
                (groundGrace > 0 && velocity.y <= 0) || !CloudAvailable) return false;
            cloudSpent = true;
            jumpBuffer = groundGrace = jumpWindup = 0;
            Vector3 aim = new(moveInput.x, 0, moveInput.y);
            Vector3 planar = new(velocity.x, 0, velocity.z);
            if (aim.sqrMagnitude > .04f)
            {
                Vector3 wish = Quaternion.Euler(0, yaw, 0) * aim.normalized * runSpeed;
                planar = Vector3.Lerp(planar, wish, .78f);
            }
            velocity = planar + Vector3.up * Mathf.Max(jumpSpeed * .92f, velocity.y);
            cat.TakeOff();
            Sparks?.Dust(Position, 1);
            Sparks?.Ripple(Position, 1.18f);
            Sound?.Play(NightCue.RopeRelease, .35f, 40);
            Feedback?.Invoke("CloudStep");
            return true;
        }

        void StrikeRipple(Vector3 at)
        {
            if (GetUpgradeLevel(UpgradeKind.KickRipple) == 0) return;
            // The common blast test rejects walls, bosses and stale targets.
            targets?.StaggerMachines(at, RippleRadius, RippleDuration);
            Sparks?.Ripple(at, RippleRadius);
            Feedback?.Invoke("KickRipple");
        }

        Collider fishWall;
        Vector3 fishCenter, fishContact;

        internal void SetSignAnchor(Collider wall, Vector3 center, Vector3 contact)
        {
            fishWall=wall;
            fishCenter=center;
            fishContact=contact;
        }

        // A sign projects out of the facade. A cast through its face should grab
        // the mounting point even if the camera ray continues past the corner.
        // Preserve actual foreground hits, ordinary visibility and rope reach.
        RaycastHit SignCast(Ray sight,RaycastHit direct)
        {
            if (!fishWall || GoldenShellReady || Roped || Kicking) return direct;
            Vector3 toFish=fishCenter-sight.origin;
            float along=Vector3.Dot(sight.direction,toFish);
            if (along<=0 || (toFish-along*sight.direction).sqrMagnitude>.79f*.79f) return direct;
            if (direct.collider && direct.distance<along-.08f && direct.collider!=fishWall) return direct;
            Vector3 rope=fishContact-RopeOrigin;
            if (rope.sqrMagnitude>maxRopeRange*maxRopeRange || rope.sqrMagnitude<.1f) return direct;
            if (!FirstSurface(new Ray(RopeOrigin,rope),rope.magnitude+.05f,out var mount) ||
                mount.collider!=fishWall || (mount.point-fishContact).sqrMagnitude>.04f*.04f) return direct;
            return mount;
        }

        // A wall swing, a spring or even a well-timed jump can reach it.
        // Keep the sign for later if the previous golden round is still primed.
        internal bool TryCatchFish(Vector3 at)
        {
            if (!IsAlive || Grounded || Kicking || GoldenShellReady || InputSuspended ||
                flow.Current.Phase != RunPhase.Combat) return false;
            Vector3 origin=RopeOrigin;
            if ((at-origin).sqrMagnitude>1.45f*1.45f || !ClearTo(origin,at,0)) return false;
            AwardCombo(GoldenShellPoints,"황금 물고기");
            Sparks?.Burst(at,golden:true);
            Feedback?.Invoke("FishSign");
            return true;
        }

        void StampFish()
        {
            // Once per successful volley, irrespective of pellet and enemy count.
            if (GetUpgradeLevel(UpgradeKind.FishStamp) == 0 || !IsAlive ||
                flow.Current.Phase != RunPhase.Combat) return;
            FishStamps++;
            if (FishStamps >= StampGoal)
            {
                FishStamps = 0;
                if (Heal(1) > 0) Feedback?.Invoke("생선 도장 · 체력 +1");
            }
            Feedback?.Invoke("FishStamp");
        }

        void TryBeatReload()
        {
            // A missed attempt only spends this shell's bonus. The ordinary
            // insertion continues, including the normal double-clack rule.
            if (!CanBeatReload || Ammo >= Capacity) return;
            bool matched = BeatReady;
            beatTried = true;
            if (!matched) return;
            Ammo = Capacity;
            reloadLeft = 0f;
            reloadPending = false;
            Sound?.CancelReload();
            Sound?.Play(NightCue.Reload, .62f, 50);
            Sparks?.Burst(Position + Vector3.up * .45f);
            Feedback?.Invoke("ShellLoaded");
            Feedback?.Invoke("Reloaded");
            Feedback?.Invoke("BeatReload");
        }
    }
}
