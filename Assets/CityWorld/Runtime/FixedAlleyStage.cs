using UnityEngine;

namespace ShotgunNeko.World
{
    /// <summary>B02. 씬에 미리 놓인 테스트 골목을 매 스테이지 그대로 돌려준다. 절차 생성 규격의 기준 골목.</summary>
    public sealed class FixedAlleyStage : StageSource
    {
        [SerializeField] Transform spawn;
        [SerializeField] Transform[] enemySpawns;
        [SerializeField] Transform[] treatSites;
        [SerializeField] float treatLift = .36f;

        public Transform Spawn => spawn;

        public override StageLayout Build(int stage, int seed)
        {
            var layout = new StageLayout { Spawn = new Pose(spawn.position, spawn.rotation) };
            if (enemySpawns != null)
                foreach (var point in enemySpawns) if (point) layout.EnemySpawns.Add(point.position);
            if (treatSites != null)
                foreach (var site in treatSites) if (site) layout.TreatSites.Add(site.position + Vector3.up * treatLift);
            return layout;
        }
    }
}
