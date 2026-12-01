using System.Collections.Generic;

namespace DMCS.Core
{
    /// <summary>
    /// Debug aid (Nadi 2026-12-01: a "kling/katsching" plays when a standing enemy's throat is cut with a blade and he dies
    /// at once; which clip it is could not be found in the game's data). After a kill by the player, for a short window,
    /// every sound that starts is logged once. This decides what is reported; the game side only feeds it.
    /// </summary>
    public sealed class SoundSniff
    {
        /// <summary>Seconds after the kill in which new sounds are logged (a stinger or a late effect still falls in).</summary>
        public const float Window = 0.8f;

        /// <summary>A source already playing at the kill counts when it started at most this long before (the hit's own sounds).</summary>
        public const float StartedBefore = 0.25f;

        private readonly HashSet<long> _seen = new HashSet<long>();
        private float _until = float.NegativeInfinity;

        public bool Open(float now) => now <= _until;

        /// <summary>A kill: a new window from now; what was reported for the last one may be reported again.</summary>
        public void Start(float now)
        {
            _until = now + Window;
            _seen.Clear();
        }

        /// <summary>
        /// Whether a playing source is reported now: inside the window, started recently (its playback time at most
        /// <see cref="StartedBefore"/> plus the time since the kill), and not reported yet for this clip on this source.
        /// </summary>
        public bool Report(float now, int sourceId, int clipId, float playbackTime)
        {
            if (!Open(now))
            {
                return false;
            }
            var sinceKill = Window - (_until - now);
            if (playbackTime > StartedBefore + sinceKill)
            {
                return false;
            }
            return _seen.Add(((long)sourceId << 32) ^ (uint)clipId);
        }
    }
}
