using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ShotgunNeko.ArtStudies;
using ShotgunNeko.Contracts;
using ShotgunNeko.Night;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ShotgunNeko.World.Editor
{
    /// <summary>
    /// 통합 씬을 플레이 모드로 돌려 A의 실제 플레이어 프리팹과 B 월드의 연결을 확인한다.
    /// RunBatch는 고정 골목(Alley Integration), RunCityBatch는 생성 도시(City Integration)를 돈다.
    /// 입력은 A가 제공하는 외부 입력 경로(SetInput·AimAt)로 넣는다. 사람의 조작감이나 화면은 확인 범위가 아니다.
    /// </summary>
    public static class CityWorldPlayChecks
    {
        const string Key = "neko.cityworld.playcheck";
        const string ModeKey = "neko.cityworld.playcheck.mode";
        static string report = "Logs/CityWorld-play-checks.txt";
        static readonly List<string> rows = new();
        static IEnumerator sequence;
        static bool? armed;
        static int frame = -1, failures, errors;
        static string firstError = "";
        static double deadline;
        static float previousVolume;
        static CityWorld world;
        static AlleyPlayer player;

        [MenuItem("Shotgun Neko/City World/Run alley play checks (fixed alley)")]
        public static void RunBatch() => Launch(CityWorldBuilder.AlleyIntegrationScene, "alley");
        [MenuItem("Shotgun Neko/City World/Run city play checks (generated city)")]
        public static void RunCityBatch() => Launch(CityWorldBuilder.IntegrationScene, "city");
        [MenuItem("Shotgun Neko/City World/Run rooftop boundary play checks")]
        public static void RunPerimeterBatch() => Launch(CityWorldBuilder.IntegrationScene, "perimeter");

        static void Launch(string scene, string mode)
        {
            EditorSceneManager.OpenScene(scene);
            SessionState.SetString(ModeKey, mode);
            SessionState.SetBool(Key, true);
            armed = true;
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Listen() => EditorApplication.update += Step;

        static void Step()
        {
            if (!EditorApplication.isPlaying || Time.frameCount < 3 || frame == Time.frameCount) return;
            armed ??= SessionState.GetBool(Key, false);
            if (!armed.Value) return;
            frame = Time.frameCount;
            try
            {
                if (sequence == null)
                {
                    previousVolume = AudioListener.volume;
                    AudioListener.volume = 0f;
                    world = Object.FindAnyObjectByType<CityWorld>() ?? throw new InvalidDataException("Integration scene has no CityWorld.");
                    player = Object.FindAnyObjectByType<AlleyPlayer>() ?? throw new InvalidDataException("Integration scene has no AlleyPlayer.");
                    rows.Clear();
                    failures = errors = 0;
                    firstError = "";
                    Application.logMessageReceived += Remember;
                    player.ExternalInput = true;
                    Time.captureDeltaTime = 1f / 60f;
                    QualitySettings.vSyncCount = 0;
                    Application.targetFrameRate = -1;
                    string mode = SessionState.GetString(ModeKey, "alley");
                    report = mode switch
                    {
                        "city" => "Logs/CityWorld-city-play-checks.txt",
                        "perimeter" => "Logs/CityWorld-perimeter-play-checks.txt",
                        _ => "Logs/CityWorld-play-checks.txt"
                    };
                    deadline = EditorApplication.timeSinceStartup + (mode == "city" ? 480 : 240);
                    sequence = mode switch
                    {
                        "city" => PlayCity(),
                        "perimeter" => PlayRooftopBoundary(),
                        _ => Play()
                    };
                }
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Play checks exceeded their time limit.");
                if (!sequence.MoveNext()) Finish();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Check(false, "실행", "검증 중 예외", e.GetType().Name + ": " + e.Message);
                Finish();
            }
        }

        static void Remember(string condition, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            if (errors++ == 0) firstError = condition;
        }

        static void Check(bool ok, string id, string name, string detail = "")
        {
            if (!ok) failures++;
            string row = $"{(ok ? "PASS" : "FAIL")} | {id} | {name}" + (detail == "" ? "" : " | " + detail);
            rows.Add(row);
            Debug.Log("CITY_PLAY " + row);
        }
        static void Note(string text)
        {
            rows.Add("INFO | " + text);
            Debug.Log("CITY_PLAY INFO | " + text);
        }

        static void Finish()
        {
            SessionState.SetBool(Key, false);
            armed = false;
            sequence = null;
            Application.logMessageReceived -= Remember;
            Time.captureDeltaTime = 0f;
            AudioListener.volume = previousVolume;
            Directory.CreateDirectory(Path.GetDirectoryName(report));
            File.WriteAllLines(report, rows);
            Debug.Log($"CITY_PLAY_FINISHED passed={rows.Count(r => r.StartsWith("PASS"))} failed={failures}");
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 2);
            else EditorApplication.ExitPlaymode();
        }

        static void Idle() => player.SetInput(Vector2.zero, false, false, false);

        static void AdvanceSurvivalTo(float elapsed)
        {
            var run = world.Run;
            run.Tick(Mathf.Max(0f, elapsed - (run.WaveDuration - run.TimeRemaining)), Time.time);
        }

        static Vector2 Towards(Vector3 destination)
        {
            Vector3 delta = Vector3.ProjectOnPlane(destination - player.Position, Vector3.up);
            Vector3 planar = Vector3.ProjectOnPlane(player.Velocity, Vector3.up);
            var control = Vector3.ClampMagnitude(delta * 2.6f - planar * .65f, 1f);
            var forward = Vector3.ProjectOnPlane(player.AimDirection, Vector3.up).normalized;
            return new Vector2(Vector3.Dot(control, Vector3.Cross(Vector3.up, forward)), Vector3.Dot(control, forward));
        }

        static IEnumerator Play()
        {
            var flow = world.Flow;
            var targets = world.Registry;
            var enemies = world.Enemies;
            var rewards = world.Rewards;

            // ── B01: 실제 플레이어 프리팹으로 스폰과 상태 구독
            Check(flow.Current.Phase == RunPhase.Intro, "B01", "통합 씬 초기 상태 Intro");
            Check(flow.TryStartRun() && flow.Current.Phase == RunPhase.Combat, "B01", "실제 플레이어로 런 시작");
            Idle();
            for (int i = 0; i < 30; i++) yield return null;
            Vector3 spawn = world.Run.Spawn.position;
            Vector3 offset = player.Position - spawn;
            Check(new Vector2(offset.x, offset.z).magnitude < .3f && Mathf.Abs(offset.y) < .2f && player.Grounded, "B01",
                "실제 플레이어가 스폰 위치에 서 있고 바닥을 통과하지 않음", $"위치 {player.Position:F2}");
            Check(player.Health == player.MaxHealth && player.Ammo == 2 && player.Capacity == 2, "B01", "런 시작 시 체력·장탄 초기 상태",
                $"체력 {player.Health}/{player.MaxHealth}, 탄 {player.Ammo}/{player.Capacity}");

            Check(Object.FindObjectsByType<RopeSign>(FindObjectsInactive.Include).Length == 0, "B02", "고정 통합 씬에 간판 없음");
            if (!Physics.Raycast(new Vector3(0f, 1.4f, 6.3f), Vector3.right, out var wall, 20f))
                throw new InvalidDataException("No wall to probe.");
            player.AimAt(wall.point);
            yield return null;
            bool wallAim = player.HasAimTarget;
            player.SetInput(Vector2.zero, false, true, false);
            yield return null;
            yield return null;
            Check(wallAim && player.Roped && player.SurfaceSwing && player.RopeTargetId == 0,
                "B02", "고정 골목의 일반 건물 외벽에 로프가 걸림");

            Idle();
            yield return null;
            Vector3 roof = GameObject.Find("Receiving rooftop").transform.position;
            player.MoveToSpawn(new Pose(roof + new Vector3(2.3f, 3.4f, -2.4f), Quaternion.identity));
            player.AimAt(roof - Vector3.up * .12f);
            player.SetInput(Vector2.zero, false, true, false);
            for (int i = 0; i < 12; i++) yield return null;
            Check(player.SurfaceSwing && player.RopeTargetId == 0, "B02", "일반 건물 옥상에 공중에서 로프가 걸림");
            for (int i = 0; i < 90 && !player.Grounded; i++)
            {
                player.SetInput(Towards(roof), false, player.SurfaceSwing, false);
                yield return null;
            }
            Check(player.Grounded && Planar(player.Position, roof) < 3f && Mathf.Abs(player.Position.y - roof.y) < .35f,
                "B02", "건물 표면에 건 로프를 타고 실제 옥상에 착지", $"위치 {player.Position:F2}, 옥상 {roof:F2}");
            Idle();
            yield return null;

            // ── B04: 실제 샷건과 드론
            int wait = 0;
            while (enemies.LiveCount == 0 && wait++ < 300) yield return null;
            Check(enemies.LiveCount > 0, "B04", "전투 중 드론이 자동으로 등장", $"{wait}프레임 대기");
            // 다음 표적을 조준하기 전에 자동 장전이 첫 탄을 채울 때까지 기다린다.
            wait = 0;
            while ((player.Ammo == 0 || player.Reloading || player.CyclingShot) && wait++ < 300) yield return null;
            int drone = targets.IdsOf(TargetKind.Machine).FirstOrDefault();
            targets.TryGetRopeTarget(drone, out var rope);
            player.MoveToSpawn(new Pose(new Vector3(rope.Anchor.x, .05f, rope.Anchor.z - 4.5f), Quaternion.identity));
            Idle();
            for (int i = 0; i < 4; i++) yield return null;
            targets.TryGetRopeTarget(drone, out rope);
            enemies.TryGetHealth(drone, out int hp0);
            int kills0 = enemies.Kills;
            player.AimAt(rope.Anchor);
            player.SetInput(Vector2.zero, false, false, true);
            yield return null;
            Idle();
            yield return null;
            enemies.TryGetHealth(drone, out int hp1);
            bool died = !targets.IsLive(drone);
            Check(player.LastVolleyTargets >= 1 && (died ? enemies.Kills == kills0 + 1 : hp1 < hp0), "B04", "실제 샷건 한 발이 드론 한 개체에 합산 피해로 전달",
                $"명중 펠릿 {player.LastVolleyPelletsHit}, HP {hp0}→{(died ? 0 : hp1)}, 처치 {kills0}→{enemies.Kills}");

            // ── B03/B04: 로프 접근 → 발차기 종료 → 처형
            wait = 0;
            while ((enemies.LiveCount == 0 || player.Reloading || player.CyclingShot) && wait++ < 400) yield return null;
            int victim = targets.IdsOf(TargetKind.Machine).FirstOrDefault();
            targets.TryGetRopeTarget(victim, out rope);
            player.MoveToSpawn(new Pose(new Vector3(rope.Anchor.x, .05f, rope.Anchor.z - 5f), Quaternion.identity));
            Idle();
            for (int i = 0; i < 4; i++) yield return null;
            targets.TryGetRopeTarget(victim, out rope);
            int kills1 = enemies.Kills;
            player.AimAt(rope.Anchor);
            player.SetInput(Vector2.zero, false, true, false);
            yield return null;
            bool hooked = player.Roped && player.RopeTargetId == victim;
            bool sawKick = false, early = false;
            for (int i = 0; i < 420 && targets.IsLive(victim) && (player.Roped || player.Kicking); i++)
            {
                sawKick |= player.Kicking;
                early |= player.Kicking && enemies.Kills != kills1;
                player.SetInput(Vector2.zero, false, true, false);
                yield return null;
            }
            Idle();
            yield return null;
            Check(hooked && sawKick && !early && !targets.IsLive(victim) && enemies.Kills == kills1 + 1, "B04",
                "드론에 로프 연결 → 발차기 종료 시점에 처형, 처치 수 +1",
                $"연결 {hooked}, 발차기 {sawKick}, 처치 {kills1}→{enemies.Kills}, 체력 {player.Health}");

            // ── B05/B07: 실제 플레이어로 생존 완료 → 캣닢 → 증강 → 다음 스테이지
            if (!player.IsAlive || flow.Current.Phase != RunPhase.Combat)
                Note("이 시점에 플레이어가 이미 쓰러져 보상 구간을 새 런에서 진행");
            if (flow.Current.Phase != RunPhase.Combat) flow.TryStartRun();
            player.MoveToSpawn(new Pose(new Vector3(0f, .05f, -14f), Quaternion.identity));
            AdvanceSurvivalTo(world.Run.BossStartSeconds + .05f);
            int boss = enemies.StageBossId;
            Check(enemies.BossSpawnCount == 1 && targets.TryGetRopeTarget(boss, out var bossRope) && bossRope.Kind == TargetKind.Boss, "B04",
                "웨이브 막판에 보스 1기 등장", $"남은 시간 {world.Run.TimeRemaining:F1}초");
            AdvanceSurvivalTo(world.Run.WaveDuration + .05f);
            yield return null;
            Check(!targets.IsLive(boss) && rewards.CatnipCount == 2 && flow.Current.Phase == RunPhase.Combat,
                "B05", "보스를 처치하지 않아도 생존 완료 시 보스가 사라지고 두 캣닢을 주울 수 있음");
            var collectMid = CollectAndChoose(boss: false);
            while (collectMid.MoveNext()) yield return null;
            Check(flow.Current.Stage == 1 && world.Run.CatnipRewardsChosen == 1, "B07", "첫 번째 증강을 고른 뒤 같은 웨이브 유지");
            var collectBoss = CollectAndChoose(boss: true);
            while (collectBoss.MoveNext()) yield return null;
            yield return null;
            offset = player.Position - world.Run.Spawn.position;
            Check(flow.Current.Stage == 2 && flow.Current.Phase == RunPhase.Combat && enemies.Kills == 0 &&
                  new Vector2(offset.x, offset.z).magnitude < .3f, "B07", "두 번째 증강 뒤 2스테이지 스폰 위치에서 재개",
                $"장탄 {player.Capacity}, 스테이지 {flow.Current.Stage}, 위치 {player.Position:F2}");

            // ── B07: A의 Died 이벤트 구독과 재시작
            int taken = player.TakeDamage(player.Health);
            yield return null;
            Check(taken > 0 && !player.IsAlive && flow.Current.Phase == RunPhase.GameOver, "B07", "A의 Died 이벤트로 GameOver 전환");
            Check(flow.TryStartRun() && player.IsAlive && player.Health == player.MaxHealth && player.Capacity == 2 &&
                  flow.Current.Phase == RunPhase.Combat && flow.Current.Stage == 1 && enemies.Kills == 0, "B01", "재시작 시 실제 플레이어 상태 초기화");
            for (int i = 0; i < 20; i++) yield return null;
            Check(errors == 0, "실행", "플레이 중 오류·예외 로그 없음", errors == 0 ? "" : $"{errors}건, 첫 오류: {firstError}");
        }

        static bool HasBeacon(bool boss)
        {
            string name = boss ? "Boss catnip beacon" : "Mid-wave catnip beacon";
            var core = Object.FindObjectsByType<LineRenderer>().FirstOrDefault(line =>
                line.transform.parent && line.transform.parent.name == name && line.name == "Core");
            if (!core || core.positionCount != 2 || core.GetPosition(1).y < 48f) return false;
            Color beamColor = core.colorGradient.Evaluate(.2f);
            return boss ? beamColor.r > beamColor.g && beamColor.g > beamColor.b
                        : beamColor.g > beamColor.r && beamColor.g > beamColor.b;
        }

        static IEnumerator CollectAndChoose(bool boss)
        {
            var rewards = world.Rewards;
            var flow = world.Flow;
            if (!rewards.TryGetCatnipPosition(boss, out Vector3 catnip))
            {
                Check(false, "B05", "습득하려는 캣닢이 없음", boss ? "보스" : "중간");
                yield break;
            }
            player.MoveToSpawn(new Pose(catnip + Vector3.down * .5f, Quaternion.identity));
            for (int i = 0; i < 6 && flow.Current.Phase == RunPhase.Combat; i++) yield return null;
            var offer = flow.Current.Offer;
            bool valid = flow.Current.Phase == RunPhase.ChoosingUpgrade && offer != null &&
                offer.Options.Count == 3 && offer.Options.Select(option => option.Kind).Distinct().Count() == 3;
            Check(valid && !HasBeacon(boss), "B05", "습득한 캣닢 빛기둥이 꺼지고 다른 증강 세 개가 제안됨");
            if (!valid) yield break;
            var display = Object.FindAnyObjectByType<MarketDisplay>();
            var labels = display ? display.GetComponentsInChildren<Text>() : Array.Empty<Text>();
            var effects = labels.Where(label => label.name == "Upgrade name" || label.name == "Upgrade effect").ToArray();
            Check(effects.Length == 6 && effects.All(label => label.text.All(ch => char.IsWhiteSpace(ch) || label.font.HasCharacter(ch))) &&
                  display.GetComponentsInChildren<Image>().Count(icon => icon.name == "Upgrade icon" && icon.enabled && icon.sprite) == 3,
                "A06", "통합 씬의 세 증강 카드에 아이콘·이름·효과가 표시됨");
            int index = offer.Options[2].Kind == UpgradeKind.NineLives ? 0 : 2;
            var choice = offer.Options[index];
            int previous = player.GetUpgradeLevel(choice.Kind);
            Check(flow.TryChooseUpgrade(offer.Id, index) && player.GetUpgradeLevel(choice.Kind) == previous + choice.Amount &&
                !flow.TryChooseUpgrade(offer.Id, index), "B07", "실제 플레이어에게 고른 증강을 한 번 적용");
        }

        // ───────────────────────────── B06 생성 도시

        // 걷기·연결 확인 중에는 이동 적을 전부 제거하고 체력을 채워, 도시 자체만 확인한다.
        static readonly HashSet<MachineKind> seenKinds = new();

        static void Watch()
        {
            foreach (var machine in Object.FindObjectsByType<AlleyMachine>(FindObjectsInactive.Exclude))
                if (!machine.IsBoss && !machine.IsRetiring) seenKinds.Add(machine.Kind);
        }

        static string Roster(WaveSpec wave, out HashSet<MachineKind> kinds)
        {
            kinds = new HashSet<MachineKind>(wave.machines.Select(prefab => prefab.GetComponent<AlleyMachine>().Kind));
            return string.Join(", ", wave.machines.Select(prefab => prefab.name));
        }

        static void Purge()
        {
            Watch();
            foreach (int id in world.Registry.IdsOf(TargetKind.Machine).ToArray()) world.Registry.ApplyShotgunHit(id, 9999);
            if (player.IsAlive && player.Health < player.MaxHealth) player.Heal(player.MaxHealth);
        }

        static float Planar(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        static IEnumerable<BuildingRopeAnchor> VisibleBuildingAnchors(StageLayout layout, float range)
        {
            Vector3 origin = player.Position + Vector3.up * .48f;
            foreach (var anchor in layout.RopeAnchors.OrderBy(a => (a.Point - origin).sqrMagnitude))
            {
                Vector3 gap = anchor.Point - origin;
                float distance = gap.magnitude;
                if (distance > range) yield break;
                if (distance > .01f && Physics.Raycast(origin, gap / distance, out var hit, distance + .03f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.collider == anchor.Surface)
                    yield return anchor;
            }
        }

        static IEnumerator TryAttachAtNode(StageLayout layout, float range, Action<bool> result)
        {
            foreach (var anchor in VisibleBuildingAnchors(layout, range).Take(4).ToArray())
            {
                player.AimAt(anchor.Point);
                yield return null;
                if (!player.HasAimTarget) continue;
                player.SetInput(Vector2.zero, false, true, false);
                yield return null;
                if (player.Roped && player.SurfaceSwing && player.RopeTargetId == 0)
                {
                    result(true);
                    yield break;
                }
                Idle();
                yield return null;
            }
            result(false);
        }

        static IEnumerator PlayCity()
        {
            var flow = world.Flow;
            var targets = world.Registry;
            var enemies = world.Enemies;
            var rewards = world.Rewards;
            var stage = Object.FindAnyObjectByType<GeneratedCityStage>() ?? throw new InvalidDataException("City Integration has no GeneratedCityStage.");
            float range = world.Socket.Rules.MaxRopeRange;

            // ── Intro: 도시가 미리 서 있고 플레이어가 그 위에 선다
            Idle();
            for (int i = 0; i < 30; i++) yield return null;
            var intro = stage.LastReport;
            Check(flow.Current.Phase == RunPhase.Intro && intro != null && intro.Stage == 1 && intro.Valid && stage.transform.childCount == 1, "B06",
                "Intro에서 1스테이지 도시가 미리 생성됨", intro?.ToString() ?? "생성 기록 없음");
            // A의 플레이어는 Combat 전에는 움직이지 않으므로, 서 있는 자리 바로 아래에 생성된 바닥이 있는지를 본다.
            bool floor = Physics.Raycast(player.Position + Vector3.up * .3f, Vector3.down, out var under, .6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                         under.collider.transform.IsChildOf(stage.transform);
            Check(floor && Planar(player.Position, stage.transform.position) < .3f && Mathf.Abs(player.Position.y - stage.transform.position.y) < .25f,
                "B06", "Intro에서 실제 플레이어 발밑에 생성 도시의 바닥이 있음", $"위치 {player.Position:F2}, 바닥 {(floor ? under.point.y.ToString("0.00") : "없음")}");
            int stageOneHash = intro?.Hash ?? 0;
            Check(enemies.PooledCount > 0 && enemies.LiveCount == 0 && targets.CountOf(TargetKind.Machine) == 0,
                "B04", "시작 화면에서 첫 웨이브의 풀만 준비하고 살아 있는 적이나 타깃은 등록하지 않음");

            // 경로를 걷는 동안 모달에 멈추지 않도록 이 테스트 런의 중간 드롭을 늦춘다.
            var walkWave = world.Waves.For(1);
            float configuredMidTime = walkWave.midRewardSeconds;
            walkWave.midRewardSeconds = walkWave.durationSeconds;
            bool walkRunStarted = flow.TryStartRun();
            walkWave.midRewardSeconds = configuredMidTime;
            Check(walkRunStarted && flow.Current.Phase == RunPhase.Combat, "B01", "생성 도시에서 실제 플레이어로 런 시작");
            var hud = Object.FindAnyObjectByType<MarketDisplay>();
            Check(hud && hud.WorldTexture && hud.WorldTexture.width == MarketDisplay.DefaultWorldHeight * 16 / 9 &&
                  hud.WorldTexture.height == MarketDisplay.DefaultWorldHeight && hud.WorldTexture.filterMode == FilterMode.Bilinear &&
                  hud.GetComponentInChildren<EnemyEdgeIndicators>() &&
                  !Object.FindAnyObjectByType<WorldDebugHud>(), "A06/A08", "HUD와 16대9 기본 월드 해상도, 비정수 배율용 Bilinear 샘플링이 활성화됨");
            var layout = world.Run.Layout;
            Check(ReferenceEquals(layout, stage.LastLayout) && stage.LastReport.Hash == stageOneHash && stage.transform.childCount == 1, "B06",
                "런 시작 시 Intro에서 만든 도시를 그대로 사용");
            Check(layout.RopeAnchors.Count > 0 && targets.CountOf(TargetKind.Sign) == 0 &&
                  !stage.GetComponentInChildren<RopeSign>(true), "B03", "생성 도시에 간판 없이 외벽 연결점이 있음");

            Check(rewards.TreatCount <= layout.TreatSites.Count && layout.TreatSites.Count > 0, "B05", "츄르가 생성 도시의 후보 지점 안에서만 배치됨",
                $"후보 {layout.TreatSites.Count}곳 중 {rewards.TreatCount}개");
            Idle();
            for (int i = 0; i < 30; i++) { Purge(); yield return null; }
            var countdown = hud ? hud.GetComponentsInChildren<Text>().FirstOrDefault(label => label.name == "Wave") : null;
            Check(countdown && countdown.text.Contains("생존 01:00") && countdown.text.Contains("캣닢 0/2"),
                "A06", "첫 웨이브에서 1분 생존 타이머와 캣닢 0/2를 표시함");
            Vector3 spawn = world.Run.Spawn.position;
            Check(Planar(player.Position, spawn) < .3f && Mathf.Abs(player.Position.y - spawn.y) < .2f && player.Grounded, "B06",
                "실제 플레이어가 생성 도시 출발점에 서 있고 바닥을 통과하지 않음", $"위치 {player.Position:F2}");

            for (int i = 0; i < 4; i++) enemies.SpawnNormal();
            var pursuers = Object.FindObjectsByType<AlleyMachine>().Where(machine => !machine.IsRetiring).ToArray();
            var directions = pursuers.Select(machine =>
            {
                Vector3 gap = machine.transform.position - player.Position;
                return Mathf.Abs(gap.x) > Mathf.Abs(gap.z) ? (gap.x > 0f ? "동" : "서") : (gap.z > 0f ? "북" : "남");
            }).Distinct().ToArray();
            Check(pursuers.Length == 4 && directions.Length == 4, "B04", "첫 네 적이 도시 출발점의 서로 다른 방향에서 등장",
                string.Join(", ", directions));
            for (int i = 0; i < 24; i++) yield return null;
            var beforePursuit = pursuers.Select(machine => machine.transform.position).ToArray();
            const int chaseFrames = 10;
            for (int i = 0; i < chaseFrames; i++) yield return null;
            float expected = player.GroundRunSpeed * .9f;
            var approachSpeeds = pursuers.Select((machine, index) =>
                (Planar(beforePursuit[index], spawn) - Planar(machine.transform.position, spawn)) / (chaseFrames * Time.captureDeltaTime)).ToArray();
            Check(approachSpeeds.Length == 4 && approachSpeeds.All(speed => Mathf.Abs(speed - expected) < .25f),
                "B04", "공격 거리 밖에서 사방의 적이 플레이어 달리기 속도의 약 90%로 접근",
                $"목표 {expected:F2}, 실제 {string.Join(", ", approachSpeeds.Select(speed => speed.ToString("F2")))} 유닛/초");
            Purge();

            bool hooked = false;
            var initialCast = TryAttachAtNode(layout, range, ok => hooked = ok);
            while (initialCast.MoveNext()) yield return null;
            Check(hooked, "B06", "출발점에서 실제 건물 외벽에 로프 연결");
            Idle();
            yield return null;
            player.MoveToSpawn(world.Run.Spawn);
            for (int i = 0; i < 6; i++) { Purge(); yield return null; }

            // ── 필수 경로를 실제 플레이어로 걸어서 통과하고, 구역마다 외벽에 로프를 건다 (이동 적은 제거)
            int nodes = layout.Route.Count - 1, arrivedNodes = 0, ropedNodes = 0, walkFrames = 0;
            var trouble = new List<string>();
            for (int k = 1; k < layout.Route.Count && flow.Current.Phase == RunPhase.Combat; k++)
            {
                Vector3 node = layout.Route[k];
                bool arrived = false;
                for (int f = 0; f < 900 && !arrived && flow.Current.Phase == RunPhase.Combat; f++, walkFrames++)
                {
                    Purge();
                    player.AimAt(node + Vector3.up * 1.2f);
                    player.SetInput(Towards(node), false, false, false);
                    yield return null;
                    arrived = Planar(player.Position, node) < 1f;
                }
                if (!arrived)
                {
                    trouble.Add($"구역 {k}/{nodes}에 도달하지 못함, 위치 {player.Position:F1}, 목표 {node:F1}");
                    break;
                }
                arrivedNodes++;
                Idle();
                for (int i = 0; i < 30 && Vector3.ProjectOnPlane(player.Velocity, Vector3.up).magnitude > .3f; i++) { Purge(); yield return null; }
                bool ok = false;
                var cast = TryAttachAtNode(layout, range, attached => ok = attached);
                while (cast.MoveNext()) yield return null;
                if (ok) ropedNodes++;
                else trouble.Add($"구역 {k}: 외벽 연결 실패");

                Idle();
                yield return null;
                // 로프에 끌려간 만큼을 되돌려 다음 구간을 이 구역에서 걷기 시작한다.
                player.MoveToSpawn(new Pose(node + Vector3.up * .05f, Quaternion.identity));
                for (int i = 0; i < 6; i++) { Purge(); yield return null; }
            }
            Idle();
            Check(arrivedNodes == nodes, "B06", "필수 경로 전 구간을 실제 플레이어가 걸어서 통과(이동 적 제거)",
                $"{arrivedNodes}/{nodes}구역, 경로 {stage.LastReport.RouteLength:0}m, {walkFrames}프레임" + (trouble.Count == 0 ? "" : " / " + trouble[0]));
            Check(ropedNodes == nodes, "B06", "모든 필수 구역의 외벽에 실제 로프 연결",
                $"{ropedNodes}/{nodes}구역" + (trouble.Count == 0 ? "" : " / " + string.Join(" / ", trouble.Take(3))));

            // ── B08: 걷는 동안 등장한 적이 1스테이지 웨이브 데이터와 맞는지
            var waves = world.Waves;
            if (waves)
            {
                string names = Roster(waves.For(1), out var stageOne);
                Check(seenKinds.Count > 0 && seenKinds.IsSubsetOf(stageOne) && enemies.MaxAlive == waves.For(1).maxAlive, "B08",
                    "1스테이지에는 웨이브 데이터에 적힌 적만 등장", $"등장 {string.Join(", ", seenKinds)} / 구성 {names}, 동시 상한 {enemies.MaxAlive}");
            }
            else Check(false, "B08", "통합 씬에 웨이브 데이터가 연결돼 있음");

            // ── 생존 완료 → 캣닢 → 증강 → 2스테이지 도시
            if (player.IsAlive) player.TakeDamage(player.Health);
            Check(flow.TryStartRun() && world.Run.MidRewardSeconds == configuredMidTime, "B07", "실제 웨이브 시간 설정으로 보상 테스트 시작");
            layout = world.Run.Layout;
            player.MoveToSpawn(world.Run.Spawn);
            yield return null;

            var oldCity = stage.transform.GetChild(0);
            Vector3 arena = world.Run.Spawn.position + Vector3.forward * 9f;
            AdvanceSurvivalTo(world.Run.BossStartSeconds + .05f);
            int boss = enemies.StageBossId;
            Check(enemies.BossSpawnCount == 1 && targets.TryGetRopeTarget(boss, out var bossRope) && bossRope.Kind == TargetKind.Boss, "B04",
                "생성 도시에서 웨이브 막판에 보스 1기 등장", $"남은 시간 {world.Run.TimeRemaining:F1}초");
            int oldMachine = enemies.SpawnNormalAt(arena + Vector3.forward * 12f);
            bool oldMachineWasLive = targets.IsLive(oldMachine);
            AdvanceSurvivalTo(world.Run.WaveDuration + .05f);
            yield return null;
            Check(!targets.IsLive(boss) && oldMachineWasLive && !targets.IsLive(oldMachine) &&
                  world.Run.TimeRemaining == 0f && countdown && countdown.text.Contains("생존 완료"),
                "A06/B07", "제한 시간에 적이 정리되고 생존 완료가 표시됨");
            bool midBeacon = HasBeacon(boss: false), bossBeacon = HasBeacon(boss: true);
            Check(rewards.CatnipCount == 2 && midBeacon && bossBeacon, "B05",
                "생성 도시에서 중간·완료 캣닢의 48m 빛기둥이 함께 표시됨",
                $"캣닢 {rewards.CatnipCount}개, 중간 {midBeacon}, 완료 {bossBeacon}");
            int killsBeforeReward = enemies.Kills;
            var collectBoss = CollectAndChoose(boss: true);
            while (collectBoss.MoveNext()) yield return null;
            yield return null;
            Check(flow.Current.Stage == 1 && enemies.Kills == killsBeforeReward && oldCity &&
                  HasBeacon(boss: false) && !HasBeacon(boss: true), "B07", "완료 캣닢을 먼저 먹어도 도시와 중간 빛기둥 유지");
            Check(countdown && countdown.text.Contains("남은 초록 캣닢 1개"), "A06", "완료 캣닢을 먼저 고르면 남은 초록 캣닢을 안내함");
            var collectMid = CollectAndChoose(boss: false);
            while (collectMid.MoveNext()) yield return null;
            Idle();
            for (int i = 0; i < 30; i++) { Purge(); yield return null; }
            var second = stage.LastReport;
            Check(flow.Current.Stage == 2 && flow.Current.Phase == RunPhase.Combat && second.Stage == 2 && second.Valid &&
                  second.Hash != stageOneHash && !oldCity && stage.transform.childCount == 1, "B06",
                "증강 선택 뒤 2스테이지 도시가 새로 생성되고 이전 도시는 정리됨", second.ToString());
            Check(!targets.IsLive(boss) && oldMachineWasLive && !targets.TryGetRopeTarget(oldMachine, out _) &&
                  targets.ApplyShotgunHit(oldMachine, 1) == HitResult.Rejected && targets.CountOf(TargetKind.Sign) == 0 &&
                  layout.RopeAnchors.All(anchor => !anchor.Surface) && world.Run.Layout.RopeAnchors.Count > 0,
                "B07", "이전 도시의 벽·타깃은 무효, 새 도시의 건물 외벽에만 로프 연결점이 있음");

            spawn = world.Run.Spawn.position;
            Check(world.Run.CatnipRewardsChosen == 0 && rewards.CatnipCount == 0 && Planar(player.Position, spawn) < .3f &&
                Mathf.Abs(player.Position.y - spawn.y) < .2f && player.Grounded, "B07",
                "다음 웨이브 보상 상태를 초기화하고 새 도시 출발점에서 재개", $"위치 {player.Position:F2}");
            Check(countdown && countdown.text.Contains("캣닢 0/2"), "A06", "두 캣닢을 고른 뒤 다음 웨이브의 목표가 초기화됨");

            if (waves)
            {
                var staged = VerifySecondWaveRoster(waves.For(2));
                while (staged.MoveNext()) yield return null;
            }

            // ── 사망과 재시작: 같은 시드의 1스테이지 도시가 다시 선다
            int taken = player.TakeDamage(player.Health);
            yield return null;
            Check(taken > 0 && !player.IsAlive && flow.Current.Phase == RunPhase.GameOver, "B07", "A의 Died 이벤트로 GameOver 전환");
            bool restarted = flow.TryStartRun();
            Idle();
            for (int i = 0; i < 30; i++) { Purge(); yield return null; }
            var again = stage.LastReport;
            Check(restarted && flow.Current.Stage == 1 && flow.Current.Phase == RunPhase.Combat && again.Stage == 1 && again.Valid &&
                  again.Hash == stageOneHash && stage.transform.childCount == 1 && player.Grounded && player.Capacity == 2, "B06",
                "재시작 시 같은 시드의 1스테이지 도시가 다시 생성됨", again.ToString());
            if (Array.Exists(Environment.GetCommandLineArgs(), option => option == "-captureCityDensity"))
                CaptureCityDensity(world.Run.Spawn.position);
            var perimeter = PlayPerimeter(stage);
            while (perimeter.MoveNext()) yield return null;
            var domino = PlayDomino();
            while (domino.MoveNext()) yield return null;
            var pressure = PlayEnemyPressure(stage);
            while (pressure.MoveNext()) yield return null;
            var retreat = PlayRetreatPressure();
            while (retreat.MoveNext()) yield return null;
            var opening = PlayOpening();
            while (opening.MoveNext()) yield return null;
            var campaign = PlayCampaignEnd(stage);
            while (campaign.MoveNext()) yield return null;
            var pause = PlayPauseMenu();
            while (pause.MoveNext()) yield return null;
            Check(errors == 0, "실행", "플레이 중 오류·예외 로그 없음", errors == 0 ? "" : $"{errors}건, 첫 오류: {firstError}");
            Note("외벽에서 외벽으로 스윙해 건너가는 조작과 화면·조작감은 사람이 직접 플레이해 확인해야 함");
        }

        static void CaptureCityDensity(Vector3 spawn)
        {
            var camera = Camera.main;
            ShotgunNeko.Night.Editor.NightVerification.Capture(camera, "CityDensityDouble/street");
            Vector3 previousPosition = camera.transform.position;
            Quaternion previousRotation = camera.transform.rotation;
            Vector3 vantage = spawn + new Vector3(17f, 32f, -3f);
            camera.transform.SetPositionAndRotation(vantage, Quaternion.LookRotation(spawn + new Vector3(0f, 2f, 23f) - vantage));
            ShotgunNeko.Night.Editor.NightVerification.Capture(camera, "CityDensityDouble/blocks");
            camera.transform.SetPositionAndRotation(previousPosition, previousRotation);
        }

        static IEnumerator PlayPerimeter(GeneratedCityStage stage)
        {
            var row = stage.transform.GetChild(0).Find("Perimeter buildings/South");
            if (!row)
            {
                Check(false, "B06", "도시 남쪽에 외곽 건물 배치 없음");
                yield break;
            }
            var facing = Quaternion.LookRotation(row.forward);
            player.MoveToSpawn(new Pose(row.TransformPoint(new Vector3(-5f, .05f, -7.2f)), facing));
            player.AimAt(row.TransformPoint(new Vector3(2f, 2.2f, 0f)));
            yield return null;
            if (Array.Exists(Environment.GetCommandLineArgs(), option => option == "-captureCityPerimeter"))
            {
                var camera = Camera.main;
                ShotgunNeko.Night.Editor.NightVerification.Capture(camera, "CityPerimeter/street");
                var east = stage.transform.GetChild(0).Find("Perimeter buildings/East");
                Vector3 corner = new(east.position.x, row.position.y, row.position.z);
                Vector3 vantage = corner + new Vector3(-23f, 21f, 19f);
                var previousPosition = camera.transform.position;
                var previousRotation = camera.transform.rotation;
                camera.transform.SetPositionAndRotation(vantage, Quaternion.LookRotation(corner + Vector3.up * 2f - vantage));
                ShotgunNeko.Night.Editor.NightVerification.Capture(camera, "CityPerimeter/corner");
                camera.transform.SetPositionAndRotation(previousPosition, previousRotation);
            }

            const float startDepth = -7.2f;
            player.MoveToSpawn(new Pose(row.TransformPoint(new Vector3(0f, .05f, startDepth)), facing));
            for (int i = 0; i < 105; i++)
            {
                player.SetInput(Vector2.up, false, false, false);
                yield return null;
            }
            Idle();
            Vector3 local = row.InverseTransformPoint(player.Position);
            bool visibleWall = Physics.Raycast(player.Position + Vector3.up * .55f, row.forward, out var hit, 1f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                hit.collider.transform.IsChildOf(row.parent) && hit.collider.GetComponent<MeshRenderer>();
            Check(player.Grounded && local.z > startDepth + 1f && local.z < .1f && visibleWall,
                "A01/B06", "외곽에서 전진 입력을 계속해도 눈앞의 실제 외벽이 이동을 막음",
                $"출발선에서 {local.z - startDepth:0.00}m 이동, 보이는 외벽 {(visibleWall ? $"{hit.distance:0.00}m" : "없음")}");
        }

        static IEnumerator PlayRooftopBoundary()
        {
            var stage = Object.FindAnyObjectByType<GeneratedCityStage>();
            if (!world.Flow.TryStartRun() || !stage)
            {
                Check(false, "B06", "외곽 검증용 도시를 시작할 수 있음");
                yield break;
            }
            // 전투 대신 실제 도시의 로프·반동·충돌만 입력으로 재현한다.
            world.Enemies.BeginStage(Array.Empty<Vector3>(), world.Run.SeedOf(1), world.Waves.For(1));
            var perimeter = stage.transform.GetChild(0).Find("Perimeter buildings");
            Check(perimeter && perimeter.childCount == 4, "B06", "네 방향 모두 외곽 건물과 경계 존재");
            if (!perimeter) yield break;

            // The second half of the route crosses the 12-second first drop.
            // Keep the real controller, camera, city and physics running, but do
            // not open a choice UI in the middle of a paired collision trial.
            bool running = world.enabled;
            world.enabled = false;
            try
            {
                var checks = CheckRoofSides(perimeter);
                while (checks.MoveNext()) yield return null;
            }
            finally { world.enabled = running; }
        }

        static IEnumerator CheckRoofSides(Transform perimeter)
        {
            foreach (Transform row in perimeter)
            {
                var boundary = row.Find("Outer boundary collider")?.GetComponent<BoxCollider>();
                if (!boundary)
                {
                    Check(false, "B06", $"{row.name} 투명 경계 준비");
                    continue;
                }
                var lips = PerimeterRoofLips(row).ToArray();
                (Vector3 Lip, float RoofHeight)? route = null;
                RoofFlight withoutBoundary = null;
                boundary.enabled = false;
                try
                {
                    foreach (var candidate in lips)
                    {
                        withoutBoundary = new RoofFlight();
                        var control = FlyPastRoof(row, boundary, candidate.Lip, candidate.RoofHeight, withoutBoundary);
                        while (control.MoveNext()) yield return null;
                        if (!withoutBoundary.Crossed || !withoutBoundary.RoseAboveRoof) continue;
                        route = candidate;
                        break;
                    }
                }
                finally
                {
                    boundary.enabled = true;
                    Physics.SyncTransforms();
                }
                Check(route.HasValue, "B06", $"{row.name} 검증 경로는 투명 벽을 끄면 옥상 위를 지나 외곽을 넘어감",
                    withoutBoundary?.Describe() ?? "옥상 후보 없음");
                if (!route.HasValue) continue;
                var (lip, roofHeight) = route.Value;
                var withBoundary = new RoofFlight();
                var flight = FlyPastRoof(row, boundary, lip, roofHeight, withBoundary);
                while (flight.MoveNext()) yield return null;
                Check(withBoundary.Roped && withBoundary.Fired && withBoundary.RoseAboveRoof,
                    "A02/A03/B06", $"{row.name} 외벽에 로프를 걸고 샷건 반동으로 옥상 위까지 상승",
                    $"옥상 {roofHeight:F2}m, {withBoundary.Describe()}");
                Check(withBoundary.RoseAboveRoof && withBoundary.ReachedWall && !withBoundary.Crossed,
                    "A01/B06", $"{row.name} 실제 옥상 위 이탈 시도를 투명 벽이 막음", withBoundary.Describe());
            }
            Idle();
            Check(errors == 0, "실행", "플레이 중 오류·예외 로그 없음", errors == 0 ? "" : firstError);
        }

        sealed class RoofFlight
        {
            public bool Roped, Fired, RoseAboveRoof, ReachedWall, Crossed;
            public float Peak, Farthest;
            public Vector3 Final;
            public string Describe() => $"최고 {Peak:F2}m, 가장 멀리 {Farthest:F2}m, 끝 위치 {Final:F2}, 로프 {Roped}, 발사 {Fired}";
        }

        static IEnumerable<(Vector3 Lip, float RoofHeight)> PerimeterRoofLips(Transform row)
        {
            foreach (float x in new[] { 0f, -3f, 3f, -6f, 6f, -9f, 9f })
            {
                if (!Physics.Raycast(row.TransformPoint(new Vector3(x, 20f, .45f)), Vector3.down, out var roof, 19f) ||
                    !roof.collider.transform.IsChildOf(row) || !roof.collider.GetComponentInParent<RopeSwingSurface>()) continue;
                Vector3 probe = row.TransformPoint(new Vector3(x, roof.point.y - row.position.y - .08f, -2f));
                if (!Physics.Raycast(probe, row.forward, out var front, 3f) ||
                    front.collider.GetComponentInParent<RopeSwingSurface>() != roof.collider.GetComponentInParent<RopeSwingSurface>()) continue;
                yield return (front.point, roof.point.y);
            }
        }

        static IEnumerator FlyPastRoof(Transform row, BoxCollider boundary, Vector3 lip, float roofHeight, RoofFlight result)
        {
            Vector3 localLip = row.InverseTransformPoint(lip);
            float wallFace = boundary.transform.localPosition.z + boundary.center.z - boundary.size.z * .5f;
            Vector3 spawn = row.TransformPoint(new Vector3(localLip.x, .05f, localLip.z - 2.4f));
            Vector3 beyond = row.TransformPoint(new Vector3(localLip.x, 0f, wallFace + 3f));
            player.BeginRun(new Pose(spawn, Quaternion.LookRotation(row.forward)));
            for (int settle = 0; settle < 5; settle++) yield return null;
            player.AimAt(lip);
            player.SetInput(Vector2.zero, false, true, false);
            yield return null;
            result.Roped = player.SurfaceSwing;

            for (int i = 0; i < 165; i++)
            {
                if (!result.Fired && player.Position.y >= roofHeight - 1.45f && player.Velocity.y > 1f)
                {
                    player.AimAt(player.Position - row.forward * 3f - Vector3.up * 12f);
                    player.SetInput(Towards(beyond), false, false, true);
                    yield return null;
                    result.Fired = player.Ammo == 1;
                }
                Vector3 local = row.InverseTransformPoint(player.Position);
                result.Peak = Mathf.Max(result.Peak, player.Position.y);
                result.Farthest = Mathf.Max(result.Farthest, local.z);
                result.RoseAboveRoof |= player.Position.y > roofHeight + .2f;
                result.ReachedWall |= player.Position.y > roofHeight + .15f && !player.Grounded &&
                    local.z >= wallFace - player.PlayerRadius - .14f;
                result.Crossed |= local.z > wallFace + .15f;
                result.Final = local;
                if (result.Crossed) break;
                if (result.Fired)
                {
                    player.AimAt(player.Position + row.forward * 10f + Vector3.up);
                    player.SetInput(Towards(beyond), false, false, false);
                }
                yield return null;
            }
            Idle();
        }

        static IEnumerator PlayOpening()
        {
            player.TakeDamage(player.Health);
            if (!world.Flow.TryStartRun())
            {
                Check(false, "B04/B05", "첫 웨이브 페이스 검증을 위한 재시작");
                yield break;
            }

            var run = world.Run;
            bool practiceOpening = run.OpeningPractice;
            bool hasPracticeWall = run.TryGetPracticeRopePoint(out var practiceWall);
            int firstPeak = 0, secondPeak = 0, fullPeak = 0;
            float firstDrop = -1f, returnHeight = 0f;
            bool safeOpening = true, visibleTarget = false, aimablePracticeWall = false;
            for (int i = 0; i < 1120 && world.Flow.Current.Phase == RunPhase.Combat; i++)
            {
                float elapsed = run.WaveDuration - run.TimeRemaining;
                int live = world.Enemies.LiveCount;
                if (elapsed < 6f)
                {
                    firstPeak = Mathf.Max(firstPeak, live);
                    safeOpening &= player.Health == player.MaxHealth;
                    if (i == 25 && hasPracticeWall) player.AimAt(practiceWall);
                    if (i == 26) aimablePracticeWall = player.HasAimTarget;
                    if (!visibleTarget && run.TryGetPracticeTargetPoint(out var point))
                    {
                        Vector3 origin = player.RopeOrigin;
                        Vector3 gap = point - origin;
                        visibleTarget = Vector3.Dot(run.Spawn.rotation * Vector3.forward, gap.normalized) > .6f &&
                            Physics.Raycast(origin, gap.normalized, out var hit, gap.magnitude + .02f,
                                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                            world.Registry.TryGetTargetId(hit.collider, out int id) &&
                            world.Enemies.TryGetHealth(id, out int hp) && hp == 1;
                    }
                }
                else if (elapsed < 12f) secondPeak = Mathf.Max(secondPeak, live);
                else fullPeak = Mathf.Max(fullPeak, live);
                if (firstDrop < 0f && world.Rewards.TryGetCatnipPosition(false, out var drop))
                {
                    firstDrop = elapsed;
                    returnHeight = drop.y;
                }
                if (elapsed >= 6f && player.Health < player.MaxHealth) player.Heal(player.MaxHealth);
                yield return null;
            }
            Check(practiceOpening && safeOpening && visibleTarget && hasPracticeWall && aimablePracticeWall,
                "A02/B04", "출발점 전방에서 로프 벽과 체력 1의 공격하지 않는 연습 드론을 조준할 수 있음",
                $"벽 {hasPracticeWall}/{aimablePracticeWall}, 드론 {visibleTarget}, 무피격 {safeOpening}");
            Check(firstPeak == 1 && secondPeak == 6 && fullPeak == 10 && Mathf.Abs(firstDrop - 12f) < .06f,
                "B04/B05", "첫 웨이브는 적 1→6→10기로 늘고 12초에 첫 캣닢 등장",
                $"최대 {firstPeak}→{secondPeak}→{fullPeak}, 드롭 {firstDrop:F2}초, 높이 {returnHeight:F2}m");

            if (player.IsAlive) player.TakeDamage(player.Health);
            if (!world.Flow.TryStartRun()) yield break;
            Idle();
            yield return null;
            int practiceId = world.Registry.IdsOf(TargetKind.Machine).FirstOrDefault();
            bool destroyed = world.Enemies.LiveCount == 1 && practiceId > 0 && world.Registry.ApplyShotgunHit(practiceId, 1) == HitResult.Killed;
            AdvanceSurvivalTo(5.5f);
            yield return null;
            Check(destroyed && run.OpeningPractice && !run.TryGetPracticeTargetPoint(out _) && world.Enemies.LiveCount == 0,
                "B04", "연습 드론을 처치하면 6초까지 대체 적이 나타나지 않음");
        }

        static IEnumerator VerifySecondWaveRoster(WaveSpec spec)
        {
            var enemies = world.Enemies;
            var kinds = spec.machines.Select(prefab => prefab.GetComponent<AlleyMachine>().Kind).ToArray();
            Check(kinds.Length == 4 && enemies.MaxAlive == spec.maxAlive && enemies.StageBossPrefab == spec.boss,
                "B08", "2스테이지의 4종 구성과 동시 상한 및 보스 프리팹이 적용됨");
            if (kinds.Length != 4) yield break;

            seenKinds.Clear();
            float[] elapsed = { 0f, 20f, 40f };
            for (int phase = 0; phase < elapsed.Length; phase++)
            {
                if (phase > 0) AdvanceSurvivalTo(elapsed[phase] + .02f);
                for (int i = 0; i < 150 && world.Flow.Current.Phase == RunPhase.Combat; i++)
                {
                    Purge();
                    yield return null;
                }
                Check(seenKinds.SetEquals(kinds.Take(phase + 2)), "B08", $"2웨이브 {elapsed[phase]:0}초 이후에만 {phase + 2}종 등장",
                    string.Join(", ", seenKinds));
            }
        }

        static IEnumerator PlayCampaignEnd(GeneratedCityStage stage)
        {
            var flow = world.Flow;
            var run = world.Run;
            if (player.IsAlive) player.TakeDamage(player.Health);
            if (!flow.TryStartRun() || run.FinalStage != 5)
            {
                Check(false, "B07", "5웨이브 캠페인 시작");
                yield break;
            }

            var stages = new List<int>();
            var display = Object.FindAnyObjectByType<MarketDisplay>();
            var countdown = display ? display.GetComponentsInChildren<Text>().FirstOrDefault(label => label.name == "Wave") : null;
            for (int wave = 1; wave <= run.FinalStage; wave++)
            {
                var spec = world.Waves.For(wave);
                if (flow.Current.Stage != wave || stage.LastReport.Stage != wave || run.WaveDuration != spec.durationSeconds) break;
                stages.Add(wave);

                if (wave == run.FinalStage)
                {
                    var label = display ? display.GetComponentsInChildren<Text>().FirstOrDefault(item => item.name == "District") : null;
                    Check(label && label.text.Contains("05 / 05"), "A06", "마지막 웨이브 HUD가 05 / 05를 표시");
                    int peak = 0;
                    for (int i = 0; i < 1320 && flow.Current.Phase == RunPhase.Combat; i++)
                    {
                        player.Heal(player.MaxHealth);
                        peak = Mathf.Max(peak, world.Enemies.LiveCount);
                        yield return null;
                    }
                    Check(peak == spec.maxAlive, "B08", "실제 생성 도시의 마지막 웨이브 동시 적 상한 도달", $"{peak} / {spec.maxAlive}기");
                }

                AdvanceSurvivalTo((wave == run.FinalStage ? run.BossStartSeconds : run.WaveDuration) + .05f);
                var mid = CollectAndChoose(boss: false);
                while (mid.MoveNext()) yield return null;
                if (wave == 1)
                {
                    yield return null;
                    Check(countdown && countdown.text.Contains("남은 금색 캣닢 1개"), "A06", "중간 캣닢을 먼저 고르면 남은 금색 캣닢을 안내함");
                }
                var end = CollectAndChoose(boss: true);
                while (end.MoveNext()) yield return null;
                if (wave == run.FinalStage)
                {
                    Check(flow.Current.Phase == RunPhase.Combat && run.TimeRemaining > 42f &&
                        run.CatnipRewardsChosen == 2 && world.Registry.IsLive(world.Enemies.StageBossId),
                        "B05/B07", "마지막 선택 직후 압축기를 상대로 10번째 증강 사용 가능");
                    AdvanceSurvivalTo(run.WaveDuration + .01f);
                }
            }

            Check(stages.Count == 5 && flow.Current.Stage == 5 && flow.Current.Phase == RunPhase.Cleared,
                "B07", "통합 도시에서 5웨이브의 두 증강 선택 후 엔딩", $"진입 {string.Join(", ", stages)}, 종료 {flow.Current.Phase}");
            Check(flow.TryStartRun() && flow.Current.Stage == 1 && run.CatnipRewardsChosen == 0 && player.Capacity == 2,
                "B07", "5웨이브 엔딩 후 초기 상태로 재시작");
        }

        static IEnumerator PlayPauseMenu()
        {
            var display = Object.FindAnyObjectByType<MarketDisplay>();
            var widgets = display.GetComponentsInChildren<RectTransform>(true);
            RectTransform Widget(string name) => widgets.First(item => item.name == name);
            var pause = Widget("Pause menu").gameObject;
            var run = world.Run;
            int enemy = world.Enemies.SpawnNormal();
            Click("Pause button");
            yield return null;
            Check(pause.activeSelf && Time.timeScale == 0f && AudioListener.pause && player.InputSuspended &&
                  Widget("No owned upgrades").gameObject.activeInHierarchy,
                "A06", "일시정지 메뉴를 열면 보유 증강이 없는 상태 표시",
                $"메뉴 {pause.activeSelf}, 시간 배율 {Time.timeScale}, 오디오 일시정지 {AudioListener.pause}");
            var time = run.TimeRemaining;
            Vector3 position = player.Position;
            int shells = player.Ammo;
            bool tracked = world.Registry.TryGetRopeTarget(enemy, out var savedEnemy);
            player.SetInput(Vector2.up, true, true, true);
            for (int i = 0; i < 12; i++) yield return null;
            Check(run.TimeRemaining == time && player.Position == position && player.Ammo == shells && tracked &&
                  world.Registry.TryGetRopeTarget(enemy, out var heldEnemy) && heldEnemy.Anchor == savedEnemy.Anchor,
                "A06/B07", "일시정지 중 생존 시간·플레이어·적·발사 상태 고정");
            Click("Resume game");
            yield return null;
            yield return null;
            Check(!pause.activeSelf && Time.timeScale == 1f && !AudioListener.pause && !player.InputSuspended && run.TimeRemaining < time,
                "A06", "계속하기를 눌러 진입하기 전 전투와 시간을 재개");

            AdvanceSurvivalTo(run.MidRewardSeconds + .02f);
            if (!world.Rewards.TryGetCatnipPosition(false, out Vector3 catnip))
            {
                Check(false, "B05", "보유 증강 UI 검증용 캣닢 확인");
                yield break;
            }
            Click("Pause button");
            yield return null;
            player.MoveToSpawn(new Pose(catnip + Vector3.down * .5f, Quaternion.identity));
            yield return null;
            yield return null;
            Check(pause.activeSelf && world.Rewards.CatnipCount == 1 && run.Current.Phase == RunPhase.Combat,
                "A06/B05", "일시정지 중 캣닢이 소비되거나 증강 화면이 열리지 않음");
            Click("Resume game");
            yield return null;
            yield return null;
            var offer = run.Current.Offer;
            if (offer == null || offer.Options.Count != 3) throw new InvalidOperationException("Expected three upgrade cards");
            var third = offer.Options[2];
            int previousLevel = player.GetUpgradeLevel(third.Kind);
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(UnityEngine.InputSystem.Key.Digit3));
                for (int i=0; i<4 && run.Current.Phase==RunPhase.ChoosingUpgrade; i++) yield return null;
                Check(run.Current.Phase==RunPhase.Combat && player.GetUpgradeLevel(third.Kind)==previousLevel+third.Amount &&
                    Widget($"Owned HUD {third.Kind}").gameObject.activeInHierarchy,
                    "A06", "숫자키 3으로 세 번째 증강을 고르면 전투 HUD에 즉시 표시");
            }
            finally { InputSystem.RemoveDevice(keyboard); }

            foreach (UpgradeKind kind in Enum.GetValues(typeof(UpgradeKind)))
                if (player.GetUpgradeLevel(kind) == 0) player.TryApplyUpgrade(new UpgradeOption(kind, 1));
            player.TryApplyUpgrade(new UpgradeOption(UpgradeKind.ScrapDomino, 1));
            Click("Pause button");
            yield return null;
            var owned = pause.GetComponentsInChildren<Text>();
            var names = owned.Where(label => label.name == "Owned name").ToArray();
            var effects = owned.Where(label => label.name == "Owned effect").ToArray();
            Check(names.Length == 14 && effects.Length == 14 && names.Any(label => label.text == "고철 도미노  ×2") &&
                  names.Any(label => label.text == "구름 발판") && names.Any(label => label.text == "발차기 파동") &&
                  names.Any(label => label.text == "생선 도장") && names.Any(label => label.text == "박자 장전") &&
                  pause.GetComponentsInChildren<Image>().Count(img => img.name == "Owned icon" && img.sprite && img.enabled) == 14 &&
                  names.Any(label => label.text.Contains("골목 당구")) && names.Any(label => label.text.Contains("벽차기")) &&
                  effects.Any(label => label.text.Contains("2.85") && label.text.Contains("피해 6")) &&
                  effects.All(label => label.text.All(ch => char.IsWhiteSpace(ch) || label.font.HasCharacter(ch))),
                "A06", "일시정지 화면에 보유 증강 14종과 아이콘 및 중첩 효과 수치 표시");
            Click("Resume game");
            yield return null;

            player.TakeDamage(player.Health);
            float rescueScale = Time.timeScale;
            Click("Pause button");
            yield return null;
            for (int i = 0; i < 65; i++) yield return null;
            Click("Resume game");
            yield return null;
            Check(rescueScale > 0f && rescueScale < 1f && Time.timeScale == rescueScale && player.IsAlive,
                "A05/A06", "아홉 목숨 시간 감속 중 멈췄다 다시 이어서 진행");

            void Click(string name)
            {
                var button = Widget(name).gameObject;
                var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
                ExecuteEvents.Execute<IPointerDownHandler>(button, pointer, ExecuteEvents.pointerDownHandler);
                ExecuteEvents.Execute<IPointerClickHandler>(button, pointer, ExecuteEvents.pointerClickHandler);
            }
        }

        static IEnumerator PlayEnemyPressure(GeneratedCityStage stage)
        {
            var layout = world.Run.Layout;
            var wave = new WaveSpec { machines = world.Waves.For(1).machines, maxAlive = 4 };
            var enemies = world.Enemies;
            var targets = world.Registry;
            Vector3 spawn = layout.Spawn.position;
            player.BeginRun(layout.Spawn);
            enemies.BeginStage(layout.EnemySpawns, world.Run.SeedOf(1), wave);
            var distant = layout.EnemySpawns.OrderByDescending(at => Planar(at, spawn)).Take(4)
                .Select(at => enemies.SpawnNormalAt(at)).ToArray();
            int[] hp = distant.Select(id =>
            {
                targets.ApplyShotgunHit(id, 1);
                enemies.TryGetHealth(id, out int health);
                return health;
            }).ToArray();
            var arrivalDirections = new Dictionary<int, string>();
            for (int i = 0; i < 190 && arrivalDirections.Count < distant.Length; i++)
            {
                foreach (int id in distant)
                {
                    if (arrivalDirections.ContainsKey(id) || !targets.TryGetRopeTarget(id, out var target) ||
                        Planar(target.Anchor, spawn) > 21f) continue;
                    Vector3 gap = target.Anchor - spawn;
                    arrivalDirections[id] = Mathf.Abs(gap.x) > Mathf.Abs(gap.z) ? (gap.x > 0f ? "동" : "서") : (gap.z > 0f ? "북" : "남");
                }
                yield return null;
            }
            int directions = arrivalDirections.Values.Distinct().Count();
            Check(arrivalDirections.Count == 4 && directions >= 3 && distant.Select((id, i) =>
                    enemies.TryGetHealth(id, out int health) && health == hp[i]).All(kept => kept) && enemies.LiveCount == 4 && enemies.Kills == 0,
                "B04", "멀어진 적은 체력과 타깃을 보존하며 플레이어 주변으로 분산",
                $"재배치 {arrivalDirections.Count}기, 방향 {string.Join(", ", arrivalDirections.Values)}");

            var south = stage.transform.GetChild(0).Find("Perimeter buildings/South");
            Vector3 roofProbe = south.TransformPoint(new Vector3(6f, 22f, 2.1f));
            if (!Physics.Raycast(roofProbe, Vector3.down, out var roof, 21f) || !roof.collider.transform.IsChildOf(south))
            {
                Check(false, "B04", "옥상 압박 검증 지점 확보");
                yield break;
            }
            Vector3 roofSpawn = roof.point + Vector3.up * .05f;
            Vector3 ground = south.TransformPoint(new Vector3(6f, 0f, -5f));
            for (int attempt = 0; attempt < 2; attempt++)
            {
                bool dodge = attempt == 1;
                player.BeginRun(new Pose(roofSpawn, Quaternion.LookRotation(south.right)));
                enemies.BeginStage(Array.Empty<Vector3>(), 71, wave);
                enemies.SpawnNormalAt(ground);
                var machine = Object.FindObjectsByType<AlleyMachine>().Single();
                for (int i = 0; i < 140 && machine.Phase != MachinePhase.RoofWarning; i++) yield return null;
                var marker = machine.GetComponentsInChildren<LineRenderer>().FirstOrDefault(line => line.name == "Attack outline");
                bool warned = machine.Phase == MachinePhase.RoofWarning && marker && marker.enabled &&
                    Mathf.Abs(marker.GetPosition(0).y - roof.point.y) < .15f && player.Health == player.MaxHealth;
                if (dodge)
                {
                    // The strike stays at the marked point after the player leaves it.
                    player.SetInput(Vector2.up, false, false, false);
                    for (int i = 0; i < 37; i++) yield return null;
                    Idle();
                }
                for (int i = 0; i < 90 && machine.Phase == MachinePhase.RoofWarning; i++) yield return null;
                Check(warned && (dodge ? player.Health == player.MaxHealth && Planar(player.Position, roofSpawn) > 1.9f
                                      : player.Health == player.MaxHealth - 1),
                    "B04", dodge ? "옥상 경고 원 밖으로 달려 피할 수 있음" : "옥상에 머물면 적이 예고를 띄우고 1 피해를 줌",
                    $"예고 {warned}, 체력 {player.Health}, 이동 거리 {Planar(player.Position, roofSpawn):F2}m");
            }
        }

        static IEnumerator PlayRetreatPressure()
        {
            var enemies = world.Enemies;
            var layout = world.Run.Layout;
            var wave = new WaveSpec { machines = world.Waves.For(1).machines, maxAlive = 6 };
            int seed = world.Run.SeedOf(1);
            enemies.BeginStage(Array.Empty<Vector3>(), seed, wave);
            Physics.SyncTransforms();
            var headings = new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
            var lane = (from point in layout.EnemySpawns
                        from direction in headings
                        let origin = point + Vector3.up * .7f
                        where !Physics.SphereCast(origin, .34f, direction, out _, 31f) &&
                              !Physics.SphereCast(origin, .34f, -direction, out _, 18f)
                        select (point, direction)).FirstOrDefault();
            if (lane.direction == Vector3.zero)
            {
                Check(false, "B04", "후진 사격 검증에 쓸 도로 확보");
                yield break;
            }

            StartPursuit();
            float closestAhead = float.PositiveInfinity, closestSide = float.PositiveInfinity, closestRear = float.PositiveInfinity;
            bool surrounded = false;
            int shots = 0;
            for (int i = 0; i < 300 && player.IsAlive; i++)
            {
                bool fire = i % 32 == 0 && !player.CyclingShot && player.Ammo > 0;
                if (fire) shots++;
                player.SetInput(Vector2.down, false, false, fire);
                yield return null;

                if (i % 6 != 0) continue;
                int directions = 0;
                foreach (var machine in Object.FindObjectsByType<AlleyMachine>())
                {
                    if (machine.IsRetiring) continue;
                    Vector3 gap = machine.Anchor - player.Position;
                    gap.y = 0f;
                    float distance = gap.magnitude;
                    if (distance < .01f) continue;
                    float alignment = Vector3.Dot(gap, lane.direction) / distance;
                    if (distance < 16f) directions |= alignment >= .40f ? 1 : alignment <= -.40f ? 2 : 4;
                    if (alignment >= .40f) closestAhead = Mathf.Min(closestAhead, distance);
                    else if (alignment <= -.40f) closestRear = Mathf.Min(closestRear, distance);
                    else closestSide = Mathf.Min(closestSide, distance);
                }
                surrounded |= directions == 7;
            }
            Idle();
            float retreated = Vector3.Dot(player.Position - lane.point, lane.direction);
            Check(shots >= 2 && retreated >= 17f && closestAhead < 9f && closestSide < 16f && closestRear < 16f &&
                  player.Health < player.MaxHealth,
                "B04", "한 방향으로 후진 사격해도 이동 방향과 옆 골목에서 적 접근",
                $"후진 {retreated:F1}m, 사격 {shots}회, 가장 가까운 적 진행 {closestAhead:F1}m/측면 {closestSide:F1}m/후방 {closestRear:F1}m, 세 방향 동시 접근 {surrounded}, 체력 {player.Health}");

            StartPursuit();
            AlleyMachine attacker = null;
            for (int i = 0; i < 260 && !attacker; i++)
            {
                player.SetInput(Vector2.down, false, false, i % 32 == 0 && !player.CyclingShot && player.Ammo > 0);
                yield return null;
                attacker = Object.FindObjectsByType<AlleyMachine>()
                    .FirstOrDefault(machine => machine.Phase == MachinePhase.CutoffWarning);
            }
            Idle();
            var outline = attacker ? attacker.GetComponentsInChildren<LineRenderer>()
                .FirstOrDefault(line => line.name == "Attack outline" && line.enabled) : null;
            if (!outline)
            {
                Check(false, "B04", "진행 방향에서 고정된 원으로 공격 예고");
                yield break;
            }

            Vector3 mark = outline.GetPosition(0);
            int health = player.Health;
            bool fixedMark = true;
            for (int i = 0; i < 65 && attacker.Phase == MachinePhase.CutoffWarning; i++)
            {
                fixedMark &= Vector3.Distance(mark, outline.GetPosition(0)) < .01f;
                yield return null;
            }
            Check(fixedMark && attacker.Phase == MachinePhase.CutoffImpact && player.Health == health,
                "B04", "원형 예고를 보고 멈추면 경로 차단 공격을 피함", $"체력 {health}→{player.Health}");

            void StartPursuit()
            {
                player.BeginRun(new Pose(lane.point + Vector3.up * .04f, Quaternion.LookRotation(-lane.direction)));
                enemies.BeginStage(layout.EnemySpawns, seed, wave);
                for (int i = 0; i < 4; i++) enemies.SpawnNormalAt(lane.point - lane.direction * (9f + 2.7f * i));
            }
        }

        static IEnumerator PlayDomino()
        {
            var enemies = world.Enemies;
            var targets = world.Registry;
            var mule = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/NightRun/Enemies/Prefabs/Crate Mule.prefab");
            enemies.BeginStage(Array.Empty<Vector3>(), 407, new WaveSpec { machines = new[] { mule } });
            Vector3 origin = new(250f, 2f, 250f);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.SetPositionAndRotation(origin + Vector3.down * .1f, Quaternion.identity);
            floor.transform.localScale = new Vector3(24f, .2f, 24f);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = origin + new Vector3(-1f, 1f, 0f);
            wall.transform.localScale = new Vector3(.2f, 2f, 4.25f);
            player.MoveToSpawn(new Pose(origin + Vector3.back * 5f, Quaternion.identity));

            int[] chain = new int[4];
            AlleyMachine source = null;
            for (int i = 0; i < chain.Length; i++)
            {
                chain[i] = SpawnDominoFixture(origin + Vector3.forward * (i * 2.05f), out var machine);
                enemies.TryGetHealth(chain[i], out int health);
                if (health > 6) targets.ApplyShotgunHit(chain[i], health - 6);
                if (i == 0) source = machine;
            }
            int witness = SpawnDominoFixture(origin + new Vector3(2.6f, 0f, -.6f), out _);
            int shielded = SpawnDominoFixture(origin + Vector3.left * 2f, out _);
            enemies.TryGetHealth(witness, out int witnessHealth);
            enemies.TryGetHealth(shielded, out int shieldedHealth);
            int killsBefore = enemies.Kills;
            var upgrade = new UpgradeOption(UpgradeKind.ScrapDomino, 1);
            bool acquired = player.TryApplyUpgrade(upgrade) && player.TryApplyUpgrade(upgrade);
            Check(acquired && player.GetUpgradeLevel(upgrade.Kind) == 2, "B05", "실제 플레이어에게 고철 도미노를 두 번 적용");
            source.transform.position += Vector3.up * 4f;
            Physics.SyncTransforms();
            targets.ApplyShotgunHit(chain[0], int.MaxValue);

            for (int i = 0; i < 30; i++) yield return null;
            Check(targets.IsLive(chain[1]) && enemies.TryGetHealth(witness, out int beforeImpact) &&
                  beforeImpact == witnessHealth && enemies.Kills == killsBefore + 1, "B04", "직접 처치 후 공중에 있는 동안 연쇄 피해 없음");
            SpawnDominoFixture(origin + new Vector3(8f, 0f, -5f), out var spawnedWhileFalling);
            Check(source != spawnedWhileFalling && source.IsRetiring, "B04", "낙하 중인 도미노 적의 풀 슬롯을 재사용하지 않음");
            for (int i = 0; i < 100 && enemies.TryGetHealth(witness, out int health) && health == witnessHealth; i++)
                yield return null;
            bool ringVisible = world.GetComponentsInChildren<LineRenderer>().Any(line => line.enabled &&
                line.name == "Upgrade shockwave" && line.startColor.r > line.startColor.g);
            bool witnessAlive = enemies.TryGetHealth(witness, out int afterImpact);
            Check(!targets.IsLive(chain[1]) && ringVisible && witnessAlive && witnessHealth - afterImpact == 6,
                "B04", "첫 착지에서 주황 충격파와 2중첩 피해 6 적용",
                $"충격파 표시 {ringVisible}, 체력 {witnessHealth}→{afterImpact}");

            for (int i = 0; i < 125; i++) yield return null;
            Check(!targets.IsLive(chain[2]) && targets.IsLive(chain[3]) && enemies.Kills == killsBefore + 3,
                "B04", "연쇄 처치가 한 번 더 착지 폭발하고 세 번째 연쇄는 발생하지 않음",
                $"생존 {string.Join(", ", chain.Select(targets.IsLive))}, 추가 처치 {enemies.Kills - killsBefore}");
            Check(enemies.TryGetHealth(shielded, out int behindWall) && behindWall == shieldedHealth,
                "B04", "벽이 첫 충격파와 연쇄 충격파를 차단함", $"체력 {shieldedHealth}→{behindWall}");
            Object.Destroy(wall);
            Object.Destroy(floor);
        }

        static int SpawnDominoFixture(Vector3 position, out AlleyMachine machine)
        {
            int id = world.Enemies.SpawnNormalAt(position);
            machine = Object.FindObjectsByType<AlleyMachine>()
                .First(actor => actor.GetComponentsInChildren<Collider>()
                    .Any(collider => world.Registry.TryGetTargetId(collider, out int owner) && owner == id));
            var tuning = new SerializedObject(machine);
            var settings = tuning.FindProperty("tuning");
            settings.FindPropertyRelative("speed").floatValue = 0f;
            settings.FindPropertyRelative("hover").floatValue = .4f;
            settings.FindPropertyRelative("attackRange").floatValue = .01f;
            tuning.ApplyModifiedPropertiesWithoutUndo();
            machine.Wake(position, id);
            return id;
        }
    }
}
