using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ShotgunNeko.Contracts;
using ShotgunNeko.Night;
using Pilot = ShotgunNeko.World.Verification.MarketPilot;
using Profile = ShotgunNeko.World.Verification.PilotProfile;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ShotgunNeko.World.Editor
{
    // Runs both wave tables in the same real scene. The driver can only aim, move, shoot,
    // grapple and choose cards. It never gives the player health, kills or pickups.
    public static class CampaignPlaytest
    {
        const string Armed = "neko.campaign-playtest";
        const float FrameTime = 1f / 30f;
        const string BaselineAsset = "Builds/CityFiveWaves/Stage Waves.10-stage.asset";
        static readonly int[] Seeds = { 1887, 2939, 4211, 5377, 6529, 7127, 8353, 9601 };
        static readonly Profile[] Profiles =
        {
            new("backpedal", .24f, .34f, 13f, false, false),
            new("mobile", .15f, .12f, 16f, true, false),
            new("grapple", .10f, .04f, 18f, true, true)
        };

        static readonly FieldInfo OfferRandom = typeof(RewardField).GetField("offerRandom", BindingFlags.Instance | BindingFlags.NonPublic);
        static CityWorld world;
        static AlleyPlayer player;
        static RunTuning tuning;
        static WaveSpec[] baseline, current;
        static IEnumerator<(int seed, Profile profile, bool old)> schedule;
        static StreamWriter output;
        static Pilot pilot;
        static int frame = -1, trial, gameOver, cleared, timedOut;
        static bool? armed;
        static bool reloading;
        static float originalVolume;
        static double lastProgress;

        public static void RunBatch()
        {
            EditorSceneManager.OpenScene(CityWorldBuilder.IntegrationScene);
            SessionState.SetBool(Armed, true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod] static void Register() => EditorApplication.update += Update;

        static void Update()
        {
            if (!EditorApplication.isPlaying || Time.frameCount <= 3 || frame == Time.frameCount) return;
            if (!(armed ??= SessionState.GetBool(Armed, false))) return;
            frame = Time.frameCount;
            try
            {
                if (output == null) Setup();
                if (pilot == null)
                {
                    if (trial > 0 && !reloading)
                    {
                        world.Waves.Replace(current);
                        reloading = true;
                        EditorSceneManager.LoadSceneInPlayMode(CityWorldBuilder.IntegrationScene, new LoadSceneParameters(LoadSceneMode.Single));
                        return;
                    }
                    if (reloading)
                    {
                        var next = Object.FindAnyObjectByType<CityWorld>();
                        if (!next || next == world) return;
                        BindScene(next);
                        reloading = false;
                    }
                    if (!schedule.MoveNext()) { Finish(timedOut == 0 ? 0 : 3); return; }
                    var (seed, profile, old) = schedule.Current;
                    var waves = old ? baseline : current;
                    world.Waves.Replace(waves);
                    tuning.citySeed = seed;
                    OfferRandom.SetValue(world.Rewards, new System.Random(seed ^ 49877));
                    UnityEngine.Random.InitState(seed);
                    Time.timeScale = 1f;
                    if (!world.Flow.TryStartRun()) throw new InvalidOperationException("Run failed to start.");
                    pilot = new Pilot(world, player, profile, seed)
                    {
                        LinkRopes = Array.Exists(Environment.GetCommandLineArgs(), x => x == "-nekoLink"),
                        ReadRoofCue = Array.Exists(Environment.GetCommandLineArgs(), x => x == "-nekoReadCue"),
                        AvoidDomino = Array.Exists(Environment.GetCommandLineArgs(), x => x == "-nekoNoDomino")
                    };
                    trial++;
                    lastProgress = EditorApplication.timeSinceStartup;
                    Debug.Log($"CAMPAIGN_START {trial} table={waves.Length} seed={seed} pilot={profile.Name}");
                }

                var phase = world.Run.Current.Phase;
                if (phase is RunPhase.Cleared or RunPhase.GameOver || pilot.StuckAfterCombat)
                {
                    string result = phase == RunPhase.Cleared ? "clear" : phase == RunPhase.GameOver ? "death" : "timeout";
                    if (result == "clear") cleared++;
                    else if (result == "death") gameOver++;
                    else timedOut++;
                    string row = pilot.Result(trial, world.Run.FinalStage, result);
                    output.WriteLine(row);
                    Debug.Log("CAMPAIGN_RESULT " + row);
                    Debug.Log("CAMPAIGN_FLIGHT " + pilot.FlightResults);
                    if (result == "timeout") Debug.LogWarning("CAMPAIGN_NAVIGATION " + pilot.NavigationStatus());
                    player.Feedback -= pilot.OnFeedback;
                    world.Enemies.StageBossDefeated -= pilot.OnBoss;
                    pilot = null;
                    return;
                }

                pilot.Tick(FrameTime);
                if (EditorApplication.timeSinceStartup - lastProgress >= 30.0)
                {
                    lastProgress = EditorApplication.timeSinceStartup;
                    Debug.Log($"CAMPAIGN_PROGRESS {trial} wave={world.Run.Current.Stage} left={world.Run.TimeRemaining:F1} hp={player.Health}");
                }
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Finish(2);
            }
        }

        static void Setup()
        {
            originalVolume = AudioListener.volume;
            AudioListener.volume = 0f;
            BindScene(Object.FindAnyObjectByType<CityWorld>());
            Time.captureDeltaTime = FrameTime;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            current = Enumerable.Range(1, world.Waves.Count).Select(world.Waves.For).ToArray();
            var options = Environment.GetCommandLineArgs();
            bool calibrate = Array.Exists(options, value => value == "-nekoPilot");
            bool currentOnly = Array.Exists(options, value => value == "-nekoCurrentOnly");
            bool practice = Array.Exists(options, value => value == "-nekoLearning");
            bool flight = Array.Exists(options, value => value == "-nekoFlight");
            bool hunt = Array.Exists(options, value => value == "-nekoHunt");
            baseline = currentOnly || practice || flight || hunt ? null : ReadBaseline();
            schedule = (flight || hunt ? Flight(calibrate,hunt) : practice ? Learning() :
                Trials(calibrate).Where(t => !currentOnly || !t.old)).GetEnumerator();
            Directory.CreateDirectory("Logs");
            string reportPath = Environment.GetEnvironmentVariable("NEKO_CAMPAIGN_REPORT");
            if (string.IsNullOrWhiteSpace(reportPath)) reportPath = calibrate ? "Logs/campaign-pilot.csv" : "Logs/campaign-ab.csv";
            output = new StreamWriter(reportPath) { AutoFlush = true };
            output.WriteLine("trial,table,seed,pilot,result,stage,waves_survived,combat_seconds,hp,kills,shots,hooks,pickups,first_wave_trace,hits,heals,rescues,bosses,executions,gold,landed,hit_stages,sources,build");
        }

        static void BindScene(CityWorld next)
        {
            world = next;
            player = (AlleyPlayer)world.Socket.Player;
            player.ExternalInput = true;
            tuning = (RunTuning)typeof(CityWorld).GetField("runTuning", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(world);
            // No render passes are needed to exercise the controller, geometry or hit checks.
            foreach (var camera in Object.FindObjectsByType<Camera>()) camera.enabled = false;
            var display = Object.FindAnyObjectByType<MarketDisplay>();
            if (display) display.enabled = false;
        }

        static IEnumerable<(int seed, Profile profile, bool old)> Trials(bool calibrate)
        {
            int[] seeds = calibrate ? new[] { 1151, 1597 } : Seeds;
            for (int i = 0; i < seeds.Length; i++)
                foreach (var profile in Profiles)
                {
                    yield return (seeds[i], profile, i % 2 == 0);
                    yield return (seeds[i], profile, i % 2 != 0);
                }
        }

        static IEnumerable<(int seed, Profile profile, bool old)> Flight(bool shortTrial, bool hunt)
        {
            foreach (int seed in shortTrial ? new[]{1887,2939} : Seeds)
            {
                yield return (seed, hunt ? Pilot.Hunter : Pilot.Flight,false);
                yield return (seed, hunt ? Pilot.LearningHunter : Pilot.LearningFlight,false);
            }
        }

        static IEnumerable<(int seed, Profile profile, bool old)> Learning()
        {
            // Sensitivity to imperfect aim, slower decisions and a turn-rate
            // limit. This remains synthetic and must not be read as player data.
            var learning = new Profile("learning", .36f, 1.35f, 11f, false, false, 68f);
            var learningRope = new Profile("learningRope", .30f, 1.02f, 12f, true, true, 80f);
            foreach (int seed in Seeds)
            {
                yield return (seed, learning, false);
                yield return (seed, learningRope, false);
            }
        }

        static WaveSpec[] ReadBaseline()
        {
            var text = File.ReadAllText(BaselineAsset);
            var stages = Regex.Matches(text, @"(?ms)^  - label: Stage (\d+)\r?\n(.*?)(?=^  - label:|\z)");
            if (stages.Count != 10) throw new InvalidDataException("Expected the saved ten-wave baseline.");
            var specs = new List<WaveSpec>(10);
            foreach (Match stage in stages)
            {
                string data = stage.Groups[2].Value;
                var machines = Regex.Matches(data, @"(?m)^    - \{[^\r\n]+guid: ([a-f0-9]{32})");
                specs.Add(new WaveSpec
                {
                    label = "Stage " + stage.Groups[1].Value,
                    machines = machines.Cast<Match>().Select(match => Prefab(match.Groups[1].Value)).ToArray(),
                    boss = Prefab(Regex.Match(data, @"(?m)^    boss: \{[^\r\n]+guid: ([a-f0-9]{32})").Groups[1].Value),
                    durationSeconds = Number("durationSeconds"), midRewardSeconds = Number("midRewardSeconds"),
                    bossLeadSeconds = Number("bossLeadSeconds"), maxAlive = (int)Number("maxAlive"),
                    spawnInterval = Number("spawnInterval"), bossHealthScale = Number("bossHealthScale")
                });

                float Number(string key) => float.Parse(Regex.Match(data, $@"(?m)^    {key}: ([\d.]+)").Groups[1].Value,
                    CultureInfo.InvariantCulture);
            }
            return specs.ToArray();

            static GameObject Prefab(string guid) => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)) ??
                throw new InvalidDataException("Missing baseline prefab " + guid);
        }

        static void Finish(int code)
        {
            SessionState.SetBool(Armed, false);
            if (world && current != null) world.Waves.Replace(current);
            AudioListener.volume = originalVolume;
            Time.timeScale = 1f;
            Time.captureDeltaTime = 0f;
            output?.Dispose();
            Debug.Log($"CAMPAIGN_FINISHED trials={trial} clear={cleared} death={gameOver} timeout={timedOut}");
            EditorApplication.Exit(code);
        }
    }
}
