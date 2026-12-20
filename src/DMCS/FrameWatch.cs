using System;
using DMCS.Core;
using ThunderRoad;
using UnityEngine;

namespace DMCS
{
    /// <summary>
    /// The frame-by-frame check of the rule "State changes without glitches" (Nadi 2026-11-28), on while Debug Logging is
    /// on: just before each frame is drawn (Application.onBeforeRender, after every Update and LateUpdate, and after the
    /// objects destroyed this frame are gone) it reads what DMCS shows and plays from the scene itself (renderers' alpha,
    /// active objects, the vignette's texture, the heartbeat's volume) and logs every pop-in, snap-off and thing shown before
    /// it was ready as "glitch: ...". With the environment variable DMCS_FRAME_TRACE=1 it also logs one "frame:" line per
    /// frame while anything is visible (for harness runs; too much for a normal session).
    /// Wanted jumps are announced: <see cref="Expect"/> (feature off, level unload) and options that switch or dim a thing
    /// (<see cref="GlitchWatch.MayJump"/>, through the game's ModOption.ValueChanged).
    /// </summary>
    internal static class FrameWatch
    {
        private const string Channel = "Frame";
        private const int MaxLinesPerSecond = 20;

        private static readonly GlitchWatch Watch = new GlitchWatch();
        private static readonly bool Trace = Environment.GetEnvironmentVariable("DMCS_FRAME_TRACE") == "1";
        private static bool _hooked;
        private static bool _optionsHooked;
        private static bool _wasWatching;

        /// <summary>Unscaled delta time of every update since the last sample.</summary>
        private static float _elapsed;
        private static float _second;
        private static int _lines;
        private static int _dropped;
        private static bool _errorLogged;

        public static void Start(ModManager.ModData mod)
        {
            if (_hooked)
            {
                return;
            }
            Application.onBeforeRender += OnBeforeRender;
            _hooked = true;
            // The options live as long as the mod: hooked once.
            if (!_optionsHooked && mod?.modOptions != null)
            {
                foreach (var option in mod.modOptions)
                {
                    if (GlitchWatch.MayJump(option.name))
                    {
                        option.ValueChanged += _ => Watch.Expect();
                    }
                }
                _optionsHooked = true;
            }
            if (Trace)
            {
                Dmcs.Log.Info("frame trace on (DMCS_FRAME_TRACE=1): one line per frame while anything is visible, with Debug Logging on");
            }
        }

        public static void Stop()
        {
            if (!_hooked)
            {
                return;
            }
            Application.onBeforeRender -= OnBeforeRender;
            _hooked = false;
        }

        /// <summary>Each update (DmcsScript.ScriptUpdate, first): the game time the next sample covers.</summary>
        public static void Tick()
        {
            if (Dmcs.Log.DebugEnabled)
            {
                _elapsed += Time.unscaledDeltaTime;
            }
        }

        /// <summary>A wanted jump (feature off, level unload): this frame and the next are not judged.</summary>
        public static void Expect() => Watch.Expect();

        private static void OnBeforeRender()
        {
            if (!Dmcs.Log.DebugEnabled)
            {
                _wasWatching = false;
                _elapsed = 0f;
                return;
            }
            try
            {
                if (!_wasWatching)
                {
                    // Switched on just now: what is already there did not pop in.
                    Watch.Expect();
                    _wasWatching = true;
                }
                // The game time the fades advanced since the last sample: every update's delta time since then (Tick).
                // A frame's own delta time undercounts when a frame was updated but not drawn; the real clock between
                // samples jitters against the updates (harness 2026-11-30: both gave false snap-offs).
                var dt = _elapsed;
                _elapsed = 0f;
                SurrenderPoses.Observe();
                Watch.BeginFrame(dt);
                AdrenalineSignals.Observe(Watch);
                AdrenalineGauge.Observe(Watch);
                ClashOfMight.Observe(Watch);
                var found = Watch.EndFrame();
                for (var i = 0; i < found.Count; i++)
                {
                    Write(found[i].ToString());
                }
                if (Trace && Watch.AnyVisible)
                {
                    Dmcs.Log.Debug(Channel, "frame: t " + Time.unscaledTime.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)
                        + ", time " + Time.timeScale.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " | " + Watch.Describe());
                }
            }
            catch (Exception ex)
            {
                if (!_errorLogged)
                {
                    _errorLogged = true;
                    Dmcs.Log.Info("Frame watch error: " + ex);
                }
            }
        }

        /// <summary>At most <see cref="MaxLinesPerSecond"/> lines a second; the rest is counted.</summary>
        private static void Write(string line)
        {
            var now = Time.unscaledTime;
            if (now - _second >= 1f)
            {
                if (_dropped > 0)
                {
                    Dmcs.Log.Debug(Channel, "glitch: " + _dropped + " more in the last second");
                }
                _second = now;
                _lines = 0;
                _dropped = 0;
            }
            if (_lines >= MaxLinesPerSecond)
            {
                _dropped++;
                return;
            }
            _lines++;
            Dmcs.Log.Debug(Channel, line);
        }
    }
}
