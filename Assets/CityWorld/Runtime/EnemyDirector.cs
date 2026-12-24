using System;
using System.Collections.Generic;
using ShotgunNeko.Contracts;
using ShotgunNeko.Night;
using UnityEngine;

namespace ShotgunNeko.World
{
    [Serializable]
    public sealed class EnemyTuning
    {
        [Min(1)] public int maxAlive = 10;
        [Min(.05f)] public float spawnInterval = 1.1f;
        [Min(0f)] public float firstSpawnDelay = 1.2f;
        [Min(0f)] public float minSpawnDistance = 6f;
        [Tooltip("큰 도시에서 적이 너무 먼 구역에 나오지 않게 하는 상한")]
        [Min(0f)] public float maxSpawnDistance = 30f;
    }

    /// <summary>
    /// B04. 적 풀·HP·사망을 한 경로로 처리하고, 진행 관리자가 요청한 웨이브 보스를 한 번만 부른다.
    /// 움직임과 공격 연출은 AlleyMachine이 맡고, ID·HP·수명은 여기서 소유한다.
    /// </summary>
    public sealed partial class EnemyDirector
    {
        sealed class Slot : ITargetBody
        {
            public EnemyDirector owner;
            public GameObject prefab;
            public AlleyMachine actor;
            public Collider[] colliders;
            public Action<int> hurtPlayer;
            public int id, hp, dominoRank;
            public bool stageBoss, dominoEcho;
            public bool repairUsed, repaired;
            public float retiredFor;
            public float repathIn;
            public Vector3 position, separation;
            public Vector3? turn;
            public void ResetPlan()
            {
                turn = null;
                separation = Vector3.zero;
                repathIn = 0f;
            }
            public Vector3 Anchor => actor.Anchor;
            // 임시 보스 에셋을 다른 프리팹으로 바꿔도 스테이지 보스는 보스로 취급한다.
            public bool Boss => stageBoss || actor.IsBoss;
            public HitResult TakeShotgunHit(int damage) =>
                owner.Hit(this, damage, owner.player.GetUpgradeLevel(UpgradeKind.ScrapDomino));
            public HitResult TakeFireworkHit(int damage) => Boss ? HitResult.Rejected : owner.Hit(this,damage,0);
            public bool Execute() => owner.Kick(this);
            public void Stagger(float duration)
            {
                if (this == owner.repairer) owner.StopRepair();
                actor.Stagger(duration);
            }
            public void HurtPlayer(int amount) => owner.HurtPlayer(actor, amount);
        }

        const float RetireSeconds = .4f;
        const float PursuitRunFraction = .9f;
        const float RepositionDistance = 36f, RepositionRange = 20f, RepositionInterval = .55f;
        const float CutoffCooldown = 1.65f, CutoffMinRange = 9f, ClosedTrailDistance = 11f, OpenTrailDistance = 18f;
        const float RoofDwell = 1.2f, RoofPressureInterval = 3.2f, RoofProbeInterval = .12f, RoofAttackRange = 18f;
        const float StreetPressureInterval = 2.4f, StreetReach = 6f;
        readonly TargetRegistry registry;
        readonly IPlayer player;
        readonly Transform pool;
        readonly GameObject[] machinePrefabs;
        readonly GameObject bossPrefab;
        readonly EnemyTuning tuning;
        readonly List<Slot> slots = new();
        readonly List<Vector3> spawnPoints = new();
        readonly int[] lastSpawnByDirection = new int[4];
        readonly int[] nearbyByDirection = new int[4];
        readonly RaycastHit[] approachHits = new RaycastHit[16];
        readonly float chaseSpeed;
        System.Random random = new(0);
        int seed, spawnSequence, spawnPickOrder, rosterCursor;
        int practiceTargetId;
        float airLessonBase, airLessonStart, airLessonFloor;
        bool airLessonClear;
        bool practiceSpawnAttempted, followUpPending, followUpOffered, practicing;
        float spawnDelay, repositionDelay, cutoffDelay, roofProbeDelay, roofDwell, roofCooldown, streetProbeDelay, streetCooldown;
        Vector3 lastPlayerPosition, travelVelocity, travelDirection;
        bool hasPlayerSample;
        // 현재 스테이지의 웨이브 구성. 웨이브 데이터가 없으면 기본 프리팹과 EnemyTuning 값이다.
        GameObject[] roster;
        float[] machineUnlockSeconds;
        bool[] machineIntroduced;
        GameObject stageBossPrefab;
        int maxAlive, district;
        float spawnInterval, waveElapsed, bossHealthScale = 1f;

        /// <summary>진행 상태가 Combat일 때만 true. 합성 지점이 연결한다.</summary>
        public Func<bool> InCombat = () => true;
        public event Action KillsChanged;
        public event Action<int> BossSpawned;
        internal event Action<Vector3, float> DominoBurst;
        internal event Action<NightCue, Vector3, float, int> Cue;
        public event Action StageBossDefeated;

        public int Kills { get; private set; }
        public int BossSpawnCount { get; private set; }
        public bool BossScheduled { get; private set; }
        public int StageBossId { get; private set; }
        public int LiveCount
        {
            get { int n = 0; foreach (var slot in slots) if (slot.id != 0) n++; return n; }
        }
        public int PooledCount => slots.Count;
        public IReadOnlyList<GameObject> Roster => roster;
        public GameObject StageBossPrefab => stageBossPrefab;
        public int MaxAlive => maxAlive;
        public float SpawnInterval => spawnInterval;
        internal int PracticeTargetId => practiceTargetId;
        internal AlleyMachine DamagingMachine { get; private set; }

        internal void CollectPresentedMachines(List<AlleyMachine> machines)
        {
            machines.Clear();
            foreach (var slot in slots)
                if (slot.actor && slot.actor.gameObject.activeInHierarchy && (slot.id != 0 || slot.actor.HasDamagePopup))
                    machines.Add(slot.actor);
        }

        public EnemyDirector(TargetRegistry registry, IPlayer player, Transform pool, GameObject[] machinePrefabs,
            GameObject bossPrefab, EnemyTuning tuning, float groundRunSpeed)
        {
            this.registry = registry;
            this.player = player;
            this.pool = pool;
            this.machinePrefabs = machinePrefabs ?? Array.Empty<GameObject>();
            this.bossPrefab = bossPrefab;
            this.tuning = tuning ?? new EnemyTuning();
            chaseSpeed = groundRunSpeed * PursuitRunFraction;
            ApplyWave(null);
        }

        void ApplyWave(WaveSpec wave)
        {
            roster = wave?.machines != null && wave.machines.Length > 0 ? wave.machines : machinePrefabs;
            machineUnlockSeconds = wave?.machineUnlockSeconds ?? Array.Empty<float>();
            machineIntroduced = machineUnlockSeconds.Length > 0 ? new bool[roster.Length] : Array.Empty<bool>();
            stageBossPrefab = wave != null && wave.boss ? wave.boss : bossPrefab;
            maxAlive = wave != null && wave.maxAlive > 0 ? wave.maxAlive : tuning.maxAlive;
            spawnInterval = wave != null && wave.spawnInterval > 0f ? wave.spawnInterval : tuning.spawnInterval;
            bossHealthScale = wave != null && wave.bossHealthScale > 0f ? wave.bossHealthScale : 1f;
        }

        /// <summary>이전 스테이지의 적을 모두 치우고 처치 수와 보스 플래그를 초기화한 뒤 이 스테이지의 웨이브 구성을 적용한다.</summary>
        public void BeginStage(IReadOnlyList<Vector3> stageSpawnPoints, int stageSeed, WaveSpec wave = null, int stage = 1)
        {
            Clear();
            district = Mathf.Max(1, stage);
            ApplyWave(wave);
            spawnPoints.Clear();
            if (stageSpawnPoints != null) spawnPoints.AddRange(stageSpawnPoints);
            streetMap = new StreetPathField(spawnPoints, registry);
            seed = stageSeed;
            random = new System.Random(stageSeed);
            spawnDelay = tuning.firstSpawnDelay;
            KillsChanged?.Invoke();
        }

        internal IEnumerable<GameObject> OpeningPrefabs(WaveSpec wave, bool hasPractice)
        {
            var openingRoster = wave?.machines != null && wave.machines.Length > 0 ? wave.machines : machinePrefabs;
            var practice = hasPractice ? PracticePrefab(openingRoster) : null;
            if (practice) yield return practice;

            int remaining = 2;
            foreach (var prefab in openingRoster)
            {
                if (!prefab) continue;
                yield return prefab;
                if (--remaining == 0) yield break;
            }
        }

        internal void Prewarm(GameObject prefab)
        {
            var slot = CreateSlot(prefab);
            if (slot == null) return;
            slot.actor.gameObject.SetActive(false);
            slot.actor.PrepareAttackEffects();
        }

        public void Clear()
        {
            EndWave();
            Kills = 0;
            BossSpawnCount = 0;
            BossScheduled = false;
            StageBossId = 0;
            spawnSequence = 0;
            spawnPickOrder = 0;
            rosterCursor = 0;
            waveElapsed = 0f;
            practiceTargetId = 0;
            practiceSpawnAttempted = followUpPending = followUpOffered = practicing = false;
            airLessonClear=false;
            Array.Clear(machineIntroduced, 0, machineIntroduced.Length);
            Array.Clear(lastSpawnByDirection, 0, lastSpawnByDirection.Length);
        }

        public void EndWave()
        {
            StopRepair();
            repairScan = repairCooldown = 0;
            followUpPending = practicing = false;
            windupCooldown = spacingCooldown = impactTime = 0f;
            repositionDelay = cutoffDelay = roofProbeDelay = roofDwell = roofCooldown = 0f;
            streetProbeDelay = streetCooldown = 0f;
            hasPlayerSample = false;
            travelDirection = travelVelocity = Vector3.zero;
            foreach (var slot in slots)
            {
                if (slot.id != 0) { registry.Unregister(slot.id); slot.id = 0; }
                slot.stageBoss = false;
                slot.dominoRank = 0;
                slot.retiredFor = RetireSeconds;
                if (slot.actor) slot.actor.gameObject.SetActive(false);
            }
        }

        public void Tick(float dt, int openingLimit = int.MaxValue, float waveElapsed = 0f, Pose? practiceSpawn = null)
        {
            if (dt <= 0f || !InCombat()) return;
            impactTime = impactTime > dt+.00001f ? impactTime-dt : 0f;
            this.waveElapsed = waveElapsed;
            bool practice = practiceSpawn.HasValue;
            practicing = practice;
            if (practice && !practiceSpawnAttempted)
            {
                practiceSpawnAttempted = true;
                SpawnPracticeTarget(practiceSpawn.Value);
            }
            if (followUpPending)
            {
                followUpPending = false;
                if (practice) OfferAirTarget(practiceSpawn.Value);
            }
            SamplePlayerTravel(dt);
            TickDomino();
            PrepareFormation(dt);
            if (!practice) TickRepair(dt);
            for (int i = 0; i < slots.Count && InCombat(); i++)
            {
                var slot = slots[i];
                if (slot.id != 0)
                {
                    var actor = slot.actor;
                    var previous = actor.Phase;
                    bool returning = slot.Boss && actor.RepeatWave;
                    UpdatePlan(slot, dt);
                    bool lesson=practice && slot.id==practiceTargetId;
                    if (lesson && followUpOffered && airLessonClear) LiftLessonDrone(actor,dt);
                    actor.TickMotion(dt, player.Position, slot.hurtPlayer, lesson);
                    if (!InCombat()) continue;
                    if (slot.Boss && !returning && actor.RepeatWave)
                        Cue?.Invoke(NightCue.BossImpact, actor.Anchor, .53f, 42);
                    if (previous == actor.Phase) continue;
                    if (actor.Phase == MachinePhase.Warning)
                    {
                        ReserveAttack(slot);
                        Cue?.Invoke(slot.Boss ? NightCue.BossWarning : NightCue.DroneWarning, actor.Anchor, slot.Boss ? .47f : .49f, 36);
                    }
                    else if (slot.Boss && actor.Phase == MachinePhase.Acting)
                        Cue?.Invoke(NightCue.BossImpact, actor.Anchor, .53f, 42);
                }
                else if (slot.retiredFor < RetireSeconds) slot.retiredFor += dt;
            }
            if (!InCombat()) return;
            spawnDelay -= dt;
            if (practice) return;
            RepositionDistantEnemy(dt);
            if (warningLoad < warningLimit && !bossThreatening)
            {
                TickRoofPressure(dt);
                if (windupCooldown <= 0f) TickStreetPressure(dt);
            }
            if (spawnDelay > 0f || LiveCount >= Mathf.Min(maxAlive, openingLimit)) return;
            if (SpawnNormal() != 0) spawnDelay = spawnInterval;
        }

        // Multiple overlapping contact events must still give the cat one
        // opportunity to move. Use combat time so cards cannot spend this window.
        const float ImpactGrace = .95f;
        float impactTime;
        public float ImpactProtection => impactTime / ImpactGrace;

        void HurtPlayer(AlleyMachine source, int amount)
        {
            if (impactTime>0f || !InCombat()) return;
            DamagingMachine = source;
            try
            {
                int loss=player.TakeDamage(amount);
                if (loss>0 && player.IsAlive && InCombat()) impactTime=ImpactGrace;
            }
            finally { DamagingMachine = null; }
        }

        void SpawnPracticeTarget(Pose spawn)
        {
            if (LiveCount != 0) return;
            GameObject prefab = PracticePrefab(roster);
            if (!prefab) return;

            Vector3 forward = spawn.rotation * Vector3.forward;
            float bestDistance = 14f;
            Vector3 best = default;
            foreach (Vector3 point in spawnPoints)
            {
                Vector3 gap = point - spawn.position;
                gap.y = 0f;
                float distance = gap.magnitude;
                if (distance < 4f || distance >= bestDistance || Vector3.Dot(forward, gap) < .65f * distance ||
                    !HasOpenApproach(point, gap, distance)) continue;
                bestDistance = distance;
                best = point;
            }
            if (bestDistance < 14f) practiceTargetId = Spawn(prefab, best, stageBoss: false, practice: true);
        }

        static GameObject PracticePrefab(GameObject[] candidates) =>
            Array.Find(candidates, entry => entry && entry.TryGetComponent<AlleyMachine>(out var actor) && actor.Kind == MachineKind.Patrol);

        // Only a confirmed kick invites one more passive target. It sits in the next
        // open stretch, high enough for the optional spring. No auto-turn or forced shot.
        void OfferAirTarget(Pose start)
        {
            if (LiveCount != 0) return;
            var prefab = PracticePrefab(roster);
            if (!prefab) return;
            Vector3 eye = player.Position;
            Vector3 forward = registry.PlayerRoot ? registry.PlayerRoot.forward : start.rotation * Vector3.forward;
            forward = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            Vector3 best = default;
            float score = float.NegativeInfinity;
            foreach (var point in spawnPoints)
            {
                Vector3 gap = point - eye;
                gap.y = 0f;
                float distance = gap.magnitude;
                if (distance < 4f || distance > 12f) continue;
                float facing = Vector3.Dot(forward, gap / distance);
                float quality = facing - Mathf.Abs(distance - 7.5f) * .023f;
                if (facing < .68f || quality <= score || !HasOpenApproach(point, gap, distance)) continue;
                if (Physics.Linecast(eye + Vector3.up, point + Vector3.up * 2.25f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                score = quality;
                best = point;
            }
            if (float.IsNegativeInfinity(score)) return;
            // A single hop for the second drone only. Check the whole path
            // before enabling its collider, including awnings over the lane.
            airLessonClear=!Physics.CheckCapsule(best+Vector3.up*2.35f,best+Vector3.up*4.9f,.62f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            airLessonStart=waveElapsed;
            airLessonFloor=best.y;
            practiceTargetId = Spawn(prefab, best, stageBoss: false, practice: true);
            foreach (var slot in slots)
            {
                if (slot.id != practiceTargetId || slot.id == 0) continue;
                slot.actor.transform.position += Vector3.up * 1.1f;
                airLessonBase=slot.actor.transform.position.y;
                Physics.SyncTransforms();
                break;
            }
        }

        void LiftLessonDrone(AlleyMachine actor,float dt)
        {
            // The lesson changes only this actor's altitude in its open lane.
            // Aim, horizontal movement, timing, pellets and hit tests stay live.
            float rise=waveElapsed-airLessonStart<=1.44f
                ? Mathf.Clamp(player.Position.y-airLessonFloor-1.03f,0f,2.28f) : 0f;
            Vector3 p=actor.transform.position;
            float y=Mathf.MoveTowards(p.y,airLessonBase+rise,dt*9.2f);
            if (Mathf.Approximately(p.y,y)) return;
            p.y=y;
            actor.transform.position=p;
        }

        public int SpawnNormal()
        {
            int index = PickMachine();
            return index >= 0 && TryPickSpawnPoint(out var at) ? SpawnRegular(index, at) : 0;
        }

        public int SpawnNormalAt(Vector3 floorPosition)
        {
            int index = PickMachine();
            return index >= 0 ? SpawnRegular(index, floorPosition) : 0;
        }

        int PickMachine()
        {
            int available = -1;
            for (int offset = 0; offset < roster.Length; offset++)
            {
                int index = (rosterCursor + offset) % roster.Length;
                if (!roster[index] || (index < machineUnlockSeconds.Length && machineUnlockSeconds[index] > waveElapsed)) continue;
                // Give a newly unlocked machine the first free slot, then return to rotation.
                if (machineIntroduced.Length == 0 || !machineIntroduced[index]) return index;
                if (available < 0) available = index;
            }
            return available;
        }

        int SpawnRegular(int index, Vector3 floorPosition)
        {
            spawnSequence++;
            int id = Spawn(roster[index], floorPosition, stageBoss: false);
            if (id == 0) return 0;
            rosterCursor = (index + 1) % roster.Length;
            if (machineIntroduced.Length > 0) machineIntroduced[index] = true;
            return id;
        }

        public void SpawnStageBoss(Vector3 fallback)
        {
            if (BossScheduled || !stageBossPrefab || !InCombat()) return;
            if (!TryPickSpawnPoint(out var at)) at = fallback;
            int id = Spawn(stageBossPrefab, at, true);
            if (id == 0) return;
            BossScheduled = true;
            BossSpawnCount++;
            StageBossId = id;
            BossSpawned?.Invoke(id);
        }

        void SamplePlayerTravel(float dt)
        {
            Vector3 position = player.Position;
            Vector3 step = position - lastPlayerPosition;
            step.y = 0f;
            lastPlayerPosition = position;
            // A stage transition or test teleport must not select an arbitrary pursuit direction.
            if (!hasPlayerSample || step.sqrMagnitude > 9f)
            {
                hasPlayerSample = true;
                travelVelocity = travelDirection = Vector3.zero;
                return;
            }
            travelVelocity = Vector3.Lerp(travelVelocity, step / dt, 1f - Mathf.Exp(-5f * dt));
            travelDirection = travelVelocity.sqrMagnitude >= 6.25f ? travelVelocity.normalized : Vector3.zero;
        }

        void RepositionDistantEnemy(float dt)
        {
            if (spawnPoints.Count == 0) return;
            cutoffDelay = Mathf.Max(0f, cutoffDelay - dt);
            repositionDelay -= dt;
            if (repositionDelay > 0f) return;
            repositionDelay = RepositionInterval;

            Slot distant = null, trailer = null;
            Vector3 cat = player.Position;
            float farthest = RepositionDistance * RepositionDistance;
            float trailerDistance = ClosedTrailDistance;
            int trailingCount = 0;
            bool haveAhead = false;
            bool canCutOff = cutoffDelay <= 0f && travelDirection != Vector3.zero;
            foreach (var slot in slots)
            {
                if (slot.id == 0) continue;
                Vector3 gap = slot.actor.transform.position - cat;
                gap.y = 0f;
                bool tracking = slot.actor.Phase == MachinePhase.Tracking;
                if (tracking && gap.sqrMagnitude > farthest)
                {
                    farthest = gap.sqrMagnitude;
                    distant = slot;
                }
                if (slot.Boss || !canCutOff || gap.sqrMagnitude < .01f) continue;
                float distance = gap.magnitude;
                float projection = Vector3.Dot(gap, travelDirection) / distance;
                if (distance <= RepositionRange && projection > .25f) haveAhead = true;
                if (projection > -.40f) continue;
                trailingCount++;
                if (!tracking || distance <= trailerDistance || (distance < OpenTrailDistance &&
                    HasOpenApproach(slot.actor.transform.position, gap, distance))) continue;
                trailerDistance = distance;
                trailer = slot;
            }

            if (trailer != null && trailingCount >= 2 && !haveAhead &&
                TryPickSpawnPoint(out var cutoff, repositioning: true, cutoff: true))
            {
                cutoffDelay = CutoffCooldown;
                Redeploy(trailer, cutoff);
            }
            else if (distant != null && TryPickSpawnPoint(out var at, repositioning: true)) Redeploy(distant, at);
        }

        void Redeploy(Slot slot, Vector3 position)
        {
            // Reuse the same target registration, health, and wave count.
            if (slot == patient || slot == repairer) StopRepair();
            slot.ResetPlan();
            slot.actor.Wake(position, unchecked(seed + slot.id * 13 + spawnPickOrder * 7), chaseSpeed);
            if (slot.Boss) slot.actor.ConfigureCompactor(district);
            Physics.SyncTransforms();
        }

        void TickRoofPressure(float dt)
        {
            roofCooldown = Mathf.Max(0f, roofCooldown - dt);
            roofProbeDelay -= dt;
            if (roofProbeDelay > 0f) return;
            roofProbeDelay = RoofProbeInterval;

            Vector3 cat = player.Position;
            if (!Physics.Raycast(cat + Vector3.up * .2f, Vector3.down, out var roof, .48f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || roof.normal.y < .75f ||
                roof.collider.GetComponentInParent<RopeSwingSurface>() is not { } building ||
                roof.point.y - building.transform.position.y < 1.8f)
            {
                roofDwell = 0f;
                return;
            }
            roofDwell += RoofProbeInterval;
            if (roofDwell < RoofDwell || roofCooldown > 0f) return;

            Slot attacker = null, flyer = null;
            float closest = RoofAttackRange * RoofAttackRange;
            float nearestFlight = Mathf.Min(closest,14f*14f);
            foreach (var slot in slots)
            {
                if (slot.id == 0 || slot.Boss || slot.actor.Phase != MachinePhase.Tracking) continue;
                Vector3 gap = roof.point - slot.actor.transform.position;
                if (gap.y < 1.5f) continue;
                float distance = gap.x * gap.x + gap.z * gap.z;
                if (distance>=2.1f*2.1f && distance<nearestFlight && slot.actor.CanPeek(roof.point))
                {
                    nearestFlight=distance;
                    flyer=slot;
                }
                if (distance >= closest) continue;
                closest = distance;
                attacker = slot;
            }
            if (flyer!=null)
            {
                attacker=flyer;
                flyer.actor.RiseAtRoof(roof.point);
            }
            else if (attacker!=null) attacker.actor.StartRoofStrike(roof.point);
            else return;
            AnnounceMark(attacker, roof.point);
            roofCooldown = RoofPressureInterval;
        }

        void TickStreetPressure(float dt)
        {
            streetCooldown = Mathf.Max(0f, streetCooldown - dt);
            streetProbeDelay -= dt;
            if (streetCooldown > 0f || streetProbeDelay > 0f || travelDirection == Vector3.zero) return;
            streetProbeDelay = RoofProbeInterval;

            Vector3 cat = player.Position;
            float seconds = district<=2 ? .81f : AlleyMachine.CutoffWarningSeconds;
            Vector3 lead = Vector3.ClampMagnitude(travelVelocity, chaseSpeed * 1.2f) * seconds;
            Vector3 aim = cat + lead;
            if (!Physics.Raycast(aim + Vector3.up * .45f, Vector3.down, out var floor, .85f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || floor.normal.y < .75f ||
                floor.collider.GetComponentInParent<RopeSwingSurface>() || !HasOpenApproach(aim, lead, lead.magnitude)) return;

            Slot attacker = null;
            float closest = StreetReach;
            foreach (var slot in slots)
            {
                if (slot.id == 0 || slot.Boss || slot.actor.Phase != MachinePhase.Tracking) continue;
                Vector3 fromCat = slot.actor.transform.position - cat;
                if (Mathf.Abs(fromCat.y) > 1.65f || Vector3.Dot(fromCat, travelDirection) < 1.75f) continue;
                Vector3 fromMarker = floor.point - slot.actor.transform.position;
                fromMarker.y = 0f;
                float range = fromMarker.magnitude;
                if (range >= closest || !HasOpenApproach(floor.point, fromMarker, range)) continue;
                closest = range;
                attacker = slot;
            }
            if (attacker == null) return;

            attacker.actor.StartCutoffStrike(floor.point,seconds);
            AnnounceMark(attacker,floor.point);
            streetCooldown = district<=2 ? 3.25f : StreetPressureInterval;
        }

        void AnnounceMark(Slot attacker, Vector3 point)
        {
            ReserveAttack(attacker);
            windupCooldown = district<=2 ? .42f : .26f;
            Cue?.Invoke(NightCue.DroneWarning,point,.52f,41);
        }

        bool TryPickSpawnPoint(out Vector3 at, bool repositioning = false, bool cutoff = false)
        {
            at = default;
            if (spawnPoints.Count == 0) return false;
            Vector3 cat = player.Position;
            Array.Clear(nearbyByDirection, 0, nearbyByDirection.Length);
            foreach (var slot in slots)
            {
                if (slot.id == 0) continue;
                Vector3 gap = slot.actor.transform.position - cat;
                gap.y = 0f;
                if (gap.sqrMagnitude <= RepositionRange * RepositionRange) nearbyByDirection[DirectionOf(gap)]++;
            }
            int start = random.Next(spawnPoints.Count), selected = -1, nearest = -1, farthest = -1;
            float nearestDistance = float.PositiveInfinity, farthestDistance = -1f;
            float maxDistance = repositioning ? Mathf.Min(tuning.maxSpawnDistance, RepositionRange) : tuning.maxSpawnDistance;
            float minDistance = cutoff ? Mathf.Max(tuning.minSpawnDistance, CutoffMinRange) : tuning.minSpawnDistance;
            float desiredDistance = Mathf.Lerp(minDistance, maxDistance, .3f + (float)random.NextDouble() * .2f);
            var best = (obstructed: true, pressure: int.MaxValue, lastUsed: int.MaxValue, distanceError: float.PositiveInfinity);
            for (int i = 0; i < spawnPoints.Count; i++)
            {
                int index = (start + i) % spawnPoints.Count;
                Vector3 point = spawnPoints[index];
                Vector3 gap = point - cat;
                gap.y = 0f;
                float distance = gap.magnitude;
                if (SpawnPointOccupied(point)) continue;
                if (distance >= minDistance && distance < nearestDistance) { nearestDistance = distance; nearest = index; }
                if (distance > farthestDistance) { farthestDistance = distance; farthest = index; }
                if (distance < minDistance || distance > maxDistance) continue;

                float projection = distance > .01f ? Vector3.Dot(gap, travelDirection) / distance : 0f;
                int direction = DirectionOf(gap);
                if (cutoff && (projection < .27f || nearbyByDirection[direction] > 1)) continue;
                bool obstructed = !HasOpenApproach(point, gap, distance);
                if (cutoff && obstructed) continue;
                // Prefer open roads and reinforce thin sectors. Account for where the player is going.
                int pressure = nearbyByDirection[direction] * 2 + (projection < -.20f ? 3 : projection > .33f ? 0 : 1);
                var candidate = (obstructed, pressure,
                    lastUsed: lastSpawnByDirection[direction], distanceError: Mathf.Abs(distance - desiredDistance));
                if (candidate.CompareTo(best) >= 0) continue;
                best = candidate;
                selected = index;
            }
            if (selected < 0)
            {
                if (repositioning) return false;
                selected = nearest >= 0 ? nearest : farthest;
            }
            if (selected < 0) return false;
            at = spawnPoints[selected];
            lastSpawnByDirection[DirectionOf(at - cat)] = ++spawnPickOrder;
            return true;
        }

        static int DirectionOf(Vector3 gap) => Mathf.Abs(gap.x) > Mathf.Abs(gap.z)
            ? (gap.x > 0f ? 1 : 3)
            : (gap.z > 0f ? 0 : 2);

        bool SpawnPointOccupied(Vector3 point)
        {
            foreach (var slot in slots)
            {
                if (slot.id == 0) continue;
                Vector3 delta = slot.actor.transform.position - point;
                if (delta.x * delta.x + delta.z * delta.z < 2.25f) return true;
            }
            return false;
        }

        bool HasOpenApproach(Vector3 point, Vector3 gap, float distance)
        {
            if (distance < .01f) return true;
            int count = Physics.SphereCastNonAlloc(point + Vector3.up * .85f, .28f, -gap / distance,
                approachHits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var collider = approachHits[i].collider;
                if (!collider || collider is CharacterController || registry.TryGetTargetId(collider, out _)) continue;
                return false;
            }
            return true;
        }

        internal bool HasStreetAccess(Vector3 point)
        {
            Vector3 gap = point - player.Position;
            gap.y = 0f;
            return HasOpenApproach(point, gap, gap.magnitude);
        }

        int Spawn(GameObject prefab, Vector3 floorPosition, bool stageBoss, bool practice = false)
        {
            if (!prefab || !InCombat()) return 0;
            Slot slot = null;
            foreach (var candidate in slots)
                if (candidate.prefab == prefab && candidate.id == 0 && candidate.dominoRank == 0 &&
                    candidate.retiredFor >= RetireSeconds) { slot = candidate; break; }
            slot ??= CreateSlot(prefab);
            if (slot == null) return 0;
            slot.ResetPlan();
            slot.actor.gameObject.SetActive(true);
            slot.repaired = slot.repairUsed = false;
            slot.actor.Wake(floorPosition, seed + (slots.IndexOf(slot) + 1) * 13 + spawnSequence * 7, chaseSpeed);
            if (practice)
            {
                Vector3 facing = player.Position - floorPosition;
                facing.y = 0f;
                if (facing.sqrMagnitude > .001f) slot.actor.transform.rotation = Quaternion.LookRotation(facing);
            }
            slot.hp = practice ? 1 : Mathf.Max(1, stageBoss ? Mathf.RoundToInt(slot.actor.MaxHealth * bossHealthScale) : slot.actor.MaxHealth);
            slot.actor.BeginHealthDisplay(slot.hp);
            slot.stageBoss = stageBoss;
            if (stageBoss) slot.actor.ConfigureCompactor(district);
            slot.retiredFor = 0f;
            slot.id = registry.RegisterBody(slot, slot.colliders);
            Physics.SyncTransforms();
            return slot.id;
        }

        Slot CreateSlot(GameObject prefab)
        {
            var instance = UnityEngine.Object.Instantiate(prefab, pool);
            var actor = instance.GetComponent<AlleyMachine>();
            if (!actor)
            {
                Debug.LogError($"{prefab.name}에 AlleyMachine이 없어 적으로 쓸 수 없습니다.", prefab);
                instance.SetActive(false);
                return null;
            }
            var slot = new Slot
            {
                owner = this, prefab = prefab, actor = actor,
                colliders = instance.GetComponentsInChildren<Collider>(true), retiredFor = RetireSeconds
            };
            slot.hurtPlayer = slot.HurtPlayer;
            slots.Add(slot);
            return slot;
        }

        /// <summary>퇴장 연출이 끝난 것으로 보고 빈 슬롯을 바로 재사용할 수 있게 한다. 플레이 중에는 Tick이 같은 일을 한다.</summary>
        public void SettleRetired()
        {
            foreach (var slot in slots)
            {
                if (slot.id != 0 || (slot.retiredFor >= RetireSeconds && slot.dominoRank == 0)) continue;
                slot.dominoRank = 0;
                slot.retiredFor = RetireSeconds;
                slot.actor.gameObject.SetActive(false);
            }
        }

        public bool TryGetHealth(int id, out int hp)
        {
            foreach (var slot in slots)
                if (slot.id == id && id != 0) { hp = slot.hp; return true; }
            hp = 0;
            return false;
        }

        HitResult Hit(Slot slot, int damage, int dominoRank, bool dominoEcho = false)
        {
            if (slot.id == 0) return HitResult.Rejected;
            if (slot == repairer) StopRepair();
            if (slot.Boss && slot.actor.Exposed && !dominoEcho) damage += damage / 2;
            int appliedDamage = Mathf.Min(slot.hp, damage);
            slot.hp -= appliedDamage;
            slot.actor.ShowDamage(appliedDamage, slot.hp);
            if (slot.hp > 0)
            {
                if(appliedDamage>0) slot.actor.InterruptPeek();
                slot.actor.React(false);
                Cue?.Invoke(NightCue.EnemyHit, slot.actor.Anchor, .44f, 106);
                return HitResult.Damaged;
            }
            Defeat(slot, dominoRank, dominoEcho);
            return HitResult.Killed;
        }

        bool Kick(Slot slot)
        {
            if (slot.id == 0 || slot.Boss) return false;
            if (practicing && slot.id == practiceTargetId && !followUpOffered)
                followUpPending = followUpOffered = true;
            slot.actor.React(true);
            slot.actor.ShowDamage(slot.hp, 0);
            Defeat(slot);
            return true;
        }

        // 샷건과 발차기 처형이 모두 이 한 경로로 모인다.
        void Defeat(Slot slot, int dominoRank = 0, bool dominoEcho = false)
        {
            if (slot.id == 0) return;
            if (slot == repairer || slot == patient) StopRepair();
            bool boss = slot.Boss, stageBoss = slot.stageBoss;
            // 살아 있음 표시와 타깃 등록을 먼저 내린 뒤 연출·드롭을 실행한다.
            registry.Unregister(slot.id);
            slot.id = 0;
            slot.hp = 0;
            slot.stageBoss = false;
            slot.retiredFor = 0f;
            slot.dominoRank = boss ? 0 : dominoRank;
            slot.dominoEcho = dominoEcho;
            Cue?.Invoke(NightCue.EnemyDestroyed, slot.actor.Anchor, boss ? .55f : .40f, 74);
            slot.actor.Retire();
            if (boss)
            {
                if (stageBoss) StageBossDefeated?.Invoke();
                return;
            }
            Kills++;
            KillsChanged?.Invoke();
        }

        void TickDomino()
        {
            for (int source = 0; source < slots.Count && InCombat(); source++)
            {
                var fallen = slots[source];
                if (fallen.dominoRank == 0 || !fallen.actor.RetirementLanded) continue;

                int rank = fallen.dominoRank;
                int echoRank = fallen.dominoEcho ? 0 : rank;
                fallen.dominoRank = 0;
                Vector3 origin = fallen.actor.RetirementImpact;
                var (radius, damage) = ScrapDomino.BurstAtRank(rank);
                DominoBurst?.Invoke(origin, radius);
                Physics.SyncTransforms();
                for (int i = 0; i < slots.Count && InCombat(); i++)
                {
                    var nearby = slots[i];
                    if (nearby.id != 0 && registry.BlastReaches(origin, nearby.Anchor, radius, nearby.id))
                        Hit(nearby, damage, echoRank, dominoEcho: true);
                }
            }
        }
    }
}
