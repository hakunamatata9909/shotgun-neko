using System.Collections;
using ShotgunNeko.Contracts;
using ShotgunNeko.Night;
using UnityEngine;

namespace ShotgunNeko.World
{
    /// <summary>
    /// B01. 통합 씬의 합성 지점. 플레이어 소켓과 도시·적·보상·진행을 한곳에서 연결한다.
    /// 플레이어와 월드는 서로의 구체 클래스나 GameObject 이름을 찾지 않고, 여기서 넘겨받은 계약만 쓴다.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed partial class CityWorld : MonoBehaviour
    {
        [SerializeField] PlayerSocket playerSocket;
        [SerializeField] StageSource stage;
        [SerializeField] Transform enemyPool, pickupPool;
#if UNITY_EDITOR || NEKO_WEB_REHEARSAL
        internal Transform PilotEnemies => enemyPool;
        internal Transform PilotPickups => pickupPool;
#endif
        [Header("적")]
        [SerializeField] GameObject[] machinePrefabs;
        [SerializeField] GameObject bossPrefab;
        [SerializeField] EnemyTuning enemyTuning = new();
        [Tooltip("스테이지별 적 구성. 비워 두면 위의 프리팹과 기본값만 쓴다.")]
        [SerializeField] WaveTable waves;
        [Header("보상")]
        [SerializeField] GameObject catnipPrefab;
        [SerializeField] GameObject treatPrefab;
        [SerializeField] RewardTuning rewardTuning = new();
        [Header("진행")]
        [SerializeField] RunTuning runTuning = new();

        bool built;
        UpgradeShockwaves shockwaves;
        NightAudio sounds;
        int audibleDistrict;
        MarketLighting lightingClock;
        public TargetRegistry Registry { get; private set; }
        public EnemyDirector Enemies { get; private set; }
        public RewardField Rewards { get; private set; }
        public RunDirector Run { get; private set; }
        public PlayerSocket Socket => playerSocket;
        public WaveTable Waves => waves;
        internal NightAudio Sounds => sounds;
        public IRunFlow Flow { get { Initialize(); return Run; } }
        public IWorldTargets Targets { get { Initialize(); return Registry; } }

        void Awake() => Initialize();

        IEnumerator Start()
        {
            // Let the start screen render before allocating one opening machine per frame.
            yield return null;
            if (sounds) sounds.WarmOpening();
            foreach (var prefab in Enemies.OpeningPrefabs(waves ? waves.For(1) : null, stage is GeneratedCityStage))
            {
                if (Run.Current.Phase != RunPhase.Intro) yield break;
                Enemies.Prewarm(prefab);
                yield return null;
            }
        }

        /// <summary>여러 번 불러도 한 번만 조립한다. 에디터 검증에서는 플레이 모드 없이 직접 호출한다.</summary>
        public void Initialize()
        {
            if (built) return;
            built = true;
            var player = playerSocket.Player;
            var rules = playerSocket.Rules;
            stage.Configure(rules);
            Registry = new TargetRegistry
            {
                ExecutionReach = () => rules.ExecutionReach,
                PlayerRoot = player is Component component ? component.transform : null
            };
            shockwaves = new UpgradeShockwaves(transform);
            if (Application.isPlaying) sounds = gameObject.AddComponent<NightAudio>();
            if (Application.isPlaying && stage is GeneratedCityStage)
            {
                climber=playerSocket as AlleyPlayerSocket;
                lightingClock = new MarketLighting();
                lightingClock.SetHour(1);
                var contacts = new GameObject("Market ground contacts");
                contacts.transform.SetParent(transform, false);
                contacts.AddComponent<MarketContacts>().Bind(this, Registry.PlayerRoot);
            }
            Enemies = new EnemyDirector(Registry, player, enemyPool, machinePrefabs, bossPrefab, enemyTuning, rules.GroundRunSpeed);
            Enemies.DominoBurst += ShowDominoBurst;
            Enemies.Cue += PlayEnemyCue;
            Enemies.BossSpawned += OnBossEntered;
            Enemies.StageBossDefeated += OnBossEnded;
            Rewards = new RewardField(player, pickupPool, catnipPrefab, treatPrefab, rewardTuning);
            Run = new RunDirector(player, Registry, Enemies, Rewards, stage, runTuning, waves);
            Run.Changed += OnRunChanged;
            if (playerSocket is AlleyPlayerSocket live) live.ConnectCampaign(Run, sounds);
            // 진행 상태가 준비된 뒤에 플레이어를 연결해야 플레이어가 Current로 처음 그릴 수 있다.
            playerSocket.Bind(Registry, Run);
            // Intro 화면에서도 1스테이지 도시가 서 있도록 미리 만든다. 런을 시작하면 같은 시드라 그대로 다시 쓴다.
            stage.Build(1, Run.SeedOf(1));
        }

        void OnDestroy()
        {
            if (!built) return;
            Run.Changed -= OnRunChanged;
            if (playerSocket is AlleyPlayerSocket live && live) live.ConnectCampaign(null, null);
            Run.Dispose();
            Rewards.Dispose();
            Enemies.DominoBurst -= ShowDominoBurst;
            Enemies.Cue -= PlayEnemyCue;
            Enemies.BossSpawned -= OnBossEntered;
            Enemies.StageBossDefeated -= OnBossEnded;
            sign?.Dispose();
            lightingClock?.Dispose();
            shockwaves.Dispose();
            Enemies.Clear();
            Registry.Clear();
        }

        void ShowDominoBurst(Vector3 origin, float radius)
        {
            shockwaves.Show(origin, radius, ScrapDomino.RingColor);
            if (sounds) sounds.PlayAt(NightCue.BossImpact, origin, .42f, 48);
            Run.Notify("고철 도미노!");
        }

        void PlayEnemyCue(NightCue cue, Vector3 point, float volume, int priority)
        {
            if (sounds) sounds.PlayAt(cue, point, volume, priority);
        }

        void OnBossEntered(int id)
        {
            if (sounds) sounds.BossScore(Run.Current.Stage == Run.FinalStage);
        }

        void OnBossEnded()
        {
            if (sounds && Run.Current.Phase == RunPhase.Combat) sounds.DistrictScore(Run.Current.Stage);
        }

        void OnRunChanged(RunState state)
        {
            if (sounds) sounds.DuckScore(state.Phase == RunPhase.ChoosingUpgrade);
            if (state.Phase == RunPhase.Combat)
            {
                if (audibleDistrict != Run.Generation)
                {
                    if (sounds)
                    {
                        sounds.StartDistrict();
                        sounds.DistrictScore(state.Stage);
                    }
                    lightingClock?.SetHour(state.Stage);
                    PlaceFish(state.Stage);
                }
                audibleDistrict = Run.Generation;
                return;
            }
            shockwaves.Clear();
            ClearFish(state.Phase);
            if (!sounds) return;
            sounds.ClearWorldEffects();
            if (state.Phase == RunPhase.ChoosingUpgrade) sounds.Play(NightCue.Catnip, .48f, 45);
            else
            {
                sounds.StopAmbience();
                if (state.Phase == RunPhase.Intro) sounds.StopScore();
                if (state.Phase is RunPhase.Cleared or RunPhase.GameOver)
                    sounds.ResultScore(state.Phase == RunPhase.Cleared);
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (!built || dt <= 0f) return;
            Run.Tick(dt, Time.time);
            if (Run.Current.Phase == RunPhase.Combat)
            {
                shockwaves.Tick(dt);
                TickFish(dt);
            }
        }
    }
}
