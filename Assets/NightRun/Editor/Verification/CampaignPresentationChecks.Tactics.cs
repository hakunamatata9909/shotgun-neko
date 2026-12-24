using System.Collections;
using System.Linq;
using ShotgunNeko.Contracts;
using ShotgunNeko.World;
using UnityEditor;
using UnityEngine;

namespace ShotgunNeko.Night.Editor
{
    public static partial class CampaignPresentationChecks
    {
        const float Timestep = 1f / 60f;
        static readonly Vector3 Intersection = new(600f, 0f, 0f);

        static GameObject Box(string name, Vector3 center, Vector3 size)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.position = Intersection + center;
            box.transform.localScale = size;
            Physics.SyncTransforms();
            return box;
        }

        static GameObject ActorPrefab(string name) => AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/NightRun/Enemies/Prefabs/" + name + ".prefab");
        static void PlayArea(Vector3 cat, Vector3[] corners, int population, params string[] roster)
        {
            var wave = new WaveSpec
            {
                maxAlive = population, spawnInterval = 100, machines = roster.Select(ActorPrefab).ToArray(),
                boss = ActorPrefab("Compactor Boss")
            };
            player.BeginRun(new Pose(Intersection + cat + Vector3.up * .04f, Quaternion.identity));
            city.Enemies.BeginStage(corners.Select(p => p + Intersection).ToArray(), 553, wave);
        }

        static AlleyMachine[] LivingMachines() =>
            Object.FindObjectsByType<AlleyMachine>().Where(m => !m.IsRetiring).ToArray();

        static void TickAI(int frames)
        {
            for (int i = 0; i < frames; i++) city.Enemies.Tick(Timestep);
        }

        static int UntilPhase(AlleyMachine actor, MachinePhase desired, int limit = 240)
        {
            int ticks = 0;
            while (actor.Phase != desired && ticks < limit) { TickAI(1); ticks++; }
            if (actor.Phase != desired)
                throw new System.InvalidOperationException($"{actor.Kind} stayed in {actor.Phase}, wanted {desired}");
            return ticks;
        }

        static AlleyMachine OfferBoss(int stage)
        {
            player.BeginRun(new Pose(Intersection + Vector3.up * .04f, Quaternion.identity));
            city.Enemies.BeginStage(System.Array.Empty<Vector3>(), 552, new WaveSpec
            {
                maxAlive = 1, spawnInterval = 100, machines = new[] { ActorPrefab("Patrol Drone") },
                boss = ActorPrefab("Compactor Boss")
            }, stage);
            city.Enemies.SpawnStageBoss(Intersection + Vector3.forward * 6f);
            Physics.SyncTransforms();
            var champion = LivingMachines().Single();
            UntilPhase(champion, MachinePhase.Warning);
            player.AimAt(champion.Anchor);
            return champion;
        }

        static int Signs(AlleyMachine actor) => actor.GetComponentsInChildren<MeshRenderer>()
            .Count(r => r.enabled && r.name.StartsWith("Pressure mark"));

        static IEnumerator VerifyBoss()
        {
            var boss = OfferBoss(4);
            var registry = city.Registry;
            int id = city.Enemies.StageBossId;
            city.Enemies.TryGetHealth(id, out int max);
            Check(boss.BossMove == CompactorMove.Pulse && Signs(boss) == 1 && !boss.Exposed && max > 14,
                $"B05 first move is an advertised ring. HP {max}");
            TickAI(36);
            yield return null;
            Capture("pulse");
            var bearing=Item("Boss bearing").GetComponent<CompactorBearing>();
            Check(bearing.Bearing.y>.9f && Read("Boss distance")==Mathf.RoundToInt((boss.Anchor-player.Position).magnitude)+"m",
                "A06 pressure dial points forward with the actual range");
            player.AimAt(Intersection+Vector3.right*12+Vector3.up*8);
            yield return null;
            yield return null;
            Check(bearing.Bearing.x<-.9f,"A06 looking up and right leaves the boss on the left "+bearing.Bearing);
            Capture("compass");
            player.AimAt(Intersection+Vector3.back*8);
            yield return null;
            yield return null;
            Check(bearing.Bearing.y<-.9f,"A06 turning away puts the boss behind "+bearing.Bearing);
            player.AimAt(boss.Anchor);
            yield return null;
            registry.ApplyShotgunHit(id, max - 12);
            int delay = UntilPhase(boss, MachinePhase.Acting);
            Check(boss.SecondPhase && delay >= 38 && delay <= 40 && boss.BossMove == CompactorMove.Pulse,
                $"B05 crossing half health preserves the 1.24s tell ({36+delay} frames)");
            int hp = player.Health;
            TickAI(22);
            yield return null;
            Capture("wavefront");
            UntilPhase(boss, MachinePhase.Recovering);
            Check(player.Health == hp - 2 && boss.Exposed && Signs(boss) == 0,
                "B05 one ground hit then a safe opening");
            for (int i=0; i<9; i++) yield return null;
            Capture("vent");
            registry.ApplyShotgunHit(id, 4);
            Check(city.Enemies.TryGetHealth(id, out int remaining) && remaining == 6,
                $"B05 4 damage becomes 6 in an opening. HP {remaining}");
            yield return null;
            Capture("opening");
            UntilPhase(boss, MachinePhase.Warning);
            Check(!boss.Exposed && boss.BossMove == CompactorMove.Rush && Signs(boss) == 1, "B05 locked rush next");
            hp = player.Health;
            Vector3 takeoff = boss.transform.position;
            for (int i = 0; i < 24; i++)
            {
                player.SetInput(Vector2.right, false, false, false);
                TickAI(1);
                yield return null;
            }
            player.SetInput(Vector2.zero, false, false, false);
            player.AimAt(boss.Anchor);
            yield return null;
            Capture("rush");
            delay = UntilPhase(boss, MachinePhase.Acting);
            UntilPhase(boss, MachinePhase.Recovering);
            Check(delay + 24 is >= 62 and <= 64 && player.Health == hp && (boss.transform.position - takeoff).sqrMagnitude > 10f,
                $"B05 sidestep evades the faster rush. Wind-up {24+delay} frames");
            UntilPhase(boss, MachinePhase.Warning);
            player.AimAt(boss.Anchor);
            TickAI(28);
            yield return null;
            Check(boss.BossMove == CompactorMove.Seals && Signs(boss) == 3,
                $"B05 the compactor marks three impact points on open ground ({Signs(boss)})");
            Capture("seals");
            UntilPhase(boss, MachinePhase.Recovering);
            Check(player.Health == hp - 2 && Signs(boss) == 0, "B05 staying on a seal takes damage once");
            UntilPhase(boss, MachinePhase.Warning);
            registry.ApplyShotgunHit(id, 80);
            Check(Signs(boss) == 0 && !registry.IsLive(id), "B05 destroying the compactor cancels its warning");

            yield return null;
            Check(!bearing.gameObject.activeInHierarchy,"A06 killed pressure marker retires with its owner");
            boss = OfferBoss(1);
            hp = player.Health;
            UntilPhase(boss, MachinePhase.Acting);
            yield return null;
            float peak = 0;
            int jumpAt = -1;
            for (int i = 0; i < 81; i++)
            {
                if (jumpAt < 0 && Read("Compactor timing").Contains("SPACE"))
                {
                    jumpAt = i + 12;
                    Capture("jump-cue");
                }
                player.SetInput(Vector2.zero, i == jumpAt, false, false);
                TickAI(1);
                yield return null;
                peak = Mathf.Max(peak, player.Position.y);
                if (i == 39) Capture("jump-ring");
            }
            Check(jumpAt >= 12 && player.Health == hp && peak > .8f && boss.Exposed,
                $"B05 jumping 200 ms after the displayed cue clears the expanding ring, frame {jumpAt}, apex {peak:F2} m");
            UntilPhase(boss, MachinePhase.Warning);
            UntilPhase(boss, MachinePhase.Recovering);
            UntilPhase(boss, MachinePhase.Warning);
            Check(boss.BossMove == CompactorMove.Pulse && !boss.SecondPhase && Signs(boss) == 1,
                "B05 first district teaches just ring and rush, with fresh state after reuse");
        }

        static IEnumerator VerifyTactics()
        {
            // Use the campaign's player, spawn routines, actor prefabs and colliders on an
            // isolated test block. Tick only the director so all trials have the same cadence.
            Check(city.Flow.TryStartRun(), "Campaign live for formation checks");
            city.enabled = false;
            player.ExternalInput = true;
            var floor = Box("Tactics test floor", Vector3.down * .5f, new Vector3(72f, 1f, 72f));
            var wall = Box("Corner shop", new Vector3(0, 2, 0), new Vector3(5, 4, 6));
            var corners = new[] { new Vector3(-5,0,-5), new Vector3(-5,0,5),
                new Vector3(5,0,5), new Vector3(5,0,-5) };
            PlayArea(new Vector3(5,0,0), corners, 1, "Patrol Drone");
            int tracker = city.Enemies.SpawnNormalAt(Intersection + Vector3.left * 5);
            var drone = LivingMachines().Single();
            bool crossed = false, behindWall = false;
            float side = 0;
            for (int i = 0; i < 345; i++)
            {
                TickAI(1);
                Vector3 p = drone.transform.position - Intersection;
                side = Mathf.Max(side, Mathf.Abs(p.z));
                if (Mathf.Abs(p.x) < 2.48f && Mathf.Abs(p.z) < 2.98f) behindWall = true;
                if (p.x > 2.6f && Mathf.Abs(p.z) < 2.5f) { crossed = true; break; }
                if (i == 96) notes.Add("Route after 1.6s " + p);
            }
            Check(!behindWall && crossed && side >= 3.1f && city.Registry.IsLive(tracker),
                $"B04 walks around the corner without clipping or respawning. Peak lateral distance {side:F2} m");
            wall.SetActive(false);
            Physics.SyncTransforms();

            PlayArea(Vector3.zero, corners, 3, "Patrol Drone");
            int[] ids = new int[3];
            for (int i=0; i<3; i++)
                ids[i] = city.Enemies.SpawnNormalAt(Intersection + new Vector3((i - 1)*.04f, 0, 10));
            var pack = LivingMachines();
            TickAI(66);
            foreach (var member in pack) notes.Add($"Formation at 1.1s {member.transform.position - Intersection} {member.Phase}");
            float minDistance = 100f;
            for (int i=0; i<pack.Length; i++)
                for (int j=i+1; j<pack.Length; j++)
                    minDistance = Mathf.Min(minDistance, Vector3.Distance(pack[i].transform.position,pack[j].transform.position));
            Check(pack.Length == 3 && minDistance > .85f && ids.All(city.Registry.IsLive),
                $"B04 a near-stacked group separates in motion. Minimum spacing {minDistance:F2} m");

            PlayArea(Vector3.zero, corners, 6, "Signal Watcher");
            for (int n=0; n<6; n++)
                city.Enemies.SpawnNormalAt(Intersection + Quaternion.Euler(0,n*60,0) * Vector3.forward * 1.7f);
            var group = LivingMachines();
            var prior = group.Select(m=>m.Phase).ToArray();
            int previous = -999, started = 0, tightest = 999, busiest = 0;
            for (int i=0; i<210; i++)
            {
                TickAI(1);
                int busy=0;
                for (int j=0; j<group.Length; j++)
                {
                    var phase=group[j].Phase;
                    if (phase is MachinePhase.Warning or MachinePhase.Acting) busy++;
                    if (phase==MachinePhase.Warning && prior[j]!=phase)
                    {
                        started++;
                        tightest=Mathf.Min(tightest,i-previous);
                        previous=i;
                    }
                    prior[j]=phase;
                }
                busiest=Mathf.Max(busiest,busy);
            }
            Check(group.Length==6 && started>=3 && tightest>=11 && busiest<=2,
                $"B04 opening telegraphs are staggered. {started} attacks, gap {tightest} frames, peak {busiest}");
            var grace=VerifyImpactGrace(corners);
            while(grace.MoveNext())yield return grace.Current;
            Check(!city.Registry.IsLive(tracker) && ids.All(id=>!city.Registry.IsLive(id)),
                "B02 previous formation IDs stay retired");
            VerifyWallPursuit();
            var tests = VerifyBoss();
            while (tests.MoveNext()) yield return tests.Current;
            tests = VerifyLastGate();
            while (tests.MoveNext()) yield return tests.Current;
            tests = VerifyServices();
            while (tests.MoveNext()) yield return tests.Current;
            tests = VerifyTreatGuide();
            while (tests.MoveNext()) yield return tests.Current;
            tests = VerifyCards();
            while (tests.MoveNext()) yield return tests.Current;
            tests = VerifyRoofTiming();
            while (tests.MoveNext()) yield return tests.Current;
            var attacker = OfferBoss(1);
            player.TakeDamage(player.Health - 1);
            UntilPhase(attacker, MachinePhase.Acting);
            TickAI(44);
            float visible = Time.unscaledTime + 1f;
            while (Time.unscaledTime < visible) yield return null;
            Check(Item("Story headline").GetComponentInParent<CanvasGroup>().alpha > .99f,
                "A06 the defeat callback reaches the visible result card");
            Check(city.Run.Current.Phase == RunPhase.GameOver && Read("Story headline") == "압축기 충격파"
                && Read("Next idea").Contains("Space"), "A06 last boss hit records the correct evasive action");
            Capture("last-hit");
            Click("Primary action");
            yield return null;
            player.TakeDamage(player.Health);
            visible = Time.unscaledTime + 1f;
            while (Time.unscaledTime < visible) yield return null;
            Check(Read("Story headline") == "다시, 골목으로." && Read("Next idea").Contains("Shift"),
                "A06 last hit does not leak through the restart");
            city.Enemies.Clear();
            wall.SetActive(false);
            floor.SetActive(false);
            Object.Destroy(wall);
            Object.Destroy(floor);
            yield return null;
        }
    }
}
