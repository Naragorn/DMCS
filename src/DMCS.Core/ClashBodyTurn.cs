using System;
using System.Globalization;

namespace DMCS.Core
{
    /// <summary>
    /// Clash Enemy Two Hands, since 2026-12-07 (Nadi: "ja bau das"): the enemy's upper body turns towards its sword by
    /// itself, smoothly and no faster than a set rate, as far as its free hand's shoulder needs to come within arm's reach
    /// of the handle; the game's limb IK then places both hands. It replaces the game's full-body IK, whose solution flipped
    /// between two answers from one frame to the next (the chest 27-34° in one frame in the headset, 14-29° in the harness;
    /// docs/IMPLEMENTATION.md, "Clash: the enemy's body jumped during the two-handed grip").
    /// </summary>
    public static class ClashBodyTurn
    {
        /// <summary>A chest that moves more than this in one frame (degrees) is a jolt (Debug Logging, harness check).</summary>
        public const float JoltDegrees = 10f;

        /// <summary>
        /// The turn (degrees about <paramref name="up"/> through <paramref name="pivot"/>, Unity's sign: the result of
        /// Quaternion.AngleAxis(turn, up)) that brings the shoulder within <paramref name="reach"/> of the target with the
        /// smallest turn; 0 when it is within reach already; the turn that brings it closest when no turn reaches; never past
        /// <paramref name="maxDegrees"/> either way.
        /// </summary>
        public static float Needed(Vec3 pivot, Vec3 up, Vec3 shoulder, Vec3 target, float reach, float maxDegrees)
        {
            var u = up.Normalized();
            var s = shoulder - pivot;
            var t = target - pivot;
            var sv = Vec3.Dot(s, u);
            var tv = Vec3.Dot(t, u);
            var sh = s - (u * sv);
            var th = t - (u * tv);
            var a = sh.Length;
            var b = th.Length;
            if (a < 1e-4f || b < 1e-4f || maxDegrees <= 0f)
            {
                return 0f;
            }
            var phi = SignedDegrees(sh, th, u);
            // The shoulder's horizontal distance to the target at turn θ: a² + b² − 2ab·cos(φ − θ); it may be at most
            // reach² − (height apart)².
            var room = (reach * reach) - ((sv - tv) * (sv - tv));
            var need = ((a * a) + (b * b) - room) / (2f * a * b);
            float turn;
            if (need > 1f)
            {
                turn = phi;
            }
            else if (Math.Cos(phi * Math.PI / 180.0) >= need)
            {
                turn = 0f;
            }
            else
            {
                var window = (float)(Math.Acos(Math.Max(-1f, need)) * 180.0 / Math.PI);
                turn = phi - (Math.Sign(phi) * window);
            }
            return Clamp(turn, -maxDegrees, maxDegrees);
        }

        /// <summary>
        /// The turn first (<see cref="Needed"/> about up), and where it falls short a lean towards the handle: about the
        /// horizontal axis across the way from the pivot to the target, by the smallest angle that brings the turned shoulder
        /// within reach (or as close as it gets), never away from the handle and never past <paramref name="maxLean"/>.
        /// Rotating with the turn first and the lean after (both about the pivot) gives the shoulder this goal places.
        /// </summary>
        public static (float Yaw, float Lean, Vec3 LeanAxis) NeededTurnAndLean(Vec3 pivot, Vec3 up, Vec3 shoulder, Vec3 target, float reach, float maxYaw, float maxLean)
        {
            var u = up.Normalized();
            var yaw = Needed(pivot, u, shoulder, target, reach, maxYaw);
            var toTarget = target - pivot;
            var across = Vec3.Cross(u, toTarget - (u * Vec3.Dot(toTarget, u)));
            if (across.Length < 1e-4f || maxLean <= 0f)
            {
                return (yaw, 0f, across.Normalized());
            }
            var axis = across.Normalized();
            var turned = pivot + Rotate(shoulder - pivot, u, yaw);
            var lean = Needed(pivot, axis, turned, target, reach, maxLean);
            return (yaw, Clamp(lean, 0f, maxLean), axis);
        }

        /// <summary>v turned about the axis by degrees, as Unity's Quaternion.AngleAxis(degrees, axis) * v.</summary>
        public static Vec3 Rotate(Vec3 v, Vec3 axis, float degrees)
        {
            var k = axis.Normalized();
            var r = degrees * Math.PI / 180.0;
            var c = (float)Math.Cos(r);
            var s = (float)Math.Sin(r);
            return (v * c) + (Vec3.Cross(k, v) * s) + (k * (Vec3.Dot(k, v) * (1f - c)));
        }

        /// <summary>
        /// The turn shown this frame: towards needed × weight, no faster than <paramref name="degreesPerSecond"/>, and never
        /// past maxDegrees × weight, so it is back at 0 when the grip's (eased) weight is.
        /// </summary>
        public static float Follow(float shown, float needed, float weight, float degreesPerSecond, float dt, float maxDegrees)
        {
            var w = Clamp(weight, 0f, 1f);
            var goal = needed * w;
            var step = Math.Max(0f, degreesPerSecond * dt);
            var next = Math.Abs(goal - shown) <= step ? goal : shown + (Math.Sign(goal - shown) * step);
            var cap = Math.Max(0f, maxDegrees) * w;
            return Clamp(next, -cap, cap);
        }

        /// <summary>
        /// The largest share (0..1) of a turn that <paramref name="ok"/> still accepts: 1 when the whole turn is fine, else found by
        /// halving between 0 (taken as fine: no turn changes nothing) and 1. Used to keep the sword hand's shoulder within
        /// reach of the hand's place: headset 2026-12-09, the full turn and lean dragged the sword hand 0.20-0.30 m off its
        /// swing in 2 of 4 locks, and the sword with it.
        /// </summary>
        public static float LargestShare(Func<float, bool> ok, int steps = 6)
        {
            if (ok(1f))
            {
                return 1f;
            }
            var low = 0f;
            var high = 1f;
            for (var i = 0; i < steps; i++)
            {
                var mid = (low + high) * 0.5f;
                if (ok(mid))
                {
                    low = mid;
                }
                else
                {
                    high = mid;
                }
            }
            return low;
        }

        /// <summary>Each spine bone's share of the turn, lowest first (Spine, Chest, UpperChest): a twist spread up the back.</summary>
        public static float[] Shares(int bones)
        {
            switch (bones)
            {
                case 0:
                    return new float[0];
                case 1:
                    return new[] { 1f };
                case 2:
                    return new[] { 0.5f, 0.5f };
                default:
                    var shares = new float[bones];
                    shares[0] = 0.3f;
                    shares[bones - 1] = 0.3f;
                    var middle = 0.4f / (bones - 2);
                    for (var i = 1; i < bones - 1; i++)
                    {
                        shares[i] = middle;
                    }
                    return shares;
            }
        }

        public static bool IsJolt(float chestStepDegrees) => chestStepDegrees > JoltDegrees;

        private static float SignedDegrees(Vec3 from, Vec3 to, Vec3 axis)
        {
            var sin = Vec3.Dot(Vec3.Cross(from, to), axis);
            var cos = Vec3.Dot(from, to);
            return (float)(Math.Atan2(sin, cos) * 180.0 / Math.PI);
        }

        private static float Clamp(float v, float min, float max) => v < min ? min : (v > max ? max : v);
    }

    /// <summary>
    /// The body turn's limits. Not in the menu: the defaults are the design; DMCS_GRIP_TURN ("max=30;lean=10;rate=90;reach=0.9",
    /// max=0 for the arm alone) overrides them for harness probes.
    /// </summary>
    public sealed class ClashBodyTurnSettings
    {
        /// <summary>How far the upper body may turn (degrees). A guess, to be measured: the full-body solver turned it 36-69°.</summary>
        public const float DefaultMaxDegrees = 50f;

        /// <summary>How fast it may turn: 120°/s is 1.3° a frame at 90 Hz.</summary>
        public const float DefaultDegreesPerSecond = 120f;

        /// <summary>The share of the arm's length the shoulder is brought within, so the elbow stays a little bent.</summary>
        public const float DefaultReachShare = 0.95f;

        /// <summary>How far the upper body may lean towards the handle where the turn falls short (degrees). A guess, to be measured.</summary>
        public const float DefaultMaxLeanDegrees = 20f;

        public float MaxDegrees { get; private set; } = DefaultMaxDegrees;

        public float MaxLeanDegrees { get; private set; } = DefaultMaxLeanDegrees;

        public float DegreesPerSecond { get; private set; } = DefaultDegreesPerSecond;

        public float ReachShare { get; private set; } = DefaultReachShare;

        /// <summary>Unknown keys and values that are no numbers are left out; the rest is clamped to a sane range.</summary>
        public static ClashBodyTurnSettings Parse(string probe)
        {
            var settings = new ClashBodyTurnSettings();
            if (string.IsNullOrWhiteSpace(probe))
            {
                return settings;
            }
            foreach (var part in probe.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var pair = part.Split('=');
                if (pair.Length != 2 || !float.TryParse(pair[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                {
                    continue;
                }
                switch (pair[0].Trim().ToLowerInvariant())
                {
                    case "max":
                        settings.MaxDegrees = Clamp(value, 0f, 90f);
                        break;
                    case "lean":
                        settings.MaxLeanDegrees = Clamp(value, 0f, 45f);
                        break;
                    case "rate":
                        settings.DegreesPerSecond = Clamp(value, 10f, 720f);
                        break;
                    case "reach":
                        settings.ReachShare = Clamp(value, 0.5f, 1f);
                        break;
                }
            }
            return settings;
        }

        public override string ToString()
        {
            var ci = CultureInfo.InvariantCulture;
            return "max=" + MaxDegrees.ToString("0.##", ci) + ";lean=" + MaxLeanDegrees.ToString("0.##", ci) + ";rate=" + DegreesPerSecond.ToString("0.##", ci) + ";reach=" + ReachShare.ToString("0.##", ci);
        }

        private static float Clamp(float v, float min, float max) => v < min ? min : (v > max ? max : v);
    }
}
