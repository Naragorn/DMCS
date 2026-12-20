using System;
using System.Collections.Generic;
using System.Linq;

namespace DMCS.Core
{
    /// <summary>
    /// Step 4c: the ways a beaten enemy gives up (player wish 2026-12-04: "not only the kneeling down"). Each is a
    /// Start/Loop/End trio that ships with Blade &amp; Sorcery 1.4.0 (bas.jsondb Animations, catalog_bas.json keys).
    /// </summary>
    public enum SurrenderPose
    {
        /// <summary>The classic: catalog <c>HumanIdleExamineKneel</c> (KneelingStart, ExamineKneel loop, KneelingEnd).</summary>
        Kneel,

        /// <summary>KneelingStart, the game's unused <c>Bas.Animation.Idle.KneelingLoop</c>, KneelingEnd: low, head raised.</summary>
        KneelLookingUp,

        /// <summary>Catalog <c>HumanCower</c>, the game's own panic pose (BrainModuleFear.cowerAnimationID): crouched, arms up.</summary>
        Cower,
    }

    /// <summary>One pose as the picker sees it: its Mod Menu weight and whether its animation is loaded.</summary>
    public readonly struct SurrenderChoice
    {
        public SurrenderChoice(SurrenderPose pose, int weight, bool available)
        {
            Pose = pose;
            Weight = weight;
            Available = available;
        }

        public SurrenderPose Pose { get; }
        public int Weight { get; }
        public bool Available { get; }
    }

    public static class SurrenderPoseRule
    {
        /// <summary>All off, or none loaded: the kneel DMCS had before the poses (its loop is the game's own catalog data).</summary>
        public const SurrenderPose Fallback = SurrenderPose.Kneel;

        /// <summary>
        /// A weighted pick over the poses that are on (weight above 0) and loaded; <paramref name="roll"/> in [0, 1).
        /// None left: <see cref="Fallback"/>.
        /// </summary>
        public static SurrenderPose Pick(IEnumerable<SurrenderChoice> choices, double roll)
        {
            var open = (choices ?? Enumerable.Empty<SurrenderChoice>()).Where(c => c.Available && c.Weight > 0).ToList();
            if (open.Count == 0)
            {
                return Fallback;
            }
            var total = open.Sum(c => c.Weight);
            var at = (double.IsNaN(roll) ? 0.0 : Math.Max(0.0, Math.Min(roll, 1.0))) * total;
            var sum = 0.0;
            foreach (var choice in open)
            {
                sum += choice.Weight;
                if (at < sum)
                {
                    return choice.Pose;
                }
            }
            return open[open.Count - 1].Pose;
        }

        public static string Name(SurrenderPose pose)
        {
            switch (pose)
            {
                case SurrenderPose.KneelLookingUp: return "Kneel Looking Up";
                case SurrenderPose.Cower: return "Cower";
                default: return "Kneel";
            }
        }
    }

    public static class SurrenderSettings
    {
        public const string KneelWeightName = "Surrender Kneel";
        public const string LookingUpWeightName = "Surrender Kneel Looking Up";
        public const string CowerWeightName = "Surrender Cower";

        /// <summary>Equal shares: the player asked for variety (2026-12-04); 0 switches a pose off.</summary>
        public const int DefaultKneelWeight = 5;
        public const int DefaultLookingUpWeight = 5;
        public const int DefaultCowerWeight = 5;

        public static int[] WeightValues() => Enumerable.Range(0, 11).ToArray();
    }

    public static class SurrenderTiming
    {
        /// <summary>
        /// As the game's BrainModuleFear: the brain's tree runs again only when the End clip (the stand-up) is over, so
        /// nothing it starts cuts the stand-up short.
        /// </summary>
        public static float BrainWakesAt(float now, float endClipSeconds) =>
            now + (float.IsNaN(endClipSeconds) ? 0f : Math.Max(0f, endClipSeconds));
    }

    /// <summary>Enemies standing up after a surrender, each waiting for the time its brain wakes.</summary>
    public sealed class StandUpQueue<TKey>
    {
        private readonly Dictionary<TKey, float> _wakeAt = new Dictionary<TKey, float>();

        public int Count => _wakeAt.Count;

        public bool Contains(TKey key) => _wakeAt.ContainsKey(key);

        /// <summary>Queued again: the later time wins (its newer stand-up is still running).</summary>
        public void Add(TKey key, float wakeAt)
        {
            _wakeAt[key] = _wakeAt.TryGetValue(key, out var old) ? Math.Max(old, wakeAt) : wakeAt;
        }

        /// <summary>It gives up again before its brain woke: the old wake must not start it mid-pose.</summary>
        public bool Cancel(TKey key) => _wakeAt.Remove(key);

        // The animator can still be entering the loop when the execution window closes.
        // Its End clip may therefore run well beyond the earliest wake time.
        public List<TKey> TakeDue(float now, Func<TKey, bool> stillPlaying = null)
        {
            var due = _wakeAt.Where(p => now >= p.Value && !(stillPlaying?.Invoke(p.Key) ?? false)).Select(p => p.Key).ToList();
            foreach (var key in due)
            {
                _wakeAt.Remove(key);
            }
            return due;
        }

        /// <summary>Feature off, level unload, script stop: every brain wakes now.</summary>
        public List<TKey> TakeAll()
        {
            var all = _wakeAt.Keys.ToList();
            _wakeAt.Clear();
            return all;
        }
    }

    /// <summary>
    /// The no-snap check for a surrendering enemy (rule "State changes without glitches"): its animated head, frame by
    /// frame, from the moment it gives up until its brain wakes. A move relative to the creature faster than
    /// <see cref="MaxSpeed"/> and longer than <see cref="MinJump"/> is a snap.
    /// </summary>
    public sealed class PoseSnapWatch
    {
        /// <summary>m/s. A guess: the kneel moves the head about 0.2 m/s, a fast flinch perhaps 1–2 m/s; a pose pop is a whole offset in one frame.</summary>
        public const float MaxSpeed = 3f;

        /// <summary>m. A guess: below this a one-frame move does not read as a jump.</summary>
        public const float MinJump = 0.05f;

        private bool _has;
        private double _lastSample;
        private float _x;
        private float _y;
        private float _z;
        private float _rootX;
        private float _rootY;
        private float _rootZ;

        /// <summary>The fastest world-space head speed (m/s), including locomotion.</summary>
        public float FastestSpeed { get; private set; }

        public float SampleSeconds { get; private set; }

        /// <summary>Compare the positions and game times of two rendered poses, including long frames.</summary>
        public float Sample(double gameTime, float x, float y, float z, float rootX = 0f, float rootY = 0f, float rootZ = 0f)
        {
            SampleSeconds = _has ? (float)(gameTime - _lastSample) : 0f;
            _lastSample = gameTime;
            var dx = x - _x;
            var dy = y - _y;
            var dz = z - _z;
            var travelX = rootX - _rootX;
            var travelY = rootY - _rootY;
            var travelZ = rootZ - _rootZ;
            _has = true;
            _x = x;
            _y = y;
            _z = z;
            _rootX = rootX;
            _rootY = rootY;
            _rootZ = rootZ;
            if (SampleSeconds <= 0f)
            {
                return 0f;
            }
            FastestSpeed = Math.Max(FastestSpeed, Length(dx, dy, dz) / SampleSeconds);
            // Subtract the translation vector before measuring distance. A snap can
            // also run against a stride and be invisible in world-space distance.
            var distance = Length(dx - travelX, dy - travelY, dz - travelZ);
            return distance / SampleSeconds > MaxSpeed && distance > MinJump ? distance : 0f;
        }

        private static float Length(float x, float y, float z) => (float)Math.Sqrt((x * x) + (y * y) + (z * z));

        public void Reset()
        {
            _has = false;
            SampleSeconds = 0f;
            FastestSpeed = 0f;
        }
    }
}
