using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ShotgunNeko.ArtStudies;
using ShotgunNeko.Contracts;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShotgunNeko.World.Editor
{
    /// <summary>
    /// B 담당 계약과 TASK 6절 회귀 항목을 임시 플레이어로 확인하고, B06 생성 도시를 여러 시드로 만들어 본다.
    /// 플레이 모드 없이 합성 지점을 직접 조립해 호출하므로 실제 조작·이동·애니메이션은 확인 범위가 아니다.
    /// </summary>
    public static class CityWorldChecks
    {
        const string Report = "Logs/CityWorld-checks.txt";
        static readonly List<string> rows = new();
        static int failures;
        static CityWorld world;
        static StandInPlayer cat;
        static IRunFlow flow;
        static TargetRegistry targets;
        static EnemyDirector enemies;
        static RewardField rewards;
        static readonly Vector3 Arena = new(0f, 0f, 12f);

        [MenuItem("Shotgun Neko/City World/Run B contract checks")]
        public static void RunFromMenu()
        {
            int failed = Run();
            EditorSceneManager.OpenScene(CityWorldBuilder.TestAlleyScene);
            EditorUtility.DisplayDialog("City World", failed == 0 ? $"모든 항목 통과 ({rows.Count})" : $"{failed}개 실패. {Report} 확인", "OK");
        }

        /// <summary>배치 모드 진입점. 두 씬을 다시 만든 뒤 검증하고 실패 수에 따라 종료 코드를 낸다.</summary>
        public static void RunBatch()
        {
            try
            {
                if (!Array.Exists(Environment.GetCommandLineArgs(), arg => arg == "-cityWorldUseExistingScenes"))
                    CityWorldBuilder.BuildAll();
                EditorApplication.Exit(Run() == 0 ? 0 : 2);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        static void Check(bool ok, string id, string name, string detail = "")
        {
            if (!ok) failures++;
            string row = $"{(ok ? "PASS" : "FAIL")} | {id} | {name}" + (detail == "" ? "" : " | " + detail);
            rows.Add(row);
            Debug.Log("CITY_VERIFY " + row);
        }
        static void Note(string text)
        {
            rows.Add("INFO | " + text);
            Debug.Log("CITY_VERIFY INFO | " + text);
        }

        static int Kill(Vector3 at)
        {
            int id = enemies.SpawnNormalAt(at);
            targets.ApplyShotgunHit(id, 9999);
            enemies.SettleRetired();
            return id;
        }
        static void KillUntil(int kills)
        {
            int guard = 0;
            while (enemies.Kills < kills && guard++ < 500) Kill(Arena);
        }
        static void AdvanceTo(float elapsed)
        {
            var run = world.Run;
            run.Tick(Mathf.Max(0f, elapsed - (run.WaveDuration - run.TimeRemaining)), elapsed);
        }

        static void CollectCatnip(bool boss)
        {
            if (!rewards.TryGetCatnipPosition(boss, out var position))
                throw new InvalidOperationException("Expected catnip to be available.");
            cat.transform.position = position;
            world.Run.Tick(.016f, 0f);
        }
        static Vector3 AnchorOf(int id) => targets.TryGetRopeTarget(id, out var target) ? target.Anchor : Vector3.zero;

        static int Run()
        {
            rows.Clear();
            failures = 0;
            EditorSceneManager.OpenScene(CityWorldBuilder.TestAlleyScene);
            world = Object.FindAnyObjectByType<CityWorld>() ?? throw new InvalidDataException("Test Alley has no CityWorld.");
            world.Initialize();
            cat = (StandInPlayer)world.Socket;
            flow = world.Flow;
            targets = world.Registry;
            enemies = world.Enemies;
            rewards = world.Rewards;
            int changes = 0;
            RunState seen = default;
            flow.Changed += state => { changes++; seen = state; };

            // ── B01 초기 상태와 런 시작
            Check(flow.Current.Phase == RunPhase.Intro && flow.Current.Stage == 1 && flow.Current.Wave == 1, "B01", "초기 상태 Intro·1스테이지·1웨이브");
            Check(flow.TryStartRun(), "B01", "Intro에서 TryStartRun 성공");
            Check(!flow.TryStartRun(), "B01", "연속 두 번째 TryStartRun은 false");
            Check(cat.BeginRunCalls == 1 && flow.Current.Phase == RunPhase.Combat && changes == 1 && seen.Phase == RunPhase.Combat,
                "B01", "BeginRun 1회 뒤 Combat 한 번 통지", $"BeginRun={cat.BeginRunCalls} Changed={changes}");
            Check(Vector3.Distance(cat.Position, world.Run.Spawn.position) < .001f, "B01", "플레이어가 스폰 위치에 배치됨");

            // B02/B03 고정 골목의 일반 벽은 로프 표면으로 사용한다.
            Check(Object.FindObjectsByType<RopeSign>(FindObjectsInactive.Include).Length == 0 &&
                  targets.CountOf(TargetKind.Sign) == 0, "B03", "고정 골목에 간판 오브젝트와 간판 타깃이 없음");
            Vector3 origin = new(0f, 2f, 6.3f);
            bool hasWall = Physics.Raycast(origin, Vector3.right, out var wall, world.Socket.Rules.MaxRopeRange,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            Check(hasWall && wall.collider.GetComponentInParent<ShotgunNeko.Night.RopeSwingSurface>() &&
                  !targets.TryGetTargetId(wall.collider, out _), "B02/B03", "골목에서 고정 ID 없이 로프를 걸 수 있는 건물 외벽 확인");
            Check(!targets.TryGetTargetId(null, out _), "B03", "null 콜라이더는 false");

            // ── B04 피격·사망·풀 재사용
            int drone = enemies.SpawnNormalAt(Arena);
            enemies.TryGetHealth(drone, out int fullHp);
            Check(drone > 0 && targets.TryGetRopeTarget(drone, out var droneRope) && droneRope.Kind == TargetKind.Machine,
                "B04", "드론 등록, 종류 Machine");
            var droneColliders = Object.FindObjectsByType<ShotgunNeko.Night.AlleyMachine>(FindObjectsInactive.Exclude)
                .SelectMany(machine => machine.GetComponentsInChildren<Collider>()).ToArray();
            Check(droneColliders.Length > 0 && droneColliders.All(c => targets.TryGetTargetId(c, out int own) && own == drone),
                "B03", "드론의 콜라이더가 모두 같은 ID", $"콜라이더 {droneColliders.Length}개");
            Check(targets.ApplyShotgunHit(drone, 0) == HitResult.Rejected, "B04", "0 이하 피해는 Rejected");
            Check(targets.ApplyShotgunHit(drone, 1) == HitResult.Damaged && enemies.TryGetHealth(drone, out int hurt) && hurt == fullHp - 1,
                "B04", "생존 피격은 Damaged", $"HP {fullHp}→{fullHp - 1}");
            Check(targets.ApplyShotgunHit(drone, 9999) == HitResult.Killed && enemies.Kills == 1, "B04", "치명 피격은 Killed, 처치 수 +1");
            Check(targets.ApplyShotgunHit(drone, 1) == HitResult.Rejected && !targets.TryGetRopeTarget(drone, out _) &&
                  !droneColliders.Any(c => targets.TryGetTargetId(c, out _)), "B03", "죽은 뒤 옛 ID는 조회·피격 모두 실패");
            int pooled = enemies.PooledCount;
            enemies.SettleRetired();
            int reused = enemies.SpawnNormalAt(Arena);
            Check(enemies.PooledCount == pooled && reused > drone, "B03", "풀 슬롯 재사용 시 새 ID 발급", $"옛 {drone}, 새 {reused}");
            bool staleRejected = targets.ApplyShotgunHit(drone, 9999) == HitResult.Rejected;
            enemies.TryGetHealth(reused, out int fresh);
            Check(staleRejected && fresh == fullHp,
                "회귀", "옛 ID로 재사용된 새 드론을 때릴 수 없음", $"새 드론 HP {fresh}");

            // ── B03/B04 처형
            Vector3 anchor = AnchorOf(reused);
            float reach = world.Socket.Rules.ExecutionReach;
            Vector3 near = anchor + Vector3.back * (reach * .95f);
            Check(targets.TryExecute(reused, anchor + Vector3.back * (reach + 2f)) == ExecutionResult.Rejected, "B03", "도달 거리 밖 처형은 Rejected");
            var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plate.transform.position = anchor + Vector3.back * (reach * .85f);
            plate.transform.localScale = new Vector3(3f, 3f, .02f);
            Physics.SyncTransforms();
            Check(targets.TryExecute(reused, near) == ExecutionResult.Rejected && targets.IsLive(reused), "B03", "벽에 가려진 처형은 Rejected");
            Object.DestroyImmediate(plate);
            Physics.SyncTransforms();
            int before = enemies.Kills;
            Check(targets.TryExecute(reused, near) == ExecutionResult.Executed && enemies.Kills == before + 1, "B04", "처형 성공 시 Executed, 처치 수 +1");
            Check(targets.TryExecute(reused, near) == ExecutionResult.Rejected && enemies.Kills == before + 1, "회귀", "같은 드론 처형 두 번째 요청은 Rejected");
            enemies.SettleRetired();

            KillUntil(55);
            var run = world.Run;
            Check(enemies.Kills >= 55 && enemies.BossSpawnCount == 0 && rewards.CatnipCount == 0 &&
                Mathf.Approximately(run.TimeRemaining, run.WaveDuration), "B05/B07", "처치 수가 늘어나도 시간·캣닢·보스 상태에는 영향 없음");
            AdvanceTo(run.MidRewardSeconds - .25f);
            Check(rewards.CatnipCount == 0, "B05", "중간 보상 시각 직전에는 캣닢 없음");
            AdvanceTo(run.MidRewardSeconds);
            Check(rewards.CatnipDrops == 1 && rewards.TryGetCatnipPosition(false, out _) &&
                  flow.Current.Phase == RunPhase.Combat, "B05", "중간 보상 시각에 초록 캣닢 하나 생성");

            CollectCatnip(boss: false);
            var offer = flow.Current.Offer;
            Check(flow.Current.Phase == RunPhase.ChoosingUpgrade && offer != null && offer.Id > 0 && offer.Options.Count == 3 &&
                  offer.Options.Select(option => option.Kind).Distinct().Count() == 3 && rewards.CatnipCount == 0,
                "B05", "중간 캣닢을 먹으면 서로 다른 증강 후보 세 개 제안");
            Check(offer != null && offer.Options.Any(option => option.Kind is UpgradeKind.AirFireworks or UpgradeKind.ScrapDomino),
                "B05", "첫 증강 후보에 공중 폭죽 또는 고철 도미노가 포함됨");
            float pausedSeconds = run.TimeRemaining;
            run.Tick(10f, 0f);
            Check(flow.Current.Offer == offer && run.TimeRemaining == pausedSeconds && enemies.SpawnNormalAt(Arena) == 0,
                  "B07", "증강 선택 중 카운트다운과 적 생성 정지");
            Check(!flow.TryChooseUpgrade(offer.Id + 1, 0) && !flow.TryChooseUpgrade(offer.Id, offer.Options.Count) && !flow.TryChooseUpgrade(offer.Id, -1),
                "B05", "다른 offerId·범위 밖 인덱스는 false");
            cat.RefuseNextUpgrade = true;
            var firstKind = offer.Options[2].Kind;
            Check(!flow.TryChooseUpgrade(offer.Id, 2) && flow.Current.Offer == offer && flow.Current.Stage == 1 && cat.GetUpgradeLevel(firstKind) == 0,
                "B05", "적용 실패 시 같은 제안 유지, 성장·스테이지 불변");
            int moves = cat.MoveToSpawnCalls;
            bool first = flow.TryChooseUpgrade(offer.Id, 2), again = flow.TryChooseUpgrade(offer.Id, 0);
            Check(first && !again && cat.GetUpgradeLevel(firstKind) == 1, "회귀", "보상 더블클릭: 첫 요청만 성공하고 증강 레벨은 1");
            Check(flow.Current.Phase == RunPhase.Combat && flow.Current.Stage == 1 &&
                run.TimeRemaining == pausedSeconds && cat.MoveToSpawnCalls == moves, "B07", "첫 선택 뒤 남은 전투 시간부터 재개");

            AdvanceTo(run.BossStartSeconds - .25f);
            Check(enemies.BossSpawnCount == 0, "B04", "막판 시간 직전에는 보스 없음");
            AdvanceTo(run.BossStartSeconds);
            int boss = enemies.StageBossId;
            enemies.SpawnStageBoss(Arena);
            Check(enemies.BossSpawnCount == 1 && targets.TryGetRopeTarget(boss, out var bossRope) && bossRope.Kind == TargetKind.Boss,
                "B04", "막판 시간에 보스가 한 번만 등장");
            Vector3 bossNear = AnchorOf(boss) + Vector3.back * .1f;
            Check(targets.TryExecute(boss, bossNear) == ExecutionResult.Immune && targets.IsLive(boss), "B04", "보스 처형 요청은 Immune, 생존 유지");
            Check(targets.ApplyShotgunHit(boss, 1) == HitResult.Damaged, "B04", "보스 생존 피격은 Damaged");
            cat.TakeDamage(3);
            int hpBeforeBossKill = cat.Health;
            bool killed = targets.ApplyShotgunHit(boss, 99999) == HitResult.Killed;
            Check(killed && targets.ApplyShotgunHit(boss, 1) == HitResult.Rejected && rewards.CatnipCount == 0 &&
                flow.Current.Stage == 1 && run.TimeRemaining > 0f && cat.Health == hpBeforeBossKill + 2,
                "B07", "보스를 격파하면 체력 2를 한 번 회복하고 웨이브는 계속됨");
            cat.Heal(cat.MaxHealth);

            AdvanceTo(run.WaveDuration - .25f);
            Check(!rewards.TryGetCatnipPosition(true, out _), "B05", "생존 시간 직전에는 금색 캣닢 없음");
            int oldEnemy = enemies.SpawnNormalAt(Arena + Vector3.right * 3f);
            AdvanceTo(run.WaveDuration);
            bool endDrop = rewards.TryGetCatnipPosition(true, out var gold);
            Check(endDrop && gold.y - Ground(gold) < 1.35f && run.TimeRemaining == 0f &&
                  enemies.LiveCount == 0 && !targets.IsLive(oldEnemy) && enemies.SpawnNormalAt(Arena) == 0,
                "B05/B07", "생존 완료 때 적을 정리하고 접근 가능한 금색 캣닢 생성");
            foreach (UpgradeKind kind in Enum.GetValues(typeof(UpgradeKind)))
            {
                var option = new UpgradeOption(kind, 1);
                if (!option.CanStack && cat.GetUpgradeLevel(kind) == 0) cat.TryApplyUpgrade(option);
            }
            CollectCatnip(boss: true);
            var bossOffer = flow.Current.Offer;
            Check(bossOffer != null && bossOffer.Options.Count == 3 && bossOffer.Options.All(option => option.CanStack) &&
                bossOffer.Options.Select(option => option.Kind).Distinct().Count() == 3,
                "B05", "단일 획득 증강을 모두 가진 뒤에도 중첩 가능한 증강 세 장을 한 번씩 제안");
            Check(bossOffer != null && bossOffer.Id > offer.Id && flow.TryChooseUpgrade(bossOffer.Id, 0), "B07", "완료 캣닢 증강을 별도로 선택");
            Check(flow.Current.Phase == RunPhase.Combat && flow.Current.Stage == 2 && flow.Current.Offer == null &&
                  enemies.BossSpawnCount == 0 && cat.MoveToSpawnCalls == moves + 1 && cat.GetUpgradeLevel(firstKind) >= 1 &&
                  run.TimeRemaining == run.WaveDuration, "B07", "생존과 두 선택 완료 후 새 도시의 카운트다운으로 시작");

            // ── B05 츄르
            var sites = new List<Vector3> { new(3f, .4f, 0f), new(-3f, .4f, 0f), new(0f, .4f, 3f), new(0f, .4f, 6f) };
            int all = rewards.PlaceTreats(sites, 1f, new System.Random(7)), none = rewards.PlaceTreats(sites, 0f, new System.Random(7));
            Check(all == sites.Count && none == 0 && rewards.TreatCount == 0, "회귀", "츄르 배치 확률 100%는 전부, 0%는 전무", $"{all}/{sites.Count}, {none}/{sites.Count}");
            cat.transform.position = new Vector3(20f, 0f, -20f);
            rewards.PlaceTreats(new List<Vector3> { cat.Position, cat.Position }, 1f, new System.Random(7));
            int fullHealth = cat.Health;
            Check(rewards.CollectTreats() == 0 && rewards.TreatCount == 2, "B05", "최대 체력에서는 츄르를 소비하지 않음");
            cat.TakeDamage(1);
            int consumed = rewards.CollectTreats();
            Check(consumed == 1 && rewards.TreatCount == 1 && cat.Health == fullHealth, "회귀", "HP 9/10에서 츄르 1개만 소비, 두 번째는 남음",
                $"소비 {consumed}, 남은 츄르 {rewards.TreatCount}");
            int treatsBefore = rewards.TreatCount;
            Kill(Arena);
            Check(rewards.TreatCount == treatsBefore, "회귀", "적 사망만으로는 츄르가 생기지 않음");

            // 종료 직전에 죽으면 남은 시간을 넘겨도 완료 보상을 지급하지 않는다.
            AdvanceTo(run.WaveDuration - .25f);
            bool droppedBeforeDeath = rewards.TryGetCatnipPosition(false, out var dropped);
            cat.TakeDamage(9999);
            Check(droppedBeforeDeath && flow.Current.Phase == RunPhase.GameOver && cat.DiedEvents == 1 && rewards.CatnipCount == 0,
                "B07", "사망 시 GameOver, 남은 중간 캣닢 정리");
            cat.transform.position = dropped;
            run.Tick(run.WaveDuration, 0f);
            Check(flow.Current.Phase == RunPhase.GameOver && flow.Current.Offer == null && rewards.CatnipCount == 0,
                "회귀", "사망한 뒤 시간이 흘러도 완료 보상이나 다음 웨이브가 열리지 않음");
            Check(targets.ApplyShotgunHit(boss, 1) == HitResult.Rejected && enemies.SpawnNormalAt(Arena) == 0 &&
                  !flow.TryChooseUpgrade(offer.Id, 0), "B07", "GameOver에서는 피격·스폰·옛 제안 선택이 모두 거절");

            // ── 재시작과 전체 캠페인 완주
            Check(flow.TryStartRun() && flow.Current.Phase == RunPhase.Combat && flow.Current.Stage == 1 && cat.Capacity == 2 &&
                  cat.Health == cat.MaxHealth && enemies.Kills == 0 && cat.BeginRunCalls == 2, "회귀", "재시작 시 1스테이지·장탄 2·초기 체력·처치 수 0");
            bool chain = true, independent = true, sawDomino = false;
            int lastOffer = 0;
            var bossIds = new HashSet<int>();
            int finalStage = world.Run.FinalStage;
            for (int s = 1; s <= finalStage && chain; s++)
            {
                AdvanceTo(run.MidRewardSeconds);
                CollectCatnip(boss: false);
                var mid = flow.Current.Offer;
                sawDomino |= mid != null && mid.Options.Any(option => option.Kind == UpgradeKind.ScrapDomino);
                chain = mid != null && mid.Id > lastOffer && flow.TryChooseUpgrade(mid.Id, 0) && flow.Current.Stage == s;
                if (!chain) break;
                lastOffer = mid.Id;
                int dropsBefore = rewards.CatnipDrops;
                AdvanceTo(run.BossStartSeconds);
                int stageBoss = enemies.StageBossId;
                independent &= enemies.BossSpawnCount == 1 && stageBoss > 0 && bossIds.Add(stageBoss) &&
                    targets.IsLive(stageBoss) && enemies.Kills == 0;
                if (s < finalStage) AdvanceTo(run.WaveDuration);
                independent &= rewards.CatnipDrops == dropsBefore + 1 && rewards.CatnipCount == 1 &&
                    targets.IsLive(stageBoss) == (s == finalStage) && enemies.Kills == 0;

                CollectCatnip(boss: true);
                var next = flow.Current.Offer;
                sawDomino |= next != null && next.Options.Any(option => option.Kind == UpgradeKind.ScrapDomino);
                chain &= flow.Current.Phase == RunPhase.ChoosingUpgrade && flow.Current.Stage == s && next != null && next.Id > lastOffer;
                if (!chain) break;
                lastOffer = next.Id;
                chain &= flow.TryChooseUpgrade(next.Id, 0);
                if (s == finalStage)
                {
                    Check(flow.Current.Phase == RunPhase.Combat && targets.IsLive(stageBoss) &&
                        Mathf.Abs(run.TimeRemaining - (run.WaveDuration - run.BossStartSeconds)) < .05f &&
                        run.CatnipRewardsChosen == 2 && !flow.TryChooseUpgrade(next.Id, 1),
                        "B05/B07", "최종 금색 캣닢을 먼저 선택해도 보스와 생존 시간이 유지됨",
                        $"비교용 골목에서 보스 등장 후 남은 시간 {run.TimeRemaining:F2}초, 기대 {run.WaveDuration-run.BossStartSeconds:F2}초");
                    AdvanceTo(run.WaveDuration);
                    independent &= !targets.IsLive(stageBoss) && rewards.CatnipDrops == dropsBefore + 1;
                }
                chain &= s < finalStage ? flow.Current.Phase == RunPhase.Combat && flow.Current.Stage == s + 1
                                : flow.Current.Phase == RunPhase.Cleared;
            }
            Check(chain && finalStage == 5 && flow.Current.Phase == RunPhase.Cleared && world.Run.CatnipRewardsChosen == 2, "B07", "5스테이지의 두 보상 뒤 Cleared 도달",
                $"최종 단계 {flow.Current.Phase}, 스테이지 {flow.Current.Stage}, 장탄 {cat.Capacity}");
            Check(independent && bossIds.Count == finalStage, "B08", "다섯 스테이지를 적 처치 없이 생존하고 금색 보상을 한 번씩 획득",
                $"서로 다른 보스 ID {bossIds.Count}개");
            Note($"이번 완주에서 고철 도미노 제안 관측: {sawDomino}");
            Check(!flow.TryChooseUpgrade(lastOffer, 0) && enemies.SpawnNormalAt(Arena) == 0, "B07", "Cleared에서는 옛 제안·전투가 무효");
            Check(flow.TryStartRun() && flow.Current.Stage == 1 && cat.Capacity == 2 && flow.Current.Phase == RunPhase.Combat, "회귀", "엔딩 뒤 새 런은 초기 상태");

            try { WaveChecks(); }
            catch (Exception e)
            {
                Debug.LogException(e);
                Check(false, "B08", "웨이브 데이터 검증 중 예외", e.GetType().Name + ": " + e.Message);
            }

            try { GeneratedCityChecks(); }
            catch (Exception e)
            {
                Debug.LogException(e);
                Check(false, "B06", "생성 도시 검증 중 예외", e.GetType().Name + ": " + e.Message);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(Report));
            File.WriteAllLines(Report, rows);
            Debug.Log($"CITY_VERIFY_FINISHED passed={rows.Count(r => r.StartsWith("PASS"))} failed={failures}");
            return failures;
        }

        static float Ground(Vector3 at) =>
            Physics.Raycast(at + Vector3.up * .05f, Vector3.down, out var hit, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.point.y : at.y;

        static bool Sees(Vector3 ground, BuildingRopeAnchor anchor, float range) =>
            SeesFrom(ground + Vector3.up * .48f, anchor, range);

        static bool SeesFrom(Vector3 origin, BuildingRopeAnchor anchor, float range)
        {
            Vector3 gap = anchor.Point - origin;
            float distance = gap.magnitude;
            return distance >= .01f && distance <= range &&
                Physics.Raycast(origin, gap / distance, out var hit, distance + .03f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                hit.collider == anchor.Surface && (hit.point - anchor.Point).sqrMagnitude < .0036f;
        }

        // ───────────────────────────── B08 웨이브 데이터

        static ShotgunNeko.Night.AlleyMachine MachineOf(GameObject prefab) => prefab ? prefab.GetComponent<ShotgunNeko.Night.AlleyMachine>() : null;

        // Test Alley의 임시 플레이어 월드가 Combat 상태일 때 호출한다.
        static void WaveChecks()
        {
            var table = AssetDatabase.LoadAssetAtPath<WaveTable>(CityWorldBuilder.WaveAsset);
            Check(table && table.Count == 5, "B08", "웨이브 데이터가 5스테이지분 있음", table ? $"{table.Count}줄" : "에셋 없음");
            if (!table) return;

            bool rosterOk = true, bossOk = true, ramp = true;
            WaveSpec before = null;
            for (int s = 1; s <= table.Count; s++)
            {
                var spec = table.For(s);
                rosterOk &= spec.machines.Length > 0 && spec.machines.Distinct().Count() == spec.machines.Length &&
                            spec.machines.All(prefab => MachineOf(prefab) && !MachineOf(prefab).IsBoss);
                bossOk &= MachineOf(spec.boss) && MachineOf(spec.boss).IsBoss && spec.bossHealthScale > 0f;
                if (before != null)
                    ramp &= spec.machines.Length >= before.machines.Length && spec.maxAlive >= before.maxAlive &&
                            spec.spawnInterval <= before.spawnInterval && spec.bossHealthScale >= before.bossHealthScale;
                before = spec;
            }
            WaveSpec first = table.For(1), last = table.For(table.Count);
            Check(rosterOk, "B08", "모든 스테이지의 일반 적이 서로 다른 AlleyMachine 프리팹이고 보스가 섞여 있지 않음");
            Check(bossOk, "B08", "모든 스테이지에 보스 프리팹이 지정됨");
            Check(ramp && first.maxAlive > 0 && first.spawnInterval > 0f, "B08", "스테이지가 오를수록 적 종류·동시 수·등장 속도·보스 체력이 쉬워지지 않음",
                $"1스테이지 {first.machines.Length}종·동시 {first.maxAlive}·{first.spawnInterval:0.00}초·보스 ×{first.bossHealthScale:0.0} → " +
                $"{table.Count}스테이지 {last.machines.Length}종·동시 {last.maxAlive}·{last.spawnInterval:0.00}초·보스 ×{last.bossHealthScale:0.0}");
            Check(first.machines.Any(prefab => prefab.name == "Patrol Drone"), "B08", "1스테이지에 비행 드론이 포함됨",
                string.Join(", ", first.machines.Select(prefab => prefab.name)));
            Check(ReferenceEquals(table.For(table.Count + 5), last) && ReferenceEquals(table.For(0), first), "B08", "표 범위 밖 스테이지는 가장 가까운 줄을 씀");

            // 5스테이지 구성을 적 관리자에 넣고 20초를 돌려 본다. 고양이는 멀리 두어 공격받지 않게 한다.
            var wave = table.For(5);
            var points = new List<Vector3> { Arena, Arena + Vector3.right * 4f, Arena + Vector3.left * 4f };
            cat.transform.position = Arena + Vector3.back * 90f;
            enemies.BeginStage(points, 77, wave);
            var allowed = new HashSet<ShotgunNeko.Night.MachineKind>(wave.machines.Select(prefab => MachineOf(prefab).Kind));
            var seen = new HashSet<ShotgunNeko.Night.MachineKind>();
            int peak = 0;
            for (int tick = 0; tick < 200 && flow.Current.Phase == RunPhase.Combat; tick++)
            {
                enemies.Tick(.1f);
                peak = Mathf.Max(peak, enemies.LiveCount);
                foreach (var machine in Object.FindObjectsByType<ShotgunNeko.Night.AlleyMachine>(FindObjectsInactive.Exclude)) seen.Add(machine.Kind);
            }
            Check(flow.Current.Phase == RunPhase.Combat && peak == wave.maxAlive && enemies.MaxAlive == wave.maxAlive, "B08", "동시 등장 수가 웨이브 데이터의 상한을 넘지 않고 채워짐",
                $"최대 {peak} / 상한 {wave.maxAlive}");
            Check(seen.Count > 0 && seen.IsSubsetOf(allowed) && seen.Count == Mathf.Min(allowed.Count, wave.maxAlive), "B08", "웨이브 데이터에 적힌 적만 번갈아 등장",
                $"등장 {string.Join(", ", seen)} / 구성 {allowed.Count}종");
            enemies.SpawnStageBoss(Arena);
            int expected = Mathf.RoundToInt(MachineOf(wave.boss).MaxHealth * wave.bossHealthScale);
            enemies.TryGetHealth(enemies.StageBossId, out int bossHp);
            Check(enemies.BossSpawnCount == 1 && enemies.StageBossPrefab == wave.boss && bossHp == expected, "B08", "보스 프리팹과 체력 배율이 웨이브 데이터대로 적용됨",
                $"보스 HP {bossHp} (기본 {MachineOf(wave.boss).MaxHealth} × {wave.bossHealthScale:0.0})");
            enemies.BeginStage(points, 1);
            Check(enemies.Roster.Count == 1 && enemies.MaxAlive != wave.maxAlive && enemies.Kills == 0 && enemies.LiveCount == 0, "B08",
                "웨이브 데이터가 없으면 기본 구성으로 돌아감", $"기본 {enemies.Roster.Count}종·동시 {enemies.MaxAlive}");
        }

        // ───────────────────────────── B06 생성 도시

        // 생성기 자체 검증과 다른 방법(가는 광선, 최대 사거리)으로 벽면 연결점을 출발점부터 다시 걷는다.
        // 적이 하나도 없는 상태라서 "이동 적을 전부 제거해도 필수 구역이 연결된다"는 회귀 항목과 같은 조건이다.
        static int UnreachedZones(StageLayout layout, float range, out int reachedAnchors)
        {
            var anchors = layout.RopeAnchors;
            var reached = new bool[anchors.Count];
            var queue = new Queue<int>();
            for (int i = 0; i < anchors.Count; i++)
                if (Sees(layout.Spawn.position, anchors[i], range)) { reached[i] = true; queue.Enqueue(i); }
            while (queue.Count > 0)
            {
                int at = queue.Dequeue();
                for (int other = 0; other < anchors.Count; other++)
                {
                    if (reached[other] || !SeesFrom(anchors[at].Approach, anchors[other], range)) continue;
                    reached[other] = true;
                    queue.Enqueue(other);
                }
            }
            reachedAnchors = reached.Count(hit => hit);
            int missing = 0;
            foreach (var zone in layout.Zones)
            {
                bool any = false;
                for (int i = 0; i < anchors.Count && !any; i++) any = reached[i] && Sees(zone, anchors[i], range);
                if (!any) missing++;
            }
            return missing;
        }

        // 편집 모드에서는 씬에 놓인 플레이어 프리팹이 아직 초기화되지 않았으므로 도시에 속한 충돌체만 센다.
        static bool Blocked(Collider[] found, Transform city) => found.Any(collider => !collider.isTrigger && collider.transform.IsChildOf(city));

        static int PerimeterGaps(Transform generated)
        {
            var perimeter = generated.Find("Perimeter buildings");
            if (!perimeter || perimeter.childCount != 4) return 1;
            Vector3 north = perimeter.Find("North").position, south = perimeter.Find("South").position;
            Vector3 east = perimeter.Find("East").position, west = perimeter.Find("West").position;
            int gaps = 0;
            foreach (Transform row in perimeter)
            {
                float halfSpan = row.name is "North" or "South" ? (east.x - west.x) * .5f : (north.z - south.z) * .5f;
                int samples = Mathf.CeilToInt(halfSpan * 2f / 1.5f);
                for (int i = 0; i <= samples; i++)
                {
                    float x = Mathf.Lerp(-halfSpan + .12f, halfSpan - .12f, (float)i / samples);
                    Vector3 eye = row.TransformPoint(new Vector3(x, .85f, -.55f));
                    if (!Physics.Raycast(eye, row.forward, out var hit, 2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                        !hit.collider.transform.IsChildOf(perimeter) || !hit.collider.GetComponent<MeshRenderer>()) gaps++;
                }
                Vector3 aboveRoof = row.TransformPoint(new Vector3(0f, 16f, 0f));
                var boundary = row.Find("Outer boundary collider").GetComponent<BoxCollider>();
                if (!Physics.Raycast(aboveRoof, row.forward, out var high, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                    high.collider != boundary) gaps++;
            }
            return gaps;
        }

        static void GeneratedCityChecks()
        {
            EditorSceneManager.OpenScene(CityWorldBuilder.IntegrationScene);
            var stage = Object.FindAnyObjectByType<GeneratedCityStage>() ?? throw new InvalidDataException("City Integration has no GeneratedCityStage.");
            var cityWorld = Object.FindAnyObjectByType<CityWorld>() ?? throw new InvalidDataException("City Integration has no CityWorld.");
            // A의 실제 플레이어 프리팹에 적힌 이동 규격을 그대로 쓴다. 플레이어를 초기화하지는 않는다.
            var rules = cityWorld.Socket.Rules;
            stage.Configure(rules);
            float range = rules.MaxRopeRange, radius = rules.PlayerRadius, height = rules.PlayerHeight;
            int citySeed = new SerializedObject(cityWorld).FindProperty("runTuning").FindPropertyRelative("citySeed").intValue;
            var tuning = stage.Tuning;
            Note($"B06 이동 규격: 사거리 {range:0.0}m, 반경 {radius:0.00}m, 높이 {height:0.00}m / 건물 프리팹 {stage.BuildingPrefabs.Count}종");
            Note("B06 건물 프리팹 크기(가로×깊이×높이, 배율 전): " + string.Join(", ", stage.BuildingPrefabs.Select(prefab =>
            {
                var print = stage.Footprint(prefab);
                return $"{prefab.name} {print.size.x:0.0}×{print.size.z:0.0}×{print.max.y:0.0}";
            })));

            // 실제 런이 쓰는 스테이지 시드와 임의 시드 30개.
            var runs = new List<(int stage, int seed)>();
            int stageCount = cityWorld.Waves.Count;
            for (int s = 1; s <= stageCount; s++) runs.Add((s, RunDirector.SeedFor(citySeed, s)));
            for (int k = 0; k < 30; k++) runs.Add((1, 5000 + k * 7919));

            float density = tuning.buildingDensity;
            int baseBuildings = 0;
            Vector2 originalStreet = default;
            try
            {
                tuning.buildingDensity = 1f;
                foreach (var (number, seed) in runs)
                {
                    stage.Build(number, seed);
                    baseBuildings += stage.LastReport.Buildings;
                }
                Vector3 dimensions = stage.transform.GetChild(0).Find("Street").localScale;
                originalStreet = new Vector2(dimensions.x, dimensions.z);
            }
            finally
            {
                tuning.buildingDensity = density;
                stage.Teardown();
            }

            int resizedStreets = 0;
            int valid = 0, fallbacks = 0, retried = 0, repaired = 0, unreached = 0, orphanAnchors = 0, invalidAnchors = 0, badSpawns = 0, badEnemySpawns = 0,
                badTreats = 0, noTreats = 0, overlaps = 0, plainWalls = 0, leftovers = 0, anchorTotal = 0, buildingTotal = 0;
            int gaps = 0;
            float minCrossing = float.MaxValue, maxHop = 0f, maxMs = 0f, totalMs = 0f, lowestAnchor = float.MaxValue, highestAnchor = 0f;
            var hashes = new HashSet<int>();
            var trouble = new List<string>();
            foreach (var (number, seed) in runs)
            {
                var layout = stage.Build(number, seed);
                var report = stage.LastReport;
                Physics.SyncTransforms();
                if (report.Valid) valid++; else trouble.Add($"시드 {seed}: {report}");
                if (report.UsedFallback) fallbacks++; else hashes.Add(report.Hash);
                if (report.Attempts > 1) retried++;
                if (report.Repairs > 0) repaired++;
                minCrossing = Mathf.Min(minCrossing, report.Crossing);
                maxHop = Mathf.Max(maxHop, report.LongestHop);
                maxMs = Mathf.Max(maxMs, report.BuildMs);
                totalMs += report.BuildMs;
                anchorTotal += layout.RopeAnchors.Count;
                buildingTotal += report.Buildings;

                int missing = UnreachedZones(layout, range, out int reachedAnchors);
                unreached += missing;
                if (missing > 0) trouble.Add($"시드 {seed}: 독립 재검증에서 닿지 않는 구역 {missing}개");
                orphanAnchors += layout.RopeAnchors.Count - reachedAnchors;

                foreach (var anchor in layout.RopeAnchors)
                {
                    lowestAnchor = Mathf.Min(lowestAnchor, anchor.Point.y);
                    highestAnchor = Mathf.Max(highestAnchor, anchor.Point.y);
                    if (!anchor.Surface || !anchor.Surface.GetComponentInParent<ShotgunNeko.Night.RopeSwingSurface>() ||
                        !SeesFrom(anchor.Approach, anchor, range)) invalidAnchors++;
                }
                Check(!stage.GetComponentInChildren<RopeSign>(true), "B06", "생성 도시에 간판 오브젝트 없음", $"시드 {seed}");

                Vector3 spawn = layout.Spawn.position;
                bool floor = Physics.Raycast(spawn + Vector3.up * .3f, Vector3.down, .6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                bool free = !Blocked(Physics.OverlapCapsule(spawn + Vector3.up * (radius + .08f), spawn + Vector3.up * (height - radius), radius), stage.transform);
                if (!floor || !free || Vector3.Distance(spawn, stage.transform.position + Vector3.up * .05f) > .01f) badSpawns++;
                if (layout.EnemySpawns.Count == 0) badEnemySpawns++;
                foreach (var at in layout.EnemySpawns)
                    if (Blocked(Physics.OverlapSphere(at + Vector3.up * .8f, .5f), stage.transform)) badEnemySpawns++;
                if (layout.TreatSites.Count == 0 || layout.TreatSites.Count > tuning.maxTreatSites) noTreats++;
                foreach (var site in layout.TreatSites)
                    if (!Physics.Raycast(site, Vector3.down, 1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                        Blocked(Physics.OverlapSphere(site, .15f), stage.transform)) badTreats++;

                // 이전 도시가 남아 있지 않아야 하고, 건물끼리 겹치지 않아야 한다.
                if (stage.transform.childCount != 1) leftovers++;
                var generated = stage.transform.GetChild(stage.transform.childCount - 1);
                Vector3 streetSize = generated.Find("Street").localScale;
                if ((new Vector2(streetSize.x, streetSize.z) - originalStreet).sqrMagnitude > .001f) resizedStreets++;
                int perimeterGaps = PerimeterGaps(generated);
                if (perimeterGaps > 0) trouble.Add($"시드 {seed}: 외곽 검증 실패 {perimeterGaps}개");
                gaps += perimeterGaps;
                var buildingRoot = generated.Find("Buildings");
                var boxes = new List<Bounds>();
                foreach (Transform building in buildingRoot)
                {
                    if (!building.GetComponent<ShotgunNeko.Night.RopeSwingSurface>()) plainWalls++;
                    var colliders = building.GetComponentsInChildren<Collider>();
                    if (colliders.Length == 0) continue;
                    var box = colliders[0].bounds;
                    foreach (var collider in colliders) box.Encapsulate(collider.bounds);
                    box.Expand(-.1f);
                    boxes.Add(box);
                }
                for (int a = 0; a < boxes.Count; a++)
                    for (int b = a + 1; b < boxes.Count; b++)
                        if (boxes[a].Intersects(boxes[b])) overlaps++;
            }

            int total = runs.Count;
            float actualDensity = buildingTotal / (float)Mathf.Max(1, baseBuildings);
            Check(baseBuildings > 0 && Mathf.Abs(actualDensity - density) <= .15f && resizedStreets == 0,
                "B06", "같은 도시 면적에서 건물 수가 밀도 설정에 맞게 증가",
                $"40개 동일 시드의 평균 건물 {baseBuildings / (float)total:0.0}→{buildingTotal / (float)total:0.0}채, {actualDensity:0.00}배, 면적 변경 {resizedStreets}건");
            Check(valid == total, "B06", "런 시드 10개와 임의 시드 30개 모두 경로 검증을 통과한 도시 생성",
                $"{valid}/{total}, 재생성 {retried}회, 표면 경로 보정 {repaired}회, 기본 맵 진입 {fallbacks}회" + (trouble.Count == 0 ? "" : " / " + trouble[0]));
            Check(minCrossing >= range * tuning.crossingHops * .98f, "B06", "도시 횡단 규모가 최대 로프 사거리 약 10회분",
                $"최소 {minCrossing:0.0}m = 사거리 {range:0.0}m × {minCrossing / range:0.0}");
            Check(unreached == 0, "회귀", "적이 없는 생성 도시에서 출발점부터 모든 필수 구역까지 건물 외벽 경로 유지(독립 재검증)",
                $"닿지 않는 구역 {unreached}개, 경로에 이어지지 않은 벽면 표본 {orphanAnchors}개");
            Check(maxHop <= range && maxHop > 0f, "B06", "필수 경로 벽면 사이 거리가 로프 사거리 안", $"가장 긴 구간 {maxHop:0.0}m / 사거리 {range:0.0}m");
            Check(invalidAnchors == 0, "B06", "연결점이 모두 실제 건물 표면에 있음", $"전체 벽면 표본 {anchorTotal}개 중 {invalidAnchors}개, 연결점 높이 {lowestAnchor:0.0}~{highestAnchor:0.0}m");
            Check(badSpawns == 0 && badEnemySpawns == 0, "B06", "출발점과 적 등장 지점이 막힌 곳에 놓이지 않음", $"출발점 {badSpawns}건, 적 등장 지점 {badEnemySpawns}건");
            Check(noTreats == 0 && badTreats == 0, "B06", "츄르 후보 지점이 바닥이나 옥상 위에 놓임", $"후보 없음·초과 {noTreats}건, 공중·매몰 {badTreats}건");
            Check(overlaps == 0 && plainWalls == 0, "B06", "건물끼리 겹치지 않고 모든 건물 벽에 로프 표식", $"겹침 {overlaps}건, 표식 없는 건물 {plainWalls}채");
            Check(gaps == 0, "B06", "40개 시드에서 외곽 네 면의 가시적인 건물 벽과 높은 경계 충돌 확인",
                $"{gaps}개 개방 지점" + (gaps == 0 ? "" : " / " + trouble[0]));
            Check(leftovers == 0, "B06", "새 도시를 만들 때 이전 도시가 남지 않음");
            Check(hashes.Count == total - fallbacks, "B06", "시드가 다르면 다른 도시", $"서로 다른 배치 {hashes.Count}종 / 일반 생성 {total - fallbacks}회");

            // 같은 시드는 같은 도시. 한 번 만든 도시는 같은 요청에 다시 만들지 않는다.
            int probe = RunDirector.SeedFor(citySeed, 1);
            stage.Teardown();
            var firstLayout = stage.Build(1, probe);
            int firstHash = stage.LastReport.Hash, firstAnchors = firstLayout.RopeAnchors.Count;
            bool reused = ReferenceEquals(stage.Build(1, probe), firstLayout);
            stage.Teardown();
            var again = stage.Build(1, probe);
            Check(stage.LastReport.Hash == firstHash && again.RopeAnchors.Count == firstAnchors && !ReferenceEquals(again, firstLayout), "B06",
                "같은 시드는 같은 도시를 다시 만든다", $"벽면 표본 {firstAnchors}개, 배치 해시 {firstHash}");
            Check(reused, "B06", "Intro에서 만든 도시를 런 시작 때 그대로 재사용");

            // 시도 한도 이후 기본 맵.
            stage.ForceFailAttempts = true;
            var fallback = stage.Build(99, 424242);
            stage.ForceFailAttempts = false;
            var last = stage.LastReport;
            Physics.SyncTransforms();
            int fallbackMissing = UnreachedZones(fallback, range, out _);
            Check(last.UsedFallback && last.Valid && last.Attempts == tuning.maxAttempts && last.Failures.Count == tuning.maxAttempts &&
                  fallbackMissing == 0 && PerimeterGaps(stage.transform.GetChild(0)) == 0 &&
                  last.Crossing >= range * tuning.crossingHops * .98f, "B06", "시도 한도 이후 외곽이 닫힌 검증된 기본 맵으로 진입",
                $"시도 {last.Attempts}회 실패 처리 후 기본 시드 {last.UsedSeed}, 벽면 표본 {last.Anchors}개, 닿지 않는 구역 {fallbackMissing}개");

            Note($"B06 생성 시간(에디터): 평균 {totalMs / total:0}ms, 최대 {maxMs:0}ms / 도시당 평균 건물 {buildingTotal / (float)total:0.0}채, 벽면 표본 {anchorTotal / (float)total:0.0}개");
            Note("B06 외벽에서 외벽으로 실제 스윙해 건너가는 이동은 이 검증 범위가 아님 (거리·시야·통과 여유는 물리 질의로 확인)");
            stage.Teardown();
        }
    }
}
