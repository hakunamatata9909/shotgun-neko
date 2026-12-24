using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShotgunNeko.Contracts
{
    public enum TargetKind { Sign, Machine, Boss }
    public enum HitResult { Rejected, Damaged, Killed }
    public enum ExecutionResult { Rejected, Immune, Executed }
    // Append only. Existing card sprites and authored runs use these numeric values.
    public enum UpgradeKind
    {
        MagazineCapacity, KickPump, AirFireworks, ScrapDomino, LastShell, RoofLanding, DoubleClack,
        NineLives, AlleyBilliards, WallKick, CloudStep, KickRipple, FishStamp, BeatReload
    }
    public enum UpgradeGroup { Movement, Survival, Rope, Reload, Firepower }
    public enum RunPhase { Intro, Combat, ChoosingUpgrade, GameOver, Cleared }

    public readonly struct RopeTarget
    {
        public int Id { get; }
        public TargetKind Kind { get; }
        public Vector3 Anchor { get; }
        public RopeTarget(int id, TargetKind kind, Vector3 anchor) => (Id, Kind, Anchor) = (id, kind, anchor);
    }

    public readonly struct UpgradeOption
    {
        public UpgradeKind Kind { get; }
        public int Amount { get; }
        public bool CanStack => Kind is UpgradeKind.MagazineCapacity or UpgradeKind.ScrapDomino or UpgradeKind.RoofLanding;
        public UpgradeGroup Group => Kind switch
        {
            UpgradeKind.CloudStep or UpgradeKind.WallKick or UpgradeKind.RoofLanding => UpgradeGroup.Movement,
            UpgradeKind.FishStamp or UpgradeKind.NineLives => UpgradeGroup.Survival,
            UpgradeKind.KickPump or UpgradeKind.KickRipple or UpgradeKind.AirFireworks => UpgradeGroup.Rope,
            UpgradeKind.MagazineCapacity or UpgradeKind.DoubleClack or UpgradeKind.BeatReload => UpgradeGroup.Reload,
            _ => UpgradeGroup.Firepower
        };
        public UpgradeOption(UpgradeKind kind, int amount) => (Kind, Amount) = (kind, amount);
    }

    public sealed class UpgradeOffer
    {
        public const int ChoiceCount = 3;
        static readonly UpgradeKind[] Kinds = (UpgradeKind[])Enum.GetValues(typeof(UpgradeKind));
        public int Id { get; }
        public IReadOnlyList<UpgradeOption> Options { get; }
        public UpgradeOffer(int id, IEnumerable<UpgradeOption> options)
        {
            var copy = new List<UpgradeOption>(options);
            if (id <= 0) throw new ArgumentOutOfRangeException(nameof(id));
            if (copy.Count != ChoiceCount)
                throw new ArgumentException($"An offer needs {ChoiceCount} options.", nameof(options));
            var kinds = new HashSet<UpgradeKind>();
            foreach (var option in copy)
                if (!kinds.Add(option.Kind)) throw new ArgumentException("Offer options must be distinct.", nameof(options));
            Id = id;
            Options = copy.AsReadOnly();
        }

        // Draw the freshest possible three-category hand. Late in a run, a stackable
        // card can be the only survivor of its category. Never spend a token for no change.
        internal UpgradeOffer Exchange(int id, System.Random random, Func<UpgradeKind, int> level)
        {
            var pool = new List<UpgradeOption>(Kinds.Length);
            var seen = new HashSet<UpgradeKind>();
            foreach (var item in Options) seen.Add(item.Kind);
            foreach (var kind in Kinds)
            {
                var option = new UpgradeOption(kind, 1);
                if (option.CanStack || level(kind) == 0) pool.Add(option);
            }
            var pick = new UpgradeOption[ChoiceCount];
            int best = 0, count = 0;
            for (int a = 0; a < pool.Count - 2; a++)
            for (int b = a+1; b < pool.Count - 1; b++)
            for (int c = b+1; c < pool.Count; c++)
            {
                var x = pool[a]; var y = pool[b]; var z = pool[c];
                if (x.Group == y.Group || y.Group == z.Group || z.Group == x.Group) continue;
                int score = (seen.Contains(x.Kind) ? 0 : 1) + (seen.Contains(y.Kind) ? 0 : 1) +
                    (seen.Contains(z.Kind) ? 0 : 1);
                if (score == 0 || score < best) continue;
                if (score > best) { best = score; count = 0; }
                if (random.Next(++count) != 0) continue;
                (pick[0],pick[1],pick[2]) = (x,y,z);
            }
            if (count == 0) return null;
            for (int i = pick.Length-1; i>0; i--)
            {
                int other = random.Next(i+1);
                (pick[i], pick[other]) = (pick[other], pick[i]);
            }
            return new UpgradeOffer(id, pick);
        }

        internal static UpgradeOffer Draw(int id, System.Random random, Func<UpgradeKind, int> level, bool firstReward = false)
        {
            var eligible = new List<UpgradeOption>(Kinds.Length);
            foreach (var kind in Kinds)
            {
                var option = new UpgradeOption(kind, 1);
                if (option.CanStack || level(kind) == 0) eligible.Add(option);
            }
            var options = new UpgradeOption[ChoiceCount];
            // A first-time player should be able to choose either a direct
            // benefit on foot or a movement experiment. Keep the featured pair.
            int usedGroups = 0;
            var pool = new List<int>(Kinds.Length);
            for (int i=0; i<options.Length; i++)
            {
                pool.Clear();
                for (int j=0; j<eligible.Count; j++)
                {
                    var next = eligible[j];
                    if ((usedGroups & 1 << (int)next.Group) != 0) continue;
                    if (firstReward && i==0 && next.Kind is not (UpgradeKind.AirFireworks or UpgradeKind.ScrapDomino)) continue;
                    if (firstReward && i==1)
                    {
                        bool traversal = next.Group is UpgradeGroup.Rope or UpgradeGroup.Movement;
                        bool firstTraversal = options[0].Group is UpgradeGroup.Rope or UpgradeGroup.Movement;
                        if (traversal == firstTraversal) continue;
                    }
                    pool.Add(j);
                }
                int index = pool.Count>0 ? pool[random.Next(pool.Count)] : random.Next(eligible.Count);
                options[i] = eligible[index];
                usedGroups |= 1 << (int)options[i].Group;
                eligible.RemoveAt(index);
            }
            // Avoid teaching the player that the featured effect is always key 1.
            for (int i=options.Length-1; i>0; i--)
            {
                int other = random.Next(i+1);
                (options[i], options[other]) = (options[other], options[i]);
            }
            return new UpgradeOffer(id, options);
        }
    }

    public readonly struct RunState
    {
        public RunPhase Phase { get; }
        public int Stage { get; }
        public int Wave { get; }
        public UpgradeOffer Offer { get; }
        public RunState(RunPhase phase, int stage, int wave, UpgradeOffer offer = null) =>
            (Phase, Stage, Wave, Offer) = (phase, stage, wave, offer);
    }

    public interface IWorldTargets
    {
        bool TryGetTargetId(Collider hitCollider, out int targetId);
        bool TryGetRopeTarget(int targetId, out RopeTarget target);
        HitResult ApplyShotgunHit(int targetId, int damage);
        ExecutionResult TryExecute(int targetId, Vector3 ropeOrigin);
        void StaggerMachines(Vector3 origin, float radius, float duration);
        // The first live contact is the origin. All direct contacts are exempt
        // from collateral damage, including other targets of the same volley.
        int BurstFireworks(ReadOnlySpan<int> directHits, float radius, int damage);
    }

    public interface IRunFlow
    {
        RunState Current { get; }
        event Action<RunState> Changed;
        bool TryStartRun();
        bool TryChooseUpgrade(int offerId, int optionIndex);
    }
}
