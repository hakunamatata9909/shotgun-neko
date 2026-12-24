using System;
using System.Collections.Generic;
using ShotgunNeko.Contracts;
using ShotgunNeko.Night;
using UnityEngine;

namespace ShotgunNeko.World
{
    [Serializable]
    public sealed class CityTuning
    {
        [Min(3)] public int columns = 3;
        [Tooltip("같은 도시 면적 안에서 늘릴 내부 건물 필지 수의 배율")]
        [Range(1f, 2f)] public float buildingDensity = 2f;
        [Tooltip("도시 횡단 길이 = 최대 로프 사거리 × 이 값")]
        [Min(2f)] public float crossingHops = 10f;
        [Min(3f)] public float avenueWidth = 7f;
        [Min(2f)] public float crossStreetWidth = 5f;
        [Min(3f)] public float lotDepth = 8f;
        [Min(.1f)] public float buildingScale = .69f;
        [Range(0f, .4f)] public float vacancy = .12f;
        [Range(0f, 1f)] public float lateralChance = .35f;
        [Tooltip("건물 표면 사이 한 번 이동으로 인정하는 거리 = 최대 사거리 × 이 값")]
        [Range(.5f, 1f)] public float hopSafety = .9f;
        [Range(.4f, 1f)] public float comfortHop = .75f;
        [Min(1)] public int maxAttempts = 5;
        [Min(0)] public int maxTreatSites = 6;
        [Tooltip("길 중앙에서 확보해야 하는 폭 = 플레이어 반경 × 이 값")]
        [Min(1f)] public float clearanceFactor = 2.5f;
        public int fallbackSeed = 20261202;
    }

    /// <summary>한 번의 도시 생성과 경로 검증 결과. 실패 시드를 다시 재현할 수 있게 시드를 함께 남긴다.</summary>
    public sealed class CityReport
    {
        public int Stage, Seed, UsedSeed, Attempts;
        public bool UsedFallback, UsedHint, Valid;
        public int Buildings, Anchors, ChainAnchors, ReachedAnchors, Roots, UncoveredZones, UncoveredSamples, BlockedSamples, Repairs, Hash;
        public float RouteLength, Crossing, LongestHop, BuildMs;
        public string Failure = "";
        public readonly List<string> Failures = new();
        public override string ToString() =>
            $"stage={Stage} seed={Seed} used={UsedSeed} attempts={Attempts} fallback={UsedFallback} valid={Valid} buildings={Buildings} " +
            $"anchors={Anchors} chain={ChainAnchors} reached={ReachedAnchors} roots={Roots} uncoveredZones={UncoveredZones} uncoveredSamples={UncoveredSamples} " +
            $"blocked={BlockedSamples} route={RouteLength:0.0}m crossing={Crossing:0.0}m longestHop={LongestHop:0.0}m repairs={Repairs} " +
            $"ms={BuildMs:0} hash={Hash} hint={UsedHint}" + (Failures.Count == 0 ? "" : " failures=[" + string.Join("; ", Failures) + "]");
    }

    /// <summary>
    /// B06. 교차로 격자에서 필수 경로를 뽑고 그 길을 따라 건물을 놓는다.
    /// 건물 외벽 사이의 거리·시야·통과 여유를 물리 질의로 확인하며 실패한 시드는 보정하거나 다시 만든다.
    /// 시도 한도를 넘으면 빈터와 갈림길이 없는 기본 맵으로 들어간다.
    /// 출발 노드는 항상 이 오브젝트의 위치에 온다.
    /// </summary>
    public sealed class GeneratedCityStage : StageSource
    {
        [SerializeField] GameObject[] buildingPrefabs;
        [SerializeField] Material groundMaterial;
        [SerializeField] CityTuning tuning = new();

        sealed class Building
        {
            public Transform root;
            public float roofTop, halfZ;
            public Vector3 center;
        }
        struct Candidate
        {
            public BuildingRopeAnchor anchor;
            public float along;
        }
        readonly struct PerimeterBuilding
        {
            public readonly GameObject prefab;
            public readonly Bounds streetWall, footprint;

            public PerimeterBuilding(GameObject prefab, Bounds streetWall, Bounds footprint) =>
                (this.prefab, this.streetWall, this.footprint) = (prefab, streetWall, footprint);
        }

        const float RopeOriginHeight = .53f, TreatLift = .36f, AnchorSpacing = 1.75f, LowRoof = 5f;
        const float Outskirts = 8.5f, PerimeterDepth = 6f, BoundaryHeight = 80f;
        readonly Dictionary<GameObject, Bounds> footprints = new();
        readonly List<PerimeterBuilding> perimeterPrefabs = new();
        readonly Dictionary<Transform, Building> owners = new();
        readonly List<Building> placed = new();
        readonly List<Candidate> candidates = new();
        readonly List<Vector3> uncovered = new();
        readonly RaycastHit[] sweep = new RaycastHit[24];
        readonly Collider[] overlaps = new Collider[16];
        ITraversalRules rules;
        Transform root, buildingRoot;
        MeshRenderer pavement;
        float mainStreetWidth, blockPitch;

        public CityReport LastReport { get; private set; }
        public StageLayout LastLayout { get; private set; }
        public CityTuning Tuning => tuning;
        public IReadOnlyList<GameObject> BuildingPrefabs => buildingPrefabs;
        /// <summary>true면 일반 시도를 모두 실패로 처리해 기본 맵 진입 경로를 확인한다.</summary>
        public bool ForceFailAttempts { get; set; }

        public override void Configure(ITraversalRules traversalRules) => rules = traversalRules;

        float Range => rules != null ? rules.MaxRopeRange : 14f;
        float Radius => rules != null ? rules.PlayerRadius : .24f;
        float Height => rules != null ? rules.PlayerHeight : .92f;
        float Hop => Range * tuning.hopSafety;

        internal bool TryGetPracticeRopePoint(Pose spawn, out Vector3 point)
        {
            point = default;
            Vector3 origin = spawn.position + Vector3.up * RopeOriginHeight;
            Vector3 forward = spawn.rotation * Vector3.forward;
            float best = float.PositiveInfinity;
            foreach (var candidate in candidates)
            {
                var anchor = candidate.anchor;
                Vector3 gap = anchor.Point - origin;
                float facing = Vector3.Dot(forward, new Vector3(gap.x, 0f, gap.z).normalized);
                if (facing < .35f || gap.y < 1.5f) continue;
                // Favor the initial viewport, with wider angles as a fallback on a different city seed.
                float score = (facing >= .766f ? 0f : Range) + Mathf.Abs(gap.magnitude - 6f) +
                    2f * Mathf.Abs(gap.y - 2.6f) + 4f * (1f - facing);
                if (score >= best || !CanApproach(origin, anchor, Range * .9f)) continue;
                best = score;
                point = anchor.Point;
            }
            return best < float.PositiveInfinity;
        }

        // Sweep both sides of the opening lane. Use a consistent hanging height
        // and validate an actual wall and a clear arc, even on multi-storey lots.
        internal bool TryGetFishWall(Pose spawn,int district,out BuildingRopeAnchor wall)
        {
            wall=default;
            Vector3 origin=spawn.position+Vector3.up*RopeOriginHeight;
            Vector3 high=spawn.position+Vector3.up*2.73f;
            float best=float.PositiveInfinity;
            int prefer=district%2==0 ? -1 : 1;
            for (int i=0;i<2;i++)
            for (int angle=17;angle<=41;angle+=3)
            {
                int side=i==0 ? prefer : -prefer;
                var direction=spawn.rotation*Quaternion.Euler(0f,side*angle,0f)*Vector3.forward;
                if (!Physics.Raycast(high,direction,out var hit,Range*.9f,Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) || Owner(hit.collider)==null || Mathf.Abs(hit.normal.y)>.18f ||
                    hit.distance<4.6f || !hit.collider.GetComponentInParent<RopeSwingSurface>()) continue;
                float score=Mathf.Abs(hit.distance-6.8f)+Mathf.Abs(angle-29)*.042f+i*1.4f;
                if(score>=best) continue;
                var approach=hit.point+hit.normal*(Radius+.10f);
                var candidate=new BuildingRopeAnchor(hit.point,approach,hit.collider);
                if(!CanApproach(origin,candidate,Range*.94f)) continue;
                best=score;
                wall=candidate;
            }
            return best<float.PositiveInfinity;
        }

        public override StageLayout Build(int stage, int seed)
        {
            // Intro에서 미리 만든 1스테이지 도시는 런 시작 때 그대로 다시 쓴다.
            if (root && LastLayout != null && LastReport.Stage == stage && LastReport.Seed == seed && !ForceFailAttempts) return LastLayout;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var report = new CityReport { Stage = stage, Seed = seed };
            StageLayout layout = null;
            Bounds lotBounds = default;
            int attempts = Mathf.Max(1, tuning.maxAttempts);
            var hint = Application.isPlaying && !ForceFailAttempts ? CityRouteHints.Find(stage, seed, attempts) : default;
            // Revalidate a cached route, including its geometry fingerprint. If a setting,
            // prefab or physics query changed, preserve the original iteration order.
            for (int pass = hint.candidate > 0 ? -1 : 0; pass < attempts && layout == null; pass++)
            {
                int attempt = pass < 0 ? hint.candidate : pass;
                int used = unchecked(seed + attempt * 9973);
                report.Attempts++;
                report.UsedSeed = used;
                var made = Generate(used, false, report, out lotBounds);
                if (made != null && ForceFailAttempts) { made = null; report.Failure = "forced failure"; }
                if (made != null && (Validate(made, report) || (Repair(made, report) && Validate(made, report))))
                {
                    if (pass >= 0 || Hash(made) == hint.hash)
                    {
                        layout = made;
                        report.UsedHint = pass < 0;
                        continue;
                    }
                    report.Failure = "cached route changed";
                }
                report.Failures.Add($"{used}: {report.Failure}");
            }
            if (layout == null)
            {
                // 시도 한도 이후에는 빈터·갈림길이 없는 기본 맵으로 들어간다.
                report.UsedFallback = true;
                report.UsedSeed = tuning.fallbackSeed;
                layout = Generate(tuning.fallbackSeed, true, report, out lotBounds);
                if (layout == null || !Validate(layout, report))
                    Debug.LogError("기본 맵도 건물 로프 경로 검증에 실패했습니다: " + report.Failure, this);
            }
            if (root) BuildPerimeter(lotBounds, report.UsedSeed);
            // Perimeter facades and street props can extend into an otherwise open spawn lane.
            layout?.EnemySpawns.RemoveAll(point => Touches(Physics.OverlapSphereNonAlloc(point + Vector3.up * .8f, .5f,
                overlaps, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)));
            if (Application.isPlaying && root && layout != null)
            {
                var scenery = root.gameObject.AddComponent<MarketScenery>();
                scenery.Begin(stage, report.UsedSeed, pavement);
                foreach (var building in placed) scenery.Dress(building.root, layout.Spawn.position);
                for (int i = 0; i + 1 < layout.Route.Count; i++)
                {
                    Vector3 a = layout.Route[i], b = layout.Route[i + 1];
                    if (b.z > a.z + 1f && (i == 0 || i % 2 == 0))
                        scenery.Across(a, mainStreetWidth, blockPitch, i == 0);
                }
                scenery.Finish();
                scenery.BatchBuildings(buildingRoot, root.Find("Perimeter buildings"));
            }
            report.Hash = Hash(layout);
            report.BuildMs = (float)watch.Elapsed.TotalMilliseconds;
            LastReport = report;
            LastLayout = layout ?? new StageLayout { Spawn = new Pose(transform.position + Vector3.up * .05f, Quaternion.identity) };
            Debug.Log("CITY_STAGE " + report);
            return LastLayout;
        }

        /// <summary>지금 서 있는 도시를 치운다. 다음 Build는 같은 시드라도 새로 만든다.</summary>
        public void Teardown()
        {
            owners.Clear();
            placed.Clear();
            candidates.Clear();
            uncovered.Clear();
            if (!root) return;
            // 지연 파괴 전에 꺼 두어야 같은 프레임의 물리 질의가 이전 도시를 보지 않는다.
            root.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(root.gameObject);
            else DestroyImmediate(root.gameObject);
            root = null;
            Physics.SyncTransforms();
        }

        // ───────────────────────────── 생성

        StageLayout Generate(int seed, bool safe, CityReport report, out Bounds lotBounds)
        {
            Teardown();
            report.Failure = "";
            report.ChainAnchors = report.Repairs = 0;
            report.LongestHop = 0f;

            var random = new System.Random(seed);
            int baseColumns = Mathf.Max(3, tuning.columns), baseRows = Mathf.Max(2, Mathf.RoundToInt(tuning.crossingHops));
            float density = tuning.buildingDensity;
            int cols = Mathf.RoundToInt(baseColumns * Mathf.Sqrt(density));
            int rows = Mathf.RoundToInt(baseColumns * baseRows * density / cols);
            // 도시 크기는 기본 격자에 맞추고, 늘어난 필지와 골목을 같은 면적에 배분한다.
            float basePitchZ = Mathf.Max(Range, tuning.crossStreetWidth + 4f);
            float width = baseColumns * (tuning.lotDepth + tuning.avenueWidth) - tuning.avenueWidth;
            float length = baseRows * basePitchZ + tuning.crossStreetWidth;
            float widthScale = width / (cols * (tuning.lotDepth + tuning.avenueWidth) - tuning.avenueWidth);
            float lengthScale = length / (rows * basePitchZ + tuning.crossStreetWidth);
            float lotDepth = tuning.lotDepth * widthScale, avenueWidth = tuning.avenueWidth * widthScale;
            float crossStreetWidth = tuning.crossStreetWidth * lengthScale;
            float pitchZ = basePitchZ * lengthScale, lotZ = pitchZ - crossStreetWidth;
            float pitchX = lotDepth + avenueWidth;
            mainStreetWidth = avenueWidth;
            blockPitch = pitchZ;
            int avenue = 1 + random.Next(cols - 1);
            Vector3 origin = transform.position;
            float x0 = origin.x - (avenue * pitchX - avenueWidth * .5f), z0 = origin.z - crossStreetWidth * .5f;
            Vector3 Node(int a, int s) => new(x0 + a * pitchX - avenueWidth * .5f, origin.y, z0 + s * pitchZ + crossStreetWidth * .5f);

            root = new GameObject($"Generated city · seed {seed}").transform;
            root.SetParent(transform, false);
            buildingRoot = Child("Buildings");
            lotBounds = new Bounds(new Vector3(x0 + width * .5f, origin.y, z0 + length * .5f), new Vector3(width, 0f, length));
            Ground(lotBounds.center, width, length);

            // 노드: 교차로 격자. 안쪽 대로를 따라 북쪽으로 가며 가끔 옆 대로로 갈아타는 필수 경로를 뽑는다.
            var route = new List<Vector3> { Node(avenue, 0) };
            var steps = new List<(int a, int s, bool lateral)>();
            for (int s = 1; s <= rows; s++)
            {
                steps.Add((avenue, s - 1, false));
                route.Add(Node(avenue, s));
                if (safe || s == rows || random.NextDouble() >= tuning.lateralChance) continue;
                int next = avenue + (random.Next(2) == 0 ? -1 : 1);
                if (next < 1 || next > cols - 1) next = 2 * avenue - next;
                if (next < 1 || next > cols - 1) continue;
                steps.Add((Mathf.Min(avenue, next), s, true));
                avenue = next;
                route.Add(Node(avenue, s));
            }

            // 빈터. 필수 경로 구간의 양옆이 모두 비지 않게 한다.
            var vacant = new bool[cols, rows];
            if (!safe)
                for (int i = 0; i < cols; i++)
                    for (int j = 0; j < rows; j++) vacant[i, j] = random.NextDouble() < tuning.vacancy;
            foreach (var step in steps)
            {
                // 대로 구간은 좌우 필지, 가로 구간은 앞뒤 필지가 그 길을 끼고 있다.
                (int i1, int j1, int i2, int j2) = step.lateral ? (step.a, step.s - 1, step.a, step.s) : (step.a - 1, step.s, step.a, step.s);
                // 모퉁이를 도는 가로 구간은 양쪽 벽이 모두 있어야 로프 경로가 이어진다.
                if (step.lateral) { vacant[i1, j1] = vacant[i2, j2] = false; continue; }
                if (!vacant[i1, j1] || !vacant[i2, j2]) continue;
                if (random.Next(2) == 0) vacant[i1, j1] = false; else vacant[i2, j2] = false;
            }

            // 건물: 긴 변이 대로를 따르도록 놓고, 정면(-Z)을 마주 보는 대로의 필지 경계에 맞춘다.
            var bag = new List<GameObject>();
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < cols; i++)
                {
                    if (vacant[i, j] || buildingPrefabs == null || buildingPrefabs.Length == 0) continue;
                    if (bag.Count == 0) { bag.AddRange(buildingPrefabs); Shuffle(bag, random); }
                    var prefab = bag[bag.Count - 1];
                    bag.RemoveAt(bag.Count - 1);
                    if (!prefab) continue;
                    Bounds print = Footprint(prefab);
                    float scale = Mathf.Min(tuning.buildingScale, lotZ / print.size.x, lotDepth / print.size.z);
                    bool facesEast = i == 0 || (i < cols - 1 && random.Next(2) == 0);
                    var rotation = Quaternion.Euler(0f, facesEast ? -90f : 90f, 0f);
                    float halfX = scale * print.size.z * .5f, halfZ = scale * print.size.x * .5f;
                    float lotMinX = x0 + i * pitchX, lotMinZ = z0 + j * pitchZ + crossStreetWidth;
                    float centerX = facesEast ? lotMinX + lotDepth - halfX : lotMinX + halfX;
                    float slack = Mathf.Max(0f, lotZ * .5f - halfZ);
                    float centerZ = lotMinZ + lotZ * .5f + ((float)random.NextDouble() * 2f - 1f) * slack * .5f;
                    Vector3 offset = rotation * (print.center * scale);
                    var model = Instantiate(prefab, buildingRoot);
                    model.name = prefab.name;
                    model.transform.SetPositionAndRotation(new Vector3(centerX - offset.x, origin.y, centerZ - offset.z), rotation);
                    model.transform.localScale = Vector3.one * scale;
                    if (!model.GetComponent<RopeSwingSurface>()) model.AddComponent<RopeSwingSurface>();
                    var building = new Building
                    {
                        root = model.transform, roofTop = print.max.y * scale, halfZ = halfZ,
                        center = new Vector3(centerX, origin.y, centerZ)
                    };
                    owners[model.transform] = building;
                    placed.Add(building);
                }
            Physics.SyncTransforms();

            var layout = new StageLayout { Spawn = new Pose(route[0] + Vector3.up * .05f, Quaternion.identity) };
            layout.Route.AddRange(route);
            layout.Zones.AddRange(route);
            const float outerLaneOffset = 5f;
            for (int street = 0; street <= rows; street++)
            {
                for (int lane = 1; lane < cols; lane++)
                    layout.EnemySpawns.Add(Node(lane, street));
                float streetZ = Node(avenue, street).z;
                layout.EnemySpawns.Add(new Vector3(lotBounds.min.x - outerLaneOffset, origin.y, streetZ));
                layout.EnemySpawns.Add(new Vector3(lotBounds.max.x + outerLaneOffset, origin.y, streetZ));
            }
            for (int lane = 1; lane < cols; lane++)
            {
                float laneX = Node(lane, 0).x;
                layout.EnemySpawns.Add(new Vector3(laneX, origin.y, lotBounds.min.z - outerLaneOffset));
                layout.EnemySpawns.Add(new Vector3(laneX, origin.y, lotBounds.max.z + outerLaneOffset));
            }
            report.Buildings = placed.Count;
            report.RouteLength = 0f;
            for (int k = 1; k < route.Count; k++) report.RouteLength += Vector3.Distance(route[k - 1], route[k]);
            report.Crossing = Vector3.Distance(route[0], route[route.Count - 1]);

            float wallReach = avenueWidth * .5f + lotDepth * .7f;

            // 필수 경로를 따라 벽에 붙일 수 있는 지점을 모은다.
            float travelled = 0f;
            for (int k = 1; k < route.Count; k++)
            {
                Vector3 from = route[k - 1], gap = route[k] - from;
                float span = gap.magnitude;
                Vector3 forward = gap / span, right = Vector3.Cross(Vector3.up, forward);
                float reach = Mathf.Abs(forward.x) > .5f ? crossStreetWidth * .5f + lotZ - .5f : wallReach;
                for (float d = 0f; d < span; d += 1f)
                {
                    Vector3 sample = from + forward * d;
                    Probe(sample, right, reach, travelled + d, candidates);
                    Probe(sample, -right, reach, travelled + d, candidates);
                    if (d <= 2f || span - d <= 2f)
                    {
                        // 교차로에서는 직각 광선으로 놓치는 건물 모서리를 양쪽 대각선에서도 찾는다.
                        Probe(sample, (right + forward * .55f).normalized, reach, travelled + d, candidates);
                        Probe(sample, (right - forward * .55f).normalized, reach, travelled + d, candidates);
                        Probe(sample, (-right + forward * .55f).normalized, reach, travelled + d, candidates);
                        Probe(sample, (-right - forward * .55f).normalized, reach, travelled + d, candidates);
                    }
                }
                travelled += span;
            }

            // 출발점에서 도착 구역까지 건물 외벽의 연결점을 이어 간다.
            Vector3 start = route[0] + Vector3.up * RopeOriginHeight, goal = route[route.Count - 1] + Vector3.up * RopeOriginHeight;
            var path = new List<int>();
            if (!Chain(start, goal, path, out float deepest))
            {
                report.Failure = $"no wall chain past {deepest:0.0}m of {report.RouteLength:0.0}m (candidates {candidates.Count})";
                return null;
            }
            Vector3 previous = start;
            foreach (int index in path)
            {
                var anchor = candidates[index].anchor;
                report.LongestHop = Mathf.Max(report.LongestHop, Vector3.Distance(previous, anchor.Point));
                previous = anchor.Approach;
                layout.RopeAnchors.Add(anchor);
            }
            report.ChainAnchors = path.Count;

            // 츄르 후보: 고양이가 올라설 수 있는 낮은 옥상과 교차로 바닥에서 고른다. 실제 배치는 확률로 정한다.
            var sites = new List<Vector3>();
            foreach (var building in placed)
            {
                if (building.roofTop > LowRoof) continue;
                for (int tries = 0; tries < 3; tries++)
                {
                    Vector3 above = building.center + new Vector3(0f, 60f, (tries - 1) * building.halfZ * .5f);
                    if (!Physics.Raycast(above, Vector3.down, out var roof, 80f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                        Owner(roof.collider) != building || roof.normal.y < .9f || !Standable(roof.point)) continue;
                    sites.Add(roof.point + Vector3.up * TreatLift);
                    break;
                }
            }
            for (int k = 1; k < route.Count; k++) sites.Add(route[k] + Vector3.up * TreatLift);
            Shuffle(sites, random);
            for (int k = 0; k < sites.Count && k < tuning.maxTreatSites; k++) layout.TreatSites.Add(sites[k]);
            report.Anchors = layout.RopeAnchors.Count;
            return layout;
        }

        Transform Child(string name)
        {
            var child = new GameObject(name).transform;
            child.SetParent(root, false);
            return child;
        }

        void Ground(Vector3 center, float width, float length)
        {
            const float margin = 30f;
            var street = GameObject.CreatePrimitive(PrimitiveType.Cube);
            street.name = "Street";
            street.transform.SetParent(root, false);
            street.transform.position = center + Vector3.down * .15f;
            street.transform.localScale = new Vector3(width + margin * 2f, .30f, length + margin * 2f);
            pavement = street.GetComponent<MeshRenderer>();
            if (groundMaterial) pavement.sharedMaterial = groundMaterial;
        }

        void BuildPerimeter(Bounds lot, int seed)
        {
            if (perimeterPrefabs.Count == 0 && buildingPrefabs != null)
            {
                foreach (var prefab in buildingPrefabs)
                {
                    if (!prefab) continue;
                    Bounds footprint = Footprint(prefab);
                    Bounds streetWall = default;
                    foreach (var box in prefab.GetComponentsInChildren<BoxCollider>(true))
                    {
                        if (!box.enabled || box.isTrigger) continue;
                        var section = LocalBounds(prefab.transform, box);
                        if (section.min.y > .08f || section.max.y < 1.4f || section.size.z < footprint.size.z * .35f ||
                            section.size.x <= streetWall.size.x) continue;
                        streetWall = section;
                    }
                    // Border rows are tiled and stretched by the street wall.
                    // A rear wall in a U-shaped lot used to push both wings 9.56 m
                    // into an 8.5 m road, sealing courtyards behind the avenue.
                    // Keep those shapes in normal lots. Only tile full facades.
                    if (streetWall.size.x <= 0f || streetWall.size.x < footprint.size.x * .98f ||
                        streetWall.size.z < footprint.size.z * .96f) continue;
                    perimeterPrefabs.Add(new PerimeterBuilding(prefab, streetWall, footprint));
                }
            }

            var perimeter = Child("Perimeter buildings");
            var random = new System.Random(unchecked(seed * 113 + 17));
            var order = new List<PerimeterBuilding>();
            Vector3 center = lot.center;
            float sideX = lot.extents.x + Outskirts, sideZ = lot.extents.z + Outskirts;
            PlacePerimeterRow(perimeter, "South", center + Vector3.back * sideZ, Vector3.back, 2f * (sideX + PerimeterDepth), order, random);
            PlacePerimeterRow(perimeter, "North", center + Vector3.forward * sideZ, Vector3.forward, 2f * (sideX + PerimeterDepth), order, random);
            PlacePerimeterRow(perimeter, "West", center + Vector3.left * sideX, Vector3.left, 2f * sideZ, order, random, PerimeterDepth);
            PlacePerimeterRow(perimeter, "East", center + Vector3.right * sideX, Vector3.right, 2f * sideZ, order, random, PerimeterDepth);
            Physics.SyncTransforms();
        }

        void PlacePerimeterRow(Transform perimeter, string side, Vector3 center, Vector3 outward,
            float span, List<PerimeterBuilding> order, System.Random random, float cornerOverlap = 0f)
        {
            var row = new GameObject(side).transform;
            row.SetParent(perimeter, false);
            row.SetPositionAndRotation(center, Quaternion.LookRotation(outward, Vector3.up));
            var limit = new GameObject("Outer boundary collider", typeof(BoxCollider));
            limit.transform.SetParent(row, false);
            // High jumps remain inside the map. At street level the visible building fronts are hit first.
            limit.transform.localPosition = new Vector3(0f, BoundaryHeight * .5f - 1f, PerimeterDepth - .45f);
            limit.GetComponent<BoxCollider>().size = new Vector3(span + cornerOverlap * 2f + .1f, BoundaryHeight, 1f);
            if (perimeterPrefabs.Count == 0) return;

            int count = Mathf.CeilToInt(span / 11f);
            var slots = new PerimeterBuilding[count];
            float naturalWidth = 0f;
            for (int i = 0; i < count; i++)
            {
                if (order.Count == 0)
                {
                    order.AddRange(perimeterPrefabs);
                    Shuffle(order, random);
                }
                slots[i] = order[order.Count - 1];
                order.RemoveAt(order.Count - 1);
                naturalWidth += slots[i].streetWall.size.x;
            }
            float widthScale = span / naturalWidth, left = -span * .5f;
            foreach (var slot in slots)
            {
                var wall = slot.streetWall;
                var model = Instantiate(slot.prefab, row).transform;
                model.name = slot.prefab.name;
                float width = wall.size.x * widthScale;
                float height = Mathf.Clamp(slot.footprint.size.y * (1.04f + (float)random.NextDouble() * .26f), 5.2f, 12.5f);
                var scale = new Vector3((width + .035f) / wall.size.x,
                    height / slot.footprint.size.y, PerimeterDepth / wall.size.z);
                model.localRotation = Quaternion.identity;
                model.localScale = scale;
                model.localPosition = new Vector3(left + width * .5f, 0f, 0f)
                    - Vector3.Scale(new Vector3(wall.center.x, wall.min.y, wall.min.z), scale);
                if (!model.GetComponent<RopeSwingSurface>()) model.gameObject.AddComponent<RopeSwingSurface>();
                left += width;
            }
        }

        /// <summary>프리팹 루트 기준으로 충돌 상자 전체를 감싸는 범위. 로컬 X가 긴 변, -Z가 정면이다.</summary>
        public Bounds Footprint(GameObject prefab)
        {
            if (footprints.TryGetValue(prefab, out var known)) return known;
            var bounds = new Bounds();
            bool first = true;
            foreach (var box in prefab.GetComponentsInChildren<BoxCollider>(true))
            {
                var section = LocalBounds(prefab.transform, box);
                if (first) { bounds = section; first = false; }
                else bounds.Encapsulate(section);
            }
            if (first) bounds = new Bounds(new Vector3(0f, 2f, 0f), new Vector3(8f, 4f, 5f));
            footprints[prefab] = bounds;
            return bounds;
        }

        static Bounds LocalBounds(Transform prefabRoot, BoxCollider box)
        {
            Matrix4x4 local = prefabRoot.worldToLocalMatrix * box.transform.localToWorldMatrix;
            Vector3 half = box.size * .5f;
            var bounds = new Bounds(local.MultiplyPoint3x4(box.center - half), Vector3.zero);
            for (int corner = 1; corner < 8; corner++)
                bounds.Encapsulate(local.MultiplyPoint3x4(box.center + new Vector3(
                    (corner & 1) == 0 ? -half.x : half.x, (corner & 2) == 0 ? -half.y : half.y, (corner & 4) == 0 ? -half.z : half.z)));
            return bounds;
        }

        // 플레이어나 적처럼 도시에 속하지 않은 충돌체는 배치·검증에서 세지 않는다.
        bool Ours(Collider collider) => root && collider.transform.IsChildOf(root);

        bool Touches(int count)
        {
            if (count == overlaps.Length) return true;
            for (int i = 0; i < count; i++) if (Ours(overlaps[i])) return true;
            return false;
        }

        Building Owner(Collider collider)
        {
            var t = collider.transform;
            while (t && t.parent != buildingRoot) t = t.parent;
            return t && owners.TryGetValue(t, out var building) ? building : null;
        }

        // 고양이 몸통이 설 자리가 있는지.
        bool Standable(Vector3 floor) =>
            !Touches(Physics.OverlapCapsuleNonAlloc(floor + Vector3.up * (Radius + .06f), floor + Vector3.up * Mathf.Max(Radius + .06f, Height - Radius),
                Radius, overlaps, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore));

        // 길에서 보이는 실제 외벽의 최대 세 높이를 표본으로 삼는다.
        void Probe(Vector3 ground, Vector3 direction, float reach, float along, List<Candidate> into)
        {
            if (!Physics.Raycast(ground + Vector3.up * 1.2f, direction, out var low, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return;
            var building = Owner(low.collider);
            if (building == null) return;
            float top = building.roofTop - .35f, taken = float.MaxValue;
            for (int choice = 0; choice < 3; choice++)
            {
                float height = choice == 0 ? Mathf.Min(top - .4f, 6.5f) : choice == 1 ? top * .62f : 2.05f;
                if (height < 2f || height > top || Mathf.Abs(height - taken) < 1.2f) continue;
                if (!Physics.Raycast(ground + Vector3.up * height, direction, out var wall, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                if (Owner(wall.collider) != building || Mathf.Abs(wall.normal.y) > .2f || Vector3.Dot(wall.normal, -direction) < .7f ||
                    Mathf.Abs(wall.distance - low.distance) > 1.5f) continue;
                Vector3 approach = wall.point + wall.normal * (Radius + .10f);
                if (Touches(Physics.OverlapSphereNonAlloc(approach, Radius, overlaps,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))) continue;
                into.Add(new Candidate { anchor = new BuildingRopeAnchor(wall.point, approach, wall.collider), along = along });
                taken = Mathf.Min(taken, height);
            }
        }

        /// <summary>
        /// 출발점에서 도착 구역까지 한 번 이동 거리와 시야로 이어지는 벽 표본을 찾는다.
        /// 편한 거리 안에서 가장 멀리 가는 자리를 먼저 고르고, 막히면 되돌아가 다른 자리를 고른다.
        /// </summary>
        bool Chain(Vector3 start, Vector3 goal, List<int> path, out float deepest)
        {
            var visited = new bool[candidates.Count];
            float comfort = Range * tuning.comfortHop, reachedAlong = 0f;
            bool Step(Vector3 frontier, float frontierAlong)
            {
                if (path.Count > 0 && CanApproach(goal, candidates[path[path.Count - 1]].anchor, Range)) return true;
                // 0: 편한 거리 안, 1: 한 번 이동 거리 한도까지. 후보는 경로 진행 순으로 쌓여 있어 뒤에서부터 본다.
                for (int pass = 0; pass < 2; pass++)
                    for (int c = candidates.Count - 1; c >= 0; c--)
                    {
                        var option = candidates[c];
                        // 모퉁이에서는 각도를 얻으려고 조금 되돌아간 자리도 쓸 수 있다.
                        if (option.along <= frontierAlong - 3f) break;
                        if (visited[c]) continue;
                        float distance = Vector3.Distance(frontier, option.anchor.Point);
                        if (distance > Hop || (pass == 0) != (distance <= comfort)) continue;
                        if (!FarFromPath(path, option.anchor.Point) || !CanApproach(frontier, option.anchor, Hop)) continue;
                        visited[c] = true;
                        path.Add(c);
                        reachedAlong = Mathf.Max(reachedAlong, option.along);
                        if (Step(option.anchor.Approach, option.along)) return true;
                        path.RemoveAt(path.Count - 1);
                    }
                return false;
            }
            bool linked = Step(start, -1f);
            deepest = reachedAlong;
            return linked;
        }

        bool FarFromPath(List<int> path, Vector3 anchor)
        {
            foreach (int index in path)
                if ((candidates[index].anchor.Point - anchor).sqrMagnitude < AnchorSpacing * AnchorSpacing) return false;
            return true;
        }

        static bool FarFromAnchors(StageLayout layout, Vector3 point)
        {
            foreach (var anchor in layout.RopeAnchors)
                if ((anchor.Point - point).sqrMagnitude < AnchorSpacing * AnchorSpacing) return false;
            return true;
        }

        // ───────────────────────────── 검증

        // 실제 벽까지 로프가 닿고 플레이어는 그 표면 앞까지 통과할 수 있어야 한다.
        bool CanApproach(Vector3 from, BuildingRopeAnchor anchor, float range)
        {
            if (!anchor.Surface) return false;
            Vector3 delta = anchor.Point - from;
            float distance = delta.magnitude;
            if (distance < .01f || distance > range || !Clear(from, anchor.Approach)) return false;
            int count = Physics.RaycastNonAlloc(from, delta / distance, sweep, distance + .03f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == sweep.Length) return false;
            float nearest = float.PositiveInfinity;
            RaycastHit first = default;
            for (int i = 0; i < count; i++)
            {
                var hit = sweep[i];
                if (!Ours(hit.collider) || hit.distance >= nearest) continue;
                nearest = hit.distance;
                first = hit;
            }
            return first.collider == anchor.Surface && (first.point - anchor.Point).sqrMagnitude < .0036f;
        }

        bool Clear(Vector3 from, Vector3 to)
        {
            Vector3 gap = to - from;
            float distance = gap.magnitude;
            if (distance < .05f) return true;
            int count = Physics.SphereCastNonAlloc(from, Radius, gap / distance, sweep, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == sweep.Length) return false;
            for (int i = 0; i < count; i++)
                if (Ours(sweep[i].collider)) return false;
            return true;
        }

        /// <summary>
        /// 외벽만으로 출발점에서 모든 필수 구역까지 이어지는지, 필수 경로의 어느 지점에서도 로프를 걸 수 있는지,
        /// 길 중앙에 통과 여유가 있는지 확인한다. 적은 고려하지 않으므로 이동 적을 전부 제거한 상태의 검증과 같다.
        /// </summary>
        public bool Validate(StageLayout layout, CityReport report)
        {
            Physics.SyncTransforms();
            var anchors = layout.RopeAnchors;
            int n = anchors.Count;
            var reached = new bool[n];
            var queue = new Queue<int>();
            Vector3 start = layout.Spawn.position + Vector3.up * RopeOriginHeight;
            report.Roots = 0;
            for (int i = 0; i < n; i++)
                if (CanApproach(start, anchors[i], Hop))
                {
                    reached[i] = true;
                    queue.Enqueue(i);
                    report.Roots++;
                }
            while (queue.Count > 0)
            {
                int at = queue.Dequeue();
                for (int other = 0; other < n; other++)
                {
                    if (reached[other] || !CanApproach(anchors[at].Approach, anchors[other], Hop)) continue;
                    reached[other] = true;
                    queue.Enqueue(other);
                }
            }
            report.ReachedAnchors = 0;
            foreach (bool hit in reached) if (hit) report.ReachedAnchors++;

            uncovered.Clear();
            report.UncoveredZones = 0;
            foreach (var zone in layout.Zones)
                if (!Covered(zone, anchors, reached)) { report.UncoveredZones++; uncovered.Add(zone); }

            report.UncoveredSamples = report.BlockedSamples = 0;
            float clearance = Radius * tuning.clearanceFactor, lift = clearance + .08f;
            for (int k = 1; k < layout.Route.Count; k++)
            {
                Vector3 from = layout.Route[k - 1], gap = layout.Route[k] - from;
                float span = gap.magnitude;
                for (float d = 0f; d <= span; d += 2f)
                {
                    Vector3 point = from + gap / span * d;
                    if (Touches(Physics.OverlapCapsuleNonAlloc(point + Vector3.up * lift, point + Vector3.up * Mathf.Max(lift, Height), clearance,
                            overlaps, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))) report.BlockedSamples++;
                    if (!Covered(point, anchors, reached)) { report.UncoveredSamples++; uncovered.Add(point); }
                }
            }
            report.Anchors = n;
            report.Valid = report.Roots > 0 && report.UncoveredZones == 0 && report.UncoveredSamples == 0 && report.BlockedSamples == 0;
            report.Failure = report.Valid ? "" :
                $"roots={report.Roots} uncoveredZones={report.UncoveredZones} uncoveredSamples={report.UncoveredSamples} blocked={report.BlockedSamples}";
            return report.Valid;
        }

        bool Covered(Vector3 ground, List<BuildingRopeAnchor> anchors, bool[] reached)
        {
            Vector3 origin = ground + Vector3.up * RopeOriginHeight;
            for (int i = 0; i < anchors.Count; i++)
                if (reached[i] && CanApproach(origin, anchors[i], Range)) return true;
            return false;
        }

        // 보정: 가려진 길에서 보이는 외벽 표본을 경로에 추가한다.
        bool Repair(StageLayout layout, CityReport report)
        {
            int added = 0;
            foreach (var point in uncovered.ToArray())
            {
                Vector3 origin = point + Vector3.up * RopeOriginHeight;
                int best = -1;
                float bestDistance = Range;
                for (int c = 0; c < candidates.Count; c++)
                {
                    var anchor = candidates[c].anchor;
                    float distance = Vector3.Distance(origin, anchor.Point);
                    if (distance >= bestDistance || !FarFromAnchors(layout, anchor.Point) || !CanApproach(origin, anchor, Range)) continue;
                    if (!layout.RopeAnchors.Exists(existing => CanApproach(existing.Approach, anchor, Hop))) continue;
                    best = c;
                    bestDistance = distance;
                }
                if (best < 0) continue;
                layout.RopeAnchors.Add(candidates[best].anchor);
                added++;
            }
            report.Repairs += added;
            return added > 0;
        }

        static int Hash(StageLayout layout)
        {
            if (layout == null) return 0;
            unchecked
            {
                int hash = 17;
                foreach (var anchor in layout.RopeAnchors)
                {
                    Vector3 p = anchor.Point;
                    hash = hash * 31 + Mathf.RoundToInt(p.x * 20f);
                    hash = hash * 31 + Mathf.RoundToInt(p.y * 20f);
                    hash = hash * 31 + Mathf.RoundToInt(p.z * 20f);
                }
                foreach (var point in layout.Route) hash = hash * 31 + Mathf.RoundToInt(point.x * 20f) + Mathf.RoundToInt(point.z * 20f) * 7;
                foreach (var site in layout.TreatSites) hash = hash * 31 + Mathf.RoundToInt(site.x * 20f) + Mathf.RoundToInt(site.z * 20f) * 7;
                return hash;
            }
        }

        static void Shuffle<T>(List<T> list, System.Random random)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
