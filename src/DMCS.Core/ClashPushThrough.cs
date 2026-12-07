using System;

namespace DMCS.Core
{
    /// <summary>
    /// Push through in a blade lock (Nadi 2026-12-07: "hab einfach durchgedrückt einmal bis in seinem Körper rein. Dann hätte
    /// ich eigentlich erwartet zu gewinnen"; build: "ja bau beides"). Pushing the blade well past his, towards his body, or
    /// onto his hand or body wins: he lets go. Replaces pressing his blade to his forearm, which never fired (closest 29° of
    /// the 25° needed in that day's log).
    /// Armed only once the bind has settled with the player's blade on its own side: the swing that locked the blades
    /// carries the blade past his on its own (headset 2026-12-03: 14-48 cm within 0.3 s; 2026-12-07 lock 2: 31 cm at
    /// 0.11 s). The caller fixes the plane of his blade when it arms and measures the depth from there, so it counts the
    /// same whether his blade gave way or the weapons passed through each other.
    /// </summary>
    public sealed class ClashPushThrough
    {
        /// <summary>Seconds into the lock before a push can count.</summary>
        public const float SettleSeconds = 0.5f;

        public bool Armed { get; private set; }

        /// <summary>True in the frame it arms: after the settle, with the blade not behind his (ClashFront.BehindBy).</summary>
        public bool TryArm(float elapsed, float? side)
        {
            if (Armed || elapsed < SettleSeconds || !side.HasValue || side.Value < -ClashFront.BehindBy)
            {
                return false;
            }
            Armed = true;
            return true;
        }

        /// <param name="armed">The bind has settled (<see cref="TryArm"/>).</param>
        /// <param name="depth">Metres the player's blade is past the plane his blade stood in when it armed (towards his body).</param>
        /// <param name="distance">Clash Push Through (m); 0: off.</param>
        public static bool Through(bool armed, float depth, float distance) => armed && distance > 0f && depth >= distance;

        /// <summary>The locked weapon reached his hand, arm or body.</summary>
        public static bool IntoBody(bool armed, float distance) => armed && distance > 0f;

        public void Reset() => Armed = false;
    }

    /// <summary>
    /// Wound out to the end (Nadi 2026-12-07: "beim letzten try gings sie zu früh schon weg, hätte sie gerne wirklich zuende
    /// raus gedreht"). Before, his sword flew in the frame the sweep crossed its target, mid-sweep, and stayed rigid while
    /// the player wound (that day's lock 8: 86° at 1.91 s, 108° at 2.02 s, 157° at 2.10 s, gone). Now, once the target is
    /// reached, his sword leaves his hand but rides on the player's blade until the sweep stops, the blades part, or
    /// <see cref="MaxSeconds"/> has passed; then it flies along the sweep. (His wrist giving way before the target, a turn of
    /// his hand by IK, is not built: the hand would snap back when the sword leaves it.)
    /// </summary>
    public sealed class ClashWindOut
    {
        /// <summary>Degrees per second below which the sweep counts as stopped.</summary>
        public const float StopRate = 45f;

        /// <summary>Seconds the sweep must stay below <see cref="StopRate"/>.</summary>
        public const float StopFor = 0.1f;

        /// <summary>The sword goes at the latest this long after the target was reached.</summary>
        public const float MaxSeconds = 1f;

        /// <summary>Seconds the blades may part before the sword goes (the player's blade left his).</summary>
        public const float PartedFor = 0.1f;

        private float _elapsed;
        private float _slow;
        private float _parted;

        public bool Active { get; private set; }

        /// <summary>Why the sword left (after <see cref="Tick"/> returned true).</summary>
        public ClashWindOutEnd Ended { get; private set; }

        /// <summary>Degrees wound since the target was reached.</summary>
        public float Extra { get; private set; }

        public float Elapsed => _elapsed;

        public void Start()
        {
            Active = true;
            Ended = ClashWindOutEnd.None;
            _elapsed = 0f;
            _slow = 0f;
            _parted = 0f;
            Extra = 0f;
        }

        /// <summary>Ended from outside (feature off, level unload, someone took the sword).</summary>
        public void Stop() => Active = false;

        /// <param name="dt">Real seconds of this frame.</param>
        /// <param name="step">Degrees the player wound this frame (either way).</param>
        /// <param name="touching">The blades touch (or the sword rides on the player's blade).</param>
        /// <returns>True: his sword leaves his hand now.</returns>
        public bool Tick(float dt, float step, bool touching)
        {
            if (!Active || dt <= 0f)
            {
                return false;
            }
            _elapsed += dt;
            Extra += Math.Abs(step);
            _slow = Math.Abs(step) / dt < StopRate ? _slow + dt : 0f;
            _parted = touching ? 0f : _parted + dt;
            Ended = _slow >= StopFor - 1e-4f ? ClashWindOutEnd.SweepStopped
                : _parted >= PartedFor - 1e-4f ? ClashWindOutEnd.Parted
                : _elapsed >= MaxSeconds - 1e-4f ? ClashWindOutEnd.TimeUp
                : ClashWindOutEnd.None;
            if (Ended != ClashWindOutEnd.None)
            {
                Active = false;
            }
            return Ended != ClashWindOutEnd.None;
        }
    }

    public enum ClashWindOutEnd
    {
        None,

        /// <summary>The player's sweep stopped.</summary>
        SweepStopped,

        /// <summary>The blades parted.</summary>
        Parted,

        /// <summary>The longest wait (<see cref="ClashWindOut.MaxSeconds"/>) passed.</summary>
        TimeUp,
    }
}
