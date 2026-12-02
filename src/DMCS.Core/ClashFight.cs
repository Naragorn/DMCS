using System;
using System.Collections.Generic;

namespace DMCS.Core
{
    /// <summary>Clash of Might's feature mode (user 2026-11-18): Off, the full lock, or the simple variant.</summary>
    public static class ClashModes
    {
        public const string Off = "Off";
        public const string On = "On";

        /// <summary>The star comes; a block exactly at the star knocks the enemy's sword away. No lock, no pushing.</summary>
        public const string Simple = "Simple";

        public const string ModeName = "Clash of Might Mode";
        /// <summary>Nadi 2026-12-01: On (was Simple).</summary>
        public const string Default = On;

        public static readonly string[] All = { Off, Simple, On };

        public static string Normalize(string mode) => Array.IndexOf(All, mode) >= 0 ? mode : Default;

        public static bool IsActive(string mode) => Normalize(mode) != Off;

        public static bool Locks(string mode) => Normalize(mode) == On;
    }

    /// <summary>What happens to the player after a lost clash (spec: `clashLoseOutcome`).</summary>
    public static class ClashLoseOutcomes
    {
        public const string DisarmAndHit = "Disarm + Hit";
        public const string Disarm = "Disarm";
        public const string Hit = "Hit";
        public const string None = "None";

        public static readonly string[] All = { DisarmAndHit, Disarm, Hit, None };

        public static bool Disarms(string outcome) => outcome == DisarmAndHit || outcome == Disarm;

        public static bool Hits(string outcome) => outcome == DisarmAndHit || outcome == Hit;
    }

    /// <summary>Settings of the lock (step 5c, user 2026-11-18; the push rounds were replaced by the bind 2026-12-02, ClashBind). Every value but the female strength is a guess for the headset.</summary>
    public static class ClashFightSettings
    {
        public const string DifficultyName = "Clash Difficulty";
        public const string ScalesWithHeightName = "Clash Difficulty Scales With Height";
        public const string ScalesWithGenderName = "Clash Difficulty Scales With Gender";
        public const string FemaleStrengthName = "Clash Female Strength Reduction";
        public const string WinDisarmsName = "Clash Win Disarms";

        public const string WinKneelChanceName = "Clash Win Kneel Chance";
        public const string LoseOutcomeName = "Clash Lose Outcome";
        public const string LoseDamageName = "Clash Lose Damage";
        public const string DarkMessiahSoundsName = "Clash Dark Messiah Sounds";
        public const string HapticsName = "Clash Haptics Strength";
        public const string DuelStarName = "Clash Duel Star";
        public const string OutcomeCuesName = "Clash Outcome Cues";

        /// <summary>The star at the crossed blades shows who is ahead in the round (user 2026-11-22).</summary>
        public const bool DefaultDuelStar = true;

        /// <summary>Win and loss each get their own sparks, sound and vibration (user 2026-11-22).</summary>
        public const bool DefaultOutcomeCues = true;

        public const bool DefaultScalesWithHeight = true;
        public const bool DefaultScalesWithGender = true;
        /// <summary>
        /// A forward win disarms too. Off since 2026-11-22: a sideways win always disarms, so the push direction decides
        /// (forward: the enemy staggers or kneels; sideways: its sword flies to that side).
        /// </summary>
        /// <summary>Nadi 2026-12-01: on (was off).</summary>
        public const bool DefaultWinDisarms = true;
        public const bool DefaultDarkMessiahSounds = false;
        public const string DefaultLoseOutcome = ClashLoseOutcomes.DisarmAndHit;

        /// <summary>0 = the enemy barely pushes, 50 = some, 100 = twice 50, 200 = the player hardly has a chance (user 2026-11-18).</summary>
        public static readonly SliderSpec Difficulty = new SliderSpec(DifficultyName, 0f, 200f, 10f, 50f);

        /// <summary>
        /// Percent less force of a female enemy (user 2026-11-18, default 50). Literature: women have 40–60 % of men's upper-body
        /// strength (Roberts et al. 2016, doi 10.1139/apnm-2015-0540, after Wilmore 2008); men ~90 % more (Lassek &amp; Gaulin 2009).
        /// </summary>
        public static readonly SliderSpec FemaleStrength = new SliderSpec(FemaleStrengthName, 0f, 90f, 5f, 50f);

        public static readonly SliderSpec WinKneelChance = new SliderSpec(WinKneelChanceName, 0f, 100f, 5f, 25f);

        /// <summary>Health the player loses in a lost clash (the player has 100, Creature_PlayerDefault*.json).</summary>
        public static readonly SliderSpec LoseDamage = new SliderSpec(LoseDamageName, 0f, 100f, 5f, 20f);

        public static readonly SliderSpec Haptics = new SliderSpec(HapticsName, 0f, 1f, 0.1f, 0.6f);

        public static IEnumerable<SliderSpec> Sliders => new[]
        {
            Difficulty, FemaleStrength, WinKneelChance,
            LoseDamage, Haptics,
        };
    }

    /// <summary>Blade &amp; Sorcery's own effects for the lock (read in the catalog, Effects/*.json, game 1.3.2).</summary>
    public static class ClashFightSounds
    {
        /// <summary>
        /// Metal sparks and clang (Bas.AudioGroup.Collision.Metal); also Disarm Strike's grip spark. Played without its
        /// rubbing loop (OneShotEffect). The lock has no grinding sound (removed by the user 2026-11-21).
        /// </summary>
        public const string SparkEffectId = "HitMaterialMetal";

        /// <summary>The arena's melee-kill stinger (Bas.Audio.Stinger.OnKillMele): the sound of a won duel (user 2026-11-22).</summary>
        public const string WinEffectId = "ArenaOnKillStingerMele";

        /// <summary>A heavy body fall (Bas.AudioGroup.Ragdoll.FallIntensity3): the dull thud of a lost duel (user 2026-11-22).</summary>
        public const string LoseEffectId = "Fall";

        /// <summary>Sparks thrown around the crossed blades when the duel is won.</summary>
        public const int WinSparks = 6;

        /// <summary>Metres around the lock point the win sparks are thrown.</summary>
        public const float WinSparkSpread = 0.12f;
    }

    /// <summary>
    /// What the player sees and feels in a blade lock (user 2026-11-22: "unclear whether you win or lose"). The star at the
    /// crossed blades shows who is ahead in the round: warm white when even (the flash's own colour), green and bigger when
    /// the player is ahead, red and smaller when the enemy is. Win and loss each get their own vibration.
    /// </summary>
    public static class ClashDuelSignal
    {
        private static readonly (float R, float G, float B) Even = (1f, 0.92f, 0.7f);
        private static readonly (float R, float G, float B) Ahead = (0.3f, 1f, 0.35f);
        private static readonly (float R, float G, float B) Behind = (1f, 0.2f, 0.15f);

        /// <summary>Ahead while pushing sideways: gold, the colour of the disarm the sideways win brings.</summary>
        private static readonly (float R, float G, float B) AheadSideways = (1f, 0.78f, 0.15f);

        /// <summary>Size factor of the star when fully ahead and fully behind.</summary>
        private const float AheadSize = 1.4f;
        private const float BehindSize = 0.7f;

        /// <summary>
        /// The star's colour for an advantage from −1 (the enemy is ahead) to 1 (the player is); ahead it is green, or gold
        /// while the player pushes sideways.
        /// </summary>
        public static (float R, float G, float B) Tint(float advantage, bool sideways = false) => Tint(advantage, sideways ? 1f : 0f);

        /// <summary>
        /// As <see cref="Tint(float, bool)"/>, with the share of the push that goes sideways (0 = green, 1 = gold) blended,
        /// so the colour changes smoothly when the push direction wavers (<see cref="DuelStarLook"/>).
        /// </summary>
        public static (float R, float G, float B) Tint(float advantage, float sideways)
        {
            var a = Clamp(advantage);
            var w = Math.Max(0f, Math.Min(1f, sideways));
            var ahead = (Lerp(Ahead.R, AheadSideways.R, w), Lerp(Ahead.G, AheadSideways.G, w), Lerp(Ahead.B, AheadSideways.B, w));
            var to = a >= 0f ? ahead : Behind;
            var t = Math.Abs(a);
            return (Lerp(Even.R, to.Item1, t), Lerp(Even.G, to.Item2, t), Lerp(Even.B, to.Item3, t));
        }

        /// <summary>The star's size factor (1 when even).</summary>
        public static float Size(float advantage)
        {
            var a = Clamp(advantage);
            return a >= 0f ? Lerp(1f, AheadSize, a) : Lerp(1f, BehindSize, -a);
        }

        /// <summary>Vibration ticks (seconds after the end, strength 0–1): three strong quick beats for a win, a longer weaker rumble for a loss.</summary>
        public static IReadOnlyList<(float Time, float Strength)> Haptics(bool won)
        {
            var ticks = new List<(float Time, float Strength)>();
            if (won)
            {
                for (var i = 0; i < 3; i++)
                {
                    ticks.Add((i * 0.1f, 1f));
                }
                return ticks;
            }
            for (var t = 0f; t <= 0.5f; t += 0.04f)
            {
                ticks.Add((t, 0.7f));
            }
            return ticks;
        }

        private static float Clamp(float v) => Math.Max(-1f, Math.Min(1f, v));

        private static float Lerp(float a, float b, float t) => a + ((b - a) * t);
    }

    /// <summary>How hard an enemy pushes and how many rounds it lasts (pure values; the caller reads them from the game).</summary>
    public static class ClashStrength
    {
        /// <summary>
        /// Factor on the enemy's push: difficulty / 50 (linear), × the enemy's height over the player's (taller = stronger),
        /// × (1 − reduction) for a female enemy, each scaling only while switched on.
        /// </summary>
        public static float Factor(float difficulty, bool byHeight, float npcHeight, float playerHeight, bool byGender, bool female, float femaleReductionPercent)
        {
            var factor = Math.Max(0f, difficulty) / 50f;
            if (byHeight && npcHeight > 0f && playerHeight > 0f)
            {
                factor *= npcHeight / playerHeight;
            }
            if (byGender && female)
            {
                factor *= 1f - (Math.Min(100f, Math.Max(0f, femaleReductionPercent)) / 100f);
            }
            return factor;
        }
    }

    /// <summary>
    /// What the duel star shows, eased over a few frames: who is ahead (the round's advantage) and how much of the push
    /// goes sideways (green to gold). The round's own values jump: the push direction flips between sideways and forward
    /// from one frame to the next when the controller moves diagonally or hovers at the dead zone, and every new round
    /// starts even. Shown raw, the star flickered between green and gold and snapped back to white at each round
    /// (2026-11-30). A step without a push keeps the last direction.
    /// </summary>
    public sealed class DuelStarLook
    {
        /// <summary>Time constant of the easing: 63 % of a change shows after this, 95 % after three times it.</summary>
        public const float Seconds = 0.08f;

        public float Advantage { get; private set; }

        /// <summary>0 = pushing forward (green), 1 = sideways (gold).</summary>
        public float Sideways { get; private set; }

        public void Reset(float advantage = 0f, float sideways = 0f)
        {
            Advantage = advantage;
            Sideways = sideways;
        }

        public void Update(float dt, float advantage, bool pushing, bool sideways)
        {
            if (dt <= 0f)
            {
                return;
            }
            var k = 1f - (float)Math.Exp(-dt / Seconds);
            Advantage += (advantage - Advantage) * k;
            if (pushing)
            {
                Sideways += ((sideways ? 1f : 0f) - Sideways) * k;
            }
        }
    }
}
