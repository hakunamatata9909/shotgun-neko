using System;
using ShotgunNeko.Contracts;
using UnityEngine;

namespace ShotgunNeko.World
{
    [Serializable]
    public sealed class RunTuning
    {
        [Min(1)] public int finalStage = 5;
        public int citySeed = 1887;
        public float fallRescueHeight = -5f;
        [Min(0f)] public float catnipLift = .55f;
    }

    /// <summary>
    /// B07(진행 상태)과 B01(초기 상태). 진행 상태를 소유하고 A에 IRunFlow로 공개한다.
    /// 상태를 완전히 기록한 뒤에만 Changed를 발행한다.
    /// </summary>
    public sealed class RunDirector : IRunFlow
    {
        const float DefaultDuration = 60f, FirstMidReward = 12f, DefaultMidReward = 20f, DefaultBossLead = 15f;
        const float OpeningPracticeSeconds = 6f;
        readonly IPlayer player;
        readonly TargetRegistry registry;
        readonly EnemyDirector enemies;
        readonly RewardField rewards;
        readonly StageSource stages;
        readonly RunTuning tuning;
        readonly WaveTable waves;
        Pose spawn;
        Vector3 practiceRopePoint;
        bool starting, choosing, midRewardDropped, practiceAvailable, hasPracticeRopePoint;
        bool goldDropped, exchanged, compactorClaimed;
        public int Tickets { get; private set; }
        public bool IsSprint { get; private set; }
        public bool CanExchange => Current.Phase == RunPhase.ChoosingUpgrade && Tickets > 0 && !exchanged;
        float elapsed, deliveryIn;

        public RunState Current { get; private set; } = new(RunPhase.Intro, 1, 1);
        public event Action<RunState> Changed;
        internal event Action<string> Notice;
        internal void Notify(string message) => Notice?.Invoke(message);
        /// <summary>도시가 바뀌거나 런이 끝날 때마다 증가한다. 이전 세대의 콜백을 걸러내는 데 쓴다.</summary>
        public int Generation { get; private set; }
        public Pose Spawn => spawn;
        public int FinalStage => waves && waves.Count > 0 ? waves.Count : Mathf.Max(1, tuning.finalStage);
        public float WaveDuration { get; private set; } = DefaultDuration;
        public float MidRewardSeconds { get; private set; } = DefaultMidReward;
        public float BossStartSeconds { get; private set; }
        public float TimeRemaining => WaveDuration - elapsed;
        public bool OpeningPractice => practiceAvailable && Current.Stage == 1 && IsFighting() && elapsed < OpeningPracticeSeconds;
        public int CatnipRewardsChosen { get; private set; }
        public int CatnipForRescue { get; private set; }
        public bool LastStand => Current.Stage == FinalStage && FinalStage > 1;
        /// <summary>현재 스테이지의 도시 배치. 런을 시작하기 전에는 null이다.</summary>
        public StageLayout Layout { get; private set; }
        // Locations are deterministic per map. Retry keeps the same five
        // districts. Only a deliberate change on a campaign receipt rotates them.
        static readonly int[] RouteOffsets = { 0,2324,6466,7714 };
        public static int RouteCount => RouteOffsets.Length;
        public int RouteNumber { get; private set; } = 1;
        public int NextRouteNumber => RouteNumber % RouteCount + 1;
        public static int RouteSeed(int citySeed,int routeNumber) =>
            unchecked(citySeed + RouteOffsets[routeNumber-1]);
        public int SeedOf(int stage) => SeedFor(RouteSeed(tuning.citySeed,RouteNumber),stage);
        public static int SeedFor(int citySeed, int stage) => unchecked(citySeed + stage * 431);

        public bool TryGetPracticeRopePoint(out Vector3 point)
        {
            bool available = Current.Stage == 1 && IsFighting() && hasPracticeRopePoint;
            point = available ? practiceRopePoint : default;
            return available;
        }

        public bool TryGetPracticeTargetPoint(out Vector3 point)
        {
            point = default;
            if (Current.Stage != 1 || !IsFighting() || !registry.TryGetRopeTarget(enemies.PracticeTargetId, out var target)) return false;
            point = target.Anchor;
            return true;
        }

        public RunDirector(IPlayer player, TargetRegistry registry, EnemyDirector enemies, RewardField rewards,
            StageSource stages, RunTuning tuning, WaveTable waves = null)
        {
            this.waves = waves;
            this.player = player;
            this.registry = registry;
            this.enemies = enemies;
            this.rewards = rewards;
            this.stages = stages;
            this.tuning = tuning ?? new RunTuning();
            registry.InCombat = IsFighting;
            enemies.InCombat = IsFighting;
            enemies.StageBossDefeated += OnStageBossDefeated;
            enemies.BossSpawned += OnBossSpawned;
            player.Died += OnPlayerDied;
        }

        public void Dispose()
        {
            enemies.StageBossDefeated -= OnStageBossDefeated;
            enemies.BossSpawned -= OnBossSpawned;
            player.Died -= OnPlayerDied;
        }

        bool InCombat() => Current.Phase == RunPhase.Combat;
        bool IsFighting() => InCombat() && TimeRemaining > 0f;

        void Publish(RunPhase phase, int stage, UpgradeOffer offer = null)
        {
            Current = new RunState(phase, stage, 1, offer);
            Changed?.Invoke(Current);
        }

        public bool TryStartRun() => Begin(false,RouteNumber);
        public bool TryStartSprint() => Begin(true,1);
        public bool CanStartNextRoute => !IsSprint && stages is GeneratedCityStage &&
            Current.Phase is (RunPhase.GameOver or RunPhase.Cleared);
        public bool TryStartNextRoute() => CanStartNextRoute && Begin(false,NextRouteNumber);

        public bool TryReturnToTitle()
        {
            if (starting || choosing || Current.Phase is RunPhase.Intro or RunPhase.ChoosingUpgrade) return false;
            starting = true;
            try
            {
                Generation++;
                enemies.Clear();
                rewards.Clear();
                registry.Clear();
                Layout = null;
                IsSprint = false;
                RouteNumber = 1;
                Tickets = CatnipRewardsChosen = CatnipForRescue = 0;
                deliveryIn = float.PositiveInfinity;
                elapsed = 0;
                Publish(RunPhase.Intro, 1);
                return true;
            }
            finally { starting = false; }
        }

        bool Begin(bool sprint,int routeNumber)
        {
            if (starting || choosing) return false;
            var phase = Current.Phase;
            if (phase != RunPhase.Intro && phase != RunPhase.GameOver && phase != RunPhase.Cleared) return false;
            starting = true;
            try
            {
                // 이전 타깃·드롭·제안·적을 정리하고, BeginRun 뒤에 Combat을 공개한다.
                IsSprint = sprint;
                RouteNumber = routeNumber;
                Tickets = 0;
                PrepareStage(1);
                player.BeginRun(spawn);
                Publish(RunPhase.Combat, 1);
                return true;
            }
            finally { starting = false; }
        }

        void PrepareStage(int stage)
        {
            Generation++;
            CatnipRewardsChosen = 0;
            CatnipForRescue = 0;
            elapsed = 0f;
            goldDropped = exchanged = compactorClaimed = false;
            deliveryIn = float.PositiveInfinity;
            midRewardDropped = false;
            enemies.Clear();
            rewards.Clear();
            registry.Clear();
            int seed = SeedOf(stage);
            var layout = stages.Build(stage, seed);
            Layout = layout;
            spawn = layout.Spawn;
            rewards.PlaceTreats(layout.TreatSites, rewards.TreatChance, new System.Random(seed ^ 0x5eed));
            var wave = waves ? waves.For(stage) : null;
            WaveDuration = !IsSprint && wave != null && wave.durationSeconds >= 1f ? wave.durationSeconds : DefaultDuration;
            MidRewardSeconds = Mathf.Clamp(wave?.midRewardSeconds ?? (stage == 1 ? FirstMidReward : DefaultMidReward), 0f, WaveDuration);
            BossStartSeconds = Mathf.Clamp(WaveDuration - (wave?.bossLeadSeconds ?? DefaultBossLead), 0f, WaveDuration);
            enemies.BeginStage(layout.EnemySpawns, seed, wave, stage);
            Physics.SyncTransforms();
            practiceAvailable = false;
            practiceRopePoint = default;
            hasPracticeRopePoint = false;
            if (stage == 1 && layout.Route.Count > 1 && stages is GeneratedCityStage generated)
            {
                practiceAvailable = true;
                hasPracticeRopePoint = generated.TryGetPracticeRopePoint(spawn, out practiceRopePoint);
            }
        }

        public bool TryExchangeOffer(int offerId)
        {
            if (choosing || !CanExchange || Current.Offer == null || Current.Offer.Id != offerId || !player.IsAlive) return false;
            choosing = true;
            try
            {
                var next = rewards.Exchange(Current.Offer);
                if (next == null) return false;
                Tickets--;
                exchanged = true;
                Publish(RunPhase.ChoosingUpgrade, Current.Stage, next);
                return true;
            }
            finally { choosing = false; }
        }

        public bool TryChooseUpgrade(int offerId, int optionIndex)
        {
            var offer = Current.Offer;
            if (choosing || Current.Phase != RunPhase.ChoosingUpgrade || offer == null || offer.Id != offerId ||
                (uint)optionIndex >= (uint)offer.Options.Count || !player.IsAlive) return false;
            choosing = true;
            try
            {
                // 적용에 실패하면 같은 제안을 그대로 유지한다.
                if (!player.TryApplyUpgrade(offer.Options[optionIndex])) return false;
                int stage = Current.Stage;
                CatnipRewardsChosen++;
                if (deliveryIn <= 0f) deliveryIn = .65f;
                if (TimeRemaining > 0f || CatnipRewardsChosen < 2)
                {
                    Publish(RunPhase.Combat, stage);
                    return true;
                }
                if (stage >= FinalStage)
                {
                    Generation++;
                    Publish(RunPhase.Cleared, stage);
                    return true;
                }
                PrepareStage(stage + 1);
                player.MoveToSpawn(spawn);
                Publish(RunPhase.Combat, stage + 1);
                return true;
            }
            finally { choosing = false; }
        }

        Vector3 RewardGround()
        {
            bool midOnGround = rewards.TryGetCatnipPosition(false, out var mid);
            Vector3 best = spawn.position;
            float nearest = float.PositiveInfinity;
            // Layout.Zones follows a suggested route. The player can be several
            // streets away, so consider nearby open intersections on every road.
            foreach (var site in Layout.Zones) Test(site);
            if (stages is GeneratedCityStage || Layout.Zones.Count == 0)
                foreach (var site in Layout.EnemySpawns) Test(site);
            return best;

            void Test(Vector3 site)
            {
                if (midOnGround && (mid - site).sqrMagnitude < 4f) return;
                Vector3 gap = site - player.Position;
                float distance = gap.x * gap.x + gap.z * gap.z;
                if (distance < 6.25f || distance >= nearest) return;
                if (stages is GeneratedCityStage && !enemies.HasStreetAccess(site)) distance += 18f * 18f;
                if (distance >= nearest) return;
                best = site;
                nearest = distance;
            }
        }

        void TickSurvival(float dt)
        {
            if (dt <= 0f || TimeRemaining <= 0f) return;
            int openingLimit = Current.Stage == 1 && elapsed < FirstMidReward ? (elapsed < OpeningPracticeSeconds ? 3 : 6) : int.MaxValue;
            enemies.Tick(Mathf.Min(dt, TimeRemaining), openingLimit, elapsed, OpeningPractice ? spawn : null);
            if (!IsFighting()) return;
            elapsed = Mathf.Min(WaveDuration, elapsed + dt);

            if (!IsSprint && !midRewardDropped && elapsed >= MidRewardSeconds)
            {
                midRewardDropped = true;
                rewards.DropCatnip(RewardGround(), boss: false, lift: tuning.catnipLift);
                Notify("초록 빛기둥의 캣닢을 주워 증강 선택");
            }

            if (LastStand && !goldDropped && elapsed >= BossStartSeconds)
            {
                goldDropped = true;
                rewards.DropCatnip(RewardGround(), boss: true, lift: tuning.catnipLift);
                deliveryIn = 4.25f;
            }
            if (TimeRemaining <= 0f)
            {
                enemies.EndWave();
                if (LastStand || IsSprint)
                {
                    // Enter the reunion exactly once, even after a large time step.
                    // Leftover leaves are souvenirs. There is no post-game card.
                    CatnipForRescue = rewards.CatnipCount;
                    rewards.DiscardCatnip();
                    Generation++;
                    Publish(RunPhase.Cleared, Current.Stage);
                    return;
                }
                rewards.DropCatnip(RewardGround(), boss: true, lift: tuning.catnipLift);
                deliveryIn = 2.15f;
                // Pay once on the crossing of zero, still in Combat. A card
                // choice, return animation or new map cannot repeat this heal.
                int recovered = stages is GeneratedCityStage ? player.Heal(2) : 0;
                Notify(recovered>0 ? $"생존 성공! 체력 +{recovered}  ·  캣닢 배달 중" : "생존 완료! 남은 캣닢은 곧 날아와");
                return;
            }
            if (elapsed >= BossStartSeconds) enemies.SpawnStageBoss(spawn.position);
        }

        void OnBossSpawned(int _) => Notify(LastStand ? "마지막 압축기! 금색 캣닢으로 강화" : "골목 압축기 등장");
        void OnStageBossDefeated()
        {
            if (!IsFighting() || compactorClaimed) return;
            compactorClaimed = true;
            int recovered = player.Heal(2);
            if (IsSprint)
            {
                Notify(recovered > 0 ? $"보스 격파 · 체력 +{recovered}" : "압축기 격파!");
                return;
            }
            if (Current.Stage < FinalStage) Tickets++;
            string bonus = Current.Stage == FinalStage ? "금메달 획득!" : "증강 교환권 +1";
            Notify(recovered > 0 ? $"보스 격파 · 체력 +{recovered} · {bonus}" : $"보스 격파 · {bonus}");
        }

        void OnPlayerDied()
        {
            if (Current.Phase != RunPhase.Combat && Current.Phase != RunPhase.ChoosingUpgrade) return;
            if (Debug.isDebugBuild)
            {
                var attacker = enemies.DamagingMachine;
                string cause = attacker ? $"{attacker.Kind}/{attacker.Phase}" : "non-enemy";
                int requestedSeed = SeedOf(Current.Stage);
                int usedSeed = stages is GeneratedCityStage generated && generated.LastReport != null ? generated.LastReport.UsedSeed : requestedSeed;
                Debug.Log($"NEKO_RUN_END wave={Current.Stage} elapsed={elapsed:F2} seed={requestedSeed} usedSeed={usedSeed} cause={cause} position={player.Position:F2}");
            }
            // 활성 보상과 예약된 진행을 폐기한다. 남은 드롭이나 보스 사망 콜백이 웨이브를 넘기지 못한다.
            Generation++;
            rewards.DiscardCatnip();
            Publish(RunPhase.GameOver, Current.Stage);
        }

        public void Tick(float dt, float time)
        {
            if (!InCombat()) return;
            bool hadDelivery = !float.IsPositiveInfinity(deliveryIn);
            TickSurvival(dt);
            if (!InCombat()) return;
            if (hadDelivery && dt > 0f && rewards.CatnipCount > 0)
            {
                deliveryIn -= dt;
                if (deliveryIn <= 0f) rewards.ReturnNext(dt);
            }
            rewards.Animate(time);
            if (rewards.TryCollectCatnip(out var offer, firstReward: Current.Stage == 1 && CatnipRewardsChosen == 0))
            {
                exchanged = false;
                Publish(RunPhase.ChoosingUpgrade, Current.Stage, offer);
                return;
            }
            rewards.CollectTreats();
            if (player.IsAlive && player.Position.y < tuning.fallRescueHeight) player.MoveToSpawn(spawn);
        }
    }
}
