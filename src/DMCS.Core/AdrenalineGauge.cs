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

        public const string RingDistanceName = "Adrenaline Ring Distance";
        public const string RingRadiusName = "Adrenaline Ring Radius";
        public const string RingWidthName = "Adrenaline Ring Line Width";
        public const string RingPalmOffsetName = "Adrenaline Ring Palm Offset";
        public const string RingThumbOffsetName = "Adrenaline Ring Thumb Offset";

        // The ring's place and size (metres). The defaults are the values Nadi set in the headset on 2026-11-28
        // ("so wie ich den ring eingestellt habe sollte es passen": distance 2.0 cm, radius 4.0 cm, line 0.5 cm).

        /// <summary>From the hand bone towards the forearm; negative: towards the fingers.</summary>
        public static readonly SliderSpec RingDistance = new SliderSpec(RingDistanceName, -0.1f, 0.15f, 0.005f, 0.02f);

        public static readonly SliderSpec RingRadius = new SliderSpec(RingRadiusName, 0.02f, 0.08f, 0.005f, 0.04f);

        public static readonly SliderSpec RingWidth = new SliderSpec(RingWidthName, 0.002f, 0.02f, 0.001f, 0.005f);

        /// <summary>Towards the palm (+) or the back of the hand (−).</summary>
        public static readonly SliderSpec RingPalmOffset = new SliderSpec(RingPalmOffsetName, -0.05f, 0.05f, 0.005f, 0f);

        /// <summary>Towards the thumb (+) or the little finger (−).</summary>
        public static readonly SliderSpec RingThumbOffset = new SliderSpec(RingThumbOffsetName, -0.05f, 0.05f, 0.005f, 0f);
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

    /// <summary>The ring's place and size as set in the Mod Menu; the ring is rebuilt when it changes.</summary>
    public readonly struct GaugeRingShape : IEquatable<GaugeRingShape>
    {
        public GaugeRingShape(float distance, float radius, float width, float palmOffset, float thumbOffset)
        {
            Distance = distance;
            Radius = radius;
            Width = width;
            PalmOffset = palmOffset;
            ThumbOffset = thumbOffset;
        }

        public float Distance { get; }
        public float Radius { get; }
        public float Width { get; }
        public float PalmOffset { get; }
        public float ThumbOffset { get; }

        public bool Equals(GaugeRingShape other) =>
            Distance.Equals(other.Distance) && Radius.Equals(other.Radius) && Width.Equals(other.Width)
            && PalmOffset.Equals(other.PalmOffset) && ThumbOffset.Equals(other.ThumbOffset);

        public override bool Equals(object obj) => obj is GaugeRingShape other && Equals(other);

        public override int GetHashCode() => (Distance, Radius, Width, PalmOffset, ThumbOffset).GetHashCode();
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

        /// <summary>
        /// The ring's centre in the hand bone's own space (RagdollHand: PointDir = −right, PalmDir = −forward, ThumbDir =
        /// +up on the right hand and −up on the left): +X is the forearm, −Z the palm.
        /// </summary>
        public static Vec3 RingCentre(float distance, float palmOffset, float thumbOffset, bool rightHand) =>
            new Vec3(distance, rightHand ? thumbOffset : -thumbOffset, -palmOffset);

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

        /// <summary>
        /// The side (0 x, 1 y, 2 z) along which the weapon glow's line runs: the longest side of the box around the edge
        /// colliders in the weapon's own space. -1 for a box under a millimetre (no line).
        /// </summary>
        public static int LongestAxis(float sizeX, float sizeY, float sizeZ)
        {
            var longest = Math.Max(sizeX, Math.Max(sizeY, sizeZ));
            if (longest < 0.001f)
            {
                return -1;
            }
            return sizeX >= longest ? 0 : (sizeY >= longest ? 1 : 2);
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
