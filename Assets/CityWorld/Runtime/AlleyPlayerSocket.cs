using ShotgunNeko.Contracts;
using ShotgunNeko.Night;
using UnityEngine;

namespace ShotgunNeko.World
{
    /// <summary>A의 실제 플레이어 프리팹을 통합 씬에 꽂는 소켓. A의 구체 클래스를 아는 곳은 여기 하나뿐이다.</summary>
    public sealed class AlleyPlayerSocket : PlayerSocket
    {
        [SerializeField] AlleyPlayer player;
        [SerializeField] Camera worldCamera;
        [SerializeField] GameObject catPrefab, gunPrefab;

        public override IPlayer Player => player;
        internal Camera WorldCamera => worldCamera;
        internal void SetSignAnchor(Collider wall,Vector3 center=default,Vector3 contact=default)
        {
            if (player) player.SetSignAnchor(wall,center,contact);
        }
        internal bool TryCatchFish(Vector3 at) => player && player.TryCatchFish(at);
        internal void ConnectCampaign(RunDirector run, NightAudio audio)
        {
            if (!player) return;
            player.Sound = audio;
            player.OpeningPractice = run == null ? null : () => run.OpeningPractice;
            player.OpeningTarget = run == null ? null : () => run.TryGetPracticeTargetPoint(out var point) ? point : null;
        }
        public override ITraversalRules Rules => player;
        public override void Bind(IWorldTargets targets, IRunFlow flow) =>
            player.Configure(targets, flow, worldCamera, catPrefab, gunPrefab);
        public override string StatusLine =>
            $"체력 {player.Health}/{player.MaxHealth}    탄 {(player.Reloading ? "재장전" : player.Ammo + "/" + player.Capacity)}";
    }
}
