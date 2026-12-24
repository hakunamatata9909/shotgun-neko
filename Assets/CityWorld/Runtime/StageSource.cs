using System.Collections.Generic;
using ShotgunNeko.Contracts;
using UnityEngine;

namespace ShotgunNeko.World
{
    /// <summary>한 스테이지의 도시가 진행 쪽에 넘겨 주는 배치 결과.</summary>
    public sealed class StageLayout
    {
        public Pose Spawn;
        public readonly List<BuildingRopeAnchor> RopeAnchors = new();
        public readonly List<Vector3> EnemySpawns = new();
        public readonly List<Vector3> TreatSites = new();
        /// <summary>출발점에서 도착 구역까지의 필수 경로(바닥 좌표). 고정 골목처럼 경로가 없는 도시는 비어 있다.</summary>
        public readonly List<Vector3> Route = new();
        /// <summary>필수 전투 구역의 바닥 좌표.</summary>
        public readonly List<Vector3> Zones = new();
    }

    public readonly struct BuildingRopeAnchor
    {
        public readonly Vector3 Point, Approach;
        public readonly Collider Surface;

        internal BuildingRopeAnchor(Vector3 point, Vector3 approach, Collider surface) =>
            (Point, Approach, Surface) = (point, approach, surface);
    }

    /// <summary>
    /// 스테이지 도시 공급원. P0는 고정 골목(FixedAlleyStage)이고, B06의 절차 생성 도시(GeneratedCityStage)가 같은 자리에 들어온다.
    /// Build는 이전 스테이지의 도시를 정리한 뒤 새 배치를 돌려준다.
    /// </summary>
    public abstract class StageSource : MonoBehaviour
    {
        /// <summary>플레이어의 실제 이동 규격(사거리·반경·높이)을 받는다. 합성 지점이 첫 Build 전에 한 번 부른다.</summary>
        public virtual void Configure(ITraversalRules traversalRules) { }
        public abstract StageLayout Build(int stage, int seed);
    }
}
