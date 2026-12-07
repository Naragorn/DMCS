using System;

namespace DMCS.Core
{
    /// <summary>
    /// Push through in a blade lock (Nadi 2026-12-07: "hab einfach durchgedrückt einmal bis in seinem Körper rein. Dann hätte
    /// ich eigentlich erwartet zu gewinnen"; build: "ja bau beides"). Pushing the blade past his, towards his body, and
    /// keeping it there, or onto his hand or body, wins: he lets go. Replaces pressing his blade to his forearm, which never
    /// fired (closest 29° of the 25° needed in that day's log).
    /// Second build, same day (Nadi: "viel zu kurz und zu schnell gewonnen die ersten clashs"): the first armed 0.5 s into
    /// the lock while the blades still jumped about and measured from a plane fixed at that moment; his own blade settling
    /// (37-96° to his forearm within 0.5 s) carried the player's blade 15 cm past that plane 0.15-0.2 s later, and 3 of 11
    /// locks were won at 0.65-0.69 s without a push. Now it arms only once the blades have touched calmly for
    /// <see cref="CalmFor"/> after <see cref="SettleSeconds"/>, the depth is the blade behind his blade as it is now, and it
    /// must stay that deep for <see cref="HoldFor"/>.
    /// </summary>
    public sealed class ClashPushThrough
    {
        /// <summary>Seconds into the lock before it can arm.</summary>
        public const float SettleSeconds = 1f;

        /// <summary>Seconds the blades must touch, the player's on its own side and not passing through, before it arms.</summary>
        public const float CalmFor = 0.3f;

        /// <summary>Seconds the blade must stay past the distance: a push, not a jolt.</summary>
        public const float HoldFor = 0.25f;

        private float _calm;
        private float _past;

        public bool Armed { get; private set; }

        /// <summary>Seconds the blade has stayed past the distance.</summary>
        public float Past => _past;

        /// <param name="elapsed">Seconds of the lock so far.</param>
        /// <param name="dt">Real seconds of this frame.</param>
        /// <param name="side">Metres the player's blade is in front of his blade (+) or behind it (−); null: unknown.</param>
        /// <param name="touching">The blades touch (Clash Contact Distance).</param>
        /// <param name="passing">The weapons pass through each other (ClashFront).</param>
        /// <returns>True in the frame it arms.</returns>
        public bool TryArm(float elapsed, float dt, float? side, bool touching, bool passing)
        {
            if (Armed)
            {
                return false;
            }
            var calm = touching && !passing && side.HasValue && side.Value >= 0f;
            _calm = calm ? _calm + Math.Max(0f, dt) : 0f;
            if (elapsed < SettleSeconds || _calm < CalmFor - 1e-4f)
            {
                return false;
            }
            Armed = true;
            return true;
        }

        /// <param name="dt">Real seconds of this frame.</param>
        /// <param name="side">Metres the player's blade is in front of his blade (+) or behind it (−); null: unknown.</param>
        /// <param name="distance">Clash Push Distance (m); 0: off.</param>
        /// <param name="decidable">The lock has lasted its minimum (Clash Min Duration).</param>
        /// <returns>True: pushed through, he lets go.</returns>
        public bool Tick(float dt, float? side, float distance, bool decidable)
        {
            if (!Armed || distance <= 0f)
            {
                _past = 0f;
                return false;
            }
            _past = side.HasValue && -side.Value >= distance ? _past + Math.Max(0f, dt) : 0f;
            return decidable && _past >= HoldFor - 1e-4f;
        }

        /// <summary>The blade stays past the distance: the enemy is overpowered and does not wind meanwhile.</summary>
        public bool Overpowering => Armed && _past > 0f;

        /// <summary>The locked weapon reached his hand, arm or body.</summary>
        public static bool IntoBody(bool armed, float distance, bool decidable) => armed && distance > 0f && decidable;

        public void Reset()
        {
            Armed = false;
            _calm = 0f;
            _past = 0f;
        }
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
