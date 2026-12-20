using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DMCS.Core;
using ThunderRoad;
using UnityEngine;

namespace DMCS
{
    /// <summary>
    /// Clash of Might (blade lock). An NPC's big swing (long wind-up, read from the running AttackMotion at
    /// AttackStage.WindUp) flashes at the middle of its blade; when the strike starts and the NPC is in reach, the
    /// player's blade near the flash and roughly at a right angle to the swing, time slows down until the swing ends.
    /// A block at the flash point: in the Simple mode the enemy's sword flies away; in the On mode the blades lock and
    /// the player winds the enemy's blade out (a big arc over it or small circles of the tip), presses it against the
    /// enemy's forearm or forces it open, while the enemy winds back (ClashBind, Nadi 2026-12-02, reworked 2026-12-03), then wins (disarm, stagger or kneel, Adrenaline) or loses (disarm
    /// and/or hit).
    /// </summary>
    public static class ClashOfMight
    {
        private const string Channel = "Clash";
        private const string ShaderName = "Universal Render Pipeline/Particles/Unlit";
        private const float GlintSize = 0.3f;
        private const int GlintTextureSize = 128;

        public static readonly FeatureToggle Toggle = new FeatureToggle(DmcsCategories.ClashOfMight, ClashModes.IsActive(ClashModes.Default), Dmcs.Log);

        private static string _mode = ClashModes.Default;
        private static readonly System.Random Dice = new System.Random();
        private static ClashBind _bind;
        private static readonly ClashClock Clock = new ClashClock();
        private static float _nextHaptic;

        /// <summary>The enemy's winding speed (degrees per second) for this lock, after difficulty, height and gender.</summary>
        private static float _enemyRate;

        /// <summary>The way the enemy winds: 1 or −1 around the player's blade.</summary>
        private static float _enemyWindSign = 1f;

        /// <summary>The enemy blade's axis and a reference square to it, in the enemy weapon's own space (the arc is measured there).</summary>
        private static Vector3 _windAxisLocal;
        private static Vector3 _windReferenceLocal;

        /// <summary>The big arc over the enemy's blade and the tip's small circles (ClashArc, ClashCircle).</summary>
        private static readonly ClashArc Arc = new ClashArc();
        private static readonly ClashCircle Circle = new ClashCircle();

        /// <summary>The enemy blade's angle to its forearm when the blades locked (NaN: unknown).</summary>
        private static float _forearmAtLock = float.NaN;
        private static ConfigurableJoint _hold;
        private static Vector3 _lockOnEnemyBlade;

        /// <summary>"In front of the enemy's blade" (towards the player, square to the blade) in the enemy weapon's own space; null: no side.</summary>
        private static Vector3? _lockFront;

        /// <summary>The player's blade got behind the enemy's: the two weapons pass through each other until it is back in front.</summary>
        private static bool _letThrough;

        /// <summary>Push through (ClashPushThrough): armed once the bind settled; then the plane his blade stood in, in the world.</summary>
        private static readonly ClashPushThrough Push = new ClashPushThrough();

        /// <summary>The part of him the locked weapon reached (a push into his hand or body); null: past his blade.</summary>
        private static string _pushInto;

        /// <summary>
        /// Wound out to the end (ClashWindOut): his sword, out of his hand, rides on the player's blade until the sweep stops,
        /// then flies along the sweep.
        /// </summary>
        private static readonly ClashWindOut WindOut = new ClashWindOut();
        private static Item _carried;
        private static Item _carrier;
        private static FixedJoint _carryJoint;
        private static Vector3 _carryBladeDir;
        private static Vector3 _carryFling;
        private static string _carryWho;
        private static float _carryLast;

        /// <summary>The two swords pass through each other while one rides on the other, and a little after (no kick apart).</summary>
        private static float _carryIgnoreUntil;
        private const float CarryIgnoreAfter = 0.5f;
        private static readonly List<(float At, float Strength, RagdollHand Hand)> CueTicks = new List<(float At, float Strength, RagdollHand Hand)>();
        private static readonly Dictionary<WavData, AudioClip> DarkMessiahClips = new Dictionary<WavData, AudioClip>();

        private static readonly ClashTelegraph<int> Telegraph = new ClashTelegraph<int>(ClashSettings.JudgeWindow);
        private static readonly Dictionary<int, Flash> Flashes = new Dictionary<int, Flash>();

        /// <summary>Stars whose swing or clash is over, fading out where they are (Glint.FadeOut).</summary>
        private static readonly List<FadingStar> Fading = new List<FadingStar>();
        private static readonly ClashLock Lock = new ClashLock();

        /// <summary>Whether the blades are locked now, and where (for diagnostics and probes).</summary>
        internal static bool IsLocked => Lock.IsLocked;

        /// <summary>The blades are locked with this NPC right now.</summary>
        internal static bool IsLockedWith(Creature npc) => npc != null && Lock.IsLocked && _lockNpc == npc.GetInstanceID();

        internal static Vector3? LockPoint => Lock.IsLocked && _lockFlash != null && _lockFlash.Weapon != null ? LockPointNow() : (Vector3?)null;
        private static int _lockNpc;

        /// <summary>The player's weapon's collision detection before the lock (restored when it ends).</summary>
        private static CollisionDetectionMode _lockDetection;

        /// <summary>The enemy whose sword goes into both hands (Clash Enemy Both Hands): the locked one, or none. Reused, no allocation per frame.</summary>
        private static readonly (int, Creature, Item, RagdollHand)[] LockedGrip = new (int, Creature, Item, RagdollHand)[1];

        private static readonly (int, Creature, Item, RagdollHand)[] NoLock = new (int, Creature, Item, RagdollHand)[0];
        private static Flash _lockFlash;
        private static Item _lockItem;
        private static RagdollHand _lockHand;
        private static float _lockAnimatorSpeed = 1f;

        /// <summary>
        /// The locked enemy's brain is held the way the game holds a cowering NPC (BrainModuleFear.Panic, as
        /// AdrenalineCritical.KneelAlive does): incapacitated, its behaviour tree reset and paused. The lock used to stop
        /// only its animator; its brain went on. Headset 2026-12-07 and -09: 0.25 s after the parry the game's riposte began
        /// (BrainModuleMelee.TriggerAttack -> PerformAttack, a "CounterSwing..." in every lock), which flashed, sounded and
        /// slowed time a second time inside the lock. With only its melee switched off (2a31076) the tree turned to other
        /// things and Nadi saw the enemy walk away during the lock (2026-12-09). Incapacitated, PerformAttack gives up after
        /// its delay (CheckBasics), BrainModuleMove stops and nothing new starts. What it was before is given back in EndLock.
        /// </summary>
        private static Brain _lockBrain;
        private static bool _lockWasIncapacitated;
        private static bool _lockUpdatedTree = true;

        /// <summary>Where the locked enemy stood and faced when the blades locked (Debug: how far it moved and turned since).</summary>
        private static Vector3 _lockNpcPosition;
        private static Quaternion _lockNpcRotation;
        private static float _lockMass;
        private static bool _hooked;
        private static Material _material;
        private static Texture2D _texture;
        private static bool _shaderMissingLogged;
        private static bool _timeOwned;
        private static bool _waitLogged;
        private static float _timeScale;
        private static float _timeEndsAt;
        private const int SoundRate = 48000;
        private static readonly Dictionary<string, System.Threading.Tasks.Task<float[]>> SoundTasks = new Dictionary<string, System.Threading.Tasks.Task<float[]>>();
        private static readonly Dictionary<string, AudioClip> SoundClips = new Dictionary<string, AudioClip>();
        private static GameObject _audioHost;
        private static AudioSource _audio;
        private static AudioSource _darkMessiahAudio;

        [ModOption(
            name = ClashModes.ModeName,
            tooltip = "Off. Simple: block exactly where an enemy's blade flashes and its sword flies away. On: the blades lock and you push against the enemy over a few rounds.",
            valueSourceName = nameof(ModeValues),
            category = DmcsCategories.ClashOfMight,
            categoryOrder = DmcsCategories.ClashOfMightOrder,
            order = 0)]
        public static string Mode
        {
            get => _mode;
            set
            {
                var mode = ClashModes.Normalize(value);
                if (mode == _mode)
                {
                    return;
                }
                _mode = mode;
                Dmcs.Log.Debug(Channel, "mode " + mode);
                if (!ClashModes.Locks(mode))
                {
                    EndLock(Lock.Break(), "mode " + mode);
                }
                Toggle.Set(ClashModes.IsActive(mode));
            }
        }

        public static ModOptionString[] ModeValues() => ClashModes.All.Select(v => new ModOptionString(v, v)).ToArray();

        [ModOption(name = ClashBindSettings.MinDurationName, tooltip = "How long (s) a blade lock lasts at least before you can win it. Wins you reach sooner count once the time is up. The enemy can still win any time. 0: off.", valueSourceName = nameof(MinDurationValues), category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 22)]
        [ModOptionSlider]
        public static float MinDuration { get; set; } = ClashBindSettings.MinDuration.Default;

        [ModOption(name = ClashFightSettings.DifficultyName, tooltip = "How fast and hard enemies wind in a blade lock. 0: not at all; 50: some; 100: twice as fast; 200: you hardly have a chance.", valueSourceName = nameof(DifficultyValues), category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 23)]
        [ModOptionSlider]
        public static float Difficulty { get; set; } = ClashFightSettings.Difficulty.Default;

        [ModOption(name = ClashFightSettings.ScalesWithHeightName, tooltip = "Taller enemies than you wind faster, smaller ones slower (in proportion to their height).", category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 24)]
        public static bool ScalesWithHeight { get; set; } = ClashFightSettings.DefaultScalesWithHeight;

        [ModOption(name = ClashFightSettings.ScalesWithGenderName, tooltip = "Female enemies wind slower (by the reduction below).", category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 25)]
        public static bool ScalesWithGender { get; set; } = ClashFightSettings.DefaultScalesWithGender;

        [ModOption(name = ClashFightSettings.FemaleStrengthName, tooltip = "How much weaker (percent) a female enemy winds. Women have about 40-60 % of men's upper-body strength.", valueSourceName = nameof(FemaleStrengthValues), category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 26)]
        [ModOptionSlider]
        public static float FemaleStrength { get; set; } = ClashFightSettings.FemaleStrength.Default;

        [ModOption(name = ClashBindSettings.WindArcName, tooltip = "Sweep your blade in a big arc over the enemy's blade, either way, to wind it out of his hand. How far the sweep must go (degrees). Keep the blades touching.", valueSourceName = nameof(WindArcValues), category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 27)]
        [ModOptionSlider]
        public static float WindArc { get; set; } = ClashBindSettings.WindArc.Default;

        [ModOption(name = ClashBindSettings.CircleAngleName, tooltip = "Or keep your hands still and draw small circles with your tip, close to his blade. How much circling winds his sword out (degrees, 360 = one circle).", valueSourceName = nameof(CircleAngleValues), category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 28)]
        [ModOptionSlider]
        public static float CircleAngle { get; set; } = ClashBindSettings.CircleAngle.Default;

        [ModOption(name = ClashBindSettings.PushThroughName, tooltip = "Or push your blade through his, towards his body, and hold it there: he lets go of his sword. How far past his blade you must push (m). Reaching his hand or body counts too. 0: off.", valueSourceName = nameof(PushThroughValues), category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 30)]
        [ModOptionSlider]
        public static float PushThrough { get; set; } = ClashBindSettings.PushThrough.Default;

        [ModOption(name = ClashBindSettings.LeverAngleName, tooltip = "Or force his blade open, away from his forearm, by this much (degrees) to beat his arm and win.", valueSourceName = nameof(LeverAngleValues), category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 31)]
        [ModOptionSlider]
        public static float LeverAngle { get; set; } = ClashBindSettings.LeverAngle.Default;

        [ModOption(name = ClashBindSettings.EnemyWindSpeedName, tooltip = "How fast the enemy winds your blade at difficulty 50. At 60 you lose after 4.5 seconds if you do nothing. Winding yourself holds him back. 0: he never winds.", valueSourceName = nameof(EnemyWindSpeedValues), category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 32)]
        [ModOptionSlider]
        public static float EnemyWindSpeed { get; set; } = ClashBindSettings.EnemyWindSpeed.Default;

        [ModOption(name = ClashBindSettings.EnemyWindForceName, tooltip = "How hard (N·m) the enemy turns its weapon while it winds, at difficulty 50: what you feel of it. 0: it only counts.", valueSourceName = nameof(EnemyWindForceValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.ClashOfMightOrder * 100 + 30)]
        [ModOptionSlider]
        public static float EnemyWindForce { get; set; } = ClashBindSettings.EnemyWindForce.Default;

        [ModOption(name = ClashBindSettings.ContactDistanceName, tooltip = "The blades count as touching up to this distance (m).", valueSourceName = nameof(ContactDistanceValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.ClashOfMightOrder * 100 + 31)]
        [ModOptionSlider]
        public static float ContactDistance { get; set; } = ClashBindSettings.ContactDistance.Default;

        [ModOption(name = ClashBindSettings.ContactGraceName, tooltip = "How long (s) the blades may part without your winding starting over.", valueSourceName = nameof(ContactGraceValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.ClashOfMightOrder * 100 + 32)]
        [ModOptionSlider]
        public static float ContactGrace { get; set; } = ClashBindSettings.ContactGrace.Default;

        [ModOption(name = ClashBindSettings.WindToTheEndName, tooltip = "When you wind his sword out, it comes along on your blade and only flies off when your sweep stops. Off: it flies the moment you have wound far enough.", category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = (DmcsCategories.ClashOfMightOrder * 100) + 33)]
        public static bool WindToTheEnd { get; set; } = ClashBindSettings.DefaultWindToTheEnd;

        [ModOption(name = ClashTwoHandsSettings.EnabledName, tooltip = "In a blade lock, an enemy with a free hand takes its sword in both hands.", category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 33)]
        public static bool EnemyBothHands { get; set; } = ClashTwoHandsSettings.DefaultEnabled;

        [ModOption(name = ClashTwoHandsSettings.HandSpacingName, tooltip = "How far apart (m) the enemy's two hands sit. On a short handle the second hand holds the pommel.", valueSourceName = nameof(EnemyHandSpacingValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.ClashOfMightOrder * 100 + 33)]
        [ModOptionSlider]
        public static float EnemyHandSpacing { get; set; } = ClashTwoHandsSettings.HandSpacing.Default;

        [ModOption(name = ClashTwoHandsSettings.BlendName, tooltip = "How long (s) the enemy's second hand takes to reach the handle and to let go.", valueSourceName = nameof(EnemyGripBlendValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.ClashOfMightOrder * 100 + 34)]
        [ModOptionSlider]
        public static float EnemyGripBlend { get; set; } = ClashTwoHandsSettings.Blend.Default;

        public static ModOptionFloat[] EnemyHandSpacingValues() => Floats(ClashTwoHandsSettings.HandSpacing, "0.00", " m");

        public static ModOptionFloat[] EnemyGripBlendValues() => Floats(ClashTwoHandsSettings.Blend, "0.00", " s");

        [ModOption(name = ClashFightSettings.WinDisarmsName, tooltip = "Clash: forcing his blade open (Clash Lever Angle) knocks his sword away too. Off: he staggers or kneels. Winding it out always disarms; pressing it against his forearm always staggers him. Needs All Disarms.", category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 35)]
        public static bool WinDisarms { get; set; } = ClashFightSettings.DefaultWinDisarms;

        [ModOption(name = ClashFightSettings.WinKneelChanceName, tooltip = "Chance (percent) that a beaten enemy goes down on its knees and you can execute it. Otherwise it staggers.", valueSourceName = nameof(WinKneelChanceValues), category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 36)]
        [ModOptionSlider]
        public static float WinKneelChance { get; set; } = ClashFightSettings.WinKneelChance.Default;

        [ModOption(name = ClashFightSettings.LoseOutcomeName, tooltip = "What a lost blade lock costs you: your weapon flies away, you take a hit, both, or nothing.", valueSourceName = nameof(LoseOutcomeValues), category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 37)]
        public static string LoseOutcome { get; set; } = ClashFightSettings.DefaultLoseOutcome;

        [ModOption(name = ClashFightSettings.LoseDamageName, tooltip = "Health you lose with the hit of a lost blade lock (you have 100).", valueSourceName = nameof(LoseDamageValues), category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 38)]
        [ModOptionSlider]
        public static float LoseDamage { get; set; } = ClashFightSettings.LoseDamage.Default;

        [ModOption(name = ClashFightSettings.HapticsName, tooltip = "Strength of the vibration in your weapon hand during a blade lock (it grows as the enemy winds your blade).", valueSourceName = nameof(HapticsValues), category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 39)]
        [ModOptionSlider]
        public static float Haptics { get; set; } = ClashFightSettings.Haptics.Default;

        [ModOption(name = ClashFightSettings.DuelStarName, tooltip = "The star at the crossed blades shows who is closer to winning: green and bigger when you are, red when the enemy is.", category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 40)]
        public static bool DuelStar { get; set; } = ClashFightSettings.DefaultDuelStar;

        [ModOption(name = ClashFightSettings.OutcomeCuesName, tooltip = "A won blade lock throws sparks with a victory sound and three strong beats in your hand; a lost one gives a dull thud and a long rumble.", category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 41)]
        public static bool OutcomeCues { get; set; } = ClashFightSettings.DefaultOutcomeCues;

        [ModOption(name = ClashFightSettings.DarkMessiahSoundsName, tooltip = "Dark Messiah's own blade lock and disarm sounds, read from your Dark Messiah install (never shipped). Falls back to Blade & Sorcery's sounds when it is not found.", category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 42)]
        public static bool DarkMessiahSounds
        {
            get => _darkMessiahSounds;
            set
            {
                _darkMessiahSounds = value;
                if (value)
                {
                    DarkMessiahAssets.Begin();
                }
            }
        }

        private static bool _darkMessiahSounds = ClashFightSettings.DefaultDarkMessiahSounds;

        public static ModOptionFloat[] DifficultyValues() => Floats(ClashFightSettings.Difficulty, "0", "");

        public static ModOptionFloat[] FemaleStrengthValues() => Floats(ClashFightSettings.FemaleStrength, "0", " %");

        public static ModOptionFloat[] WindArcValues() => Floats(ClashBindSettings.WindArc, "0", "°");

        public static ModOptionFloat[] CircleAngleValues() => Floats(ClashBindSettings.CircleAngle, "0", "°");

        public static ModOptionFloat[] PushThroughValues() => Floats(ClashBindSettings.PushThrough, "0.00", " m");

        public static ModOptionFloat[] MinDurationValues() => Floats(ClashBindSettings.MinDuration, "0.0", " s");

        public static ModOptionFloat[] LeverAngleValues() => Floats(ClashBindSettings.LeverAngle, "0", "°");

        public static ModOptionFloat[] EnemyWindSpeedValues() => Floats(ClashBindSettings.EnemyWindSpeed, "0", "°/s");

        public static ModOptionFloat[] EnemyWindForceValues() => Floats(ClashBindSettings.EnemyWindForce, "0", " N·m");

        public static ModOptionFloat[] ContactDistanceValues() => Floats(ClashBindSettings.ContactDistance, "0.00", " m");

        public static ModOptionFloat[] ContactGraceValues() => Floats(ClashBindSettings.ContactGrace, "0.00", " s");

        public static ModOptionFloat[] WinKneelChanceValues() => Floats(ClashFightSettings.WinKneelChance, "0", " %");

        public static ModOptionString[] LoseOutcomeValues() => ClashLoseOutcomes.All.Select(v => new ModOptionString(v, v)).ToArray();

        public static ModOptionFloat[] LoseDamageValues() => Floats(ClashFightSettings.LoseDamage, "0", "");

        public static ModOptionFloat[] HapticsValues() => Floats(ClashFightSettings.Haptics, "0.0", "");

        [ModOption(name = ClashSettings.OnlySwordsName, tooltip = "Only enemies with a sword flash. Off: any blade that cuts.", category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 1)]
        public static bool OnlySwords { get; set; } = ClashSettings.DefaultOnlySwords;

        [ModOption(name = ClashSettings.MinWindUpName, tooltip = "How long (seconds) an enemy must wind up for its swing to flash. Plain swings take 0.13–0.37 s, big ones 0.40–0.77 s.", valueSourceName = nameof(MinWindUpValues), category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 2)]
        [ModOptionSlider]
        public static float MinWindUp { get; set; } = ClashSettings.MinWindUp.Default;

        [ModOption(name = ClashSettings.SlowMoName, tooltip = "Time slows when a flashing swing comes and your blade is ready to block it.", category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 3)]
        public static bool SlowMo { get; set; } = ClashSettings.DefaultSlowMo;

        [ModOption(name = ClashSettings.SlowMoScaleName, tooltip = "World speed during the clash slow-motion.", valueSourceName = nameof(SlowMoScaleValues), category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 4)]
        [ModOptionSlider]
        public static float SlowMoScale { get; set; } = ClashSettings.SlowMoScale.Default;

        [ModOption(name = ClashSettings.NpcReachName, tooltip = "How close (m) the enemy must be for the slow-motion.", valueSourceName = nameof(NpcReachValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.ClashOfMightOrder * 100 + 5)]
        [ModOptionSlider]
        public static float NpcReach { get; set; } = ClashSettings.NpcReach.Default;

        [ModOption(name = ClashSettings.FlashAtTopName, tooltip = "The blade flashes when the enemy has raised it all the way, just before the strike, like sunlight caught on it. Off: as soon as the wind-up starts (more warning).", category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.ClashOfMightOrder * 100 + 22)]
        public static bool FlashAtTop { get; set; } = ClashSettings.DefaultFlashAtTop;

        [ModOption(name = ClashSettings.WeaponWeightName, tooltip = "How much heavier your weapon gets while the blades are locked, so you cannot just push through.", valueSourceName = nameof(WeaponWeightValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.ClashOfMightOrder * 100 + 10)]
        [ModOptionSlider]
        public static float WeaponWeight { get; set; } = ClashSettings.WeaponWeight.Default;

        [ModOption(name = ClashSettings.HoldBladeName, tooltip = "Your blade stays where the blades met for the whole lock, however hard you swung into it. Off: only its weight holds it back.", category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 11)]
        public static bool HoldBlade { get; set; } = ClashSettings.DefaultHoldBlade;

        [ModOption(name = ClashSettings.HoldStyleName, tooltip = "Spring: your held blade gives a little and springs back to where the blades met. Hard: it stops dead.", valueSourceName = nameof(HoldStyleValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.ClashOfMightOrder * 100 + 12)]
        public static string HoldStyle { get; set; } = ClashSettings.DefaultHoldStyle;

        [ModOption(name = ClashSettings.HoldSlackName, tooltip = "How far (m) your held blade moves freely around the point where the blades met before the hold catches it. 0: not at all.", valueSourceName = nameof(HoldSlackValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.ClashOfMightOrder * 100 + 13)]
        [ModOptionSlider]
        public static float HoldSlack { get; set; } = ClashSettings.HoldSlack.Default;

        [ModOption(name = ClashSettings.HoldSpringName, tooltip = "Spring style: how firmly the spring pulls your blade back. Higher is firmer.", valueSourceName = nameof(HoldSpringValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.ClashOfMightOrder * 100 + 14)]
        [ModOptionSlider]
        public static float HoldSpring { get; set; } = ClashSettings.HoldSpring.Default;

        [ModOption(name = ClashSettings.HoldSpringDampingName, tooltip = "Spring style: how quickly the spring settles. 0: it bounces a while. 1: no bounce.", valueSourceName = nameof(HoldSpringDampingValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.ClashOfMightOrder * 100 + 15)]
        [ModOptionSlider]
        public static float HoldSpringDamping { get; set; } = ClashSettings.HoldSpringDamping.Default;

        [ModOption(name = ClashSettings.HoldRotationName, tooltip = "Your held blade also cannot turn around the point where the blades met. Off: it can.", category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.ClashOfMightOrder * 100 + 16)]
        public static bool HoldRotation { get; set; } = ClashSettings.DefaultHoldRotation;

        [ModOption(name = ClashSettings.HoldBrieflyName, tooltip = "Hold your blade only for the first moment of the lock, to catch your swing. After that only its weight holds it back.", category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.ClashOfMightOrder * 100 + 17)]
        public static bool HoldBriefly { get; set; } = ClashSettings.DefaultHoldBriefly;

        [ModOption(name = ClashSettings.HoldTimeName, tooltip = "How long (s) the hold lasts with Clash Hold Briefly.", valueSourceName = nameof(HoldTimeValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.ClashOfMightOrder * 100 + 18)]
        [ModOptionSlider]
        public static float HoldTime { get; set; } = ClashSettings.HoldTime.Default;


        [ModOption(name = ClashSettings.KeepInFrontName, tooltip = "If your blade slips past the enemy's blade during a lock, it is let back through to your side. Off: it stays where it ended up.", category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = (DmcsCategories.ClashOfMightOrder * 100) + 19)]
        public static bool KeepInFront { get; set; } = ClashSettings.DefaultKeepInFront;

        public static ModOptionFloat[] WeaponWeightValues() => Floats(ClashSettings.WeaponWeight, "0", "x");

        public static ModOptionString[] HoldStyleValues() => ClashHold.Styles.Select(v => new ModOptionString(v, v)).ToArray();

        public static ModOptionFloat[] HoldSlackValues() => Floats(ClashSettings.HoldSlack, "0.00", " m");

        public static ModOptionFloat[] HoldSpringValues() => Floats(ClashSettings.HoldSpring, "0.0", "");

        public static ModOptionFloat[] HoldSpringDampingValues() => Floats(ClashSettings.HoldSpringDamping, "0.0", "");

        public static ModOptionFloat[] HoldTimeValues() => Floats(ClashSettings.HoldTime, "0.00", " s");

        [ModOption(name = ClashSettings.FlashSoundName, tooltip = "Sound when an enemy's blade flashes. DMCS 1 is modelled on Sekiro's perilous-attack cue; DMCS 2 is a short one, DMCS 3 a darker one, DMCS 4 a bright one. Combines with the game sound below.", valueSourceName = nameof(FlashSoundValues), category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 19)]
        public static string FlashSoundStyle { get; set; } = ClashSettings.DefaultFlashSound;

        [ModOption(name = ClashSettings.FlashGameSoundName, tooltip = "One of Blade & Sorcery's own sounds with the flash (Metal Hit also sparks). Plays together with the sound above.", valueSourceName = nameof(FlashGameSoundValues), category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 20)]
        public static string FlashGameSound { get; set; } = ClashSettings.DefaultFlashGameSound;

        [ModOption(name = ClashSettings.FlashSoundVolumeName, tooltip = "Volume of the DMCS flash sound.", valueSourceName = nameof(FlashSoundVolumeValues), category = DmcsCategories.ClashOfMight, categoryOrder = DmcsCategories.ClashOfMightOrder, order = 21)]
        [ModOptionSlider]
        public static float FlashSoundVolume { get; set; } = ClashSettings.FlashSoundVolume.Default;

        public static ModOptionString[] FlashSoundValues() => FlashSound.Styles.Select(v => new ModOptionString(v, v)).ToArray();

        public static ModOptionString[] FlashGameSoundValues() => ClashSettings.GameSounds.Select(v => new ModOptionString(v, v)).ToArray();

        public static ModOptionFloat[] FlashSoundVolumeValues() => Floats(ClashSettings.FlashSoundVolume, "0.00", "");

        public static ModOptionFloat[] MinWindUpValues() => Floats(ClashSettings.MinWindUp, "0.00", " s");

        public static ModOptionFloat[] SlowMoScaleValues() => Floats(ClashSettings.SlowMoScale, "0.00", "x");

        public static ModOptionFloat[] NpcReachValues() => Floats(ClashSettings.NpcReach, "0.00", " m");

        public static void Start()
        {
            Toggle.Changed -= OnToggle;
            Toggle.Changed += OnToggle;
            if (_hooked)
            {
                return;
            }
            EventManager.onCreatureAttacking += OnCreatureAttacking;
            EventManager.onCreatureAttackParry += OnParry;
            EventManager.onCreatureHit += OnCreatureHit;
            _hooked = true;
        }

        public static void Stop()
        {
            Toggle.Changed -= OnToggle;
            if (_hooked)
            {
                EventManager.onCreatureAttacking -= OnCreatureAttacking;
                EventManager.onCreatureAttackParry -= OnParry;
                EventManager.onCreatureHit -= OnCreatureHit;
                _hooked = false;
            }
            ResetAll();
        }

        /// <summary>Level unloading or feature off: flashes gone, our slow-motion ended.</summary>
        public static void ResetAll()
        {
            // Every star goes at once (feature off, level unload): wanted, not a glitch.
            FrameWatch.Expect();
            EndLock(Lock.Break(), "reset");
            EndCarry("reset", fly: false);
            RestoreCarryCollision();
            foreach (var id in Telegraph.Clear())
            {
                RemoveFlash(id, fade: false);
            }
            foreach (var id in Flashes.Keys.ToList())
            {
                RemoveFlash(id, fade: false);
            }
            foreach (var star in Fading)
            {
                star.Destroy();
            }
            Fading.Clear();
            CueTicks.Clear();
            ClashEnemyGrip.ReleaseAll();
            EndTime();
        }

        public static void Update()
        {
            UpdateLock();
            UpdateCarry();
            PlayCueTicks();
            if (_timeOwned && Time.unscaledTime >= _timeEndsAt)
            {
                if (!_waitLogged)
                {
                    Dmcs.Log.Debug(Channel, "slow-motion cap reached");
                }
                EndTime();
            }
            var cam = Player.local != null && Player.local.head != null ? Player.local.head.cam : null;
            UpdateFading(cam);
            var locked = Lock.IsLocked && _lockFlash != null;
            if (locked || ClashEnemyGrip.Active)
            {
                if (locked)
                {
                    LockedGrip[0] = (_lockNpc, _lockFlash.Npc, _lockFlash.Weapon, _lockFlash.Hand);
                }
                ClashEnemyGrip.Sync(locked ? LockedGrip : NoLock, EnemyBothHands, EnemyHandSpacing, EnemyGripBlend);
            }
            if (Flashes.Count == 0)
            {
                return;
            }
            foreach (var pair in Flashes.ToList())
            {
                var flash = pair.Value;
                if (flash.Weapon == null || flash.Glint == null || flash.Weapon.mainHandler == null)
                {
                    Telegraph.Ended(pair.Key);
                    RemoveFlash(pair.Key);
                    continue;
                }
                if (!flash.ShownAt.HasValue)
                {
                    var tip = flash.TipHeight();
                    if (flash.Top == null || (tip.HasValue && flash.Top.Sample(Time.time - flash.WindUpAt, tip.Value)))
                    {
                        Show(flash);
                    }
                }
                var now = Time.unscaledTime;
                var age = flash.ShownAt.HasValue ? now - flash.ShownAt.Value : 0f;
                // In a lock the star glides to the crossed blades and shows who is ahead in the round (Clash Duel Star),
                // eased over a few frames (DuelStarLook): the round's own values jump.
                var duel = DuelStar && Lock.IsLocked && pair.Key == _lockNpc && _bind != null;
                if (duel && !flash.DuelSince.HasValue)
                {
                    flash.DuelSince = now;
                    flash.Look.Reset();
                }
                else if (!duel)
                {
                    flash.DuelSince = null;
                }
                var glide = duel ? Glint.Glide(now - flash.DuelSince.Value) : 0f;
                if (duel)
                {
                    flash.Look.Update(Time.unscaledDeltaTime, _bind.Advantage, false, false);
                }
                var advantage = duel ? flash.Look.Advantage : 0f;
                flash.Glint.transform.position = duel ? Vector3.Lerp(flash.Point, LockPointNow(), glide) : flash.Point;
                flash.Glint.transform.localScale = Vector3.one * (GlintSize * Glint.Scale(age) * (duel ? ClashDuelSignal.Size(advantage) : 1f));
                Face(flash.Glint.transform, cam, age);
                var (r, g, b) = ClashDuelSignal.Tint(advantage, duel ? flash.Look.Sideways : 0f);
                // In a lock the star is at full brightness: it rises from where its pulse was over the glide.
                var alpha = duel ? Mathf.Lerp(Glint.Pulse(age), 1f, glide) : Glint.Pulse(age);
                flash.Colour = new Color(r, g, b, alpha);
                flash.Renderer.material.SetColor("_BaseColor", flash.Colour);
            }
        }

        /// <summary>Frame watch: every clash star as it is in the scene right before the frame is drawn.</summary>
        internal static void Observe(GlitchWatch watch)
        {
            foreach (var flash in Flashes.Values)
            {
                if (flash.Glint != null)
                {
                    var a = flash.Glint.activeInHierarchy && flash.Renderer != null ? flash.Renderer.material.GetColor("_BaseColor").a : 0f;
                    watch.See(flash.Glint.GetInstanceID(), "clash star", a, WatchedFades.GlintRise, WatchedFades.GlintFall);
                }
            }
            foreach (var star in Fading)
            {
                if (star.Glint != null)
                {
                    var a = star.Glint.activeInHierarchy && star.Renderer != null ? star.Renderer.material.GetColor("_BaseColor").a : 0f;
                    watch.See(star.Glint.GetInstanceID(), "clash star", a, WatchedFades.GlintRise, WatchedFades.GlintFall);
                }
            }
        }

        /// <summary>The star faces the camera and turns slowly so its rays glitter.</summary>
        private static void Face(Transform star, Camera cam, float age)
        {
            if (cam != null)
            {
                star.rotation = Quaternion.LookRotation(star.position - cam.transform.position) * Quaternion.Euler(0f, 0f, Glint.SpinDegrees(age));
            }
        }

        private static void UpdateFading(Camera cam)
        {
            var now = Time.unscaledTime;
            for (var i = Fading.Count - 1; i >= 0; i--)
            {
                var star = Fading[i];
                var level = Glint.FadeOut(now - star.Since);
                if (star.Glint == null || level <= 0f)
                {
                    star.Destroy();
                    Fading.RemoveAt(i);
                    continue;
                }
                Face(star.Glint.transform, cam, now - star.ShownAt);
                star.Renderer.material.SetColor("_BaseColor", new Color(star.Colour.r, star.Colour.g, star.Colour.b, star.Colour.a * level));
            }
        }

        /// <summary>Each physics step: judge the slow-motion of every swing that just started its strike.</summary>
        public static void FixedUpdate()
        {
            if (!Toggle.Enabled)
            {
                return;
            }
            WindEnemyBlade();
            if (Flashes.Count == 0)
            {
                return;
            }
            var now = Time.unscaledTime;
            foreach (var pair in Flashes.ToList())
            {
                var id = pair.Key;
                if (Telegraph.IsJudging(id, now))
                {
                    var verdict = Judge(pair.Value);
                    if (Telegraph.Verdict(id, verdict, now))
                    {
                        StartTime(pair.Value);
                    }
                }
                var over = Telegraph.JudgingOver(id, now);
                if (over.HasValue)
                {
                    Dmcs.Log.Debug(Channel, "no slow-motion for " + pair.Value.NpcName + "'s swing: " + over.Value + " (" + pair.Value.LastDetail + ")");
                }
            }
        }

        private static void OnToggle(bool enabled)
        {
            if (!enabled)
            {
                ResetAll();
            }
        }

        private static void OnCreatureAttacking(Creature attacker, Creature target, Transform targetTransform,
            BrainModuleAttack.AttackType type, BrainModuleAttack.AttackStage stage)
        {
            try
            {
                if (!Toggle.Enabled || attacker == null || attacker.isPlayer || type != BrainModuleAttack.AttackType.Melee)
                {
                    return;
                }
                var id = attacker.GetInstanceID();
                switch (stage)
                {
                    case BrainModuleAttack.AttackStage.WindUp:
                        if (Lock.IsLocked && _lockNpc == id)
                        {
                            // No new flash, sound or slow-motion from the enemy whose blade is locked, and the lock's own flash
                            // stays (its brain is held in the lock; this is for an attack another path starts).
                            Dmcs.Log.Debug(Channel, attacker.name + " starts an attack inside the lock: no flash");
                            break;
                        }
                        WindUp(attacker, target, id);
                        break;
                    case BrainModuleAttack.AttackStage.Attack:
                        Telegraph.StrikeStarted(id, Time.unscaledTime);
                        if (Flashes.TryGetValue(id, out var striking) && !striking.ShownAt.HasValue)
                        {
                            // No top seen before the strike: the flash shows now at the latest.
                            Show(striking);
                        }
                        break;
                    case BrainModuleAttack.AttackStage.End:
                    case BrainModuleAttack.AttackStage.Cancel:
                        if (Lock.IsLocked && _lockNpc == id)
                        {
                            break;
                        }
                        if (Telegraph.Ended(id))
                        {
                            EndTime();
                        }
                        RemoveFlash(id);
                        break;
                }
            }
            catch (Exception ex)
            {
                Dmcs.Log.Info("Clash error: " + ex);
            }
        }

        private static void WindUp(Creature attacker, Creature target, int id)
        {
            if (Telegraph.Ended(id))
            {
                EndTime();
            }
            RemoveFlash(id);
            if (target == null || !target.isPlayer)
            {
                return;
            }
            var melee = attacker.brain.instance?.GetModule<BrainModuleMelee>(false);
            var attack = melee?.attack;
            if (attack == null)
            {
                return;
            }
            var side = attack.attackSide == Interactable.HandSide.Left ? Side.Left : Side.Right;
            var windUp = attack.GetRealStartTime(melee.GetBrainSpeedMultiplier(side));
            var thrust = ClashRules.IsThrust(attack.attackMotion == ItemModuleAI.AttackType.Thrust, attack.address);
            var weapon = attacker.equipment?.GetHeldItem(side);
            var name = attacker.name;
            if (!ClashRules.IsBigSwing(thrust, windUp, MinWindUp))
            {
                Dmcs.Log.Debug(Channel, thrust
                    ? name + " stabs " + attack.id + " (wind-up " + F(windUp) + " s, animation " + attack.address + "): a thrust, no star"
                    : name + " swings " + attack.id + " (wind-up " + F(windUp) + " s): not a big swing");
                return;
            }
            if (weapon == null)
            {
                Dmcs.Log.Debug(Channel, name + " swings " + attack.id + ": no weapon in the " + side + " hand");
                return;
            }
            if (!TryBladeMiddle(weapon, attacker.GetHand(side), out var local))
            {
                Dmcs.Log.Debug(Channel, name + " swings " + attack.id + " with " + weapon.data?.id + ": no slashing blade ("
                    + string.Join(", ", weapon.collisionHandlers.SelectMany(h => h.damagers).Where(d => d != null)
                        .Select(d => (d.data?.id ?? "?") + "/" + (d.data?.damageModifierData?.damageType.ToString() ?? "?"))) + ")");
                return;
            }
            var isSword = ClashRules.IsSword(weapon.data?.category, weapon.data?.id);
            if (!ClashRules.CanFlash(OnlySwords, isSword, true))
            {
                Dmcs.Log.Debug(Channel, name + " swings " + attack.id + " with " + weapon.data?.id + ": not a sword");
                return;
            }
            var glint = NewGlint();
            if (glint == null)
            {
                return;
            }
            Telegraph.WindUp(id);
            var flash = new Flash(attacker, weapon, attacker.GetHand(side), local, glint, Time.unscaledTime)
            {
                WindUpAt = Time.time,
                WindUpSeconds = windUp,
                Top = FlashAtTop ? new SwingTop(windUp) : null,
            };
            Flashes[id] = flash;
            Dmcs.Log.Debug(Channel, name + " winds up " + attack.id + " (" + F(windUp) + " s) with " + weapon.data?.id + ": flash" + (FlashAtTop ? " at the swing top" : string.Empty));
            if (!FlashAtTop)
            {
                Show(flash);
            }
        }

        /// <summary>The flash appears (at the swing top, or at once): its burst starts, its sound plays.</summary>
        private static void Show(Flash flash)
        {
            flash.ShownAt = Time.unscaledTime;
            var into = Time.time - flash.WindUpAt;
            Dmcs.Log.Debug(Channel, flash.NpcName + "'s blade flashes " + (flash.Top != null ? "at the swing top" : "as the wind-up starts") + " ("
                + F(into) + " of " + F(flash.WindUpSeconds) + " s)" + PlayFlashSound(flash.Point));
        }

        /// <summary>The middle of the weapon's slashing blade along handle → tip, as a point local to the weapon.</summary>
        private static bool TryBladeMiddle(Item weapon, RagdollHand hand, out Vector3 local)
        {
            local = Vector3.zero;
            var handle = hand != null && hand.grabbedHandle != null ? hand.grabbedHandle.transform.position : weapon.transform.position;
            var colliders = BladeColliders(weapon);
            if (colliders.Count == 0)
            {
                return false;
            }
            weapon.GetFurthestDamagerCollider(out _, out var tipCollider);
            var tip = tipCollider != null ? tipCollider.bounds.center : colliders[0].bounds.center;
            var axis = (tip - handle).normalized;
            if (axis == Vector3.zero)
            {
                return false;
            }
            var projections = colliders.SelectMany(Corners).Select(p => Vector3.Dot(p - handle, axis));
            var middle = ClashGeometry.MiddleOfExtent(projections);
            if (!middle.HasValue)
            {
                return false;
            }
            local = weapon.transform.InverseTransformPoint(handle + (axis * middle.Value));
            return true;
        }

        /// <summary>The weapon's blade: the colliders of its slash damagers (a damager's own collider, else its group's).</summary>
        internal static List<Collider> BladeColliders(Item weapon)
        {
            var colliders = new List<Collider>();
            foreach (var handler in weapon.collisionHandlers)
            {
                foreach (var damager in handler.damagers)
                {
                    if (damager == null || damager.data?.damageModifierData == null || damager.data.damageModifierData.damageType != DamageType.Slash)
                    {
                        continue;
                    }
                    if (damager.colliderOnly != null)
                    {
                        colliders.Add(damager.colliderOnly);
                    }
                    else if (damager.colliderGroup != null)
                    {
                        colliders.AddRange(damager.colliderGroup.colliders.Where(c => c != null));
                    }
                }
            }
            return colliders;
        }

        /// <summary>
        /// Whether the block was blade on blade: the game's collision names the collider (and its group) of each weapon that
        /// touched; each must be one of that weapon's blade colliders (BladeColliders). Without a collider the group counts
        /// when all its colliders are blade. `where` names the touching parts for the log.
        /// </summary>
        private static bool BladesMeet(CollisionInstance hit, Item theirs, Item mine, out string where)
        {
            var theirPart = Touching(hit, theirs, out var theirName);
            var myPart = Touching(hit, mine, out var myName);
            where = "your " + myName + " on its " + theirName;
            return theirPart && myPart;
        }

        internal static bool Touching(CollisionInstance hit, Item weapon, out string name)
        {
            var blade = BladeColliders(weapon);
            foreach (var collider in new[] { hit.sourceCollider, hit.targetCollider })
            {
                if (collider != null && weapon.colliderGroups.Any(g => g != null && g.colliders.Contains(collider)))
                {
                    var onBlade = blade.Contains(collider);
                    name = collider.name + (onBlade ? " (blade)" : " (not blade)");
                    return onBlade;
                }
            }
            foreach (var group in new[] { hit.sourceColliderGroup, hit.targetColliderGroup })
            {
                if (group != null && weapon.colliderGroups.Contains(group))
                {
                    var onBlade = group.colliders.Count > 0 && group.colliders.All(c => c == null || blade.Contains(c));
                    name = "group " + group.name + (onBlade ? " (blade)" : " (not blade)");
                    return onBlade;
                }
            }
            name = "unknown part";
            return false;
        }

        internal static IEnumerable<Vector3> Corners(Collider c)
        {
            var b = c.bounds;
            for (var i = 0; i < 8; i++)
            {
                yield return b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            }
        }

        private static SlowMoVerdict Judge(Flash flash)
        {
            var player = CurrentPlayer.Body;
            if (player == null)
            {
                return SlowMoVerdict.NpcTooFar;
            }
            var npcDistance = Vector3.Distance(flash.Npc.transform.position, player.transform.position);
            var twoHanded = TwoHandedWeapon(player);
            flash.LastDetail = "enemy " + F(npcDistance) + " m, " + (twoHanded != null ? "both hands on " + twoHanded.data?.id : "no weapon in both hands");
            return ClashRules.JudgeSlowMo(npcDistance, NpcReach, twoHanded != null);
        }

        /// <summary>The item the player holds with both hands (the game's own Item.IsTwoHanded), or null.</summary>
        private static Item TwoHandedWeapon(Creature player)
        {
            foreach (var hand in new[] { player.handRight, player.handLeft })
            {
                var item = hand != null && hand.grabbedHandle != null ? hand.grabbedHandle.item : null;
                if (item != null && item.IsTwoHanded())
                {
                    return item;
                }
            }
            return null;
        }

        /// <summary>The player's held blade as handle → tip; false when the hand holds nothing with a damager.</summary>
        private static bool TryPlayerBlade(RagdollHand hand, out Vector3 handle, out Vector3 tip)
        {
            handle = tip = Vector3.zero;
            var item = hand != null && hand.grabbedHandle != null ? hand.grabbedHandle.item : null;
            if (item == null)
            {
                return false;
            }
            item.GetFurthestDamagerCollider(out _, out var tipCollider);
            if (tipCollider == null)
            {
                return false;
            }
            handle = hand.grabbedHandle.transform.position;
            tip = tipCollider.bounds.center;
            return (tip - handle).sqrMagnitude > 0.0001f;
        }

        private static void StartTime(Flash flash)
        {
            if (!SlowMo)
            {
                Dmcs.Log.Debug(Channel, "block ready against " + flash.NpcName + "'s swing (" + flash.LastDetail + "); slow-motion is off");
                return;
            }
            if (_timeOwned || TimeManager.slowMotionState != TimeManager.SlowMotionState.Disabled)
            {
                Dmcs.Log.Debug(Channel, "block ready against " + flash.NpcName + "'s swing; no slow-motion: another one runs (" + TimeManager.slowMotionState + ")");
                return;
            }
            _timeScale = SlowMoScale;
            TimeManager.SetSlowMotion(true, _timeScale, AnimationCurve.EaseInOut(0f, 0f, 0.1f, 1f), Catalog.GetData<EffectData>("SpellSlowTime", false));
            _timeOwned = true;
            _timeEndsAt = Time.unscaledTime + ClashSettings.SlowMoMaxSeconds;
            Dmcs.Log.Debug(Channel, "block ready against " + flash.NpcName + "'s swing (" + flash.LastDetail + "): slow-motion " + F(_timeScale) + "x");
        }

        /// <summary>
        /// Ends our slow-motion (SlowMotionRules.End): eased back when it is still ours (the player's Focus, a critical or
        /// the game's death slow-motion may have taken over); kept while the game is paused and ended right after the pause
        /// (Update tries again each frame).
        /// </summary>
        private static void EndTime()
        {
            if (!_timeOwned)
            {
                return;
            }
            var playerGone = CurrentPlayer.Body == null || CurrentPlayer.Body.isKilled;
            var starting = TimeManager.slowMotionState == TimeManager.SlowMotionState.Starting;
            var verdict = SlowMotionRules.End(TimeManager.isPaused, playerGone, ClashRules.StillOurSlowMotion(starting, Time.timeScale, _timeScale));
            if (verdict == SlowMotionEnd.Wait)
            {
                _timeEndsAt = Mathf.Min(_timeEndsAt, Time.unscaledTime);
                if (!_waitLogged)
                {
                    _waitLogged = true;
                    Dmcs.Log.Debug(Channel, "slow-motion due to end while the game is paused: it ends after the pause");
                }
                return;
            }
            _timeOwned = false;
            _waitLogged = false;
            if (verdict == SlowMotionEnd.LeaveToOther)
            {
                Dmcs.Log.Debug(Channel, "slow-motion over; another slow-motion took over, left running");
                return;
            }
            TimeManager.SetSlowMotion(false, _timeScale, AnimationCurve.EaseInOut(0f, 0f, 0.1f, 1f));
            Dmcs.Log.Debug(Channel, "slow-motion over: time back to normal");
        }

        /// <summary>
        /// The NPC's swing hit the player's weapon (the game's own block event, raised by BrainModuleMelee when an attack
        /// hits a held weapon at more than ~1.4 m/s). At the flash point and across the swing the blades lock; anything else
        /// stays an ordinary parry.
        /// </summary>
        private static void OnParry(Creature parried, Item parriedItem, Creature parrying, Item parryingItem, CollisionInstance hit)
        {
            try
            {
                if (!Toggle.Enabled || Lock.IsLocked || parried == null || parried.isPlayer || parrying == null || !parrying.isPlayer || parryingItem == null || hit == null)
                {
                    return;
                }
                var id = parried.GetInstanceID();
                if (!Flashes.TryGetValue(id, out var flash))
                {
                    return;
                }
                if (parriedItem != null && parriedItem != flash.Weapon)
                {
                    Dmcs.Log.Debug(Channel, "you blocked " + flash.NpcName + "'s other weapon (" + parriedItem.data?.id + "), not the flashing one: an ordinary parry");
                    return;
                }
                var point = flash.Point;
                var contactToFlash = Vector3.Distance(hit.contactPoint, point);
                var hand = parryingItem.mainHandler;
                var twoHanded = parryingItem.IsTwoHanded();
                var handSpeed = hand != null ? HandSpeeds.Peak(hand.side, Parry.SpeedWindow) : 0f;
                var bladesMeet = BladesMeet(hit, flash.Weapon, parryingItem, out var where);
                var verdict = ClashRules.JudgeBlock(twoHanded, bladesMeet);
                // Contact and hand speed only for the log (the headset values): hands and blades decide (user 2026-11-24).
                var detail = (twoHanded ? "both hands" : "one hand") + " on " + parryingItem.data?.id + ", " + where + ", contact " + F(contactToFlash)
                    + " m from the flash, hand " + F(handSpeed) + " m/s";
                if (verdict != BlockVerdict.Clash)
                {
                    Dmcs.Log.Debug(Channel, "you blocked " + flash.NpcName + "'s swing: " + verdict + " (" + detail + "), an ordinary parry; a clash needs both hands on the weapon and blade on blade");
                    return;
                }
                if (!ClashModes.Locks(Mode))
                {
                    if (!DisarmStrike.Toggle.Enabled)
                    {
                        Dmcs.Log.Debug(Channel, "you blocked " + flash.NpcName + "'s swing at the star (" + detail + "): no clash disarm, All Disarms is off, an ordinary parry");
                        return;
                    }
                    SimpleDisarm(id, flash, hit, detail);
                    return;
                }
                StartLock(id, flash, parryingItem, hand, detail, hit.contactPoint);
            }
            catch (Exception ex)
            {
                Dmcs.Log.Info("Clash error: " + ex);
            }
        }

        /// <summary>
        /// The simple variant (user 2026-11-18): a block exactly at the star knocks the enemy's sword away, through Disarm
        /// Strike's path (fling away from the player, no-regrab lock, catch bonus); Clash Win adrenaline as for a won lock.
        /// </summary>
        private static void SimpleDisarm(int id, Flash flash, CollisionInstance hit, string detail)
        {
            EndTime();
            var npc = flash.Npc;
            var away = AwayFromPlayer(npc);
            Spark(hit.contactPoint);
            var disarmed = DisarmStrike.DisarmAlong(npc, flash.Hand, away, "clash, at the star", hit);
            PlayDarkMessiahDisarm(disarmed);
            Telegraph.Ended(id);
            RemoveFlash(id);
            if (!disarmed)
            {
                Dmcs.Log.Debug(Channel, "you blocked " + flash.NpcName + "'s swing at the star (" + detail + "), but it holds no weapon there any more");
                return;
            }
            Dmcs.Log.Debug(Channel, "you blocked " + flash.NpcName + "'s swing at the star (" + detail + "): its sword flies away (simple clash)");
            Adrenaline.Add(AdrenalineSource.ClashWin, flash.NpcName);
        }

        private static void StartLock(int id, Flash flash, Item item, RagdollHand hand, string detail, Vector3 contact)
        {
            EndTime();
            _lockNpc = id;
            _lockFlash = flash;
            _lockItem = item;
            _lockHand = hand;
            _lockOnEnemyBlade = flash.Weapon.transform.InverseTransformPoint(contact);
            _lockFront = FrontOf(flash.Weapon, contact);
            _lockNpcPosition = flash.Npc.transform.position;
            _lockNpcRotation = flash.Npc.transform.rotation;
            _letThrough = false;
            _lockAnimatorSpeed = flash.Npc.animator != null ? flash.Npc.animator.speed : 1f;
            if (flash.Npc.animator != null)
            {
                flash.Npc.animator.speed = 0f;
            }
            _lockBrain = flash.Npc.brain != null && flash.Npc.brain.instance != null ? flash.Npc.brain : null;
            if (_lockBrain != null)
            {
                _lockWasIncapacitated = _lockBrain.isIncapacitated;
                _lockUpdatedTree = _lockBrain.instance.updateTree;
                _lockBrain.isIncapacitated = true;
                _lockBrain.instance.tree.Reset();
                _lockBrain.instance.updateTree = false;
            }
            _lockDetection = item.physicBody != null ? item.physicBody.collisionDetectionMode : CollisionDetectionMode.Discrete;
            if (item.physicBody != null)
            {
                // A held weapon is Discrete (the game's collisionDetection.grabbed): at the lock's swing speed it moves several
                // centimetres per physics step, more than a blade is thick, and can pass through the enemy's blade. Speculative
                // CCD also catches the turning of the blade (sweep CCD only the straight motion: Unity manual).
                item.physicBody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            }
            _lockMass = item.physicBody != null ? item.physicBody.mass : 0f;
            if (item.physicBody != null)
            {
                item.physicBody.mass = _lockMass * WeaponWeight;
            }
            // After the weight: the spring is sized on the mass the blade has during the lock.
            var held = Hold(item, flash.Weapon, contact);
            var player = CurrentPlayer.Body;
            var npcHeight = flash.Npc.GetHeight();
            var playerHeight = player != null ? player.GetHeight() : 0f;
            var female = flash.Npc.data != null && flash.Npc.data.gender == CreatureData.Gender.Female;
            var factor = ClashStrength.Factor(Difficulty, ScalesWithHeight, npcHeight, playerHeight, ScalesWithGender, female, FemaleStrength);
            _enemyRate = EnemyWindSpeed * factor;
            _enemyWindSign = Dice.NextDouble() < 0.5 ? -1f : 1f;
            StartWindMeasure(flash);
            // No forearm press since 2026-12-07 (press 0): pushing through replaces it (ClashPushThrough).
            _bind = new ClashBind(new ClashBindTargets(WindArc, CircleAngle, LeverAngle, 0f, _enemyRate, ContactGrace, MinDuration), _forearmAtLock);
            Push.Reset();
            _pushInto = null;
            Clock.Start(Time.unscaledTime);
            _nextHaptic = 0f;
            Lock.Start(Clock.Elapsed);
            Spark(contact);
            PlayDarkMessiahVersus();
            Dmcs.Log.Debug(Channel, "blades locked with " + flash.NpcName + " (" + detail + "): enemy frozen, your " + item.data?.id + " "
                + WeaponWeight.ToString("0", CultureInfo.InvariantCulture) + "x heavier" + held + "; sweep " + F0(WindArc) + "° over its blade or circle the tip " + F0(CircleAngle)
                + "°, push " + F(PushThrough) + " m through it or open it by " + F0(LeverAngle) + "° (its blade at " + F0(_forearmAtLock)
                + "° to its forearm); the enemy winds " + (_enemyWindSign > 0f ? "one" : "the other") + " way at " + F0(_enemyRate)
                + "°/s (difficulty " + Difficulty.ToString("0", CultureInfo.InvariantCulture) + ", enemy " + F(npcHeight) + " m vs you " + F(playerHeight) + " m"
                + (female ? ", female" : "") + ")");
        }

        private static void UpdateLock()
        {
            if (!Lock.IsLocked)
            {
                return;
            }
            var paused = TimeManager.isPaused;
            if (!Clock.Advance(Time.unscaledTime, paused, out var dt))
            {
                if (paused)
                {
                    // Tracking can move while input is locked. Sample a fresh reference on resume.
                    Arc.Restart();
                    Circle.Restart();
                }
                return;
            }
            var npc = _lockFlash?.Npc;
            var gone = npc == null || npc.isKilled ? "the enemy is dead or gone"
                : _lockFlash.Weapon == null || _lockFlash.Weapon.mainHandler == null ? "the enemy let go of its weapon"
                : null;
            if (gone != null)
            {
                EndLock(Lock.Break(), gone);
                return;
            }
            if (_lockItem == null || _lockItem.mainHandler == null || _lockItem.mainHandler.creature == null || !_lockItem.mainHandler.creature.isPlayer)
            {
                // Letting go is a lost clash (user 2026-11-18): the weapon is gone already, so only the hit is left.
                Lose("you let go of your weapon", disarmPlayer: false);
                return;
            }
            if (_lockHand == null || _lockHand.grabbedHandle == null || _lockHand.grabbedHandle.item != _lockItem)
            {
                // One of the two hands let go: the push is read from the hand that still holds the weapon.
                _lockHand = _lockItem.mainHandler;
            }
            var bladeSide = SideNow();
            var contact = BladesTouch(out var apart);
            KeepBladeInFront(bladeSide, contact, apart);
            var now = Clock.Elapsed;
            if (Push.TryArm(Lock.Elapsed(now), dt, bladeSide, contact, _letThrough))
            {
                Dmcs.Log.Debug(Channel, "push armed at " + F(Lock.Elapsed(now)) + " s (the blades touched calmly for " + F(ClashPushThrough.CalmFor) + " s): "
                    + F(PushThrough) + " m behind its blade for " + F(ClashPushThrough.HoldFor) + " s wins");
            }
            if (Push.Tick(dt, bladeSide, PushThrough, _bind.Decidable))
            {
                Win(ClashBindStep.PushedThrough);
                return;
            }
            if (_hold != null)
            {
                if (!ClashHold.StillHolding(Lock.Elapsed(now), HoldBriefly, HoldTime))
                {
                    ReleaseHold();
                    StopLetThrough("the hold is over");
                    Dmcs.Log.Debug(Channel, "hold released after " + F(Lock.Elapsed(now)) + " s (Clash Hold Briefly): only the weight holds your blade now");
                }
                else
                {
                    // The frozen enemy blade still settles a little (harness probe 2026-11-17: 4–28 cm in 0.25 s); the hold follows it.
                    _hold.connectedAnchor = HoldPointNow();
                }
            }
            var near = !float.IsNaN(apart) && apart <= ContactDistance + ClashBindSettings.CircleSlack;
            var forearm = ForearmNow();
            var step = _bind.Tick(new ClashBindFrame(dt, ArcStep(), CircleStep(dt), contact, near, forearm, Push.Overpowering));
            Feel(now);
            if (Lock.DiagnosticDue(now))
            {
                LogDiagnostic(now, apart, contact, forearm, bladeSide);
            }
            switch (step)
            {
                case ClashBindStep.WoundOut:
                    if (!WindToTheEnd || !StartCarry())
                    {
                        Win(step);
                    }
                    break;
                case ClashBindStep.Levered:
                case ClashBindStep.Pressed:
                    Win(step);
                    break;
                case ClashBindStep.EnemyWound:
                    Lose("the enemy wound your blade out (" + F0(_bind.EnemyWind) + "°, your arc " + F0(Mathf.Abs(_bind.SignedArc)) + "°, your circles " + F0(Mathf.Abs(_bind.SignedCircle))
                        + "°, its blade " + F0(_bind.Forearm) + "° to its forearm)", disarmPlayer: true);
                    break;
            }
        }

        /// <summary>
        /// At the lock: the enemy blade's axis and a reference square to it in its weapon's own space (the arc is measured
        /// there, so the enemy blade settling does not count as winding), the arc's and the circles' start, and the enemy
        /// blade's angle to its forearm.
        /// </summary>
        private static void StartWindMeasure(Flash flash)
        {
            Arc.Restart();
            Circle.Restart();
            _forearmAtLock = float.NaN;
            if (TryPlayerBlade(flash.Hand, out var e0, out var e1))
            {
                var axis = (e1 - e0).normalized;
                _windAxisLocal = flash.Weapon.transform.InverseTransformDirection(axis);
                var any = Mathf.Abs(Vector3.Dot(axis, Vector3.up)) < 0.9f ? Vector3.up : Vector3.forward;
                _windReferenceLocal = flash.Weapon.transform.InverseTransformDirection(Vector3.Cross(axis, any).normalized);
                _forearmAtLock = BladeToForearm(flash.Hand, axis);
            }
            ArcStep();
            CircleStep(0f);
        }

        /// <summary>Degrees the player's blade swept around the enemy's blade since the last frame, in the enemy weapon's own space (ClashArc).</summary>
        private static float ArcStep()
        {
            if (_lockFlash == null || _lockFlash.Weapon == null || !TryPlayerBlade(_lockHand, out var p0, out var p1))
            {
                Arc.Restart();
                return 0f;
            }
            var local = _lockFlash.Weapon.transform.InverseTransformDirection(p1 - p0);
            return Arc.Step(V(local), V(_windAxisLocal), V(_windReferenceLocal));
        }

        /// <summary>Degrees the player's tip circled around the blade's own mean direction since the last frame (ClashCircle).</summary>
        private static float CircleStep(float dt)
        {
            if (!TryPlayerBlade(_lockHand, out var p0, out var p1))
            {
                Circle.Restart();
                return 0f;
            }
            return Circle.Step(V(p1 - p0), dt);
        }

        /// <summary>Whether the blades touch (Clash Contact Distance), and how far apart they are.</summary>
        private static bool BladesTouch(out float apart)
        {
            apart = float.NaN;
            if (_lockFlash == null || !TryPlayerBlade(_lockHand, out var p0, out var p1) || !TryPlayerBlade(_lockFlash.Hand, out var e0, out var e1))
            {
                return false;
            }
            apart = ClashWind.SegmentDistance(V(p0), V(p1), V(e0), V(e1));
            return apart <= ContactDistance;
        }

        /// <summary>The enemy blade's angle to its forearm now (degrees; NaN: unknown).</summary>
        private static float ForearmNow()
        {
            if (_lockFlash == null || !TryPlayerBlade(_lockFlash.Hand, out var e0, out var e1))
            {
                return float.NaN;
            }
            return BladeToForearm(_lockFlash.Hand, (e1 - e0).normalized);
        }

        /// <summary>Angle (degrees) between a blade and the forearm holding it (elbow → wrist); NaN: unknown.</summary>
        private static float BladeToForearm(RagdollHand hand, Vector3 bladeAxis)
        {
            if (hand == null || hand.lowerArmPart == null)
            {
                return float.NaN;
            }
            var forearm = hand.transform.position - hand.lowerArmPart.transform.position;
            return forearm.sqrMagnitude < 1e-6f ? float.NaN : Vector3.Angle(forearm, bladeAxis);
        }

        /// <summary>
        /// Each physics step of a lock: the enemy turns its weapon around the player's blade, its winding way, with Clash
        /// Enemy Wind Force (scaled like its speed). What the player feels and sees of the enemy's winding; the count is
        /// ClashBind's.
        /// </summary>
        private static void WindEnemyBlade()
        {
            if (!Lock.IsLocked || _bind == null || _bind.Over || _lockFlash == null || _lockFlash.Weapon == null || _lockFlash.Weapon.physicBody == null
                || EnemyWindForce <= 0f || EnemyWindSpeed <= 0f || !TryPlayerBlade(_lockHand, out var p0, out var p1))
            {
                return;
            }
            var torque = (p1 - p0).normalized * (_enemyWindSign * EnemyWindForce * (_enemyRate / EnemyWindSpeed));
            _lockFlash.Weapon.physicBody.AddTorque(torque, ForceMode.Force);
        }

        /// <summary>
        /// At the lock's start: the direction in front of the enemy's blade (ClashGeometry.FrontNormal: towards the player's
        /// head, square to the blade from its grip to its tip), kept in the enemy weapon's space so it follows the blade.
        /// </summary>
        private static Vector3? FrontOf(Item enemyWeapon, Vector3 contact)
        {
            var head = Player.local != null && Player.local.head != null ? Player.local.head.transform : null;
            if (head == null || enemyWeapon == null)
            {
                return null;
            }
            enemyWeapon.GetFurthestDamagerCollider(out _, out var tip);
            var grip = enemyWeapon.mainHandler != null && enemyWeapon.mainHandler.grabbedHandle != null
                ? enemyWeapon.mainHandler.grabbedHandle.transform.position
                : enemyWeapon.transform.position;
            if (tip == null)
            {
                return null;
            }
            var normal = ClashGeometry.FrontNormal(V(contact), V(tip.bounds.center - grip), V(head.position));
            return normal.HasValue
                ? enemyWeapon.transform.InverseTransformDirection(new Vector3(normal.Value.X, normal.Value.Y, normal.Value.Z))
                : (Vector3?)null;
        }

        private static Vector3 FrontNow() => _lockFlash.Weapon.transform.TransformDirection(_lockFront.Value);

        /// <summary>Metres the player's blade is in front of (+) or behind (−) the enemy's blade at the lock point; null: unknown.</summary>
        private static float? SideNow()
        {
            if (!_lockFront.HasValue || _lockFlash == null || _lockFlash.Weapon == null || !TryPlayerBlade(_lockHand, out var a, out var b))
            {
                return null;
            }
            var point = LockPointNow();
            var nearest = ClashGeometry.ClosestOnSegment(V(point), V(a), V(b));
            return Vector3.Dot(new Vector3(nearest.X, nearest.Y, nearest.Z) - point, FrontNow());
        }

        /// <summary>Metres the player's blade is behind his blade as it is now, towards his body (ClashPushThrough); 0 in front or unknown.</summary>
        private static float PushDepth()
        {
            var side = SideNow();
            return side.HasValue ? Mathf.Max(0f, -side.Value) : 0f;
        }

        /// <summary>Where the hold pulls the blade: the lock point, or a little in front of it while the blade is behind.</summary>
        private static Vector3 HoldPointNow() =>
            _letThrough && _lockFront.HasValue ? LockPointNow() + (FrontNow() * ClashFront.PullTo) : LockPointNow();

        /// <summary>
        /// Clash Keeps Blade In Front (user 2026-11-28: "sometimes my blade is behind his"): a swing can carry the blade
        /// past the frozen enemy blade, and then the two collide from the wrong side. While it is behind and the blades no
        /// longer touch (ClashFront.LetsThrough), the two weapons pass through each other and the hold pulls the blade to the
        /// player's side; then they collide again. Never while they touch (Nadi 2026-12-04: "my blade is often behind his at
        /// the lock, I have to go around once"): in the headset log of 2026-12-03 it started 0.08-0.3 s into 5 of 9 locks at
        /// 2-4 cm "behind" in contact, and with the collision off the follow-through then carried the blade 14-26 cm behind.
        /// Needs the hold (Clash Hold Blade) to pull.
        /// </summary>
        private static void KeepBladeInFront(float? side, bool touching, float apart)
        {
            if (!KeepInFront || _hold == null || _lockItem == null || _lockFlash == null || _lockFlash.Weapon == null)
            {
                return;
            }
            if (!_letThrough && ClashFront.LetsThrough(side, touching))
            {
                _letThrough = true;
                _lockItem.IgnoreItemCollision(_lockFlash.Weapon, true);
                Dmcs.Log.Debug(Channel, "your blade is behind its blade (" + F(-side.Value) + " m): let back through to your side");
            }
            else if (_letThrough && ClashFront.CollidesAgain(side, apart))
            {
                StopLetThrough("back in front (" + F(side.Value) + " m) and clear of it (" + F(apart) + " m)");
            }
        }

        private static void StopLetThrough(string why)
        {
            if (!_letThrough)
            {
                return;
            }
            _letThrough = false;
            if (_lockItem != null && _lockFlash != null && _lockFlash.Weapon != null)
            {
                _lockItem.IgnoreItemCollision(_lockFlash.Weapon, false);
            }
            if (why != null)
            {
                Dmcs.Log.Debug(Channel, "your blade collides with its blade again: " + why);
            }
        }

        /// <summary>
        /// A hit on the locked enemy with anything but the locked weapon ends the lock without winner (ClashRules.Interrupts):
        /// at the hit's start, so the enemy is unfrozen before the game's own reaction to the hit.
        /// </summary>
        private static void OnCreatureHit(Creature target, CollisionInstance hit, EventTime eventTime)
        {
            try
            {
                if (eventTime != EventTime.OnStart || !Lock.IsLocked || target == null || hit == null)
                {
                    return;
                }
                var handler = hit.damageStruct.damager != null ? hit.damageStruct.damager.collisionHandler : null;
                var item = handler != null ? handler.item : null;
                var source = HitInfo.SourceOf(hit);
                if (item != null && item == _lockItem && target.GetInstanceID() == _lockNpc && ClashPushThrough.IntoBody(Push.Armed, PushThrough, _bind != null && _bind.Decidable))
                {
                    // The locked blade pushed on into his hand, arm or body (user 2026-12-07): he lets go.
                    _pushInto = hit.damageStruct.hitRagdollPart != null ? hit.damageStruct.hitRagdollPart.type.ToString() : "body";
                    Win(ClashBindStep.PushedThrough);
                    return;
                }
                if (!ClashRules.Interrupts(true, target.GetInstanceID() == _lockNpc, source, item != null && item == _lockItem))
                {
                    return;
                }
                var with = item != null ? (item.data != null ? item.data.id : item.name)
                    : handler != null && handler.ragdollPart != null ? "your " + handler.ragdollPart.type : source.ToString();
                EndLock(Lock.Break(), "you hit " + target.name + " with " + with + " at " + F(Lock.Elapsed(Clock.Elapsed)) + " s: no winner, the fight goes on");
            }
            catch (Exception ex)
            {
                Dmcs.Log.Info("Clash error: " + ex);
            }
        }

        /// <summary>Where the blades crossed, on the enemy's blade as it is now (the frozen blade still settles a little).</summary>
        private static Vector3 LockPointNow() => _lockFlash.Weapon.transform.TransformPoint(_lockOnEnemyBlade);

        /// <summary>The enemy's winding in the weapon hand (haptics), every 0.05 s: stronger the closer it is to winning.</summary>
        private static void Feel(float now)
        {
            var enemy = Mathf.Clamp01(_bind.EnemyWind / ClashBindSettings.EnemyWindTarget);
            if (now >= _nextHaptic)
            {
                _nextHaptic = now + 0.05f;
                if (!_bind.Over)
                {
                    Pulse(0.2f + (0.6f * enemy));
                }
            }
        }

        private static void Pulse(float strength)
        {
            if (_lockHand != null && Haptics > 0f)
            {
                _lockHand.HapticTick(Mathf.Clamp01(strength * Haptics));
            }
        }

        /// <summary>Headset diagnostic: how far each side has wound, the enemy's arm, the blades' distance.</summary>
        private static void LogDiagnostic(float now, float apart, bool contact, float forearm, float? bladeSide)
        {
            Dmcs.Log.Debug(Channel, "lock t=" + F(Lock.Elapsed(now)) + " s: your arc " + F0(_bind.SignedArc) + "° of " + F0(WindArc) + "°, your circles " + F0(_bind.SignedCircle) + "° of "
                + F0(CircleAngle) + "°, push " + (Push.Armed ? F(PushDepth()) + " m of " + F(PushThrough) + " (" + F(Push.Past) + " s)" : "not armed")
                + (_bind.Decidable ? "" : ", wins wait until " + F(MinDuration) + " s") + ", its blade " + F0(forearm) + "° to its forearm (" + F0(_forearmAtLock)
                + "° at the lock; open by " + F0(LeverAngle) + "°), the enemy wound " + F0(_bind.EnemyWind) + "° of " + F0(ClashBindSettings.EnemyWindTarget) + "°, advantage " + F(_bind.Advantage) + ", blades "
                + (float.IsNaN(apart) ? "n/a" : F(apart) + " m") + " apart" + (contact ? " (touching)" : " (apart)")
                + ", your blade " + (!bladeSide.HasValue ? "side n/a" : bladeSide.Value >= 0f ? "in front " + F(bladeSide.Value) + " m" : "BEHIND " + F(-bladeSide.Value) + " m")
                + (_letThrough ? " (let through)" : string.Empty) + LockNpcMoved());
        }

        private static string LockNpcMoved()
        {
            var npc = _lockFlash?.Npc;
            if (npc == null)
            {
                return string.Empty;
            }
            return ", the enemy moved " + F(Vector3.Distance(npc.transform.position, _lockNpcPosition)) + " m and turned " + F0(Quaternion.Angle(npc.transform.rotation, _lockNpcRotation)) + "Â° since the lock";
        }

        /// <summary>
        /// Clash Outcome Cues (user 2026-11-22: "unclear whether you win or lose"). Won: sparks thrown around the crossed
        /// blades, the arena's melee-kill stinger and three strong beats. Lost: a heavy thud and a long weaker rumble.
        /// </summary>
        private static void Cue(bool won, Vector3 point, RagdollHand hand)
        {
            if (!OutcomeCues)
            {
                return;
            }
            if (won)
            {
                for (var i = 0; i < ClashFightSounds.WinSparks; i++)
                {
                    Spark(point + (UnityEngine.Random.insideUnitSphere * ClashFightSounds.WinSparkSpread));
                }
            }
            OneShotEffect.Play(won ? ClashFightSounds.WinEffectId : ClashFightSounds.LoseEffectId, point);
            if (hand == null || Haptics <= 0f)
            {
                return;
            }
            var now = Time.unscaledTime;
            foreach (var (time, strength) in ClashDuelSignal.Haptics(won))
            {
                CueTicks.Add((now + time, strength, hand));
            }
        }

        /// <summary>Plays the due ticks of an outcome cue (they run on after the lock has ended).</summary>
        private static void PlayCueTicks()
        {
            if (CueTicks.Count == 0)
            {
                return;
            }
            var now = Time.unscaledTime;
            for (var i = CueTicks.Count - 1; i >= 0; i--)
            {
                var (at, strength, hand) = CueTicks[i];
                if (now < at)
                {
                    continue;
                }
                if (hand != null)
                {
                    hand.HapticTick(Mathf.Clamp01(strength * Haptics));
                }
                CueTicks.RemoveAt(i);
            }
        }

        /// <summary>
        /// The player won the lock. Wound out (the arc or the circles): the enemy's sword flies off the way the player wound
        /// it. Opened past the lever angle: the sword flies away with Clash Win Disarms. Otherwise, and always for a blade
        /// pressed against its forearm, the enemy kneels (Win Kneel Chance; the execution window of 4c opens) or staggers.
        /// Clash Win adrenaline either way.
        /// </summary>
        private static void Win(ClashBindStep how)
        {
            var npc = _lockFlash.Npc;
            var hand = _lockFlash.Hand;
            var name = _lockFlash.NpcName;
            var wound = how == ClashBindStep.WoundOut;
            var pushed = how == ClashBindStep.PushedThrough;
            var byArc = Mathf.Abs(_bind.SignedArc) / Mathf.Max(1f, WindArc) >= Mathf.Abs(_bind.SignedCircle) / Mathf.Max(1f, CircleAngle);
            var wind = byArc ? _bind.SignedArc : _bind.SignedCircle;
            var detail = wound ? (byArc ? "sweeping " + F0(Mathf.Abs(wind)) + "° over its blade" : "circling your tip " + F0(Mathf.Abs(wind)) + "°")
                : pushed ? (_pushInto != null ? "pushing your blade on into its " + _pushInto : "pushing your blade " + F(PushDepth()) + " m through its blade") + " at " + F(Lock.Elapsed(Clock.Elapsed)) + " s"
                : how == ClashBindStep.Pressed ? "pressing its blade to " + F0(_bind.Forearm) + "° of its forearm (" + F0(_forearmAtLock) + "° at the lock)"
                : "forcing its blade open to " + F0(_bind.Forearm) + "° (" + F0(_forearmAtLock) + "° at the lock)";
            var fling = wound ? WindFling(wind) : AwayFromPlayer(npc);
            Cue(won: true, LockPointNow(), _lockHand);
            EndLock(Lock.Decide(), "you won");
            var away = AwayFromPlayer(npc);
            string outcome;
            // A disarmed enemy gets the disarm reaction, not a stagger on top (a stagger push would end the game's cowering at once).
            // Pushed through, he lets go (user 2026-12-07): the sword goes as when it is wound out.
            var disarm = DisarmStrikeSettings.ClashWinDisarms(DisarmStrike.Toggle.Enabled, wound || pushed, how == ClashBindStep.Levered, WinDisarms);
            var disarmed = disarm && DisarmStrike.DisarmAlong(npc, hand, fling, wound ? "clash, wound out" : pushed ? "clash, pushed through" : "clash, forced open");
            PlayDarkMessiahDisarm(disarmed);
            if (disarmed)
            {
                outcome = wound ? "you wound its sword out of its hand" : pushed ? "it lets go of its sword" : "its sword flies away";
            }
            else
            {
                var kneels = Dice.NextDouble() * 100.0 < WinKneelChance && AdrenalineCritical.KneelAlive(npc, KneelReason.ClashWin);
                if (!kneels && npc != null && !npc.isKilled)
                {
                    npc.ForceStagger(away, BrainModuleHitReaction.PushBehaviour.Effect.StaggerMedium);
                }
                outcome = (disarm ? "no sword to knock away, " : "") + (kneels ? "it kneels" : "it staggers");
            }
            Dmcs.Log.Debug(Channel, "you won the clash against " + name + " " + detail + ": " + outcome);
            Adrenaline.Add(AdrenalineSource.ClashWin, name);
        }

        /// <summary>The way a wound-out sword flies: along the winding, square to the enemy's blade, a little up.</summary>
        private static Vector3 WindFling(float signedWind)
        {
            if (_lockFlash == null || _lockFlash.Weapon == null || !TryPlayerBlade(_lockHand, out var p0, out var p1))
            {
                return AwayFromPlayer(_lockFlash?.Npc);
            }
            var axis = _lockFlash.Weapon.transform.TransformDirection(_windAxisLocal);
            var tangent = Vector3.Cross(axis, (p1 - p0).normalized) * (signedWind >= 0f ? 1f : -1f);
            return tangent.sqrMagnitude < 1e-6f ? AwayFromPlayer(_lockFlash.Npc) : ((tangent.normalized * 0.8f) + (Vector3.up * 0.3f) + (AwayFromPlayer(_lockFlash.Npc) * 0.4f)).normalized;
        }

        /// <summary>
        /// Wound out to the end (ClashWindOut, Nadi 2026-12-07: "hätte sie gerne wirklich zuende raus gedreht"). The lock is
        /// won when the winding reaches its target, but the sword does not fly yet: it leaves his hand and rides on the
        /// player's blade (a fixed joint, the two swords passing through each other) until the sweep stops, the blades part or
        /// a second has passed, then flies along the sweep. False: nothing to carry (disarms off, his hand empty, no rigid
        /// bodies); the caller wins the usual way.
        /// </summary>
        private static bool StartCarry()
        {
            var npc = _lockFlash.Npc;
            var hand = _lockFlash.Hand;
            var weapon = _lockFlash.Weapon;
            var carrier = _lockItem;
            var carrierBody = carrier != null && carrier.physicBody != null ? carrier.physicBody.rigidBody : null;
            var body = weapon != null && weapon.physicBody != null ? weapon.physicBody.rigidBody : null;
            var holds = hand != null && hand.grabbedHandle != null && hand.grabbedHandle.item == weapon;
            if (!DisarmStrikeSettings.ClashWinDisarms(DisarmStrike.Toggle.Enabled, true, false, WinDisarms) || !holds || carrierBody == null || body == null
                || !TryPlayerBlade(_lockHand, out var p0, out var p1))
            {
                return false;
            }
            var name = _lockFlash.NpcName;
            var byArc = Mathf.Abs(_bind.SignedArc) / Mathf.Max(1f, WindArc) >= Mathf.Abs(_bind.SignedCircle) / Mathf.Max(1f, CircleAngle);
            var wind = byArc ? _bind.SignedArc : _bind.SignedCircle;
            var detail = byArc ? "sweeping " + F0(Mathf.Abs(wind)) + "° over its blade" : "circling your tip " + F0(Mathf.Abs(wind)) + "°";
            _carryFling = WindFling(wind);
            Cue(won: true, LockPointNow(), _lockHand);
            EndLock(Lock.Decide(), "you won");
            if (!DisarmStrike.DisarmAlong(npc, hand, _carryFling, "clash, wound out", fling: false))
            {
                Dmcs.Log.Debug(Channel, "you won the clash against " + name + " " + detail + ": its sword would not leave its hand");
                Adrenaline.Add(AdrenalineSource.ClashWin, name);
                return true;
            }
            carrier.IgnoreItemCollision(weapon, true);
            body.velocity = carrierBody.GetPointVelocity(body.worldCenterOfMass);
            body.angularVelocity = carrierBody.angularVelocity;
            _carryJoint = body.gameObject.AddComponent<FixedJoint>();
            _carryJoint.connectedBody = carrierBody;
            _carried = weapon;
            _carrier = carrier;
            _carryWho = name;
            _carryBladeDir = (p1 - p0).normalized;
            _carryLast = Time.unscaledTime;
            _carryIgnoreUntil = float.PositiveInfinity;
            WindOut.Start();
            Dmcs.Log.Debug(Channel, "you won the clash against " + name + " " + detail + ": its sword leaves its hand and comes along on your blade until your sweep stops");
            Adrenaline.Add(AdrenalineSource.ClashWin, name);
            return true;
        }

        /// <summary>Every frame while a wound-out sword rides on the player's blade, and a little after (the swords' collision comes back).</summary>
        private static void UpdateCarry()
        {
            var now = Time.unscaledTime;
            if (_carryJoint == null)
            {
                if (_carried != null && now >= _carryIgnoreUntil)
                {
                    RestoreCarryCollision();
                }
                return;
            }
            var dt = now - _carryLast;
            _carryLast = now;
            var hand = _carrier != null ? _carrier.mainHandler : null;
            if (_carried == null || hand == null || _carried.mainHandler != null)
            {
                EndCarry(_carried != null && _carried.mainHandler != null ? "someone took it" : "your blade left your hand", fly: false);
                return;
            }
            var step = 0f;
            if (TryPlayerBlade(hand, out var p0, out var p1))
            {
                var dir = (p1 - p0).normalized;
                step = Vector3.Angle(_carryBladeDir, dir);
                _carryBladeDir = dir;
            }
            var body = _carried.physicBody;
            if (dt > 0f && step / dt >= ClashWindOut.StopRate && body != null && body.velocity.sqrMagnitude > 0.04f)
            {
                // The way it flies: where the sweep took it while still moving, a little up.
                _carryFling = (body.velocity.normalized + (Vector3.up * 0.2f)).normalized;
            }
            if (WindOut.Tick(dt, step, touching: true))
            {
                EndCarry(WindOut.Ended == ClashWindOutEnd.SweepStopped ? "your sweep stopped" : "a second after the win", fly: true);
            }
        }

        private static void EndCarry(string why, bool fly)
        {
            if (_carryJoint != null)
            {
                UnityEngine.Object.Destroy(_carryJoint);
            }
            _carryJoint = null;
            var flew = fly && _carried != null && _carried.physicBody != null && _carried.mainHandler == null && DisarmStrike.FlingForce > 0f;
            if (flew)
            {
                _carried.physicBody.AddForce(_carryFling * DisarmStrike.FlingForce, ForceMode.VelocityChange);
            }
            PlayDarkMessiahDisarm(flew);
            if (_carried != null)
            {
                Dmcs.Log.Debug(Channel, (_carryWho ?? "the enemy") + "'s sword " + (flew ? "flies off" : "drops") + " (" + why + ") " + F(WindOut.Elapsed) + " s after the win, "
                    + F0(WindOut.Extra) + "° further");
            }
            WindOut.Stop();
            // The swords still overlap: they pass through each other a little longer, then collide again.
            _carryIgnoreUntil = Time.unscaledTime + CarryIgnoreAfter;
        }

        private static void RestoreCarryCollision()
        {
            if (_carrier != null && _carried != null)
            {
                _carrier.IgnoreItemCollision(_carried, false);
            }
            _carried = null;
            _carrier = null;
            _carryWho = null;
        }

        /// <summary>The player lost the lock: per Lose Outcome the weapon flies away and/or the player takes the hit; the enemy swings on.</summary>
        private static void Lose(string why, bool disarmPlayer)
        {
            var npc = _lockFlash?.Npc;
            var name = _lockFlash?.NpcName ?? "the enemy";
            var hand = _lockHand;
            var item = _lockItem;
            if (_lockFlash != null && _lockFlash.Weapon != null)
            {
                Cue(won: false, LockPointNow(), hand);
            }
            EndLock(Lock.Decide(), "you lost");
            var parts = new List<string>();
            // Every player hand on the weapon lets go: since the clash needs both hands (2026-11-24), releasing only the main
            // hand left the sword in the other one and the fling pushed a held sword (film 2026-11-24).
            var released = 0;
            if (disarmPlayer && ClashLoseOutcomes.Disarms(LoseOutcome) && item != null)
            {
                foreach (var holder in item.handlers.ToList())
                {
                    if (holder != null && holder.creature != null && holder.creature.isPlayer)
                    {
                        holder.TryRelease();
                        released++;
                    }
                }
            }
            if (released > 0)
            {
                if (item.physicBody != null && npc != null)
                {
                    var flight = item.transform.position - npc.transform.position;
                    flight.y = 0.3f * flight.magnitude;
                    item.physicBody.AddForce(flight.normalized * Mathf.Max(DisarmStrike.FlingForce, 2f), ForceMode.VelocityChange);
                }
                parts.Add("your " + item.data?.id + " flies away (" + released + (released == 1 ? " hand" : " hands") + " let go)");
            }
            var player = CurrentPlayer.Body;
            if (ClashLoseOutcomes.Hits(LoseOutcome) && LoseDamage > 0f && player != null && !player.isKilled)
            {
                var before = player.currentHealth;
                player.Damage(LoseDamage, DamageType.Blunt);
                parts.Add("you take " + LoseDamage.ToString("0", CultureInfo.InvariantCulture) + " damage (health " + F(before) + " -> " + F(player.currentHealth) + ")");
            }
            Dmcs.Log.Debug(Channel, "you lost the clash against " + name + ": " + why + (parts.Count > 0 ? "; " + string.Join(", ", parts) : "; no penalty (" + LoseOutcome + ")"));
        }

        internal static Vector3 AwayFromPlayer(Creature npc)
        {
            var player = CurrentPlayer.Body;
            if (npc == null || player == null)
            {
                return Vector3.up;
            }
            var away = npc.transform.position - player.transform.position;
            away.y = 0f;
            return (away.normalized + (Vector3.up * 0.5f)).normalized;
        }

        private static void EndLock(LockEnd end, string why)
        {
            if (end == LockEnd.None)
            {
                return;
            }
            StopLetThrough(null);
            var npc = _lockFlash?.Npc;
            if (npc != null && npc.animator != null)
            {
                npc.animator.speed = _lockAnimatorSpeed;
            }
            if (_lockBrain != null)
            {
                if (_lockBrain.instance != null && npc != null && !npc.isKilled)
                {
                    _lockBrain.isIncapacitated = _lockWasIncapacitated;
                    _lockBrain.instance.updateTree = _lockUpdatedTree;
                }
                _lockBrain = null;
            }
            ReleaseHold();
            if (_lockItem != null && _lockItem.physicBody != null && _lockMass > 0f)
            {
                _lockItem.physicBody.mass = _lockMass;
            }
            if (_lockItem != null && _lockItem.physicBody != null)
            {
                _lockItem.physicBody.collisionDetectionMode = _lockDetection;
            }
            Telegraph.Ended(_lockNpc);
            RemoveFlash(_lockNpc);
            Dmcs.Log.Debug(Channel, "blades unlocked (" + end + ": " + why + ")" + (npc != null ? ": " + npc.name + " moves again" : string.Empty));
            _lockFlash = null;
            _lockItem = null;
            _lockHand = null;
            _bind = null;
            Arc.Restart();
            Circle.Restart();
        }

        /// <summary>
        /// Hold Blade (user 2026-11-21): the player's blade stays where the blades met. A swing into the block used to carry it
        /// past the lock point (Player.log 2026-11-20, seven locks: up to 0.27–1.14 m off, mostly 0.2 s after the lock start), more so as the weight multiplies the
        /// moving blade's momentum. The swing's speed is taken out, then a joint keeps the touching point of the player's
        /// blade at the same point of the enemy's blade (user 2026-11-22: Hold Style Spring or Hard, Hold Rotation, Hold
        /// Briefly; rules in ClashHold). Free within Hold Slack; past it a hard stop or a spring sized on the blade's lock
        /// mass. The blade turns around that point unless Hold Rotation is on, and the real controller can lead the held hand
        /// (the push measure). Returns the log detail.
        /// </summary>
        private static string Hold(Item item, Item enemyWeapon, Vector3 contact)
        {
            var body = item.physicBody != null ? item.physicBody.rigidBody : null;
            if (!HoldBlade || body == null || enemyWeapon == null)
            {
                return "";
            }
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            _hold = body.gameObject.AddComponent<ConfigurableJoint>();
            _hold.autoConfigureConnectedAnchor = false;
            _hold.anchor = body.transform.InverseTransformPoint(contact);
            _hold.connectedAnchor = contact;
            var motion = ClashHold.IsRigid(HoldStyle, HoldSlack) ? ConfigurableJointMotion.Locked : ConfigurableJointMotion.Limited;
            _hold.xMotion = motion;
            _hold.yMotion = motion;
            _hold.zMotion = motion;
            _hold.linearLimit = new SoftJointLimit { limit = HoldSlack };
            var soft = ClashHold.IsSoft(HoldStyle);
            if (soft)
            {
                // Unity: a limit spring above zero makes the limit elastic (past the slack the spring pulls the blade back).
                var (spring, damper) = ClashHold.SpringFor(body.mass, HoldSpring, HoldSpringDamping);
                _hold.linearLimitSpring = new SoftJointLimitSpring { spring = spring, damper = damper };
            }
            var turning = HoldRotation ? ConfigurableJointMotion.Locked : ConfigurableJointMotion.Free;
            _hold.angularXMotion = turning;
            _hold.angularYMotion = turning;
            _hold.angularZMotion = turning;
            return ", held at the lock point (" + HoldStyle + (soft ? " " + F(HoldSpring) + "/" + F(HoldSpringDamping) : "") + ", slack " + F(HoldSlack) + " m"
                + (HoldRotation ? ", no turning" : "") + (HoldBriefly ? ", for " + F(HoldTime) + " s" : "") + ")";
        }

        private static void ReleaseHold()
        {
            if (_hold != null)
            {
                UnityEngine.Object.Destroy(_hold);
            }
            _hold = null;
        }

        /// <summary>Sparks (and the game's metal clang) at a point: Blade &amp; Sorcery's HitMaterialMetal effect, without its rubbing loop.</summary>
        private static void Spark(Vector3 point)
        {
            OneShotEffect.Play(ClashFightSounds.SparkEffectId, point);
        }

        /// <summary>Dark Messiah's "Sword_Versus_Sword" (a random take, volume 0.5–0.7, pitch 95–105 %) when switched on and found.</summary>
        private static void PlayDarkMessiahVersus()
        {
            if (!DarkMessiahSounds || !DarkMessiahAssets.TryClashSounds(out var versus, out _) || versus.Length == 0)
            {
                return;
            }
            var take = versus[Dice.Next(versus.Length)];
            PlayWav(take, 0.5f + ((float)Dice.NextDouble() * 0.2f), 0.95f + ((float)Dice.NextDouble() * 0.1f));
        }

        /// <summary>Dark Messiah's "Sword_Disarm" (volume 0.6) when switched on, found, and a sword flew.</summary>
        private static void PlayDarkMessiahDisarm(bool disarmed)
        {
            if (disarmed && DarkMessiahSounds && DarkMessiahAssets.TryClashSounds(out _, out var disarm) && disarm != null)
            {
                PlayWav(disarm, 0.6f, 1f);
            }
        }

        private static void PlayWav(WavData wav, float volume, float pitch)
        {
            if (!DarkMessiahClips.TryGetValue(wav, out var clip) || clip == null)
            {
                clip = AudioClip.Create("DMCS Clash (Dark Messiah)", wav.Samples.Length / wav.Channels, wav.Channels, wav.Rate, false);
                clip.SetData(wav.Samples, 0);
                DarkMessiahClips[wav] = clip;
            }
            EnsureAudio();
            if (_darkMessiahAudio == null)
            {
                // Its own source: the pitch of a source bends every sound it is playing, the flash sound included.
                _darkMessiahAudio = _audioHost.AddComponent<AudioSource>();
                _darkMessiahAudio.spatialBlend = 0f;
                _darkMessiahAudio.playOnAwake = false;
            }
            _darkMessiahAudio.pitch = pitch;
            _darkMessiahAudio.PlayOneShot(clip, volume);
        }

        /// <summary>Builds every DMCS flash sound in the background (each takes a moment in the game's Mono), at level load.</summary>
        public static void Prewarm()
        {
            if (DarkMessiahSounds)
            {
                DarkMessiahAssets.Begin();
            }
            foreach (var style in FlashSound.Sounding)
            {
                Samples(style);
            }
        }

        private static System.Threading.Tasks.Task<float[]> Samples(string style)
        {
            if (!SoundTasks.TryGetValue(style, out var task))
            {
                var spec = FlashSound.Spec(style);
                task = System.Threading.Tasks.Task.Run(() => FlashSound.Generate(SoundRate, 1, spec));
                SoundTasks[style] = task;
            }
            return task;
        }

        /// <summary>The chosen DMCS sound and game sound, together; returns what played, for the log.</summary>
        private static string PlayFlashSound(Vector3 point)
        {
            var played = "";
            try
            {
                var style = FlashSoundStyle;
                if (FlashSound.Spec(style) != null)
                {
                    var task = Samples(style);
                    if (!task.IsCompleted)
                    {
                        played += ", sound " + style + " still building";
                    }
                    else
                    {
                        if (!SoundClips.TryGetValue(style, out var clip) || clip == null)
                        {
                            var samples = task.Result;
                            clip = AudioClip.Create("DMCS Clash Flash (" + style + ")", samples.Length / 2, 2, SoundRate, false);
                            clip.SetData(samples, 0);
                            SoundClips[style] = clip;
                        }
                        EnsureAudio();
                        _audio.PlayOneShot(clip, FlashSoundVolume);
                        played += ", sound " + style + " (" + clip.length.ToString("0.00", CultureInfo.InvariantCulture) + " s)";
                    }
                }
                var effectId = ClashSettings.GameSoundEffect(FlashGameSound);
                if (effectId != null)
                {
                    played += OneShotEffect.Play(effectId, point)
                        ? ", game sound " + FlashGameSound
                        : ", game sound " + FlashGameSound + " missing (" + effectId + ")";
                }
            }
            catch (Exception ex)
            {
                Dmcs.Log.Info("Clash flash sound error: " + ex);
            }
            return played;
        }

        private static void EnsureAudio()
        {
            if (_audio != null)
            {
                return;
            }
            _audioHost = new GameObject("DMCS Clash Audio");
            UnityEngine.Object.DontDestroyOnLoad(_audioHost);
            _audio = _audioHost.AddComponent<AudioSource>();
            _audio.spatialBlend = 0f;
            _audio.playOnAwake = false;
        }

        private static GameObject NewGlint()
        {
            if (_material == null)
            {
                var shader = Shader.Find(ShaderName);
                if (shader == null)
                {
                    if (!_shaderMissingLogged)
                    {
                        Dmcs.Log.Info("Clash flash: shader '" + ShaderName + "' not found; no flash.");
                        _shaderMissingLogged = true;
                    }
                    return null;
                }
                _texture = new Texture2D(GlintTextureSize, GlintTextureSize, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    name = "DMCS Clash Glint",
                };
                _texture.LoadRawTextureData(Glint.Pixels(GlintTextureSize));
                _texture.Apply(false, true);
                _material = new Material(shader) { name = "DMCS Clash Glint" };
                _material.SetFloat("_Surface", 1f);
                _material.SetFloat("_Blend", 2f);
                _material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                _material.SetFloat("_ZWrite", 0f);
                _material.SetFloat("_Cull", 0f);
                _material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                _material.SetTexture("_BaseMap", _texture);
                _material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Overlay;
            }
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "DMCS Clash Flash";
            UnityEngine.Object.Destroy(go.GetComponent<Collider>());
            go.transform.localScale = Vector3.one * GlintSize;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.material.SetColor("_BaseColor", new Color(1f, 0.92f, 0.7f, 0f));
            return go;
        }

        /// <summary>
        /// The flash is over (its swing ended, the clash ended, a new wind-up): its star fades out where it is
        /// (Glint.FadeOut); at once only when everything stops (feature off, level unload).
        /// </summary>
        private static void RemoveFlash(int id, bool fade = true)
        {
            if (!Flashes.TryGetValue(id, out var flash))
            {
                return;
            }
            Flashes.Remove(id);
            if (flash.Glint == null)
            {
                return;
            }
            var star = new FadingStar(flash.Glint, flash.Renderer, flash.Colour, Time.unscaledTime, flash.ShownAt ?? Time.unscaledTime);
            if (fade && flash.Colour.a > 0f)
            {
                Fading.Add(star);
            }
            else
            {
                star.Destroy();
            }
        }

        private static Vec3 V(Vector3 v) => new Vec3(v.x, v.y, v.z);

        private static string F(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);

        private static string F0(float v) => v.ToString("0", CultureInfo.InvariantCulture);

        private static ModOptionFloat[] Floats(SliderSpec spec, string format, string unit) =>
            spec.Values().Select(v => new ModOptionFloat(v.ToString(format, CultureInfo.InvariantCulture) + unit, v)).ToArray();

        private sealed class Flash
        {
            public Flash(Creature npc, Item weapon, RagdollHand hand, Vector3 local, GameObject glint, float startedAt)
            {
                Npc = npc;
                NpcName = npc.name;
                Weapon = weapon;
                Hand = hand;
                Local = local;
                Glint = glint;
                Renderer = glint.GetComponent<MeshRenderer>();
                StartedAt = startedAt;
            }

            public Creature Npc { get; }
            public string NpcName { get; }
            public Item Weapon { get; }
            public RagdollHand Hand { get; }
            public Vector3 Local { get; }
            public GameObject Glint { get; }
            public MeshRenderer Renderer { get; }
            public float StartedAt { get; }

            /// <summary>Game time (Time.time) the wind-up started, its length, and the top tracker (null = show at once).</summary>
            public float WindUpAt { get; set; }

            public float WindUpSeconds { get; set; }

            public SwingTop Top { get; set; }

            /// <summary>Real time the flash appeared; null while it waits for the swing top.</summary>
            public float? ShownAt { get; set; }

            /// <summary>The colour the star was given this frame (its fade-out starts from it).</summary>
            public Color Colour { get; set; }

            /// <summary>Real time the blades locked with this star's swing (it glides to them from then); null outside a lock.</summary>
            public float? DuelSince { get; set; }

            public DuelStarLook Look { get; } = new DuelStarLook();

            /// <summary>The blade tip's height above the NPC's feet.</summary>
            public float? TipHeight()
            {
                Weapon.GetFurthestDamagerCollider(out _, out var tip);
                return tip != null ? tip.bounds.center.y - Npc.transform.position.y : (float?)null;
            }
            public string LastDetail { get; set; } = "";

            /// <summary>The swing plane's normal from the strike start (null until read).</summary>

            public Vector3 Point => Weapon.transform.TransformPoint(Local);
        }

        private sealed class FadingStar
        {
            public FadingStar(GameObject glint, MeshRenderer renderer, Color colour, float since, float shownAt)
            {
                Glint = glint;
                Renderer = renderer;
                Colour = colour;
                Since = since;
                ShownAt = shownAt;
            }

            public GameObject Glint { get; }
            public MeshRenderer Renderer { get; }
            public Color Colour { get; }
            public float Since { get; }
            public float ShownAt { get; }

            public void Destroy()
            {
                if (Glint == null)
                {
                    return;
                }
                if (Renderer != null)
                {
                    UnityEngine.Object.Destroy(Renderer.material);
                }
                UnityEngine.Object.Destroy(Glint);
            }
        }
    }
}
