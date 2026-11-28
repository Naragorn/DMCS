using System;
using System.Collections.Generic;

namespace DMCS.Core
{
    public static class GaugeSettings
    {
        public const string RingName = "Adrenaline Wrist Ring";
        public const string HandGlowName = "Adrenaline Hand Glow Builds Up";
        public const string WeaponGlowName = "Adrenaline Weapon Glow Builds Up";
        public const string HeartbeatBuildUpName = "Adrenaline Heartbeat Builds Up";
        public const string BrightnessName = "Adrenaline Display Brightness";

        public const string RingOff = "Off";
        public const string RingWeaponHand = "Weapon Hand";
        public const string RingLeft = "Left";
        public const string RingRight = "Right";
        public const string RingBoth = "Both";

        public static readonly string[] RingChoices = { RingOff, RingWeaponHand, RingLeft, RingRight, RingBoth };

        public const string DefaultRing = RingWeaponHand;

        /// <summary>Off by default: it sits where the ring is and where the weapon glow starts.</summary>
        public const bool DefaultHandGlow = false;
        public const bool DefaultWeaponGlow = true;
        public const bool DefaultHeartbeatBuildUp = true;

        public static readonly SliderSpec Brightness = new SliderSpec(BrightnessName, 0.1f, 1f, 0.05f, 0.6f);
    }

    public readonly struct GaugeHands
    {
        public GaugeHands(bool left, bool right)
        {
            Left = left;
            Right = right;
        }

        public bool Left { get; }
        public bool Right { get; }
    }

    public readonly struct GaugeColour
    {
        public GaugeColour(float r, float g, float b)
        {
            R = r;
            G = g;
            B = b;
        }

        public float R { get; }
        public float G { get; }
        public float B { get; }
    }

    /// <summary>
    /// How the meter shows while it fills (Nadi, 2026-11-28: a circle at the hand, the sword glowing more and more).
    /// All sizes and curves here are first guesses, not tuned in the headset yet.
    /// </summary>
    public static class GaugeRule
    {
        /// <summary>When full, ring and glows pulse between this and 1.</summary>
        public const float PulseLow = 0.55f;
        public const float PulseHz = 1.5f;

        /// <summary>The heartbeat is heard from half full on, at most this share of its volume before the meter is full.</summary>
        public const float HeartbeatStart = 0.5f;
        public const float HeartbeatBuildMax = 0.6f;

        /// <summary>The looped heartbeat's pitch at half full; 1 when full (pitch also sets the tempo).</summary>
        public const float HeartbeatSlowPitch = 0.75f;

        public static float Fraction(float value, float max, bool ready)
        {
            if (ready)
            {
                return 1f;
            }
            return max <= 0f ? 0f : Clamp01(value / max);
        }

        /// <summary>Points of the filled arc: its start plus one per started segment; 0 when empty.</summary>
        public static int RingPoints(float fraction, int segments)
        {
            var f = Clamp01(fraction);
            if (f <= 0f || segments <= 0)
            {
                return 0;
            }
            return Math.Max(2, (int)Math.Ceiling((f * segments) - 1e-4f) + 1);
        }

        /// <summary>Angle (degrees) of an arc point; the last one is cut at the fraction.</summary>
        public static float RingAngle(int index, float fraction, int segments) =>
            Math.Min(index * 360f / segments, Clamp01(fraction) * 360f);

        public static float Pulse(bool ready, float seconds)
        {
            if (!ready)
            {
                return 1f;
            }
            var s = (float)Math.Sin(Math.PI * PulseHz * seconds);
            return PulseLow + ((1f - PulseLow) * s * s);
        }

        /// <summary>Glow strength: quadratic, so the last third is clearly brighter than the first.</summary>
        public static float GlowLevel(float fraction)
        {
            var f = Clamp01(fraction);
            return f * f;
        }

        public static GaugeColour Colour(float fraction)
        {
            var f = Clamp01(fraction);
            return new GaugeColour(1f, Lerp(0.9f, 0.12f, f), Lerp(0.7f, 0.05f, f));
        }

        public static float HeartbeatVolume(float fraction, bool buildUp) =>
            buildUp ? HeartbeatBuildMax * BuildShare(fraction) : 0f;

        public static float HeartbeatPitch(float fraction) => Lerp(HeartbeatSlowPitch, 1f, BuildShare(fraction));

        private static float BuildShare(float fraction) => Clamp01((Clamp01(fraction) - HeartbeatStart) / (1f - HeartbeatStart));

        /// <summary>Weapon Hand: the hands that hold something, the right one when none does.</summary>
        public static GaugeHands RingHands(string choice, bool leftHolds, bool rightHolds)
        {
            switch (choice)
            {
                case GaugeSettings.RingOff: return new GaugeHands(false, false);
                case GaugeSettings.RingLeft: return new GaugeHands(true, false);
                case GaugeSettings.RingRight: return new GaugeHands(false, true);
                case GaugeSettings.RingBoth: return new GaugeHands(true, true);
                default: return leftHolds || rightHolds ? new GaugeHands(leftHolds, rightHolds) : new GaugeHands(false, true);
            }
        }

        /// <summary>From where to where the blade runs along the weapon's axis: the extent of its edge colliders' corners.</summary>
        public static bool TryExtent(IEnumerable<float> projections, out float from, out float to)
        {
            from = float.PositiveInfinity;
            to = float.NegativeInfinity;
            foreach (var p in projections)
            {
                from = Math.Min(from, p);
                to = Math.Max(to, p);
            }
            return to - from > 1e-3f;
        }

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);

        private static float Lerp(float a, float b, float t) => (a * (1f - t)) + (b * t);
    }
}
