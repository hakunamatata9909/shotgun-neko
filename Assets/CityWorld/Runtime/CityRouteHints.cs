using System;
using UnityEngine;

namespace ShotgunNeko.World
{
    /// <summary>
    /// Avoid rebuilding the same unsuccessful cities on the main thread in a WebGL run.
    /// The seed, traversal checks, route hash and recovery path still belong to the generator.
    /// </summary>
    [Serializable]
    public sealed class CityRouteHints
    {
        [Serializable]
        public struct Hint
        {
            public int stage, seed, candidate, hash;
        }

        public Hint[] routes;

        public const string ResourceName = "Daybreak/City Routes";
        static CityRouteHints known;

        internal static Hint Find(int stage, int seed, int limit)
        {
            if (known == null)
            {
                var data = Resources.Load<TextAsset>(ResourceName);
                known = data ? JsonUtility.FromJson<CityRouteHints>(data.text) : new CityRouteHints();
            }
            if (known?.routes != null)
                foreach (var hint in known.routes)
                    if (hint.stage == stage && hint.seed == seed && hint.candidate > 0 && hint.candidate < limit)
                        return hint;
            return default;
        }
    }
}
