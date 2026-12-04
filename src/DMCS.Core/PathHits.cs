using System;
using System.Collections.Generic;

namespace DMCS.Core
{
    /// <summary>
    /// The three "Min Hits" rows (Nadi 2026-12-04): within one stagger of an enemy, a disarm on a path can only happen from the
    /// Nth qualifying hit of that path on. Names, ranges and defaults in one place.
    /// </summary>
    public static class PathHitSettings
    {
        public const string HandName = "Hand Hit Min Hits";
        public const string BodyName = "Body Hit Min Hits";
        public const string BladeName = "Blade Hit Min Hits";

        public const int DefaultHand = 1;
        public const int DefaultBody = 2;
        public const int DefaultBlade = 1;

        public const int Min = 1;
        public const int Max = 5;

        /// <summary>
        /// Seconds without a hit of the path after which its count starts again, used when Disarm Only When Staggered is off (no
        /// stagger then ends the count). A first guess for the headset.
        /// </summary>
        public const float UnstaggeredWindowSeconds = 4f;

        public static int[] Values()
        {
            var values = new int[Max - Min + 1];
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = Min + i;
            }
            return values;
        }

        /// <summary>The seconds after which a count lapses: never while stagger ends it, else the window.</summary>
        public static float WindowSeconds(bool requireStagger) => requireStagger ? float.PositiveInfinity : UnstaggeredWindowSeconds;

        /// <summary>Whether this hit may disarm: it is hit number <paramref name="earlierHits"/> + 1 of the path in this stagger.</summary>
        public static bool Enough(int earlierHits, int minHits) => Math.Max(0, earlierHits) + 1 >= Math.Max(Min, minHits);
    }

    /// <summary>Per enemy: the qualifying hits of one path in its current stagger (or time window), and when the last one came.</summary>
    public sealed class PathHitCounts<TKey>
    {
        private readonly Dictionary<TKey, (int Hits, float Last)> _hits = new Dictionary<TKey, (int Hits, float Last)>();

        public int Count => _hits.Count;

        public bool Has(TKey key) => _hits.ContainsKey(key);

        /// <summary>Hits so far; 0 when the last one is older than <paramref name="windowSeconds"/>.</summary>
        public int Get(TKey key, float now, float windowSeconds)
        {
            return _hits.TryGetValue(key, out var entry) && now - entry.Last <= windowSeconds ? entry.Hits : 0;
        }

        /// <summary>Counts one more hit; a lapsed count starts again from 1.</summary>
        public void Add(TKey key, float now, float windowSeconds)
        {
            _hits[key] = (Get(key, now, windowSeconds) + 1, now);
        }

        public void Forget(TKey key) => _hits.Remove(key);

        public void Clear() => _hits.Clear();

        /// <summary>Forgets every enemy no longer staggered.</summary>
        public void EndStaggers(Func<TKey, bool> stillStaggered)
        {
            var ended = new List<TKey>();
            foreach (var key in _hits.Keys)
            {
                if (!stillStaggered(key))
                {
                    ended.Add(key);
                }
            }
            foreach (var key in ended)
            {
                _hits.Remove(key);
            }
        }

        /// <summary>Forgets every count whose last hit is older than the window (housekeeping; <see cref="Get"/> already ignores them).</summary>
        public void EndExpired(float now, float windowSeconds)
        {
            var ended = new List<TKey>();
            foreach (var pair in _hits)
            {
                if (now - pair.Value.Last > windowSeconds)
                {
                    ended.Add(pair.Key);
                }
            }
            foreach (var key in ended)
            {
                _hits.Remove(key);
            }
        }
    }
}
