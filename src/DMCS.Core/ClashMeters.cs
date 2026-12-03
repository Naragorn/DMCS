using System;

namespace DMCS.Core
{
    /// <summary>
    /// The big arc over the enemy's blade (W1, 2026-12-03): each frame the step of the player blade's azimuth around the
    /// enemy blade's axis. Headset lock 5 jumped −204° in 0.1 s when the blade passed through the enemy blade's line,
    /// where the azimuth flips by 180° at once. So a blade near parallel to the enemy's counts nothing and starts the
    /// measure over, and a single frame step over <see cref="MaxStep"/> counts nothing.
    /// </summary>
    public sealed class ClashArc
    {
        /// <summary>The blade must stand at least this square to the enemy's (sine; 0.3 ≈ 17° off parallel).</summary>
        public const float MinShare = 0.3f;

        /// <summary>Degrees in one frame no 100x heavy blade turns (5400°/s at 90 Hz): a flip, not a sweep.</summary>
        public const float MaxStep = 60f;

        private float? _last;

        /// <summary>Degrees swept since the last frame (signed); 0 on the first frame, near parallel, or a flip.</summary>
        public float Step(Vec3 direction, Vec3 axis, Vec3 reference)
        {
            var now = ClashWind.SquareShare(direction, axis) >= MinShare ? ClashWind.TryAzimuth(direction, axis, reference) : null;
            if (!now.HasValue)
            {
                _last = null;
                return 0f;
            }
            var last = _last;
            _last = now;
            if (!last.HasValue)
            {
                return 0f;
            }
            var step = ClashWind.Delta(last.Value, now.Value);
            return Math.Abs(step) > MaxStep ? 0f : step;
        }

        public void Restart() => _last = null;
    }

    /// <summary>
    /// Small circles of the tip (W2, 2026-12-03: "with small ones nothing happened"): the player's blade direction turns
    /// around its own mean direction (a slow running average), the hands staying put. The deviation from the mean turns
    /// once per circle whatever the lag of the mean, so one circle counts close to 360°. A wiggle or a sweep in one plane
    /// keeps the deviation on one line (0° or a flip, both not counted).
    /// </summary>
    public sealed class ClashCircle
    {
        /// <summary>Seconds the mean direction takes to follow the blade (running average).</summary>
        public const float MeanTime = 0.4f;

        /// <summary>A deviation under this (sine, ≈ 2°) is hand tremor, no circle.</summary>
        public const float MinCone = 0.035f;

        public const float MaxStep = 60f;

        private Vec3? _mean;
        private Vec3? _lastDeviation;

        /// <summary>Degrees the tip turned around the mean direction since the last frame (signed).</summary>
        public float Step(Vec3 direction, float dt)
        {
            var d = direction.Normalized();
            if (d.Length < 0.5f)
            {
                _lastDeviation = null;
                return 0f;
            }
            if (!_mean.HasValue)
            {
                _mean = d;
                return 0f;
            }
            var k = dt > 0f ? dt / (MeanTime + dt) : 0f;
            var mean = (_mean.Value + ((d - _mean.Value) * k)).Normalized();
            _mean = mean;
            var deviation = d - (mean * Vec3.Dot(d, mean));
            if (deviation.Length < MinCone)
            {
                _lastDeviation = null;
                return 0f;
            }
            var last = _lastDeviation;
            _lastDeviation = deviation;
            if (!last.HasValue)
            {
                return 0f;
            }
            var step = (float)(Math.Atan2(Vec3.Dot(Vec3.Cross(last.Value, deviation), mean), Vec3.Dot(last.Value, deviation)) * 180.0 / Math.PI);
            return Math.Abs(step) > MaxStep ? 0f : step;
        }

        public void Restart()
        {
            _mean = null;
            _lastDeviation = null;
        }
    }

    public enum ClashForearm
    {
        None,

        /// <summary>The enemy's blade was pressed against its own forearm.</summary>
        Pressed,

        /// <summary>The enemy's blade was forced open past the lever angle.</summary>
        Opened,
    }

    /// <summary>
    /// The enemy blade against its forearm (2026-12-03). At the lock it stood 69–79° to the forearm, so the old "90° from
    /// the lock" could only be met by opening it, never by pressing it against the arm. Now: pressed to within the press
    /// angle wins (if it started at least <see cref="MinPress"/> above it), opened by the lever angle wins; only while the
    /// blades touch, so the enemy blade's own settling (36° in 0.4 s without contact, headset lock 2) wins nothing.
    /// </summary>
    public static class ClashForearmRule
    {
        /// <summary>Degrees the blade must have stood above the press angle at the lock for a press to count.</summary>
        public const float MinPress = 15f;

        public static ClashForearm Judge(float atLock, float now, bool touching, float pressAngle, float leverAngle)
        {
            if (!touching || float.IsNaN(atLock) || float.IsNaN(now))
            {
                return ClashForearm.None;
            }
            if (CanPress(atLock, pressAngle) && now <= pressAngle)
            {
                return ClashForearm.Pressed;
            }
            return now - atLock >= leverAngle ? ClashForearm.Opened : ClashForearm.None;
        }

        /// <summary>0..1: from the angle at the lock down to the press angle.</summary>
        public static float PressProgress(float atLock, float now, float pressAngle) =>
            float.IsNaN(now) || float.IsNaN(atLock) || !CanPress(atLock, pressAngle) ? 0f : Clamp01((atLock - now) / (atLock - pressAngle));

        /// <summary>0..1: from the angle at the lock up by the lever angle.</summary>
        public static float OpenProgress(float atLock, float now, float leverAngle) =>
            float.IsNaN(now) || float.IsNaN(atLock) || leverAngle <= 0f ? 0f : Clamp01((now - atLock) / leverAngle);

        private static bool CanPress(float atLock, float pressAngle) => pressAngle > 0f && atLock >= pressAngle + MinPress;

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }
}
