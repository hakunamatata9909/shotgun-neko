using System;
using UnityEngine;

namespace ShotgunNeko.Contracts
{
    public interface ITraversalRules
    {
        float MaxRopeRange { get; }
        float ExecutionReach { get; }
        float PlayerRadius { get; }
        float PlayerHeight { get; }
        float GroundRunSpeed { get; }
    }

    public interface IPlayer
    {
        Vector3 Position { get; }
        bool IsAlive { get; }
        void BeginRun(Pose spawn);
        void MoveToSpawn(Pose spawn);
        int TakeDamage(int amount);
        int Heal(int amount);
        event Action Died;
        int GetUpgradeLevel(UpgradeKind kind);
        bool TryApplyUpgrade(UpgradeOption option);
    }
}
