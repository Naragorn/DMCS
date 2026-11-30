using System;

namespace DMCS.Core
{
    public enum SlowMotionStart
    {
        /// <summary>No slow-motion runs: start ours.</summary>
        Begin,

        /// <summary>Ours runs: keep it going longer.</summary>
        Extend,

        /// <summary>Another one runs (the player's Focus, the game's death slow-motion): leave it alone.</summary>
        Busy,
    }

    public enum SlowMotionEnd
    {
        /// <summary>Ease ours back to normal time.</summary>
        End,

        /// <summary>The game is paused (time scale 0): try again after the pause.</summary>
        Wait,

        /// <summary>Another slow-motion took over: let go of ours without touching the time.</summary>
        LeaveToOther,
    }

    /// <summary>
    /// Who owns the game's single slow-motion (TimeManager) when DMCS starts and ends its own (the critical, the clash).
    /// Read in TimeManager (game 1.3.2): SetSlowMotion starts a coroutine that sets the state at once (Starting, or
    /// Stopping when ending); a pause sets Time.timeScale to 0 and puts the old scale back afterwards; a level load calls
    /// StopSlowMotion; the player's death starts the game's own death slow-motion.
    /// </summary>
    public static class SlowMotionRules
    {
        /// <summary>
        /// A second critical inside the first one's slow-motion extends it. Before 2026-11-30 it ended the first (state
        /// Stopping) and then refused its own because a slow-motion was running: time eased back to normal at the second
        /// fatality (state-change audit 2026-11-28, finding 2).
        /// </summary>
        public static SlowMotionStart Start(bool ours, bool gameIdle) =>
            ours ? SlowMotionStart.Extend : gameIdle ? SlowMotionStart.Begin : SlowMotionStart.Busy;

        public static float ExtendedEnd(float endsAt, float now, float duration) => Math.Max(endsAt, now + duration);

        /// <summary>
        /// Paused, the time scale is 0 and ours looked like someone else's: it was let go and ran on after the pause until
        /// something else ended it (finding 3). Now it waits for the pause to end.
        /// </summary>
        public static SlowMotionEnd End(bool paused, bool playerGone, bool stillOurs)
        {
            if (playerGone)
            {
                return SlowMotionEnd.LeaveToOther;
            }
            if (paused)
            {
                return SlowMotionEnd.Wait;
            }
            return stillOurs ? SlowMotionEnd.End : SlowMotionEnd.LeaveToOther;
        }

        /// <summary>
        /// The running slow-motion is still ours: while the game eases the scale down (state Starting) it is not at our
        /// value yet; once running, only at our scale.
        /// </summary>
        public static bool StillOurs(bool starting, float timeScale, float ourScale) =>
            starting || Math.Abs(timeScale - ourScale) <= 0.01f;
    }
}
