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

        /// <summary>Nadi 2026-12-01: Right (was Weapon Hand).</summary>
        public const string DefaultRing = RingRight;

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

    public readonly struct HeartbeatMix
    {
        public HeartbeatMix(float volume, float pitch, bool wanted)
        {
            Volume = volume;
            Pitch = pitch;
            Wanted = wanted;
        }

        /// <summary>Share of the Adrenaline Heartbeat Volume, 0–1.</summary>
        public float Volume { get; }

        public float Pitch { get; }

        /// <summary>It should be playing (it may still be fading out when not).</summary>
        public bool Wanted { get; }
    }

    /// <summary>
    /// Whether the meter's display (wrist ring, glows) shows, and with which look: it fades in when the meter starts to
    /// fill and fades out when it empties (the critical, an unused window, the player's death), keeping the last look while
    /// it fades: the full, pulsing ring does not turn pale and empty in the frame the meter is spent (before 2026-11-30 it
    /// vanished in that frame). A fade-out always runs to its end, even when the meter fills again meanwhile; then the new
    /// look fades in (headset 2026-12-07: the critical's later contacts gave points 0.01-0.05 s after it, the display took
    /// that look at once, and the full weapon glow dropped to nothing in one frame, 33 times in 40 minutes).
    /// While shown, the look follows the meter no faster than the display fades: up over <see cref="FadeInSeconds"/>,
    /// down over <see cref="FadeOutSeconds"/> for the whole height (a charge stagger and its hits once added 40 points in
    /// one frame and the glow jumped from nothing).
    /// </summary>
    public sealed class GaugeDisplay
    {
        public const float FadeInSeconds = 0.25f;
        public const float FadeOutSeconds = 0.6f;

        private readonly SignalFader _fader = new SignalFader(FadeInSeconds, FadeOutSeconds);

        public float Level => _fader.Level;

        public bool Visible => Level > 0f;

        /// <summary>Fading out with its last look; new gains wait until it is gone.</summary>
        public bool Leaving { get; private set; }

        /// <summary>The meter as shown: the eased live value while it shows, the last one while it fades out.</summary>
        public float Fraction { get; private set; }

        public bool Ready { get; private set; }

        /// <summary>Seconds since the shown look became full (the pulse starts there); 0 while it is not full.</summary>
        public float ReadySeconds { get; private set; }

        public void Update(bool show, float fraction, bool ready, float dt)
        {
            var wasReady = Ready;
            var wasVisible = Visible;
            // Spent: the meter was full and is not now. Gains of the same hit may already be in, so it need not be empty.
            if (wasVisible && (!show || (wasReady && !ready)))
            {
                Leaving = true;
            }
            var shows = show && !Leaving;
            if (shows)
            {
                Fraction = wasVisible ? Follow(Fraction, fraction, dt) : fraction;
                Ready = ready;
            }
            ReadySeconds = Ready && wasReady ? ReadySeconds + Math.Max(0f, dt) : 0f;
            _fader.Update(shows, dt);
            if (!Visible)
            {
                Leaving = false;
            }
        }

        private static float Follow(float shown, float target, float dt)
        {
            var step = Math.Max(0f, dt);
            return target >= shown
                ? Math.Min(target, shown + (step / FadeInSeconds))
                : Math.Max(target, shown - (step / FadeOutSeconds));
        }

        /// <summary>Feature off, level unload: gone at once.</summary>
        public void Reset()
        {
            _fader.Reset();
            Leaving = false;
            Fraction = 0f;
            Ready = false;
            ReadySeconds = 0f;
        }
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

        /// <summary>
        /// Brightness factor: 1 while filling; when full it pulses between 1 and <see cref="PulseLow"/>, starting at 1
        /// <paramref name="seconds"/> after the meter became full (it started at the clock's phase before 2026-11-30 and
        /// jumped in the frame the meter filled).
        /// </summary>
        public static float Pulse(bool ready, float seconds)
        {
            if (!ready)
            {
                return 1f;
            }
            var c = (float)Math.Cos(Math.PI * PulseHz * seconds);
            return PulseLow + ((1f - PulseLow) * c * c);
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

        /// <summary>Ring and glows fade in and out on their own when they come or go (a weapon taken or dropped, the ring moving to the other hand).</summary>
        public const float ElementFadeIn = 0.2f;

        public const float ElementFadeOut = 0.3f;

        public static float HeartbeatVolume(float fraction, bool buildUp) =>
            buildUp ? HeartbeatBuildMax * BuildShare(fraction) : 0f;

        /// <summary>The build-up falls no faster than the window's own fade-out (0.6 s for the whole height).</summary>
        public const float BuildFallSeconds = 0.6f;

        /// <summary>
        /// The heartbeat's volume share (of Adrenaline Heartbeat Volume) and pitch: the build-up from half full on
        /// (<paramref name="build"/>, eased with <see cref="EaseBuild"/>), and the window's own level (its fader) while a
        /// window is open or fading out, whichever is louder. The build-up counts while the window opens too (the meter is
        /// full then), so the volume never dips there: before 2026-11-30 it fell from 0.48 to the fader's first step (0.04)
        /// and climbed back over 0.25 s.
        /// </summary>
        public static HeartbeatMix Heartbeat(bool windowOpen, float level, float fraction, float build)
        {
            var pitch = windowOpen || level >= build ? 1f : HeartbeatPitch(fraction);
            return new HeartbeatMix(Math.Max(level, build), pitch, windowOpen || build > 0f);
        }

        /// <summary>
        /// The build-up's share as heard: it rises with the meter at once (a gain), and falls no faster than
        /// <see cref="BuildFallSeconds"/> allows. Harness 2026-11-30: a meter spent 0.1 s into the window dropped it from
        /// 0.60 to 0.12, damage that lowered the meter from 0.12 to 0.06, each in one frame.
        /// </summary>
        public static float EaseBuild(float shown, float target, float dt)
        {
            if (target >= shown)
            {
                return target;
            }
            return Math.Max(target, shown - (Math.Max(0f, dt) / BuildFallSeconds));
        }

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
