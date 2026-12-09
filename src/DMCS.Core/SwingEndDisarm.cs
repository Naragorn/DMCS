using System.Collections.Generic;

namespace DMCS.Core
{
    /// <summary>
    /// Swing End Disarm's Mod Menu names, ranges and defaults (Nadi 2026-12-04: "wenn ein gegner einen großen schwung beendet
    /// hat oder am ende des schwungs ist und noch am halten des end schwungs ist, kann ich die klinge aus der hand schlagen mit
    /// genug schwung sagen wir 3 m/s. das soll nur bei großen gegner schwüngen sein. default an"). Part of Disarm Strike: its
    /// master switch and its skill (Disarm Needs Skill, default off) gate it too.
    /// </summary>
    public static class SwingEndSettings
    {
        public const string EnabledName = "Swing End Disarm";
        public const string MinSpeedName = "Swing End Min Speed";
        public const string ChanceName = "Swing End Chance";
        public const string HoldName = "Swing End Hold";
        public const string MinArcName = "Swing End Min Arc";

        public const bool DefaultEnabled = true;

        /// <summary>Metres per second of the player's blade on the enemy's (Nadi: "sagen wir 3 m/s").</summary>
        public static readonly SliderSpec MinSpeed = new SliderSpec(MinSpeedName, 1f, 10f, 0.5f, 3f);

        /// <summary>Seconds after the swing's end in which the enemy still holds it (the end pose); a guess for the headset.</summary>
        public static readonly SliderSpec Hold = new SliderSpec(HoldName, 0f, 1.5f, 0.1f, 0.5f);

        /// <summary>
        /// Degrees the enemy's blade must turn away from where it pointed at the strike's start for the swing to count as
        /// wide. Harness 2026-12-04 (a sword NPC, 3 min, 48 swings): every one-handed sword swing reached 120-178°, the
        /// flashing big ones (Lunge, Combo) and the plain stepping ones alike; thrusts were not seen. 100° keeps every swing
        /// measured and leaves out short pokes; narrow swings of other weapons are not measured. 0: every swing.
        /// </summary>
        public static readonly SliderSpec MinArc = new SliderSpec(MinArcName, 0f, 180f, 10f, 100f);

        /// <summary>Chance (%) that a hard enough hit at a swing's end disarms (Nadi 2026-12-09: "bau den chance regler"). 100: always, as before.</summary>
        public static readonly SliderSpec Chance = new SliderSpec(ChanceName, 0f, 100f, 5f, 100f);

        public static IEnumerable<SliderSpec> Sliders => new[] { MinSpeed, Chance, Hold, MinArc };
    }

    public enum SwingEndDecision
    {
        Disarm,
        Disabled,
        NotPlayerWeapon,
        NotEnemyWeapon,
        EnemyDeadOrPlayer,
        KeepsShield,
        InLock,

        /// <summary>The enemy is not at the end of a big swing (no swing, a small one, still winding up or striking).</summary>
        NotInSwingEnd,

        /// <summary>Below Swing End Min Speed.</summary>
        TooSlow,

        Cooldown,

        /// <summary>Hard enough at a swing's end, but Swing End Chance said no.</summary>
        ChanceFailed,
    }

    /// <summary>One blade contact (plain values read from the game by the caller).</summary>
    public readonly struct SwingEndContact
    {
        public SwingEndContact(
            bool enabled, bool playerWeapon, bool enemyWeapon, bool enemyDeadOrPlayer, bool keepsShield, bool inLock,
            bool coolingDown, bool inSwingEnd, float impactSpeed, float minSpeed, float roll = 0f, float chance = 1f)
        {
            Roll = roll;
            Chance = chance;
            Enabled = enabled;
            PlayerWeapon = playerWeapon;
            EnemyWeapon = enemyWeapon;
            EnemyDeadOrPlayer = enemyDeadOrPlayer;
            KeepsShield = keepsShield;
            InLock = inLock;
            CoolingDown = coolingDown;
            InSwingEnd = inSwingEnd;
            ImpactSpeed = impactSpeed;
            MinSpeed = minSpeed;
        }

        public bool Enabled { get; }
        public bool PlayerWeapon { get; }
        public bool EnemyWeapon { get; }
        public bool EnemyDeadOrPlayer { get; }
        public bool KeepsShield { get; }
        public bool InLock { get; }
        public bool CoolingDown { get; }
        public bool InSwingEnd { get; }

        /// <summary>m/s, the collision's impact velocity.</summary>
        public float ImpactSpeed { get; }

        public float MinSpeed { get; }

        /// <summary>0..1, a fresh random number per contact.</summary>
        public float Roll { get; }

        /// <summary>0..1, Swing End Chance.</summary>
        public float Chance { get; }
    }

    /// <summary>
    /// Swing End Disarm: the player's held weapon hits the weapon of an enemy at the end of a big swing (its follow-through,
    /// or up to Swing End Hold seconds after the swing ended) at Swing End Min Speed or more: the weapon leaves its hand.
    /// No stagger needed: the swing's end is the opening; Swing End Chance (100 % by default) can make it rarer. Same guards as Blade Hit Disarm (shields, Clash of
    /// Might lock, dead enemy, one disarm per contact).
    /// </summary>
    public static class SwingEndRule
    {
        public static SwingEndDecision Decide(SwingEndContact c)
        {
            if (!c.Enabled)
            {
                return SwingEndDecision.Disabled;
            }
            if (!c.PlayerWeapon)
            {
                return SwingEndDecision.NotPlayerWeapon;
            }
            if (!c.EnemyWeapon)
            {
                return SwingEndDecision.NotEnemyWeapon;
            }
            if (c.EnemyDeadOrPlayer)
            {
                return SwingEndDecision.EnemyDeadOrPlayer;
            }
            if (c.KeepsShield)
            {
                return SwingEndDecision.KeepsShield;
            }
            if (c.InLock)
            {
                return SwingEndDecision.InLock;
            }
            if (!c.InSwingEnd)
            {
                return SwingEndDecision.NotInSwingEnd;
            }
            if (c.ImpactSpeed < c.MinSpeed)
            {
                return SwingEndDecision.TooSlow;
            }
            if (c.CoolingDown)
            {
                return SwingEndDecision.Cooldown;
            }
            return c.Roll < c.Chance ? SwingEndDecision.Disarm : SwingEndDecision.ChanceFailed;
        }

        /// <summary>
        /// Not worth a log line: not this feature's contact, the same contact again, or a slow touch outside a swing's end
        /// (a hard hit outside one is logged: it tells when the swing's end was missed).
        /// </summary>
        public static bool IsQuiet(SwingEndDecision d, float impactSpeed, float minSpeed) =>
            d == SwingEndDecision.Disabled || d == SwingEndDecision.NotPlayerWeapon || d == SwingEndDecision.NotEnemyWeapon
            || d == SwingEndDecision.EnemyDeadOrPlayer || d == SwingEndDecision.Cooldown
            || (d == SwingEndDecision.NotInSwingEnd && impactSpeed < minSpeed);
    }

    /// <summary>
    /// Where each enemy is in its swing, from the game's attack events (BrainModuleMelee: WindUp, Attack at the strike's
    /// start, FollowThrough at its peak, End when the motion is over; Cancel or End without FollowThrough when it stopped
    /// early), and how wide the swing is: the widest angle its blade reached from where it pointed when the strike began
    /// (Widen, fed each frame by the caller). A swing's end is open from its FollowThrough (at most <see cref="MaxFollowThrough"/> s, in case no End comes)
    /// until <c>hold</c> seconds after its End, once the blade swept at least <c>minArc</c> degrees. Width, not wind-up:
    /// Nadi 2026-12-04, "es gibt auch schwünge ohne stern die weit sind".
    /// </summary>
    public sealed class SwingEndTracker<TKey>
    {
        /// <summary>Seconds a follow-through stays open without an End (a guard; the game's End normally comes first).</summary>
        public const float MaxFollowThrough = 2f;

        private enum Stage
        {
            Striking,
            FollowingThrough,
            Ended,
        }

        private readonly Dictionary<TKey, Swing> _swings = new Dictionary<TKey, Swing>();

        /// <summary>A new swing winds up: the last one is over.</summary>
        public void WindUp(TKey key) => _swings.Remove(key);

        /// <summary>The strike starts: the blade's sweep is counted from here.</summary>
        public void Attack(TKey key) => _swings[key] = new Swing(Stage.Striking, 0f, 0f);

        public void FollowThrough(TKey key, float now)
        {
            if (_swings.TryGetValue(key, out var swing) && swing.Stage == Stage.Striking)
            {
                _swings[key] = new Swing(Stage.FollowingThrough, now, swing.Arc);
            }
        }

        public void End(TKey key, float now)
        {
            // A combo raises End more than once (SwingCombo, harness 2026-12-04: 0.26 s apart): the hold counts from the last.
            if (_swings.TryGetValue(key, out var swing) && swing.Stage != Stage.Striking)
            {
                _swings[key] = new Swing(Stage.Ended, now, swing.Arc);
            }
            else
            {
                _swings.Remove(key);
            }
        }

        public void Cancel(TKey key) => _swings.Remove(key);

        public void Forget(TKey key) => _swings.Remove(key);

        public void Clear() => _swings.Clear();

        /// <summary>
        /// The blade now points <paramref name="degrees"/> away from where it pointed when the strike began; the swing's arc
        /// is the widest such angle (a path sum would add the wobble and the way back, harness 2026-12-04: 250-890°).
        /// </summary>
        public void Widen(TKey key, float degrees)
        {
            if (_swings.TryGetValue(key, out var swing) && degrees > swing.Arc)
            {
                _swings[key] = new Swing(swing.Stage, swing.Since, degrees);
            }
        }

        /// <summary>The widest angle the blade reached from its direction at the strike's start; 0 when no swing is followed.</summary>
        public float Arc(TKey key) => _swings.TryGetValue(key, out var swing) ? swing.Arc : 0f;

        /// <summary>The swing still moves (from its strike until its End): where it pulls is read only then.</summary>
        public bool IsSwinging(TKey key) =>
            _swings.TryGetValue(key, out var swing) && (swing.Stage == Stage.Striking || swing.Stage == Stage.FollowingThrough);

        /// <summary>The swing is still followed (striking, following through or in its hold): its blade is sampled.</summary>
        public bool IsFollowed(TKey key, float now, float hold) =>
            _swings.TryGetValue(key, out var swing) && (swing.Stage == Stage.Striking || Open(swing, now, hold));

        public bool InSwingEnd(TKey key, float now, float hold, float minArc) =>
            _swings.TryGetValue(key, out var swing) && swing.Arc >= minArc && Open(swing, now, hold);

        private static bool Open(Swing swing, float now, float hold)
        {
            switch (swing.Stage)
            {
                case Stage.FollowingThrough:
                    return now - swing.Since <= MaxFollowThrough;
                case Stage.Ended:
                    return now - swing.Since <= hold;
                default:
                    return false;
            }
        }

        private readonly struct Swing
        {
            public Swing(Stage stage, float since, float arc)
            {
                Stage = stage;
                Since = since;
                Arc = arc;
            }

            public Stage Stage { get; }

            /// <summary>When the follow-through began, or when the swing ended.</summary>
            public float Since { get; }

            public float Arc { get; }
        }
    }
}
