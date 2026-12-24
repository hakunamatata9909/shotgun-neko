#if UNITY_WEBGL && !UNITY_EDITOR && NEKO_WEB_CITY_REVIEW
using System;
using ShotgunNeko.Contracts;
using ShotgunNeko.Night;
using UnityEngine;

namespace ShotgunNeko.World
{
    internal sealed class CityDominoReview : MonoBehaviour
    {
        CityWorld world;
        AlleyPlayer player;
        MarketDisplay display;
        Vector3 lane, direction;
        int bursts;
        bool prepared, selected;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Open()
        {
            var world = FindAnyObjectByType<CityWorld>();
            if (!world) return;
            if (!Uri.TryCreate(Application.absoluteURL, UriKind.Absolute, out var url) ||
                Array.IndexOf(url.Query.TrimStart('?').Split('&'), "review=domino") < 0)
            {
                Debug.Log("NEKO_CITY_NORMAL_READY");
                return;
            }
            var review = world.gameObject.AddComponent<CityDominoReview>();
            review.world = world;
            review.player = (AlleyPlayer)world.Socket.Player;
            review.display = FindAnyObjectByType<MarketDisplay>();
            world.Run.Changed += review.OnChanged;
            world.Enemies.DominoBurst += review.OnBurst;
            Debug.Log("NEKO_CITY_REVIEW_READY");
        }

        void OnChanged(RunState state)
        {
            if (state.Phase == RunPhase.ChoosingUpgrade && !selected)
            {
                Debug.Log($"NEKO_CITY_REVIEW_CHOICE first={state.Offer.Options[0].Kind}");
            }
            if (state.Phase != RunPhase.Combat || state.Stage != 1) return;
            if (!prepared)
            {
                prepared = true;
                var layout = world.Run.Layout;
                lane = layout.Route[0];
                direction = Vector3.ProjectOnPlane(layout.Route[1] - lane, Vector3.up).normalized;
                world.Enemies.BeginStage(Array.Empty<Vector3>(), world.Run.SeedOf(1), world.Waves.For(1));
                world.Rewards.OfferDominoForReview = true;
                world.Run.Tick(world.Run.MidRewardSeconds, Time.time);
                if (world.Rewards.TryGetCatnipPosition(false, out var catnip))
                {
                    player.MoveToSpawn(new Pose(catnip - direction * 3.5f, Quaternion.LookRotation(direction)));
                    player.AimAt(catnip);
                }
                display.ShowReviewHint("W로 초록 빛기둥에 접근");
                Debug.Log("NEKO_CITY_REVIEW_BEACON");
            }
            else if (!selected && world.Run.CatnipRewardsChosen == 1)
            {
                selected = true;
                if (player.GetUpgradeLevel(UpgradeKind.ScrapDomino) == 0)
                {
                    display.ShowReviewHint("새로고침하면 고철 도미노를 다시 선택할 수 있어요.");
                    return;
                }
                Vector3 row = lane + direction * 4f;
                SpawnWaiting(row + direction * 4f, 1);
                SpawnWaiting(row + direction * 2f, 1);
                SetShot(SpawnWaiting(row, 1));
                display.ShowReviewHint("정면 첫 기계를 한 번 쏘고 착지 연쇄 폭발 확인");
                Debug.Log("NEKO_CITY_REVIEW_DOMINO_ARMED");
            }
        }

        int SpawnWaiting(Vector3 floor, int health)
        {
            int id = world.Enemies.SpawnNormalAt(floor);
            foreach (var machine in FindObjectsByType<AlleyMachine>())
            {
                if (!world.Registry.TryGetTargetId(machine.GetComponent<BoxCollider>(), out int owner) || owner != id) continue;
                machine.Stagger(120f);
                break;
            }
            if (world.Enemies.TryGetHealth(id, out int current) && current > health)
                world.Registry.ApplyShotgunHit(id, current - health);
            return id;
        }

        void SetShot(int id)
        {
            player.MoveToSpawn(new Pose(lane + Vector3.up * .05f, Quaternion.LookRotation(direction)));
            if (world.Registry.TryGetRopeTarget(id, out var aim)) player.AimAt(aim.Anchor);
        }

        void OnBurst(Vector3 origin, float radius)
        {
            Debug.Log($"NEKO_CITY_REVIEW_BURST count={++bursts}");
        }

        void OnDestroy()
        {
            if (!world) return;
            world.Run.Changed -= OnChanged;
            world.Enemies.DominoBurst -= OnBurst;
        }
    }
}
#endif
