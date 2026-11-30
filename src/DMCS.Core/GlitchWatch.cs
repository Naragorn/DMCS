using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DMCS.Core
{
    public enum GlitchKind
    {
        None,

        /// <summary>Appeared brighter (or louder) than its fade-in allows in one frame.</summary>
        PopIn,

        /// <summary>Dropped or vanished faster than its fade-out allows in one frame.</summary>
        SnapOff,

        /// <summary>Shown before it was ready (e.g. the vignette without its frame texture).</summary>
        Unprepared,
    }

    /// <summary>
    /// One thing DMCS shows or plays, frame by frame (rule "State changes without glitches", Nadi 2026-11-28): its level as
    /// read from the scene just before the frame is drawn (alpha or a share of the volume; 0 = not there). It may appear no
    /// faster than its fade-in and drop no faster than its fade-out. A rise while it is visible is not judged: a meter
    /// gain, a flare or a pulse may brighten what is already there.
    /// </summary>
    public sealed class FadeWatch
    {
        /// <summary>Below this level it is not seen.</summary>
        public const float Seen = 0.01f;

        /// <summary>Allowed on top of the fade's own step (frame times jitter).</summary>
        public const float Slack = 0.02f;

        private readonly float _riseSeconds;
        private readonly float _fallSeconds;

        /// <param name="riseSeconds">Its shortest fade-in; 0 = it may appear at any strength.</param>
        /// <param name="fallSeconds">Its shortest fade-out; 0 = it may vanish at once.</param>
        public FadeWatch(float riseSeconds, float fallSeconds)
        {
            _riseSeconds = riseSeconds;
            _fallSeconds = fallSeconds;
        }

        /// <summary>The level of the last frame.</summary>
        public float Last { get; private set; }

        public GlitchKind Step(float level, float dt, bool judged = true)
        {
            var last = Last;
            Last = level;
            if (!judged || dt <= 0f)
            {
                return GlitchKind.None;
            }
            if (last <= Seen && level > Seen && level > Allowed(dt, _riseSeconds))
            {
                return GlitchKind.PopIn;
            }
            return last - level > Allowed(dt, _fallSeconds) ? GlitchKind.SnapOff : GlitchKind.None;
        }

        private static float Allowed(float dt, float seconds) => seconds <= 0f ? float.PositiveInfinity : (dt / seconds) + Slack;
    }

    /// <summary>The shortest fades of each thing the frame watch reads (seconds); anything faster is a glitch.</summary>
    public static class WatchedFades
    {
        /// <summary>The vignette fades in with the window over 0.25 s (AdrenalineSignals.FadeIn).</summary>
        public const float VignetteRise = 0.25f;

        /// <summary>Its flare falls like (1 - t/0.6)², at most 3.3 per second: 0.3 s for the whole height.</summary>
        public const float VignetteFall = 0.3f;

        /// <summary>The heartbeat starts with a beat (any strength); it fades out with the window over 0.6 s.</summary>
        public const float HeartbeatRise = 0f;

        public const float HeartbeatFall = 0.6f;

        /// <summary>Ring and glows: their own fades (0.2 s in, 0.3 s out) times the display's (0.25 s in, 0.6 s out).</summary>
        public const float GaugeRise = 0.2f;

        public const float GaugeFall = 0.2f;

        /// <summary>The clash star bursts to its peak in <see cref="Glint.PeakSeconds"/> and fades out over 0.15 s.</summary>
        public const float GlintRise = Glint.PeakSeconds;

        public const float GlintFall = 0.12f;
    }

    /// <summary>What the frame watch found in one frame, as one log line.</summary>
    public readonly struct GlitchReport
    {
        public GlitchReport(string channel, GlitchKind kind, float from, float to, float dt, string detail = null)
        {
            Channel = channel;
            Kind = kind;
            From = from;
            To = to;
            Dt = dt;
            Detail = detail;
        }

        public string Channel { get; }
        public GlitchKind Kind { get; }
        public float From { get; }
        public float To { get; }
        public float Dt { get; }
        public string Detail { get; }

        public override string ToString()
        {
            var what = Kind == GlitchKind.PopIn ? "pops in" : Kind == GlitchKind.SnapOff ? "snaps off" : "shows before it is ready: " + Detail;
            return "glitch: " + Channel + " " + what + " (" + F(From) + " -> " + F(To) + " in " + F(Dt) + " s)";
        }

        private static string F(float v) => v.ToString("0.000", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Every thing DMCS shows or plays, frame by frame: each frame the game side reports what it sees
    /// (<see cref="See"/>) between <see cref="BeginFrame"/> and <see cref="EndFrame"/>; a thing not reported is gone
    /// (destroyed or switched off) and counts as level 0. Wanted jumps (a feature switched off, a level unloading, an
    /// option that switches or dims a thing) are announced with <see cref="Expect"/>.
    /// </summary>
    public sealed class GlitchWatch
    {
        private sealed class Channel
        {
            public Channel(float rise, float fall)
            {
                Fade = new FadeWatch(rise, fall);
            }

            public FadeWatch Fade { get; }
            public string Name { get; set; }
            public bool SeenThisFrame { get; set; }
            public string Unprepared { get; set; }
        }

        /// <summary>Options whose change may switch, dim or quieten a thing at once (the player moved it in the menu).</summary>
        private static readonly HashSet<string> JumpOptions = new HashSet<string>
        {
            AdrenalineSettings.VignetteName,
            AdrenalineSettings.VignetteIntensityName,
            AdrenalineSettings.HeartbeatName,
            AdrenalineSettings.HeartbeatVolumeName,
            GaugeSettings.BrightnessName,
            GaugeSettings.HeartbeatBuildUpName,
            ClashFightSettings.DuelStarName,
        };

        private readonly Dictionary<int, Channel> _channels = new Dictionary<int, Channel>();
        private readonly List<int> _gone = new List<int>();
        private readonly List<GlitchReport> _found = new List<GlitchReport>();
        private readonly List<int> _order = new List<int>();
        private float _dt;
        private int _quietFrames;

        /// <summary>Things being watched (seen this frame or still fading in the watch's memory).</summary>
        public int Channels => _channels.Count;

        /// <summary>Anything above <see cref="FadeWatch.Seen"/> in the last frame.</summary>
        public bool AnyVisible { get; private set; }

        public static bool MayJump(string optionName) => optionName != null && JumpOptions.Contains(optionName);

        /// <summary>This frame and the next are not judged: a wanted jump.</summary>
        public void Expect() => _quietFrames = 2;

        public void BeginFrame(float dt)
        {
            _dt = dt;
            _found.Clear();
            foreach (var c in _channels.Values)
            {
                c.SeenThisFrame = false;
                c.Unprepared = null;
            }
        }

        /// <param name="key">Stable per thing (e.g. its GameObject's instance id).</param>
        /// <param name="name">For the log.</param>
        /// <param name="level">Alpha or volume share as read from the scene; 0 = not there.</param>
        /// <param name="rise">Its shortest fade-in in seconds (0: may appear at once).</param>
        /// <param name="fall">Its shortest fade-out in seconds (0: may vanish at once).</param>
        public void See(int key, string name, float level, float rise, float fall)
        {
            if (!_channels.TryGetValue(key, out var c))
            {
                c = new Channel(rise, fall);
                _channels[key] = c;
                _order.Add(key);
            }
            c.Name = name;
            c.SeenThisFrame = true;
            Judge(c, level);
        }

        /// <summary>The thing is visible but not ready (call after <see cref="See"/> in the same frame).</summary>
        public void Unprepared(int key, string name, string what)
        {
            if (_channels.TryGetValue(key, out var c))
            {
                c.Unprepared = what;
            }
            if (_quietFrames == 0)
            {
                _found.Add(new GlitchReport(name, GlitchKind.Unprepared, 0f, 0f, _dt, what));
            }
        }

        public IReadOnlyList<GlitchReport> EndFrame()
        {
            _gone.Clear();
            AnyVisible = false;
            foreach (var pair in _channels)
            {
                var c = pair.Value;
                if (!c.SeenThisFrame)
                {
                    Judge(c, 0f);
                    _gone.Add(pair.Key);
                }
                else if (c.Fade.Last > FadeWatch.Seen)
                {
                    AnyVisible = true;
                }
            }
            foreach (var key in _gone)
            {
                _channels.Remove(key);
                _order.Remove(key);
            }
            if (_quietFrames > 0)
            {
                _quietFrames--;
            }
            return _found;
        }

        /// <summary>The levels of the last frame, in the order things first appeared: "vignette 0.500, heartbeat 0.250".</summary>
        public string Describe()
        {
            var sb = new StringBuilder();
            foreach (var key in _order)
            {
                var c = _channels[key];
                if (sb.Length > 0)
                {
                    sb.Append(", ");
                }
                sb.Append(c.Name).Append(' ').Append(c.Fade.Last.ToString("0.000", CultureInfo.InvariantCulture));
                if (c.Unprepared != null)
                {
                    sb.Append(" UNPREPARED");
                }
            }
            return sb.ToString();
        }

        private void Judge(Channel c, float level)
        {
            var from = c.Fade.Last;
            var kind = c.Fade.Step(level, _dt, _quietFrames == 0);
            if (kind != GlitchKind.None)
            {
                _found.Add(new GlitchReport(c.Name, kind, from, level, _dt));
            }
        }
    }
}
