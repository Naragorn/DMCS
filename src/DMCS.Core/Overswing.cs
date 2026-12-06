using System;
using System.Collections.Generic;

namespace DMCS.Core
{
    /// <summary>
    /// Overswing's Mod Menu names, ranges and defaults (Nadi 2026-12-05: "wenn ein gegner ausholt und der schwung gross ist
    /// und er seinen schwung beendet hat, kann ich seinem schwung vergrößern zb durch schlag auf die klinge oder indem ich
    /// ihn schubse oder festhalte und weiter in diese richtung werfe. die geschsindigkeit erhöht sich dann dadurch und er
    /// fällt in diese richtung da von mir aus der balance gebracht"). Decided with Nadi the same day: a blade hit that could
    /// also disarm rolls a chance; the fall drops the weapon by a chance; its own Body skill (Needs Skill, default off);
    /// push and throw keep the window open 1 s after the swing's end.
    /// </summary>
    public static class OverswingSettings
    {
        public const string EnabledName = "Overswing Enabled";
        public const bool DefaultEnabled = true;
        public const string ChanceName = "Overswing Chance";
        public const string DropChanceName = "Overswing Drop Chance";
        public const string BladeSpeedName = "Overswing Blade Speed";
        public const string PushSpeedName = "Overswing Push Speed";
        public const string WindowName = "Overswing Push Window";
        public const string MaxAngleName = "Overswing Max Angle";
        public const string StrengthName = "Overswing Fall Strength";
        public const string MaxFallName = "Overswing Max Fall Speed";
        public const string DownTimeName = "Overswing Down Time";
        public const string MinFallName = "Overswing Min Fall Speed";

        /// <summary>A blade hit that both Overswing and Swing End Disarm would take: chance (%) that it throws.</summary>
        public static readonly SliderSpec Chance = new SliderSpec(ChanceName, 0f, 100f, 5f, 50f);

        /// <summary>Chance (%) that the thrown enemy loses its weapon in the fall.</summary>
        public static readonly SliderSpec DropChance = new SliderSpec(DropChanceName, 0f, 100f, 5f, 25f);

        /// <summary>m/s of the player's blade on the enemy's (as Swing End Min Speed, Nadi 2026-12-04: "sagen wir 3 m/s").</summary>
        public static readonly SliderSpec BladeSpeed = new SliderSpec(BladeSpeedName, 1f, 10f, 0.5f, 3f);

        /// <summary>m/s of the player's hand for a push or a throw; a guess for the headset.</summary>
        public static readonly SliderSpec PushSpeed = new SliderSpec(PushSpeedName, 0.5f, 6f, 0.5f, 2f);

        /// <summary>
        /// Seconds after the swing's end in which a push or a throw still counts (Nadi 2026-12-05: "1s ok"); a blade hit
        /// keeps Swing End Hold.
        /// </summary>
        public static readonly SliderSpec Window = new SliderSpec(WindowName, 0.2f, 2f, 0.1f, 1f);

        /// <summary>Degrees the player's move may be off the swing's direction; 180 = any direction.</summary>
        public static readonly SliderSpec MaxAngle = new SliderSpec(MaxAngleName, 15f, 180f, 15f, 45f);

        /// <summary>
        /// The upper body's push (m/s) per m/s of the player's move. Headset 2026-12-05 (first build, the whole body at 1x,
        /// at most 5 m/s): a blade hit at 5.9 m/s threw the enemy at 5 m/s, "zu sehr katapultiert, es soll eher ein aus balance
        /// kommen sein". 0.3 and 2 m/s are a guess for the headset. Renamed with the change, so the first build's saved
        /// values do not carry over.
        /// </summary>
        public static readonly SliderSpec Strength = new SliderSpec(StrengthName, 0.1f, 2f, 0.05f, 0.3f);

        /// <summary>
        /// The upper body's push (m/s) at least. Harness 2026-12-05 (step3i-b, a dummy shoved with its back to the player): at
        /// 1 m/s it once only sagged (head 1.43 -> 0.77 m) and once fell half sideways (1.30 m along the swing, 1.26 m to the
        /// side); at 1.5-2.8 m/s it fell along the swing every time (1.7-2.0 m along, 0.15-0.54 m aside).
        /// </summary>
        public static readonly SliderSpec MinFall = new SliderSpec(MinFallName, 0f, 4f, 0.25f, 1.5f);

        /// <summary>The upper body's push (m/s) at most.</summary>
        public static readonly SliderSpec MaxFall = new SliderSpec(MaxFallName, 0.5f, 6f, 0.25f, 2f);

        /// <summary>
        /// Seconds the fallen enemy stays down before the game may stand it up. Harness 2026-12-05 (step3i-b): a dummy pushed
        /// at 1-2.8 m/s fell (head 1.4 m -> 0.1 m above the ground) and the game stood it up again within 1.5 s (it stands a
        /// destabilized creature up once its root moved slower than 1 m/s near the ground for 0.5-2 s); Nadi: "kaum
        /// bemerkt". 2 s is a guess for the headset; 0: the game's own stand-up.
        /// </summary>
        public static readonly SliderSpec DownTime = new SliderSpec(DownTimeName, 0f, 5f, 0.5f, 2f);

        /// <summary>Metres between the player's hand and the enemy's body that count as touching it (a push).</summary>
        public const float TouchReach = 0.12f;

        /// <summary>
        /// Metres: a sword hand that moved less than this, level, during the swing gives no swing direction (a standing
        /// dummy); the enemy's facing stands in. Real swings of a sword NPC moved it 0.32-1.19 m (harness 2026-12-06).
        /// </summary>
        public const float MinPullLength = 0.2f;

        public static IEnumerable<SliderSpec> Sliders => new[] { Chance, DropChance, BladeSpeed, PushSpeed, Window, MaxAngle, Strength, MinFall, MaxFall, DownTime };
    }

    /// <summary>How the player adds to the swing.</summary>
    public enum OverswingWay
    {
        Blade,
        Push,
        Throw,
    }

    public enum OverswingDecision
    {
        Overswing,
        Disabled,
        EnemyDeadOrPlayer,

        /// <summary>Already lying or falling: nothing to unbalance.</summary>
        AlreadyDown,

        InLock,

        /// <summary>Not at the end of a big swing (no swing, a narrow one, or its window has passed).</summary>
        NotInWindow,

        /// <summary>The move is further than Overswing Max Angle off the swing's direction.</summary>
        OffDirection,

        TooSlow,
        Cooldown,
    }

    public enum BladeOutcome
    {
        None,
        Disarm,
        Overswing,
    }

    /// <summary>One move of the player against an enemy's swing (plain values read from the game by the caller).</summary>
    public readonly struct OverswingContact
    {
        public OverswingContact(
            bool enabled, bool enemyDeadOrPlayer, bool alreadyDown, bool inLock, bool inWindow, float angle, float maxAngle,
            float speed, float minSpeed, bool coolingDown)
        {
            Enabled = enabled;
            EnemyDeadOrPlayer = enemyDeadOrPlayer;
            AlreadyDown = alreadyDown;
            InLock = inLock;
            InWindow = inWindow;
            Angle = angle;
            MaxAngle = maxAngle;
            Speed = speed;
            MinSpeed = minSpeed;
            CoolingDown = coolingDown;
        }

        public bool Enabled { get; }
        public bool EnemyDeadOrPlayer { get; }
        public bool AlreadyDown { get; }
        public bool InLock { get; }
        public bool InWindow { get; }

        /// <summary>Degrees between the player's move and the swing's direction.</summary>
        public float Angle { get; }

        public float MaxAngle { get; }

        /// <summary>m/s of the player's blade or hand.</summary>
        public float Speed { get; }

        public float MinSpeed { get; }
        public bool CoolingDown { get; }
    }

    /// <summary>
    /// Overswing: at the end of an enemy's big swing (the window Swing End Disarm follows) the player moves along it, fast
    /// enough, by a hit on its blade, a push of its body or a throw of a part it holds: the enemy loses its balance and falls
    /// that way, the faster the move the harder.
    /// </summary>
    public static class OverswingRule
    {
        public static OverswingDecision Decide(OverswingContact c)
        {
            if (!c.Enabled)
            {
                return OverswingDecision.Disabled;
            }
            if (c.EnemyDeadOrPlayer)
            {
                return OverswingDecision.EnemyDeadOrPlayer;
            }
            if (c.AlreadyDown)
            {
                return OverswingDecision.AlreadyDown;
            }
            if (c.InLock)
            {
                return OverswingDecision.InLock;
            }
            if (!c.InWindow)
            {
                return OverswingDecision.NotInWindow;
            }
            if (c.Angle > c.MaxAngle)
            {
                return OverswingDecision.OffDirection;
            }
            if (c.Speed < c.MinSpeed)
            {
                return OverswingDecision.TooSlow;
            }
            return c.CoolingDown ? OverswingDecision.Cooldown : OverswingDecision.Overswing;
        }

        /// <summary>
        /// Not worth a log line: not this feature's business, the same enemy again, or a slow move outside the window or off
        /// the swing's direction (a fast one there is logged: it tells when the window or the direction was missed).
        /// </summary>
        public static bool IsQuiet(OverswingDecision d, float speed, float minSpeed) =>
            d == OverswingDecision.Disabled || d == OverswingDecision.EnemyDeadOrPlayer || d == OverswingDecision.AlreadyDown
            || d == OverswingDecision.Cooldown
            || ((d == OverswingDecision.NotInWindow || d == OverswingDecision.OffDirection) && speed < minSpeed);

        /// <summary>
        /// A blade hit at a swing's end that Swing End Disarm and Overswing could both take: <paramref name="roll"/> (0..1)
        /// below <paramref name="chance"/> (0..1) throws, else it disarms (Nadi 2026-12-05: "wir machen ein percentage
        /// roll"). When only one of them can take it, that one does, without a roll.
        /// </summary>
        public static BladeOutcome Blade(bool disarms, bool overswings, float roll, float chance)
        {
            if (disarms && overswings)
            {
                return roll < chance ? BladeOutcome.Overswing : BladeOutcome.Disarm;
            }
            if (overswings)
            {
                return BladeOutcome.Overswing;
            }
            return disarms ? BladeOutcome.Disarm : BladeOutcome.None;
        }

        /// <summary>The fall drops the weapon: <paramref name="roll"/> (0..1) below <paramref name="chance"/> (0..1).</summary>
        public static bool Drops(float roll, float chance) => roll < chance;

        /// <summary>
        /// The push on the falling enemy's upper body (m/s): the player's speed times the strength, at least
        /// <paramref name="min"/> (below it the enemy may not fall) and at most <paramref name="max"/> (the max wins).
        /// </summary>
        public static float FallSpeed(float speed, float strength, float min, float max) =>
            Math.Min(max, Math.Max(min, Math.Max(0f, speed) * strength));

        /// <summary>The fallen enemy is kept down from <paramref name="since"/> for <paramref name="downTime"/> seconds (0: not at all).</summary>
        public static bool KeepsDown(float since, float now, float downTime) => downTime > 0f && now - since <= downTime;

        /// <summary>
        /// The fall pushes the upper body only (torso, neck, head, arms, hands): the feet stay where they are and the enemy
        /// topples over them the way it swung, instead of flying off as a whole.
        /// </summary>
        public static bool Topples(BodyPartKind kind) => kind != BodyPartKind.FootOrLeg;
    }

    /// <summary>
    /// The direction a swing pulls its body: the level path of the enemy's sword hand from the strike's start to where the
    /// swing has taken it, fed each frame by the caller while the swing moves. Below
    /// <see cref="OverswingSettings.MinPullLength"/> it is not measured and the caller takes the enemy's facing.
    /// Harness 2026-12-06 (38 swings of a sword NPC): the first build took the blade tip's fastest sideways moment, which for
    /// the same attack pointed up to 160° apart (mid-strike or in the follow-through behind the body); the hand's path
    /// varied 4-16° per attack and points the way the attack is named (LeftToRight right, RightToLeft left).
    /// </summary>
    public sealed class SwingPull
    {
        private readonly float _startX;
        private readonly float _startZ;

        /// <param name="x">World x of the sword hand at the strike's start.</param>
        /// <param name="z">World z of the sword hand at the strike's start.</param>
        public SwingPull(float x, float z)
        {
            _startX = x;
            _startZ = z;
        }

        /// <summary>World x of the hand's path so far (m).</summary>
        public float X { get; private set; }

        /// <summary>World z of the hand's path so far (m).</summary>
        public float Z { get; private set; }

        /// <summary>Its length (m).</summary>
        public float Length { get; private set; }

        public bool Measured => Length >= OverswingSettings.MinPullLength;

        /// <summary>The sword hand is here now (world x, z).</summary>
        public void Track(float x, float z)
        {
            X = x - _startX;
            Z = z - _startZ;
            Length = (float)Math.Sqrt((X * X) + (Z * Z));
        }
    }
}
