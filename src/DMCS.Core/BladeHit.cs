using System.Collections.Generic;

namespace DMCS.Core
{
    /// <summary>Blade Hit Disarm's Mod Menu names, ranges and defaults (Nadi 2026-12-04, split off Twist Disarm).</summary>
    public static class BladeHitSettings
    {
        public const string EnabledName = "Blade Hit Disarm";
        public const string ChanceName = "Blade Hit Chance";
        public const string MinSpeedName = "Blade Hit Min Speed";

        public const bool DefaultEnabled = true;

        /// <summary>Metres per second: the one threshold that separates a hit (at or above) from a bind (below).</summary>
        public const float DefaultMinSpeed = 3f;

        /// <summary>100 %: parry, then hit his blade, and it drops (the player's wish).</summary>
        public static readonly SliderSpec Chance = new SliderSpec(ChanceName, 0f, 100f, 5f, 100f);

        /// <summary>Headset log 2026-12-03: ordinary strikes on a blade arrived at 4-14 m/s; a slow touch of a bind is below 3.</summary>
        public static readonly SliderSpec MinSpeed = new SliderSpec(MinSpeedName, 1f, 10f, 0.5f, DefaultMinSpeed);

        public static IEnumerable<SliderSpec> Sliders => new[] { Chance, MinSpeed };
    }

    public enum BladeHitDecision
    {
        Disarm,
        Disabled,
        NotPlayerWeapon,
        NotEnemyWeapon,
        EnemyDeadOrPlayer,
        KeepsShield,
        InLock,

        /// <summary>Below Blade Hit Min Speed: a bind, the twist's business.</summary>
        TooSlow,

        Cooldown,
        ParryGrace,
        NotStaggered,

        /// <summary>Hit k of "Blade Hit Min Hits" N in this stagger, k below N: earlier hits never disarm.</summary>
        TooFewHits,

        ChanceFailed,
    }

    /// <summary>One blade contact (plain values read from the game by the caller). The wrist roll is not an input.</summary>
    public readonly struct BladeHitContact
    {
        public BladeHitContact(
            bool enabled, bool playerWeapon, bool enemyWeapon, bool enemyDeadOrPlayer, bool keepsShield, bool inLock,
            bool coolingDown, bool inParryGrace, float impactSpeed, float minSpeed, bool requireStagger, bool staggered,
            float roll, float chance, int earlierHits = 0, int minHits = 1)
        {
            EarlierHits = earlierHits;
            MinHits = minHits;
            Enabled = enabled;
            PlayerWeapon = playerWeapon;
            EnemyWeapon = enemyWeapon;
            EnemyDeadOrPlayer = enemyDeadOrPlayer;
            KeepsShield = keepsShield;
            InLock = inLock;
            CoolingDown = coolingDown;
            InParryGrace = inParryGrace;
            ImpactSpeed = impactSpeed;
            MinSpeed = minSpeed;
            RequireStagger = requireStagger;
            Staggered = staggered;
            Roll = roll;
            Chance = chance;
        }

        public bool Enabled { get; }
        public bool PlayerWeapon { get; }
        public bool EnemyWeapon { get; }
        public bool EnemyDeadOrPlayer { get; }
        public bool KeepsShield { get; }
        public bool InLock { get; }
        public bool CoolingDown { get; }
        public bool InParryGrace { get; }

        /// <summary>m/s, the collision's impact velocity.</summary>
        public float ImpactSpeed { get; }

        public float MinSpeed { get; }
        public bool RequireStagger { get; }
        public bool Staggered { get; }

        /// <summary>0..1 dice.</summary>
        public float Roll { get; }

        /// <summary>0..1.</summary>
        public float Chance { get; }

        /// <summary>Blade hits earlier in this stagger that did not disarm (counted ones only).</summary>
        public int EarlierHits { get; }

        /// <summary>"Blade Hit Min Hits".</summary>
        public int MinHits { get; }
    }

    /// <summary>
    /// Blade Hit Disarm: the player's held weapon strikes an enemy's held weapon at or above Blade Hit Min Speed while the
    /// enemy is staggered (when Disarm Requires Stagger is on): it drops it with Blade Hit Chance. The wrist does not matter.
    /// Same guards as Twist Disarm (shields, Clash of Might lock, dead enemy, parry grace, one disarm per clash).
    /// </summary>
    public static class BladeHitRule
    {
        /// <summary>The shared split: at or above the threshold is a hit, below it a bind (Twist Disarm).</summary>
        public static bool IsFast(float impactSpeed, float minSpeed) => impactSpeed >= minSpeed;

        public static BladeHitDecision Decide(BladeHitContact c)
        {
            if (!c.Enabled)
            {
                return BladeHitDecision.Disabled;
            }
            if (!c.PlayerWeapon)
            {
                return BladeHitDecision.NotPlayerWeapon;
            }
            if (!c.EnemyWeapon)
            {
                return BladeHitDecision.NotEnemyWeapon;
            }
            if (c.EnemyDeadOrPlayer)
            {
                return BladeHitDecision.EnemyDeadOrPlayer;
            }
            if (c.KeepsShield)
            {
                return BladeHitDecision.KeepsShield;
            }
            if (c.InLock)
            {
                return BladeHitDecision.InLock;
            }
            if (!IsFast(c.ImpactSpeed, c.MinSpeed))
            {
                return BladeHitDecision.TooSlow;
            }
            if (c.CoolingDown)
            {
                return BladeHitDecision.Cooldown;
            }
            if (c.InParryGrace)
            {
                return BladeHitDecision.ParryGrace;
            }
            if (c.RequireStagger && !c.Staggered)
            {
                return BladeHitDecision.NotStaggered;
            }
            if (!PathHitSettings.Enough(c.EarlierHits, c.MinHits))
            {
                return BladeHitDecision.TooFewHits;
            }
            return c.Roll < c.Chance ? BladeHitDecision.Disarm : BladeHitDecision.ChanceFailed;
        }

        /// <summary>Decisions not worth a log line (no blade-on-blade contact with an enemy, a bind, or repeats).</summary>
        public static bool IsQuiet(BladeHitDecision d) =>
            d == BladeHitDecision.Disabled || d == BladeHitDecision.NotPlayerWeapon || d == BladeHitDecision.NotEnemyWeapon
            || d == BladeHitDecision.EnemyDeadOrPlayer || d == BladeHitDecision.Cooldown || d == BladeHitDecision.TooSlow;

        /// <summary>A hit that passed every guard and did not disarm counts towards Blade Hit Min Hits.</summary>
        public static bool CountsAsEarlierHit(BladeHitDecision d) => d == BladeHitDecision.TooFewHits || d == BladeHitDecision.ChanceFailed;

        /// <summary>A decided hit starts the cooldown; a slow contact does not, nor one inside the parry grace.</summary>
        public static bool StartsCooldown(BladeHitDecision d) => d != BladeHitDecision.TooSlow && d != BladeHitDecision.ParryGrace;
    }
}
