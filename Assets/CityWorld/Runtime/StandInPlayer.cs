using System;
using System.Collections.Generic;
using ShotgunNeko.Contracts;
using UnityEngine;

namespace ShotgunNeko.World
{
    /// <summary>
    /// B 작업 씬용 임시 플레이어. A의 IPlayer·ITraversalRules 계약을 그대로 지키는 테스트 대역이며 움직이지 않는다.
    /// 수치는 A의 현재 기본값(사거리 14, 처형 거리 1.2, 캡슐 0.24×0.92)을 따른다.
    /// </summary>
    public sealed class StandInPlayer : PlayerSocket, IPlayer, ITraversalRules
    {
        [SerializeField, Min(1f)] float maxRopeRange = 14f;
        [SerializeField, Min(.1f)] float executionReach = 1.2f;
        [SerializeField, Min(.01f)] float playerRadius = .24f;
        [SerializeField, Min(.01f)] float playerHeight = .92f;
        [SerializeField, Min(.1f)] float groundRunSpeed = 6.4f;
        [SerializeField, Min(1)] int maxHealth = 10;
        IRunFlow flow;

        public override IPlayer Player => this;
        public override ITraversalRules Rules => this;
        public override void Bind(IWorldTargets targets, IRunFlow run) => flow = run;
        public override string StatusLine => $"임시 플레이어    체력 {Health}/{maxHealth}    장탄 {Capacity}";

        public float MaxRopeRange => maxRopeRange;
        public float ExecutionReach => executionReach;
        public float PlayerRadius => playerRadius;
        public float PlayerHeight => playerHeight;
        public float GroundRunSpeed => groundRunSpeed;

        public int Health { get; private set; } = 10;
        public int MaxHealth => maxHealth;
        readonly Dictionary<UpgradeKind, int> upgradeLevels = new();
        public int Capacity => 2 + GetUpgradeLevel(UpgradeKind.MagazineCapacity);
        public int BeginRunCalls { get; private set; }
        public int MoveToSpawnCalls { get; private set; }
        public int DiedEvents { get; private set; }
        /// <summary>true면 다음 증강 적용을 한 번 거절한다. 실패 시 제안 유지 규칙을 확인할 때 쓴다.</summary>
        public bool RefuseNextUpgrade { get; set; }

        public Vector3 Position => transform.position;
        public bool IsAlive => Health > 0;
        public event Action Died;

        bool InCombat => flow != null && flow.Current.Phase == RunPhase.Combat;

        public void BeginRun(Pose spawn)
        {
            BeginRunCalls++;
            Health = maxHealth;
            upgradeLevels.Clear();
            transform.SetPositionAndRotation(spawn.position, spawn.rotation);
        }

        public void MoveToSpawn(Pose spawn)
        {
            MoveToSpawnCalls++;
            transform.SetPositionAndRotation(spawn.position, spawn.rotation);
        }

        public int TakeDamage(int amount)
        {
            if (amount <= 0 || !IsAlive || !InCombat) return 0;
            int change = Mathf.Min(Health, amount);
            Health -= change;
            if (!IsAlive)
            {
                DiedEvents++;
                Died?.Invoke();
            }
            return change;
        }

        public int Heal(int amount)
        {
            if (amount <= 0 || !IsAlive || !InCombat) return 0;
            int change = Mathf.Min(amount, maxHealth - Health);
            Health += change;
            return change;
        }

        public int GetUpgradeLevel(UpgradeKind kind) =>
            upgradeLevels.TryGetValue(kind, out int level) ? level : 0;

        public bool TryApplyUpgrade(UpgradeOption option)
        {
            if (RefuseNextUpgrade) { RefuseNextUpgrade = false; return false; }
            if (!IsAlive || option.Amount <= 0 || !Enum.IsDefined(typeof(UpgradeKind), option.Kind)) return false;
            int level = GetUpgradeLevel(option.Kind);
            if (!option.CanStack && (level > 0 || option.Amount != 1)) return false;
            upgradeLevels[option.Kind] = level + option.Amount;
            return true;
        }
    }
}
