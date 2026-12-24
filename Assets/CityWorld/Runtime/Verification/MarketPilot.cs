#if UNITY_EDITOR || NEKO_WEB_REHEARSAL
using System;
using System.Collections.Generic;
using System.Linq;
using ShotgunNeko.Contracts;
using ShotgunNeko.Night;
using UnityEngine;

namespace ShotgunNeko.World.Verification
{
    // The same input driver is exercised by editor balance trials and the
    // opt-in WebGL rehearsal. The distribution build contains neither driver.
    public readonly struct PilotProfile
    {
        public readonly string Name;
        public readonly float Reaction, AimError, Range, Turn;
        public readonly bool Dodge, Rope;
        public PilotProfile(string name, float reaction, float aimError, float range, bool dodge, bool rope, float turn=180f) =>
            (Name, Reaction, AimError, Range, Dodge, Rope, Turn) = (name, reaction, aimError, range, dodge, rope, turn);
    }

    public sealed partial class MarketPilot
    {
        public bool ReadRoofCue { get; set; }
        readonly CityWorld world;
        readonly AlleyPlayer player;
        readonly PilotProfile profile;
        readonly int seed;
        readonly System.Random aim;
        readonly Transform enemyPool, pickupPool;
        readonly List<AlleyMachine> foes = new(32);
        readonly List<Vector3> danger = new(4);
        readonly List<Vector3> nodes = new(80);
        readonly Queue<Vector3> pickupPath = new();
        readonly Vector3[] headings = Enumerable.Range(0, 16)
            .Select(i => Quaternion.Euler(0, i * 22.5f, 0) * Vector3.forward).ToArray();
        float[,] roads;
        float[] distances;
        bool[] visited;
        int stage, pathGoal = -1, wavesSurvived, shots, hooks, kills, pickups, lastKills, firstWaveTrace = 17;
        float untilDecision, nextJump, nextRope, ropeFor, pickupSeconds, combatSeconds;
        Vector3 movement, previousChoice;
        Vector3 wantedPickup, waypoint, plannedPickup, escapeDirection, positionAtWalkCheck;
        float planAgainAt, walkCheckAt, escapeUntil;
        int attemptedEscapes;
        bool fire, jump, topUp;
        int hits, heals, rescues, bosses, executions, gold, landed;
        readonly int[] byStage = new int[10];
        readonly Dictionary<string,int> sources = new();
        readonly List<UpgradeKind> build = new();

        public MarketPilot(CityWorld world, AlleyPlayer player, PilotProfile profile, int seed)
        {
            this.world = world;
            this.player = player;
            this.profile = profile;
            this.seed = seed;
            aim = new System.Random(seed ^ 184773);
            enemyPool = world.PilotEnemies;
            pickupPool = world.PilotPickups;
            player.Feedback += OnFeedback;
            world.Enemies.StageBossDefeated += OnBoss;
        }

        public bool StuckAfterCombat => pickupSeconds > 75f;

        public void OnBoss() => bosses++;

        public void OnFeedback(string cue)
        {
            WatchChain(cue);
            if (cue == "Shot") shots++;
            if (cue == "Hook") hooks++;
            if (cue is "ShotHit" or "ShotKill") landed++;
            if (cue == "Healed") heals++;
            if (cue == "Executed") executions++;
            if (cue == "GoldenShot") gold++;
            if (cue is "Hit" or "아홉 목숨!")
            {
                if (cue != "Hit") rescues++;
                hits++;
                byStage[Mathf.Clamp(world.Run.Current.Stage-1, 0, byStage.Length-1)]++;
                var source = world.Enemies.DamagingMachine;
                string key = !source ? "other" : source.IsBoss ? source.BossMove.ToString() :
                    source.Phase is MachinePhase.CutoffImpact or MachinePhase.RoofImpact
                        ? source.Phase.ToString() : source.Kind.ToString();
                sources.TryGetValue(key, out int previous);
                sources[key] = previous+1;
            }
        }

        public string Result(int trial, int table, string result) => FormattableString.Invariant(
            $"{trial},{table},{seed},{profile.Name},{result},{world.Run.Current.Stage},{(result == "clear" ? table : wavesSurvived)},{combatSeconds:F2},{player.Health},{kills},{shots},{hooks},{pickups},{firstWaveTrace},{hits},{heals},{rescues},{bosses},{executions},{gold},{landed},{string.Join("/",byStage.Take(table))},{string.Join("|",sources.Select(kv=>kv.Key+"="+kv.Value))},{string.Join("|",build)}");

        public string NavigationStatus() => $"player={player.Position:F2} target={wantedPickup:F2} " +
            $"waypoint={waypoint:F2} movement={movement:F2} velocity={player.Velocity:F2} " +
            $"grounded={player.Grounded} available={world.Rewards.CatnipCount} exits={attemptedEscapes}";

        public void Tick(float dt)
        {
            var run = world.Run;
            if (run.Current.Stage != stage) BeginStage(run.Current.Stage, run.Layout);
            int stageKills = world.Enemies.Kills;
            kills += Mathf.Max(0, stageKills - lastKills);
            lastKills = stageKills;
            if (run.Current.Phase == RunPhase.ChoosingUpgrade)
            {
                var offer = run.Current.Offer;
                int option = 0;
                for (int i = 1; i < offer.Options.Count; i++)
                    if (Value(offer.Options[i].Kind) > Value(offer.Options[option].Kind)) option = i;
                if (Hunting && run.CanExchange && Value(offer.Options[option].Kind) < 65 &&
                    run.TryExchangeOffer(offer.Id))
                {
                    swaps++;
                    return;
                }
                build.Add(offer.Options[option].Kind);
                if (!run.TryChooseUpgrade(offer.Id, option)) throw new InvalidOperationException("Presented upgrade was refused.");
                pickups++;
                return;
            }

            if (run.TimeRemaining > 0f) combatSeconds += Time.deltaTime;
            else
            {
                wavesSurvived = stage;
                pickupSeconds += dt;
            }
            nextJump -= dt;
            nextRope -= dt;
            ropeFor = Mathf.Max(0f, ropeFor - dt);
            untilDecision -= dt;
            if (untilDecision <= 0f)
            {
                untilDecision = profile.Reaction;
                Decide();
                if (stage == 1)
                    firstWaveTrace = unchecked(firstWaveTrace * 31 + (player.Health * 23 + shots * 13 + player.Ammo + hooks * 7));
            }

            if (PursueKicks) Fly(dt);
            Vector3 forward = Flat(player.AimDirection).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            var input = new Vector2(Vector3.Dot(movement, right), Vector3.Dot(movement, forward));
            player.SetInput(input, jump, ropeFor > 0f, fire, topUp);
            fire = jump = topUp = false;
        }

        void BeginStage(int number, StageLayout layout)
        {
            acrobatic=springSent=false;
            composeShot=0;
            stage = number;
            lastKills = 0;
            pathGoal = -1;
            pickupSeconds = untilDecision = ropeFor = 0f;
            planAgainAt = 4f;
            walkCheckAt = 2f;
            escapeUntil = attemptedEscapes = 0;
            pickupPath.Clear();
            previousChoice = Vector3.zero;
            nodes.Clear();
            foreach (Vector3 node in layout.EnemySpawns.Concat(layout.Zones).Concat(layout.TreatSites))
                if (!nodes.Any(existing => Flat(existing - node).sqrMagnitude < .09f)) nodes.Add(node);
            roads = new float[nodes.Count, nodes.Count];
            distances = new float[nodes.Count];
            visited = new bool[nodes.Count];
            for (int i = 0; i < nodes.Count; i++)
                for (int j = i + 1; j < nodes.Count; j++)
                {
                    float length = Flat(nodes[i] - nodes[j]).magnitude;
                    if (length <= 24f && Open(nodes[i], nodes[j])) roads[i, j] = roads[j, i] = length;
                }
        }

        void Decide()
        {
            foes.Clear();
            danger.Clear();
            bool roofAlert=false;
            foreach (Transform child in enemyPool)
            {
                if (!child.gameObject.activeInHierarchy || !child.TryGetComponent(out AlleyMachine machine) || machine.IsRetiring) continue;
                foes.Add(machine);
                if (!profile.Dodge || machine.Phase is not (MachinePhase.CutoffWarning or MachinePhase.RoofWarning)) continue;
                if (ReadRoofCue && machine.Phase==MachinePhase.RoofWarning &&
                    (player.Position-machine.MarkPosition).sqrMagnitude < 9f) roofAlert=true;
                // The mark remains fixed through the telegraph. Its public-facing centre
                // is the same one supplied to Attack outline and the HUD.
                danger.Add(machine.MarkPosition);
            }

            Vector3 here = player.Position;
            bool quiet = world.Run.TimeRemaining <= 0f;
            Vector3? objective = Objective(here, quiet);
            waypoint = objective.HasValue ? NextPoint(here, objective.Value) : here;
            Vector3 gap = Flat(waypoint - here);
            Vector3 desired = gap.normalized;
            if (quiet && objective.HasValue)
            {
                wantedPickup = objective.Value;
                if (here.y - objective.Value.y > 1.1f && player.Grounded)
                    movement = FindRoofExit(here, objective.Value);
                else
                {
                    if (pickupSeconds >= walkCheckAt)
                    {
                        if (Flat(here - positionAtWalkCheck).sqrMagnitude < 1f && Flat(here - wantedPickup).sqrMagnitude > 2.25f)
                        {
                            int turn = attemptedEscapes++ % 4;
                            escapeDirection = Quaternion.Euler(0f, turn == 0 ? 90f : turn == 1 ? -90f : turn == 2 ? 180f : 45f, 0f) * desired;
                            escapeUntil = pickupSeconds + 1.3f;
                            pickupPath.Clear();
                            planAgainAt = escapeUntil;
                            jump = player.Grounded;
                        }
                        positionAtWalkCheck = here;
                        walkCheckAt = pickupSeconds + 1.5f;
                    }
                    if (pickupSeconds < escapeUntil)
                    {
                        movement = escapeDirection;
                        return;
                    }
                    if (pickupSeconds >= planAgainAt || (pickupPath.Count > 0 && plannedPickup != wantedPickup))
                    {
                        PlanPickupWalk(here, wantedPickup);
                        planAgainAt = pickupSeconds + 4f;
                    }
                    while (pickupPath.Count > 0 && Flat(pickupPath.Peek() - here).sqrMagnitude < .55f * .55f)
                        pickupPath.Dequeue();
                    if (pickupPath.Count > 0) waypoint = pickupPath.Peek();
                    else if (pickupSeconds > 6f && !WalkClear(here, waypoint))
                    {
                        waypoint = here + Steer(here, desired).choice * 2f;
                        jump = player.Grounded && nextJump <= 0f;
                        if (jump) nextJump = 1.25f;
                    }
                    movement = Vector3.ClampMagnitude((Flat(waypoint - here) - Flat(player.Velocity) * .08f) * 1.5f, 1f);
                }
                return;
            }

            var steering = Steer(here, desired);
            movement = steering.choice;
            float nearest = steering.nearest;
            if (ropeFor > 0f) return;
            var champion = Hunting && world.Registry.IsLive(world.Enemies.StageBossId) ? ShotTarget(here) : null;
            bool takingOpening = champion && champion.IsBoss && player.Ammo > 0 && !player.CyclingShot;
            if (!takingOpening && PursueKicks && TryFlight(here,objective)) return;
            if (!takingOpening && profile.Rope && nearest < 8f && nextRope <= 0f && player.RopeCooldownRemaining <= 0f &&
                (!objective.HasValue || Flat(objective.Value - here).sqrMagnitude > 36f) && TryRope()) return;

            jump = !roofAlert && profile.Dodge && player.Grounded && nextJump <= 0f &&
                (nearest < 2.4f || danger.Any(point => Flat(point - here).sqrMagnitude < 8f));
            if (jump) nextJump = 1.25f;
            if (player.CyclingShot || player.Ammo == 0) return;
            var target = champion ? champion : ShotTarget(here);
            if (!target)
            {
                topUp = nearest > 7f && player.Ammo < player.Capacity && !player.Reloading;
                return;
            }
            var offset = new Vector3((float)aim.NextDouble() - .5f, (float)aim.NextDouble() - .5f, (float)aim.NextDouble() - .5f);
            Vector3 point = target.Anchor + offset * profile.AimError;
            if (profile.Turn < 180f)
            {
                Vector3 toTarget = (point - player.RopeOrigin).normalized;
                if (Vector3.Angle(player.AimDirection, toTarget) > profile.Turn)
                {
                    var turning = Vector3.RotateTowards(player.AimDirection, toTarget, profile.Turn * Mathf.Deg2Rad, 0f);
                    player.AimAt(player.RopeOrigin + turning * 8f);
                    return;
                }
            }
            player.AimAt(point);
            fire = true;
        }

        void PlanPickupWalk(Vector3 here, Vector3 goal)
        {
            plannedPickup = goal;
            pickupPath.Clear();
            if (WalkClear(here, goal)) return;

            const float spacing = 1.35f;
            int radius = Mathf.CeilToInt((Flat(goal - here).magnitude + 18f) / spacing);
            var frontier = new Queue<Vector2Int>();
            var previous = new Dictionary<Vector2Int, Vector2Int>();
            var directions = new[] { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };
            frontier.Enqueue(Vector2Int.zero);
            previous[Vector2Int.zero] = Vector2Int.zero;
            while (frontier.Count > 0)
            {
                Vector2Int cell = frontier.Dequeue();
                Vector3 point = PointOf(cell);
                if (Flat(goal - point).sqrMagnitude < 12f && WalkClear(point, goal))
                {
                    var reversed = new Stack<Vector3>();
                    while (cell != Vector2Int.zero)
                    {
                        reversed.Push(PointOf(cell));
                        cell = previous[cell];
                    }
                    foreach (var step in reversed) pickupPath.Enqueue(step);
                    pickupPath.Enqueue(goal);
                    return;
                }

                foreach (var heading in directions)
                {
                    Vector2Int next = cell + heading;
                    if (Mathf.Abs(next.x) > radius || Mathf.Abs(next.y) > radius || previous.ContainsKey(next) ||
                        !WalkClear(point, PointOf(next))) continue;
                    previous[next] = cell;
                    frontier.Enqueue(next);
                }
            }

            Vector3 PointOf(Vector2Int cell) => here + new Vector3(cell.x * spacing, 0f, cell.y * spacing);
        }

        static bool WalkClear(Vector3 from, Vector3 to)
        {
            Vector3 gap = Flat(to - from);
            float length = gap.magnitude;
            const float radius = .26f;
            Vector3 low = from + Vector3.up * .30f, high = from + Vector3.up * .66f;
            return length < .02f || (!Physics.CheckCapsule(low + gap, high + gap, radius,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !Physics.CapsuleCast(low, high, radius,
                gap / length, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore));
        }

        Vector3 FindRoofExit(Vector3 here, Vector3 goal)
        {
            float best = float.NegativeInfinity;
            Vector3 choice = Vector3.zero;
            Vector3 desired = Flat(goal - here).normalized;
            foreach (var heading in headings)
            {
                float clearance = Clearance(here, heading, 7f);
                if (clearance < .6f) continue;
                float length = Mathf.Min(clearance - .24f, 6.2f);
                Vector3 end = here + heading * length + Vector3.up * .3f;
                bool drop = !Physics.Raycast(end, Vector3.down, 1.3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                float score = (drop ? 8f : 0f) + length + 1.5f * Vector3.Dot(heading, desired);
                if (score > best) { best = score; choice = heading; }
            }
            return choice;
        }

        Vector3? Objective(Vector3 here, bool quiet)
        {
            if (!quiet && player.Health <= player.MaxHealth - world.Rewards.TreatHeal)
            {
                Vector3? food = null;
                float best = 26f * 26f;
                foreach (Transform child in pickupPool)
                {
                    if (!child.gameObject.activeInHierarchy || child.name.IndexOf("Churu", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    float distance = Flat(child.position - here).sqrMagnitude;
                    if (distance < best) { best = distance; food = child.position; }
                }
                if (food.HasValue) return food;
            }

            if ((quiet || world.Run.LastStand) && world.Rewards.TryGetCatnipPosition(true, out var last)) return last;
            if (world.Rewards.TryGetCatnipPosition(false, out var mid)) return mid;
            return null;
        }

        (Vector3 choice, float nearest) Steer(Vector3 here, Vector3 desired)
        {
            float nearest = foes.Count == 0 ? 99f : foes.Min(foe => Flat(foe.transform.position - here).magnitude);
            float best = float.NegativeInfinity;
            Vector3 choice = Vector3.zero;
            foreach (var heading in headings)
            {
                float clearance = Clearance(here, heading, 5f);
                if (clearance < .8f) continue;
                Vector3 future = here + heading * Mathf.Min(clearance - .25f, 4.2f);
                float closest = 11f;
                foreach (var foe in foes)
                {
                    Vector3 enemy = foe.transform.position;
                    if (Mathf.Abs(enemy.y - here.y) > 2.3f) continue;
                    closest = Mathf.Min(closest, Flat(enemy - future).magnitude);
                }
                float score = closest * .85f + clearance * .35f + Vector3.Dot(previousChoice, heading) * 1.7f +
                              Vector3.Dot(desired, heading) * (profile.Dodge ? 4.8f : 5.5f);
                foreach (var warning in danger)
                {
                    float crossing = Vector3.Dot(Flat(warning - here), heading);
                    Vector3 along = here + heading * Mathf.Clamp(crossing, 0f, 4.2f);
                    if (Flat(warning - along).sqrMagnitude < 3.4f && crossing > .3f) score -= 8f;
                }
                if (score > best) { best = score; choice = heading; }
            }
            previousChoice = choice;
            return (choice, nearest);
        }

        AlleyMachine ShotTarget(Vector3 here)
        {
            float best = profile.Range;
            AlleyMachine target = null;
            foreach (var foe in foes)
            {
                Vector3 anchor = foe.Anchor;
                float distance = Vector3.Distance(here, anchor);
                if (distance >= profile.Range) continue;
                if (foe.IsBoss) distance += Hunting ? -profile.Range : 2f;
                if (distance >= best) continue;
                if (Physics.Linecast(here + Vector3.up * .55f, anchor, out var obstruction,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                    !obstruction.collider.transform.IsChildOf(foe.transform)) continue;
                best = distance;
                target = foe;
            }
            return target;
        }

        bool TryRope()
        {
            float best = 0f;
            Vector3? point = null;
            foreach (var anchor in world.Run.Layout.RopeAnchors)
            {
                Vector3 gap = anchor.Point - player.RopeOrigin;
                float length = gap.magnitude;
                if (gap.y < 1.8f || length < 4f || length > player.MaxRopeRange - .7f) continue;
                float score = Vector3.Dot(Flat(gap).normalized, movement) * 3f + gap.y * .15f - length * .04f;
                if (score <= best || Physics.Raycast(player.RopeOrigin, gap / length, length - .14f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                best = score;
                point = anchor.Point;
            }
            if (!point.HasValue) return false;
            player.AimAt(point.Value);
            ropeFor = .78f;
            nextRope = 2.7f;
            return true;
        }

        Vector3 NextPoint(Vector3 here, Vector3 goal)
        {
            if (Open(here, goal)) return goal;
            int nearest = -1;
            float closest = float.PositiveInfinity;
            for (int i = 0; i < nodes.Count; i++)
            {
                float distance = Flat(goal - nodes[i]).sqrMagnitude;
                if (distance >= closest) continue;
                closest = distance;
                nearest = i;
            }
            if (nearest < 0) return goal;
            if (pathGoal != nearest) FindDistances(nearest);
            float best = float.PositiveInfinity;
            Vector3 next = goal;
            for (int i = 0; i < nodes.Count; i++)
            {
                float distance = Flat(nodes[i] - here).magnitude;
                float score = distances[i] + distance;
                if (distance < .55f || score >= best || !Open(here, nodes[i])) continue;
                best = score;
                next = nodes[i];
            }
            return next;
        }

        void FindDistances(int goal)
        {
            pathGoal = goal;
            Array.Fill(distances, float.PositiveInfinity);
            Array.Clear(visited, 0, visited.Length);
            distances[goal] = 0f;
            for (int step = 0; step < nodes.Count; step++)
            {
                int next = -1;
                float nearest = float.PositiveInfinity;
                for (int i = 0; i < nodes.Count; i++)
                    if (!visited[i] && distances[i] < nearest) { next = i; nearest = distances[i]; }
                if (next < 0) break;
                visited[next] = true;
                for (int i = 0; i < nodes.Count; i++)
                    if (roads[next, i] > 0) distances[i] = Mathf.Min(distances[i], nearest + roads[next, i]);
            }
        }

        public bool AvoidDomino { get; set; }

        int Value(UpgradeKind kind) => kind switch
        {
            UpgradeKind.ScrapDomino when AvoidDomino => -1000,
            UpgradeKind.KickPump when PursueKicks => 76,
            UpgradeKind.KickRipple when PursueKicks => 62,
            UpgradeKind.AirFireworks when PursueKicks => 55,
            UpgradeKind.BeatReload when PursueKicks => 64,
            UpgradeKind.FishStamp when PursueKicks => 75,
            UpgradeKind.NineLives => 80, UpgradeKind.ScrapDomino => 70, UpgradeKind.DoubleClack => 60,
            UpgradeKind.MagazineCapacity => 50, UpgradeKind.LastShell => 40, UpgradeKind.RoofLanding => 30,
            UpgradeKind.AirFireworks => 25, _ => 10
        };

        static Vector3 Flat(Vector3 vector) => new(vector.x, 0f, vector.z);

        static bool Open(Vector3 from, Vector3 to)
        {
            Vector3 gap = Flat(to - from);
            return gap.sqrMagnitude < .01f || Clearance(from, gap.normalized, gap.magnitude) >= gap.magnitude - .02f;
        }

        static float Clearance(Vector3 from, Vector3 toward, float distance) =>
            Physics.SphereCast(from + Vector3.up * .42f, .26f, toward, out var hit, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.distance : distance;
    }
}
#endif
