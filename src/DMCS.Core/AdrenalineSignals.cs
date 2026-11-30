using System;

namespace DMCS.Core
{
    /// <summary>When the adrenaline signals run: the feature is on and the adrenaline window or an execution window is open.</summary>
    public static class AdrenalineSignalRule
    {
        public static bool Active(bool featureEnabled, bool adrenalineWindowOpen, bool executionWindowOpen) =>
            featureEnabled && (adrenalineWindowOpen || executionWindowOpen);

        /// <summary>
        /// A hand glows (the game's Hyperfocus hand effect) while the window is open and it holds something; checked every
        /// frame, so a weapon taken during the window glows and a hand that lets go stops (before 2026-11-30 only the hands
        /// holding something when the window opened glowed, until it closed).
        /// </summary>
        public static bool HandGlows(bool active, bool glowOn, bool holds) => active && glowOn && holds;
    }

    public enum VignetteShow
    {
        Hidden,

        /// <summary>Wanted, but its frames are still being drawn: nothing shows yet.</summary>
        Waiting,

        Shown,
    }

    /// <summary>Prepare, then show: the vignette's cap is drawn only with a frame texture and its colour set.</summary>
    public static class VignetteRule
    {
        /// <summary>
        /// Its own fade, on top of the window's: it rises only while the vignette can show (wanted and its frames ready),
        /// so a vignette that waited for its frames, or was switched on during the window, fades in from nothing instead
        /// of appearing at the window's full level; switched off, it fades out.
        /// </summary>
        public const float FadeInSeconds = 0.25f;

        public const float FadeOutSeconds = 0.3f;

        public static VignetteShow Show(bool wanted, bool framesReady) =>
            !wanted ? VignetteShow.Hidden : framesReady ? VignetteShow.Shown : VignetteShow.Waiting;

        /// <summary>
        /// The size slider moved: the cap's mesh is swapped on the same object, so no frame goes without it (before
        /// 2026-11-30 the setter destroyed the cap and a new one came in the next update).
        /// </summary>
        public static bool Rebuild(float builtFor, float size) => Math.Abs(builtFor - size) > 0.001f;
    }

    /// <summary>A level 0..1 that follows on/off with linear fades (seconds; 0 = at once).</summary>
    public sealed class SignalFader
    {
        private readonly float _fadeIn;
        private readonly float _fadeOut;

        public SignalFader(float fadeIn, float fadeOut)
        {
            _fadeIn = fadeIn;
            _fadeOut = fadeOut;
        }

        public float Level { get; private set; }

        public float Update(bool on, float dt)
        {
            if (on)
            {
                Level = _fadeIn <= 0f ? 1f : Math.Min(1f, Level + (dt / _fadeIn));
            }
            else
            {
                Level = _fadeOut <= 0f ? 0f : Math.Max(0f, Level - (dt / _fadeOut));
            }
            return Level;
        }

        public void Reset() => Level = 0f;
    }

    /// <summary>A one-shot flare: 1 at the trigger, easing out to 0 over its duration.</summary>
    public sealed class SignalFlare
    {
        private readonly float _duration;
        private float _start = float.NegativeInfinity;

        public SignalFlare(float duration)
        {
            _duration = duration;
        }

        public void Trigger(float now) => _start = now;

        public void Reset() => _start = float.NegativeInfinity;

        public float Level(float now)
        {
            var t = now - _start;
            if (t < 0f || t >= _duration || _duration <= 0f)
            {
                return 0f;
            }
            var u = 1f - (t / _duration);
            return u * u;
        }
    }

    /// <summary>A "lub-dub" haptic heartbeat: a strong beat, a weaker one <see cref="DubDelay"/> later, then rest.</summary>
    public static class HeartbeatPulse
    {
        public const float DubDelay = 0.28f;
        public const float BeatLength = 0.09f;
        public const float DubLevel = 0.55f;

        public static float At(float seconds, float bpm)
        {
            if (bpm <= 0f)
            {
                return 0f;
            }
            var period = 60f / bpm;
            var t = seconds % period;
            if (t < 0f)
            {
                t += period;
            }
            return Math.Max(Beat(t), DubLevel * Beat(t - DubDelay));
        }

        private static float Beat(float t) => t < 0f || t >= BeatLength ? 0f : (float)Math.Sin(Math.PI * t / BeatLength);
    }
}
