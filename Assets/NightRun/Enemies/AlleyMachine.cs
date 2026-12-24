using System;
using UnityEngine;

namespace ShotgunNeko.Night
{
    public enum MachineKind { Patrol, Post, Sweeper, Vent, Mender, Signal, Mule, Reel, Beacon, Shutter, Compactor }
    public enum MachinePhase { Appearing, Tracking, Warning, Acting, Recovering, Retiring, Staggered, RoofWarning, RoofImpact, CutoffWarning, CutoffImpact, Mending }
    enum MachineAttackShape { Rush, Lane, Fan, Ring, Seals, DoublePulse }

    [Serializable]
    public struct MachineTuning
    {
        public MachineKind kind;
        public string displayName;
        public int health, damage;
        public float speed, hover, stride, sway, attackRange, warning, action, recovery, contactRadius;
    }

    /// <summary>Local movement and poses. The encounter owns IDs, HP, rewards and pooled lifetimes.</summary>
    public sealed partial class AlleyMachine : MonoBehaviour
    {
        internal const float FanBaseWidth = .20f;
        const float HitFlashSeconds = .12f, DamagePopupSeconds = .65f, DamageStackSeconds = .22f;
        const float FallGravity = 16f, GroundClearance = .01f, GroundHold = 1.20f;
        const float RoofWarningSeconds = .90f, RoofImpactSeconds = .24f, RoofStrikeRadius = 1.9f;
        internal const float CutoffWarningSeconds = .68f;
        float markedSeconds;
        internal bool ReadingMark => Phase is MachinePhase.CutoffWarning or MachinePhase.RoofWarning;
        internal float MarkProgress => ReadingMark ? Mathf.Clamp01(clock / markedSeconds) : 0f;
        internal Vector3 MarkPosition => strikeMark;
        internal float MarkRemaining => ReadingMark ? Mathf.Max(0,markedSeconds-clock) : 0f;
        internal float MarkRadius => Phase == MachinePhase.RoofWarning ? RoofStrikeRadius : CutoffStrikeRadius;
        const float CutoffStrikeRadius = 1.65f;
        [SerializeField] MachineTuning tuning;
        [SerializeField] Transform housing, jointA, jointB;
        [SerializeField] Vector3 anchorOffset;
        [SerializeField] BoxCollider hitBox;
        readonly RaycastHit[] sweepHits = new RaycastHit[12];
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        static MaterialPropertyBlock hitFlash;
        MeshRenderer[] bodyRenderers;
        Collider[] bodyColliders;
        bool[] colliderEnabledOnWake;
        Vector3 floorHome, launchPoint, attackDirection, startA, startB, strikeMark;
        MachineAttackShape attackShape;
        MachineAttackEffects attackEffects;
        Vector3 fallCenter, fallPivot;
        Quaternion fallStart, fallRest;
        float age, clock, beat, noise, delay, flinch, reach, width, diveHeight, fallFloor, fallSide;
        float staggerDuration, pursuitSpeed;
        int displayHealth, displayMaxHealth, popupDamage;
        float popupStarted;
        bool flashing;
        int attacksStarted;
        bool delivered, initialized, onGround, landsFlat;
        public MachinePhase Phase { get; private set; }
        public Vector3 Anchor
        {
            get
            {
                // The animated attachment point must remain aimable by a ray hitting the registered collider.
                Vector3 local = transform.InverseTransformPoint(housing.TransformPoint(anchorOffset)) - hitBox.center;
                Vector3 extents = hitBox.size * .5f;
                const float inset = .045f;
                local.x = Mathf.Clamp(local.x, -extents.x + inset, extents.x - inset);
                local.y = Mathf.Clamp(local.y, -extents.y + inset, extents.y - inset);
                local.z = Mathf.Clamp(local.z, -extents.z + inset, extents.z - inset);
                return transform.TransformPoint(hitBox.center + local);
            }
        }
        public bool IsBoss => tuning.kind == MachineKind.Compactor;
        public int MaxHealth => tuning.health;
        public string DisplayName => tuning.displayName;
        public MachineKind Kind => tuning.kind;
        public bool IsRetiring => Phase == MachinePhase.Retiring;
        internal bool RetirementLanded => IsRetiring && onGround;
        internal Vector3 RetirementImpact => new(transform.position.x, fallFloor, transform.position.z);
        internal float HealthFraction => displayMaxHealth > 0 ? (float)displayHealth / displayMaxHealth : 0f;
        internal Vector3 HealthBarPosition
        {
            get
            {
                Bounds bounds = hitBox.bounds;
                return new Vector3(bounds.center.x, bounds.max.y + .16f, bounds.center.z);
            }
        }
        internal Vector3 DamageOrigin { get; private set; }
        internal int PopupDamage => popupDamage;
        internal float PopupProgress => Mathf.Clamp01((Time.time - popupStarted) / DamagePopupSeconds);
        internal bool HasDamagePopup => popupDamage > 0 && PopupProgress < 1f;

        public void Configure(MachineTuning settings, Transform body, Transform a, Transform b, Vector3 anchor, BoxCollider box)
        {
            tuning = settings;
            housing = body;
            jointA = a;
            jointB = b;
            anchorOffset = anchor;
            hitBox = box;
        }

        public void Wake(Vector3 home, int seed, float chaseSpeed = 0f)
        {
            if (!initialized)
            {
                startA = jointA.localPosition;
                startB = jointB.localPosition;
                bodyRenderers = housing.GetComponentsInChildren<MeshRenderer>();
                bodyColliders = GetComponentsInChildren<Collider>(true);
                colliderEnabledOnWake = new bool[bodyColliders.Length];
                for (int i = 0; i < bodyColliders.Length; i++)
                    colliderEnabledOnWake[i] = bodyColliders[i].enabled || bodyColliders[i] == hitBox;
                initialized = true;
            }
            ClearHitFeedback();
            floorHome = home;
            Peeking=false;
            ResetSignature();
            ClearRepair();
            AssignApproach(null, Vector3.zero, Vector3.zero, true);
            pursuitSpeed = chaseSpeed;
            noise = ((uint)seed % 997) * (Mathf.PI * 2f / 997f);
            beat = noise;
            age = clock = flinch = 0;
            delay = .35f + Mathf.Abs(Mathf.Sin(noise)) * .65f;
            Phase = MachinePhase.Appearing;
            attacksStarted = 0;
            attackEffects?.Hide();
            delivered = onGround = false;
            gameObject.SetActive(true);
            transform.SetPositionAndRotation(home + Vector3.up * tuning.hover, Quaternion.identity);
            for (int i = 0; i < bodyColliders.Length; i++) bodyColliders[i].enabled = colliderEnabledOnWake[i];
            ApplyPose();
        }

        public void TickMotion(float dt, Vector3 playerPosition, Action<int> hurtPlayer, bool practice = false)
        {
            if (!initialized || IsRetiring || dt <= 0f) return;
            // Bounded substeps keep contact and pose transitions stable on slow WebGL frames.
            float remaining = Mathf.Min(dt, .25f);
            while (remaining > .00001f && !IsRetiring)
            {
                float step = Mathf.Min(remaining, .05f);
                remaining -= step;
                Step(step, playerPosition, hurtPlayer, practice);
            }
            ApplyPose();
            RenderAttack();
        }

        void Step(float dt, Vector3 player, Action<int> hurtPlayer, bool practice)
        {
            age += dt;
            clock += dt;
            beat += dt * tuning.stride;
            flinch = Mathf.Max(0, flinch - dt * 4.5f);
            if (Peeking) TrackRoofFlight(dt);
            Vector3 flat = player - transform.position;
            flat.y = 0;
            float distance = flat.magnitude;
            Vector3 forward = distance > .01f ? flat / distance : transform.forward;
            switch (Phase)
            {
                case MachinePhase.Appearing:
                    if (clock >= .35f) Enter(MachinePhase.Tracking);
                    break;
                case MachinePhase.Tracking:
                    if (practice) break;
                    Track(dt, player, forward, distance);
                    if (attackWindow && clock >= delay && distance <= ApproachRadius &&
                        Mathf.Abs(player.y - floorHome.y) < AttackHeight && HasSight(player))
                    {
                        if (Signature) StartPressure(player, forward);
                        else StartAttack(player, ReadAdvance(player, forward));
                    }
                    break;
                case MachinePhase.Warning:
                    Face(attackDirection, dt);
                    if (clock >= attackTell) Enter(MachinePhase.Acting);
                    break;
                case MachinePhase.Acting:
                    Act(dt, player, hurtPlayer);
                    break;
                case MachinePhase.Recovering:
                    if (clock >= recoveryTime)
                    {
                        delay = .45f + .35f * Mathf.Abs(Mathf.Sin(beat));
                        Enter(MachinePhase.Tracking);
                    }
                    break;
                case MachinePhase.Staggered:
                    if (clock >= staggerDuration)
                    {
                        delay = .45f;
                        Enter(MachinePhase.Tracking);
                    }
                    break;
                case MachinePhase.Mending:
                    if (!serviceTarget || serviceTarget.IsRetiring) StopRepair();
                    else
                    {
                        Vector3 toward = serviceTarget.Anchor - transform.position;
                        toward.y=0;
                        Face(toward, dt);
                    }
                    break;
                case MachinePhase.RoofWarning:
                    if (clock >= markedSeconds) ResolveMarkedStrike(MachinePhase.RoofImpact, RoofStrikeRadius, player, hurtPlayer);
                    break;
                case MachinePhase.CutoffWarning:
                    if (clock >= markedSeconds) ResolveMarkedStrike(MachinePhase.CutoffImpact, CutoffStrikeRadius, player, hurtPlayer);
                    break;
                case MachinePhase.RoofImpact:
                case MachinePhase.CutoffImpact:
                    if (clock >= RoofImpactSeconds) Enter(MachinePhase.Recovering);
                    break;
            }
        }

        void ResolveMarkedStrike(MachinePhase impact, float radius, Vector3 player, Action<int> hurtPlayer)
        {
            Enter(impact);
            Vector3 offset = player - strikeMark;
            if (offset.y >= -.15f && offset.y <= .8f && offset.x * offset.x + offset.z * offset.z <= radius * radius)
                hurtPlayer?.Invoke(1);
        }

        internal void StartRoofStrike(Vector3 point) => StartMarkedStrike(point, MachinePhase.RoofWarning, RoofWarningSeconds);
        internal void StartCutoffStrike(Vector3 point, float seconds = CutoffWarningSeconds) =>
            StartMarkedStrike(point, MachinePhase.CutoffWarning, seconds);

        void StartMarkedStrike(Vector3 point, MachinePhase warning, float seconds)
        {
            strikeMark = point;
            markedSeconds = seconds;
            Enter(warning);
            RenderAttack();
        }

        // Ground patterns allow a jump over them. The two flyers can engage above street level.
        float AttackHeight => tuning.kind switch
        {
            MachineKind.Post => 2.1f, MachineKind.Patrol => 1.5f, MachineKind.Signal => 1.25f,
            MachineKind.Beacon => 1.15f, MachineKind.Vent => 1.4f, MachineKind.Compactor => 1.2f, _ => .8f
        };

        void StartAttack(Vector3 player, Vector3 forward)
        {
            attackDirection = forward;
            launchPoint = transform.position;
            diveHeight = Mathf.Min(launchPoint.y, Mathf.Max(floorHome.y, player.y) + .1f);
            (attackShape, reach, width) = tuning.kind switch
            {
                MachineKind.Patrol => (MachineAttackShape.Rush, tuning.attackRange, .57f),
                MachineKind.Post => (MachineAttackShape.Rush, tuning.attackRange * 1.26f, .52f),
                MachineKind.Sweeper => (MachineAttackShape.Fan, tuning.attackRange * 1.08f, .85f),
                MachineKind.Vent => (MachineAttackShape.Fan, tuning.attackRange * 1.1f, .61f),
                MachineKind.Mender => (MachineAttackShape.Lane, tuning.attackRange * 1.08f, .53f),
                MachineKind.Signal => (MachineAttackShape.Lane, tuning.attackRange * 1.47f, .29f),
                MachineKind.Mule => (MachineAttackShape.Rush, tuning.attackRange * 1.31f, .73f),
                MachineKind.Reel => (MachineAttackShape.Lane, tuning.attackRange * 1.19f, .37f),
                MachineKind.Beacon => (MachineAttackShape.Ring, tuning.attackRange * 1.12f, .25f),
                MachineKind.Shutter => (MachineAttackShape.Fan, tuning.attackRange * 1.08f, .49f),
                MachineKind.Compactor when attacksStarted % 2 == 0 => (MachineAttackShape.Ring, tuning.attackRange * 1.06f, .37f),
                _ => (MachineAttackShape.Rush, tuning.attackRange * 1.25f, .90f)
            };
            attacksStarted++;
            delivered = false;
            Enter(MachinePhase.Warning);
        }

        const float PulseStarts = .12f, PulseTravel = .82f;

        // Estimate contact at this position using the same wave front as the
        // damage check. As the cat moves the UI reevaluates when to suggest a jump.
        internal float PulseArrival(Vector3 at)
        {
            if (!Signature || BossMove is not (CompactorMove.Pulse or CompactorMove.DoublePulse) ||
                Phase is not (MachinePhase.Warning or MachinePhase.Acting) || delivered)
                return float.PositiveInfinity;
            var d = at - launchPoint;
            d.y = 0;
            float gap = d.magnitude;
            if (gap > reach || !HasSight(at)) return float.PositiveInfinity;
            if (BossMove==CompactorMove.DoublePulse) return GateArrival(at,gap);
            float fraction = Mathf.Max(0, gap - width) / Mathf.Max(.01f,reach);
            float contact = attackTime * (PulseStarts + fraction * PulseTravel);
            return Phase == MachinePhase.Warning ? attackTell - clock + contact : contact - clock;
        }

        float FrontAt(float progress)
        {
            return attackShape switch
            {
                MachineAttackShape.DoublePulse => progress*attackTime,
                MachineAttackShape.Rush when tuning.kind == MachineKind.Mule => Mathf.SmoothStep(0, reach, progress),
                MachineAttackShape.Rush => reach * Mathf.Sin(progress * Mathf.PI * .5f),
                MachineAttackShape.Ring => reach * Mathf.Clamp01((progress - PulseStarts) / PulseTravel),
                MachineAttackShape.Fan when tuning.kind == MachineKind.Vent => reach * Mathf.Clamp01((progress - .10f) / .74f),
                MachineAttackShape.Lane when tuning.kind == MachineKind.Reel => reach * Mathf.Sin(progress * Mathf.PI),
                _ => reach
            };
        }

        void Act(float dt, Vector3 player, Action<int> hurtPlayer)
        {
            float progress = Mathf.Clamp01(clock / attackTime);
            float front = FrontAt(progress);
            float previousFront = FrontAt(Mathf.Clamp01((clock - dt) / attackTime));
            Vector3 last = transform.position;
            if (attackShape == MachineAttackShape.Rush)
            {
                Vector3 next = launchPoint + attackDirection * front;
                if (tuning.hover > 0)
                    next.y = Mathf.Lerp(launchPoint.y, diveHeight, Mathf.Sin(progress * Mathf.PI));
                StepPosition(next);
            }

            if (!delivered && InsideAttack(player, last, progress, front, previousFront) && HasSight(player))
            {
                delivered = true;
                hurtPlayer?.Invoke(tuning.damage);
            }
            if (progress >= 1f) Enter(MachinePhase.Recovering);
        }

        bool InsideAttack(Vector3 player, Vector3 previous, float progress, float front, float previousFront)
        {
            if (attackShape == MachineAttackShape.DoublePulse) return DoublePulseHits(player,previousFront,front);
            if (attackShape == MachineAttackShape.Seals) return InsideSeal(player, progress);
            if (attackShape == MachineAttackShape.Rush)
            {
                Vector3 travel = transform.position - previous;
                Vector3 offset = player + Vector3.up * .36f - (previous + Vector3.up * .30f);
                float along = Mathf.Clamp01(Vector3.Dot(offset, travel) / Mathf.Max(travel.sqrMagnitude, .00001f));
                Vector3 nearest = offset - travel * along;
                return Mathf.Abs(nearest.y) <= .64f && nearest.x * nearest.x + nearest.z * nearest.z <= width * width;
            }

            if (Mathf.Abs(player.y - floorHome.y) >= AttackHeight) return false;
            Vector3 flat = player - launchPoint;
            flat.y = 0f;
            if (attackShape == MachineAttackShape.Ring)
            {
                if (Signature && player.y - floorHome.y > .54f) return false;
                float distance = flat.magnitude;
                return progress >= PulseStarts && distance <= reach && distance >= previousFront - width && distance <= front + width;
            }

            float alongAttack = Vector3.Dot(flat, attackDirection);
            float across = Vector3.Cross(attackDirection, flat).y;
            if (alongAttack < 0f || alongAttack > front) return false;
            if (attackShape == MachineAttackShape.Fan)
            {
                float halfWidth = FanBaseWidth + alongAttack * width;
                if (Mathf.Abs(across) > halfWidth) return false;
                return tuning.kind switch
                {
                    MachineKind.Sweeper => progress >= .20f && progress <= .78f && Mathf.Abs(across / halfWidth - (2f * progress - 1f)) <= .48f,
                    MachineKind.Vent => progress >= .12f && progress <= .90f && alongAttack >= previousFront - .42f,
                    _ => progress >= .30f && progress <= .56f
                };
            }

            bool striking = tuning.kind == MachineKind.Reel ? progress >= .18f && progress <= .65f : progress >= .24f && progress <= .64f;
            return striking && Mathf.Abs(across) <= width;
        }

        void Track(float dt, Vector3 player, Vector3 forward, float distance)
        {
            float wave = Mathf.Sin(beat + noise);
            Vector3 tangent = new Vector3(forward.z, 0, -forward.x);
            float advance = distance > tuning.contactRadius * .68f ? 1 : -.22f;
            float strafe = tuning.sway * wave;
            float preferRange = Mathf.Clamp01((distance / tuning.attackRange - .72f) * 2.5f);
            switch (tuning.kind)
            {
                case MachineKind.Post: strafe += .42f; break;
                case MachineKind.Sweeper: strafe = .88f * Mathf.Sign(Mathf.Cos(noise)); break;
                case MachineKind.Vent: advance *= .28f + .72f * preferRange; strafe *= 1.5f; break;
                case MachineKind.Mender: advance *= .55f + .45f * Mathf.Abs(wave); break;
                case MachineKind.Signal: advance = (wave > -.15f ? 1f : .12f) * preferRange; break;
                case MachineKind.Mule: strafe *= .35f; break;
                case MachineKind.Reel: advance *= .15f + .85f * Mathf.Pow(Mathf.Abs(wave), 3f); break;
                case MachineKind.Beacon: advance = (distance < tuning.attackRange * .55f ? -.34f : preferRange); strafe += .28f; break;
                case MachineKind.Shutter: advance *= wave > .1f ? .97f : .14f; break;
                case MachineKind.Compactor: advance *= .70f + .3f * Mathf.Abs(wave); break;
            }
            Vector3 heading = Vector3.ClampMagnitude(advance * forward + tangent * strafe, 1f);
            if (tuning.kind == MachineKind.Patrol) heading.Normalize();
            float speed = tuning.speed;
            if (pursuitSpeed > 0f && (distance > ApproachRadius || corner.HasValue))
            {
                // Close the gap at the shared pursuit speed, then switch to this machine's attack approach.
                heading = (forward + tangent * Mathf.Clamp(strafe, -.22f, .22f)).normalized;
                speed = pursuitSpeed;
            }
            heading = FormationMove(heading, tangent, distance);
            Vector3 next = transform.position + heading * (speed * dt);
            float hover = tuning.hover + (tuning.kind == MachineKind.Post ? wave * .20f : 0f);
            next.y = Mathf.MoveTowards(next.y, floorHome.y + hover, dt * 2.8f);
            StepPosition(next);
            Face(corner.HasValue && heading.sqrMagnitude > .1f ? heading.normalized : forward, dt);
        }

        void StepPosition(Vector3 next)
        {
            Vector3 move = next - transform.position;
            Vector3 planar = new Vector3(move.x, 0, move.z);
            float length = planar.magnitude;
            if (length > .0001f)
            {
                float radius = Mathf.Clamp(Mathf.Min(hitBox.size.x, hitBox.size.z) * .28f, .12f, .55f);
                Vector3 origin = transform.position + Vector3.up * Mathf.Max(hitBox.center.y, radius + .1f);
                int count = Physics.SphereCastNonAlloc(origin, radius, planar / length, sweepHits, length + .035f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                float clear = length;
                Vector3 normal = Vector3.zero;
                for (int i = 0; i < count; i++)
                {
                    RaycastHit hit = sweepHits[i];
                    if (hit.collider == hitBox || hit.collider is CharacterController || hit.normal.y > .65f) continue;
                    // A sweep starting inside a second machine reports the inverse
                    // motion as its normal. Allow escape only when separation grows.
                    if (hit.distance <= .001f && hit.collider.GetComponentInParent<AlleyMachine>() is { } other)
                    {
                        Vector3 away = transform.position - other.transform.position;
                        if (Vector3.Dot(away, planar) >= -.00001f) continue;
                    }
                    if (hit.distance < clear + .035f)
                    {
                        clear = Mathf.Max(0, hit.distance - .035f);
                        normal = hit.normal;
                    }
                }
                if (clear < length)
                {
                    Vector3 remainder = planar * (1 - clear / length);
                    Vector3 slide = Vector3.ProjectOnPlane(remainder, normal);
                    next.x = transform.position.x + planar.x * clear / length + slide.x;
                    next.z = transform.position.z + planar.z * clear / length + slide.z;
                }
            }
            transform.position = next;
        }

        bool HasSight(Vector3 player)
        {
            Vector3 offset = player + Vector3.up * .45f - Anchor;
            float distance = offset.magnitude;
            if (distance < .1f) return true;
            int n = Physics.RaycastNonAlloc(Anchor, offset / distance, sweepHits, Mathf.Max(0f, distance - .38f),
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var obstacle = sweepHits[i].collider;
                if (obstacle == hitBox || obstacle is CharacterController) continue;
                if (Signature && obstacle.GetComponentInParent<AlleyMachine>()) continue;
                return false;
            }
            return true;
        }

        internal void PrepareAttackEffects() => attackEffects ??= new MachineAttackEffects(transform, tuning.kind);

        void RenderAttack()
        {
            if (Phase == MachinePhase.Mending && serviceTarget)
            {
                attackEffects.DrawRepair(Anchor,serviceTarget.Anchor,Mathf.Clamp01(clock / RepairSeconds));
                return;
            }
            if (Phase is MachinePhase.RoofWarning or MachinePhase.RoofImpact or MachinePhase.CutoffWarning or MachinePhase.CutoffImpact)
            {
                PrepareAttackEffects();
                bool roof = Phase is MachinePhase.RoofWarning or MachinePhase.RoofImpact;
                bool markedWarning = Phase is MachinePhase.RoofWarning or MachinePhase.CutoffWarning;
                float radius = roof ? RoofStrikeRadius : CutoffStrikeRadius;
                float duration = markedWarning ? markedSeconds : RoofImpactSeconds;
                float markedProgress = Mathf.Clamp01(clock / duration);
                pressureArea ??= new CompactorArea(transform, 1);
                pressureArea.Begin(CompactorMove.Seals, markedProgress, markedWarning, false, 0);
                pressureArea.Show(0, strikeMark + Vector3.up * .061f, Vector3.forward, radius, radius);
                pressureArea.End();
                attackEffects.Draw(MachineAttackShape.Ring, strikeMark + Vector3.up * .07f, Anchor, transform.forward,
                    radius, 0f, radius * markedProgress, markedProgress, markedWarning);
                return;
            }
            if (Phase != MachinePhase.Warning && Phase != MachinePhase.Acting)
            {
                attackEffects?.Hide();
                pressureArea?.Hide();
                return;
            }

            PrepareAttackEffects();
            bool warning = Phase == MachinePhase.Warning;
            float progress = Mathf.Clamp01(clock / (warning ? attackTell : attackTime));
            float front = FrontAt(progress);
            if (!warning && attackShape == MachineAttackShape.Rush)
                front = Mathf.Clamp(Vector3.Dot(transform.position - launchPoint, attackDirection), 0f, reach);
            Vector3 floor = new Vector3(launchPoint.x, floorHome.y + .065f, launchPoint.z);
            if (Signature)
            {
                DrawPressure(floor, front, progress, warning);
                if (attackShape is MachineAttackShape.Seals or MachineAttackShape.DoublePulse) { attackEffects.Hide(); return; }
            }
            else if (Kind is MachineKind.Patrol or MachineKind.Post or MachineKind.Mule or MachineKind.Signal or MachineKind.Reel)
            {
                pressureArea ??= new CompactorArea(transform,1);
                pressureArea.Begin(CompactorMove.Rush,progress,warning,false,front/Mathf.Max(.01f,reach));
                pressureArea.Show(0,floor+attackDirection*(reach*.5f),attackDirection,width,reach*.5f);
                pressureArea.End();
            }
            attackEffects.Draw(attackShape, floor, Anchor, attackDirection, reach, width, front, progress, warning);
        }

        void Face(Vector3 forward, float dt)
        {
            if (forward.sqrMagnitude > .001f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(forward), dt * 210f);
        }

        void Enter(MachinePhase phase) { Phase = phase; clock = 0; }

        public void React(bool executing)
        {
            if (!IsRetiring) flinch = executing ? 1.55f : 1f;
        }

        internal void BeginHealthDisplay(int health)
        {
            displayHealth = displayMaxHealth = health;
        }

        internal void ShowDamage(int damage, int remainingHealth)
        {
            if (damage <= 0) return;
            displayHealth = remainingHealth;
            float now = Time.time;
            popupDamage = popupDamage > 0 && now - popupStarted <= DamageStackSeconds ? popupDamage + damage : damage;
            popupStarted = now;
            DamageOrigin = Anchor;
            if (flashing) return;
            if (hitFlash == null)
            {
                hitFlash = new MaterialPropertyBlock();
                hitFlash.SetColor(BaseColor, new Color(1f, .10f, .08f));
                hitFlash.SetColor(EmissionColor, new Color(.85f, .045f, .02f));
            }
            SetHitFlash(true);
        }

        void ClearHitFeedback()
        {
            popupDamage = 0;
            if (flashing) SetHitFlash(false);
        }

        void SetHitFlash(bool visible)
        {
            flashing = visible;
            foreach (var renderer in bodyRenderers)
                if (renderer) renderer.SetPropertyBlock(visible ? hitFlash : null);
        }

        internal void Stagger(float duration)
        {
            if (!initialized || IsRetiring || IsBoss) return;
            if(Peeking)
            {
                dropFrom=transform.position.y;
                duration=Mathf.Max(.60f,duration);
            }
            staggerDuration = Phase == MachinePhase.Staggered ? Mathf.Max(staggerDuration - clock, duration) : duration;
            Enter(MachinePhase.Staggered);
            pressureArea?.Hide();
            attackEffects?.Hide();
            ApplyPose();
        }

        public void Retire()
        {
            pressureArea?.Hide();
            if (IsRetiring) return;
            Peeking=false;
            armor?.Pose(BossMove, MachinePhase.Retiring, 0, 0, 0, false);
            foreach (var bodyCollider in bodyColliders) bodyCollider.enabled = false;
            fallCenter = hitBox.transform.TransformPoint(hitBox.center);
            fallStart = transform.rotation;
            fallPivot = Quaternion.Inverse(fallStart) * (fallCenter - transform.position);
            fallSide = Mathf.Cos(noise) < 0 ? -1f : 1f;
            Vector3 dimensions = hitBox.size;
            bool lowProfile = dimensions.y < Mathf.Min(dimensions.x, dimensions.z) * .75f;
            landsFlat = tuning.hover > 0f && lowProfile;
            fallRest = fallStart * (landsFlat
                ? Quaternion.Euler(7f, fallSide * 13f, fallSide * 6f)
                : Quaternion.Euler(fallSide * (lowProfile ? 176f : 90f), fallSide * 8f, 0f));
            fallFloor = FindRetirementFloor();
            onGround = false;
            Enter(MachinePhase.Retiring);
            attackEffects?.Hide();
        }

        float FindRetirementFloor()
        {
            Vector3 origin = transform.position + Vector3.up * .18f;
            float nearest = Mathf.Max(12f, origin.y - floorHome.y + 2f);
            float height = floorHome.y;
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, sweepHits, nearest,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = sweepHits[i];
                if (hit.normal.y < .65f || hit.collider is CharacterController || hit.distance >= nearest) continue;
                nearest = hit.distance;
                height = hit.point.y;
            }
            return height;
        }

        void OnDestroy()
        {
            pressureArea?.Dispose();
            armor?.Dispose();
            attackEffects?.Dispose();
        }
        void OnDisable() => ClearHitFeedback();

        void Update()
        {
            if (flashing && Time.time - popupStarted >= HitFlashSeconds) SetHitFlash(false);
            if (!initialized || !IsRetiring) return;
            clock += Time.deltaTime;
            if (onGround)
            {
                if (clock >= GroundHold) gameObject.SetActive(false);
                return;
            }

            float turn = Mathf.Clamp01(clock / (IsBoss ? .48f : .35f));
            Quaternion rotation = Quaternion.Slerp(fallStart, fallRest, Mathf.SmoothStep(0f, 1f, turn));
            if (landsFlat)
            {
                float bank = Mathf.Sin(turn * Mathf.PI) * 42f * fallSide;
                rotation *= Quaternion.AngleAxis(bank, Vector3.forward);
            }
            Vector3 center = fallCenter - Vector3.up * (.5f * FallGravity * clock * clock);
            transform.SetPositionAndRotation(center - rotation * fallPivot, rotation);
            float lowest = bodyRenderers.Length > 0 ? float.PositiveInfinity : transform.position.y;
            foreach (var bodyRenderer in bodyRenderers) lowest = Mathf.Min(lowest, bodyRenderer.bounds.min.y);
            float lift = fallFloor + GroundClearance - lowest;
            if (lift < 0f) return;
            transform.position += Vector3.up * lift;
            if (turn >= 1f)
            {
                onGround = true;
                clock = 0f;
            }
        }

        void ApplyPose()
        {
            float wind = Phase switch
            {
                MachinePhase.Warning => Mathf.SmoothStep(0, 1, clock / attackTell),
                MachinePhase.RoofWarning => Mathf.SmoothStep(0, 1, clock / RoofWarningSeconds),
                MachinePhase.CutoffWarning => Mathf.SmoothStep(0, 1, MarkProgress),
                _ => 0f
            };
            float progress = Phase == MachinePhase.Acting ? Mathf.Clamp01(clock / attackTime) : 0f;
            float strike = Mathf.Sin(progress * Mathf.PI);
            float snap = Mathf.Clamp01(strike * 2.6f);
            float slide = Phase == MachinePhase.Recovering ? 1f - Mathf.Clamp01(clock / recoveryTime) : 0;
            float bounce = tuning.hover > 0 ? .065f * Mathf.Sin(beat) : .012f * Mathf.Abs(Mathf.Sin(beat));
            Vector3 body = new Vector3(-wind * 13 + strike * 18 + flinch * 16, 0, Mathf.Sin(beat * .75f) * (tuning.hover > 0 ? 3.5f : 1.4f));
            if (Phase == MachinePhase.Staggered)
                body.z += 63f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(staggerDuration * .58f, staggerDuration, clock)));
            Vector3 a = Vector3.zero, b = Vector3.zero, offsetA = Vector3.zero, offsetB = Vector3.zero;
            float spin = (age * (180 + tuning.stride * 44) + noise * 48) % 360f;
            float spread = Mathf.Sin(beat) * 4 + wind * 36 - strike * 14;
            switch (tuning.kind)
            {
                case MachineKind.Patrol: a.y = spin + strike * 120; b.y = -a.y; body.x += strike * 16; break;
                case MachineKind.Post: a.z = spread - snap * 26; b.z = -a.z; body.x += strike * 38 - wind * 21; body.z += Mathf.Sin(progress * 6.28f) * 22; break;
                case MachineKind.Sweeper:
                    a.y = spin + strike * 140; b.y = -a.y; offsetA.x = -(wind + strike) * .22f; offsetB.x = -offsetA.x;
                    body.y += strike * (progress - .5f) * 105; break;
                case MachineKind.Vent: a.z = spin + strike * 170; b.x = wind * -42 + snap * 49; body.x = -wind * 13 - strike * 14; break;
                case MachineKind.Mender:
                    a.z = 8 + spread; b.z = -8 - spread; a.x = b.x = -wind * 34 + snap * 52;
                    if (Phase==MachinePhase.Mending)
                    {
                        a.x=b.x=-64f + 12f*Mathf.Sin(clock*18f);
                        a.z=27f; b.z=-27f;
                        bounce+=.17f*Mathf.Sin(Mathf.PI*Mathf.Clamp01(clock/RepairSeconds));
                    }
                    break;
                case MachineKind.Signal: a.y = (1f - Mathf.Max(wind, snap)) * Mathf.Sin(beat * .5f) * 24; b.z = wind * 78 + snap * 96; break;
                case MachineKind.Mule: a.x = -wind * 51 + strike * 36; b.x = spin + progress * 300; body.x += strike * 14; break;
                case MachineKind.Reel: a.x = spin + progress * 440; b.z = Mathf.Sin(beat) * 14 + wind * 72 - snap * 112; break;
                case MachineKind.Beacon: a.y = spin + progress * 280; b.z = spread * 1.5f + snap * 84; bounce += strike * .18f; break;
                case MachineKind.Shutter: a.x = -wind * 82 + snap * 58; b.x = spin; body.x += strike * 17; break;
                case MachineKind.Compactor:
                    offsetA.y = wind * .34f - snap * (attackShape == MachineAttackShape.Ring ? .26f : .10f);
                    a.y = wind * 12; b.x = spin + progress * 180;
                    if (Signature)
                    {
                        bool rush = BossMove == CompactorMove.Rush;
                        // Stay planted for a stamp, tuck into a charge, and expose
                        // the core on the front when the machine vents.
                        float slam = Mathf.Sin(Mathf.Min(progress * 4f, 1f) * Mathf.PI);
                        body.x = flinch * 8f - wind * (rush ? 10f : 4f) + (rush ? snap * 12f : slam * 6f);
                        offsetA.y = wind * .246f - (rush ? snap : slam) * .125f + slide * .12f;
                        armor?.Pose(BossMove, Phase, wind, progress, Opening, SecondPhase);
                    }
                    else body.x += snap * 16;
                    break;
            }
            float appear = Phase == MachinePhase.Appearing ? Mathf.Clamp01(clock / .35f) : 1;
            body.x += slide * 5;
            housing.localPosition = Vector3.up * (bounce + (1 - appear) * .24f);
            housing.localRotation = Quaternion.Euler(body);
            float size = Mathf.Lerp(.47f, 1f, Mathf.SmoothStep(0, 1, appear));
            housing.localScale = Vector3.one * size;
            jointA.localPosition = startA + offsetA;
            jointB.localPosition = startB + offsetB;
            jointA.localRotation = Quaternion.Euler(a);
            jointB.localRotation = Quaternion.Euler(b);
        }
    }
}
