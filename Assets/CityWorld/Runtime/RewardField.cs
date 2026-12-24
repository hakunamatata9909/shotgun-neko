using System;
using System.Collections.Generic;
using ShotgunNeko.Contracts;
using ShotgunNeko.Night;
using UnityEngine;

namespace ShotgunNeko.World
{
    [Serializable]
    public sealed class RewardTuning
    {
        [Min(.1f)] public float pickupReach = 1.35f;
        [Min(1)] public int treatHeal = 3;
        [Range(0f, 1f)] public float treatChance = .75f;
    }

    /// <summary>
    /// B05. 중간·생존 완료 캣닢과 맵 생성 시 배치하는 츄르, 그리고 증강 후보 작성.
    /// 효과 적용은 A(IPlayer)가 하고 여기서는 후보와 소비 여부만 결정한다.
    /// </summary>
    public sealed class RewardField
    {
        sealed class Treat
        {
            public GameObject visual;
            public Vector3 home;
            public bool present;
        }

        readonly IPlayer player;
        readonly RewardTuning tuning;
        readonly GameObject catnipPrefab, treatPrefab;
        readonly Transform parent;
        readonly List<Treat> treats = new();
        readonly System.Random offerRandom = new();
        CatnipDrop midWaveCatnip, bossCatnip, returning;
        Material beaconMaterial;
        int nextOfferId;
#if NEKO_WEB_CITY_REVIEW
        internal bool OfferDominoForReview { private get; set; }
#endif

        public int CatnipCount => (midWaveCatnip?.Available == true ? 1 : 0) + (bossCatnip?.Available == true ? 1 : 0);
        public int CatnipDrops { get; private set; }
        public int TreatCount
        {
            get { int n = 0; foreach (var treat in treats) if (treat.present) n++; return n; }
        }
        public int TreatHeal => tuning.treatHeal;
        public float TreatChance => tuning.treatChance;

        public RewardField(IPlayer player, Transform parent, GameObject catnipPrefab, GameObject treatPrefab, RewardTuning tuning)
        {
            this.player = player;
            this.parent = parent;
            this.catnipPrefab = catnipPrefab;
            this.treatPrefab = treatPrefab;
            this.tuning = tuning ?? new RewardTuning();
        }

        internal void DropCatnip(Vector3 ground, bool boss, float lift)
        {
            var drop = boss ? bossCatnip : midWaveCatnip;
            if (drop == null)
            {
                var item = catnipPrefab ? UnityEngine.Object.Instantiate(catnipPrefab, parent) : new GameObject("Catnip");
                if (!catnipPrefab) item.transform.SetParent(parent, false);
                if (!beaconMaterial) beaconMaterial = CatnipDrop.CreateBeaconMaterial();
                drop = new CatnipDrop(item, parent, beaconMaterial, boss);
                if (boss) bossCatnip = drop;
                else midWaveCatnip = drop;
            }
            if (drop.Available) return;
            drop.Show(ground, lift);
            CatnipDrops++;
        }

        public bool TryGetCatnipPosition(bool boss, out Vector3 position)
        {
            var drop = boss ? bossCatnip : midWaveCatnip;
            position = drop?.Position ?? default;
            return drop?.Available == true;
        }

        // Move one leaf to the cat. The ordinary proximity check and one-use
        // offer still own collection, including if the cat meets it in mid-air.
        internal void ReturnNext(float dt)
        {
            if (returning?.Available != true)
                returning = DistanceTo(midWaveCatnip) <= DistanceTo(bossCatnip) ? midWaveCatnip : bossCatnip;
            returning?.ReturnTo(player.Position, dt);
        }

        /// <summary>고양이가 닿으면 캣닢을 한 번만 소비하고 증강 제안을 만든다.</summary>
        public bool TryCollectCatnip(out UpgradeOffer offer, bool firstReward = false)
        {
            offer = null;
            if (!player.IsAlive) return false;
            float midDistance = DistanceTo(midWaveCatnip);
            float bossDistance = DistanceTo(bossCatnip);
            if (Mathf.Min(midDistance, bossDistance) > tuning.pickupReach * tuning.pickupReach) return false;
            int offerId = ++nextOfferId;
#if NEKO_WEB_CITY_REVIEW
            if (OfferDominoForReview)
            {
                OfferDominoForReview = false;
                offer = new UpgradeOffer(offerId, new[] { new UpgradeOption(UpgradeKind.ScrapDomino, 1),
                    new UpgradeOption(UpgradeKind.MagazineCapacity, 1), new UpgradeOption(UpgradeKind.RoofLanding, 1) });
            }
            else
#endif
            {
                offer = UpgradeOffer.Draw(offerId, offerRandom, player.GetUpgradeLevel, firstReward);
            }
            var collected = midDistance <= bossDistance ? midWaveCatnip : bossCatnip;
            if (collected == returning) returning = null;
            collected.Hide();
            return true;
        }

        internal UpgradeOffer Exchange(UpgradeOffer old)
        {
            var replacement = old.Exchange(nextOfferId + 1, offerRandom, player.GetUpgradeLevel);
            if (replacement != null) ++nextOfferId;
            return replacement;
        }

        float DistanceTo(CatnipDrop drop) => drop?.Available == true
            ? (player.Position - drop.Position).sqrMagnitude
            : float.PositiveInfinity;

        public void DiscardCatnip()
        {
            returning = null;
            midWaveCatnip?.Hide();
            bossCatnip?.Hide();
        }

        internal void Dispose()
        {
            if (!beaconMaterial) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(beaconMaterial);
            else UnityEngine.Object.DestroyImmediate(beaconMaterial);
        }

        /// <summary>맵 생성 시 후보 위치마다 확률로 츄르를 놓는다. 적 사망으로는 생기지 않는다.</summary>
        public int PlaceTreats(IReadOnlyList<Vector3> candidateSites, float chance, System.Random random)
        {
            ClearTreats();
            if (candidateSites == null) return 0;
            int placed = 0;
            for (int i = 0; i < candidateSites.Count; i++)
            {
                // 확률 0과 1이 난수와 무관하게 정확히 전무·전부가 되도록 경계를 따로 본다.
                double roll = random.NextDouble();
                if (chance <= 0f || (chance < 1f && roll >= chance)) continue;
                var treat = placed < treats.Count ? treats[placed] : null;
                if (treat == null)
                {
                    treat = new Treat { visual = treatPrefab ? UnityEngine.Object.Instantiate(treatPrefab, parent) : null };
                    treats.Add(treat);
                }
                treat.home = candidateSites[i];
                treat.present = true;
                if (treat.visual)
                {
                    treat.visual.transform.position = treat.home;
                    treat.visual.SetActive(true);
                }
                placed++;
            }
            return placed;
        }

        // Use the same resting position as the proximity test. The marker
        // must not bob, select a consumed snack or point at a previous city.
        internal bool TryFindTreat(out Vector3 point)
        {
            Vector3 origin=player.Position;
            point=default;
            float nearest=float.PositiveInfinity;
            foreach (var item in treats)
            {
                if (!item.present) continue;
                float distance=(item.home-origin).sqrMagnitude;
                if (distance>=nearest) continue;
                nearest=distance;
                point=item.home;
            }
            return nearest<float.PositiveInfinity;
        }

        /// <summary>닿은 츄르마다 회복을 요청하고, 실제로 회복된 경우에만 소비한다.</summary>
        public int CollectTreats()
        {
            int consumed = 0;
            foreach (var treat in treats)
            {
                if (!treat.present || Vector3.Distance(player.Position, treat.home) > tuning.pickupReach) continue;
                if (player.Heal(tuning.treatHeal) <= 0) continue;
                treat.present = false;
                if (treat.visual) treat.visual.SetActive(false);
                consumed++;
            }
            return consumed;
        }

        public void ClearTreats()
        {
            foreach (var treat in treats)
            {
                treat.present = false;
                if (treat.visual) treat.visual.SetActive(false);
            }
        }

        public void Clear()
        {
            DiscardCatnip();
            ClearTreats();
        }

        public void Animate(float time)
        {
            midWaveCatnip?.Animate(time);
            bossCatnip?.Animate(time);
            foreach (var treat in treats)
                if (treat.present && treat.visual) Float(treat.visual.transform, treat.home, time);
        }

        static void Float(Transform item, Vector3 home, float time)
        {
            item.position = home + Vector3.up * (Mathf.Sin(time * 3f) * .09f);
            item.rotation = Quaternion.Euler(0f, time * 60f, 12f);
        }
    }
}
