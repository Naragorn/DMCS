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
    /// Disarm Strike: a player hit on the hand (optionally forearm) of a staggered NPC makes it drop its weapon(s).
    /// "Staggered" is judged as it was when the hit started (EventTime.OnStart), so the stagger this very hit
    /// causes (Charge Stagger, the game's own push) does not count: stagger first, then disarm.
    /// Release: RagdollHand.TryRelease, then EventManager.InvokeDisarm like the game's own hand-hit disarm
    /// (BrainModuleEquipment.OnDamage). While disarmed, any grab is released again (no picking up, no drawing),
    /// and with "Stand Still" the NPC gets the game's passive HumanDummy brain (Brain.Load) until the time ends.
    /// Body Hit Disarm: a player hit anywhere but the hand on a staggered NPC makes it drop its weapon(s) with a chance
    /// that rises with every earlier such hit in the same stagger; a hit that does not drop shows sparks and a pulse.
    /// </summary>
    public static class DisarmStrike
    {
        private const string Channel = "Disarm Strike";

        public static readonly FeatureToggle Toggle = new FeatureToggle(DmcsCategories.DisarmStrike, true, Dmcs.Log);

        private static readonly StaggerWindows<int> DisarmedWindows = new StaggerWindows<int>();
        private static readonly Dictionary<int, Creature> Creatures = new Dictionary<int, Creature>();
        private static readonly Dictionary<int, DisarmHands> EmptyHands = new Dictionary<int, DisarmHands>();
        private static readonly Dictionary<int, string> OriginalBrains = new Dictionary<int, string>();
        private static readonly StaggerHitCounts<int> BodyHits = new StaggerHitCounts<int>();
        private static readonly PathHitCounts<int> HandHits = new PathHitCounts<int>();
        private static readonly PathHitCounts<int> BladeHits = new PathHitCounts<int>();
        private static readonly Dictionary<int, Creature> BodyHitCreatures = new Dictionary<int, Creature>();
        private static readonly System.Random Dice = new System.Random();
        private static readonly Dictionary<int, Reaction> Reactions = new Dictionary<int, Reaction>();

        /// <summary>The turn request handler for a backing-off enemy (BrainModuleMove keeps one request per handler).</summary>
        private static readonly object BackOffTurn = new object();
        private static bool _hooked;

        /// <summary>Raised for each disarm (Adrenaline can gain from it).</summary>
        public static event Action<Creature> Disarmed;

        /// <summary>Raised for each weapon a DMCS disarm path released from an NPC's hand (step 4e: the catch bonus).</summary>
        public static event Action<Item> KnockedAway;

        [ModOption(
            name = DisarmStrikeSettings.AllDisarmsName,
            tooltip = "Master switch for every way to disarm an enemy: hand hit, body hit, blade hit, twist, swing end, power parry and clash. Off: nobody drops a weapon.",
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 0)]
        public static bool Enabled
        {
            get => Toggle.MenuEnabled;
            set => Toggle.Set(value);
        }

        [ModOption(
            name = DisarmStrikeSettings.RequireStaggerName,
            tooltip = "Hand hit, body hit, blade hit and twist work only on a staggered (or knocked-down) enemy. Off: they work on any enemy. Power parry and clash do not need a stagger.",
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 1)]
        public static bool RequireStagger { get; set; } = DisarmStrikeSettings.DefaultRequireStagger;

        [ModOption(
            name = DisarmStrikeSettings.HandHitName,
            tooltip = "Hand hit: hitting an enemy's hand makes it drop its weapon. Off: a hit on the hand never disarms.",
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 5)]
        public static bool HandHit { get; set; } = DisarmStrikeSettings.DefaultHandHit;

        [ModOption(
            name = PathHitSettings.HandName,
            tooltip = "Hand hit: a hand hit on a staggered enemy can disarm only from this hit on, counted within one stagger. 1: the first hit can.",
            valueSourceName = nameof(MinHitsValues),
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 7)]
        [ModOptionSlider]
        public static int HandHitMinHits { get; set; } = PathHitSettings.DefaultHand;

        [ModOption(
            name = DisarmStrikeSettings.IncludeForearmName,
            tooltip = "Hand hit: a hit on the forearm counts as a hand hit too. Off: a forearm hit counts as a body hit.",
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 8)]
        public static bool IncludeForearm { get; set; } = DisarmStrikeSettings.DefaultIncludeForearm;

        [ModOption(
            name = DisarmStrikeSettings.DropBothHandsName,
            tooltip = "Hand hit and body hit: the enemy drops everything it holds. Off: only the hit hand lets go.",
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 4)]
        public static bool DropBothHands { get; set; } = DisarmStrikeSettings.DefaultDropBothHands;

        [ModOption(
            name = DisarmStrikeSettings.ChanceName,
            tooltip = "Hand hit: chance (%) that a hit on the hand disarms.",
            valueSourceName = nameof(ChanceOptionValues),
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 6)]
        [ModOptionSlider]
        public static int Chance { get; set; } = DisarmStrikeSettings.DefaultChancePercent;

        [ModOption(name = DisarmStrikeSettings.ShockChanceName, tooltip = "After a disarm: how often the enemy freezes in shock, against the other two reactions. 0: never. Afterwards it goes for a weapon.", valueSourceName = nameof(ReactionChanceValues), category = DmcsCategories.DisarmStrike, categoryOrder = DmcsCategories.DisarmStrikeOrder, order = 25)]
        [ModOptionSlider]
        public static int ShockChance { get; set; } = DisarmStrikeSettings.DefaultShockChance;

        [ModOption(name = DisarmStrikeSettings.ShockTimeName, tooltip = "After a disarm: seconds the enemy stands frozen in shock.", valueSourceName = nameof(ShockTimeValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.DisarmStrikeOrder * 100 + 6)]
        [ModOptionSlider]
        public static float ShockTime { get; set; } = DisarmStrikeSettings.ShockTime.Default;

        [ModOption(name = DisarmStrikeSettings.BackOffChanceName, tooltip = "After a disarm: how often the enemy backs away from you, against the other two reactions. 0: never. Afterwards it goes for a weapon.", valueSourceName = nameof(ReactionChanceValues), category = DmcsCategories.DisarmStrike, categoryOrder = DmcsCategories.DisarmStrikeOrder, order = 26)]
        [ModOptionSlider]
        public static int BackOffChance { get; set; } = DisarmStrikeSettings.DefaultBackOffChance;

        [ModOption(name = DisarmStrikeSettings.BackOffTimeName, tooltip = "After a disarm: seconds the enemy keeps backing away.", valueSourceName = nameof(BackOffTimeValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.DisarmStrikeOrder * 100 + 8)]
        [ModOptionSlider]
        public static float BackOffTime { get; set; } = DisarmStrikeSettings.BackOffTime.Default;

        [ModOption(name = DisarmStrikeSettings.CowerChanceName, tooltip = "After a disarm: how often the enemy cowers in fear, against the other two reactions. 0: never. Hitting it ends the cowering.", valueSourceName = nameof(ReactionChanceValues), category = DmcsCategories.DisarmStrike, categoryOrder = DmcsCategories.DisarmStrikeOrder, order = 27)]
        [ModOptionSlider]
        public static int CowerChance { get; set; } = DisarmStrikeSettings.DefaultCowerChance;

        [ModOption(name = DisarmStrikeSettings.CowerTimeName, tooltip = "After a disarm: seconds the enemy cowers.", valueSourceName = nameof(CowerTimeValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.DisarmStrikeOrder * 100 + 10)]
        [ModOptionSlider]
        public static float CowerTime { get; set; } = DisarmStrikeSettings.CowerTime.Default;

        [ModOption(
            name = DisarmStrikeSettings.StayDisarmedName,
            tooltip = "Any disarm: the enemy never re-arms. After its reaction it just stands there.",
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 3)]
        public static bool StayDisarmed { get; set; } = DisarmStrikeSettings.DefaultStayDisarmed;

        [ModOption(
            name = DisarmStrikeSettings.BodyHitDropName,
            tooltip = "Body hit: hitting a staggered enemy anywhere but the hand can make it drop its weapon. Off: a body hit never disarms.",
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 9)]
        public static bool BodyHitDrop { get; set; } = DisarmStrikeSettings.DefaultBodyHitDrop;

        [ModOption(
            name = DisarmStrikeSettings.BodyHitDropChanceName,
            tooltip = "Body hit: chance (%) that the first body hit in a stagger disarms.",
            valueSourceName = nameof(ChanceOptionValues),
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 10)]
        [ModOptionSlider]
        public static int BodyHitDropChance { get; set; } = DisarmStrikeSettings.DefaultBodyHitDropChance;

        [ModOption(
            name = DisarmStrikeSettings.DropChancePerExtraHitName,
            tooltip = "Body hit: each further body hit in the same stagger adds this much (%) to the chance.",
            valueSourceName = nameof(ChanceOptionValues),
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 11)]
        [ModOptionSlider]
        public static int DropChancePerExtraHit { get; set; } = DisarmStrikeSettings.DefaultDropChancePerExtraHit;

        [ModOption(
            name = PathHitSettings.BodyName,
            tooltip = "Body hit: a body hit on a staggered enemy can disarm only from this hit on, counted within one stagger. 1: the first hit can.",
            valueSourceName = nameof(MinHitsValues),
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 12)]
        [ModOptionSlider]
        public static int BodyHitMinHits { get; set; } = PathHitSettings.DefaultBody;

        [ModOption(
            name = DisarmStrikeSettings.LoosenedSparkName,
            tooltip = "Body hit: sparks at the enemy's weapon when a hit loosens its grip without making it drop the weapon.",
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 13)]
        public static bool LoosenedSpark { get; set; } = DisarmStrikeSettings.DefaultLoosenedSpark;

        [ModOption(
            name = DisarmStrikeSettings.LoosenedHapticsName,
            tooltip = "Body hit: a pulse in your hitting hand when a hit loosens the enemy's grip without making it drop the weapon.",
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 14)]
        public static bool LoosenedHaptics { get; set; } = DisarmStrikeSettings.DefaultLoosenedHaptics;

        [ModOption(
            name = DisarmStrikeSettings.ShieldsName,
            tooltip = "Any disarm: shields can be knocked away too. Off: a hand holding a shield keeps it, as in the base game.",
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 2)]
        public static bool ShieldsCanBeDisarmed { get; set; } = DisarmStrikeSettings.DefaultShieldsCanBeDisarmed;

        [ModOption(
            name = DisarmStrikeSettings.FlingForceName,
            tooltip = "Any disarm: how hard a dropped weapon flies away in the direction of the hit (m/s). 0: it just drops.",
            valueSourceName = nameof(FlingForceValues),
            category = DmcsCategories.Advanced,
            categoryOrder = DmcsCategories.AdvancedOrder,
            order = DmcsCategories.DisarmStrikeOrder * 100 + 18)]
        [ModOptionSlider]
        public static float FlingForce { get; set; } = DisarmStrikeSettings.FlingForce.Default;

        [ModOption(
            name = DisarmStrikeSettings.FemaleChanceName,
            tooltip = "Body hit: chance (%) of the first hit for female enemies. The highest chance that fits the enemy applies.",
            valueSourceName = nameof(ChanceOptionValues),
            category = DmcsCategories.Advanced,
            categoryOrder = DmcsCategories.AdvancedOrder,
            order = DmcsCategories.DisarmStrikeOrder * 100 + 19)]
        [ModOptionSlider]
        public static int FemaleChance { get; set; } = DisarmStrikeSettings.DefaultFemaleChance;

        [ModOption(
            name = DisarmStrikeSettings.SmallerChanceName,
            tooltip = "Body hit: chance (%) of the first hit for enemies shorter than you (by at least Smaller By). The highest chance that fits the enemy applies.",
            valueSourceName = nameof(ChanceOptionValues),
            category = DmcsCategories.Advanced,
            categoryOrder = DmcsCategories.AdvancedOrder,
            order = DmcsCategories.DisarmStrikeOrder * 100 + 20)]
        [ModOptionSlider]
        public static int SmallerChance { get; set; } = DisarmStrikeSettings.DefaultSmallerChance;

        [ModOption(
            name = DisarmStrikeSettings.SmallerMarginName,
            tooltip = "Body hit: how much shorter than you (cm) an enemy must be for Body Hit Chance Smaller. 0: any shorter.",
            valueSourceName = nameof(SmallerMarginValues),
            category = DmcsCategories.Advanced,
            categoryOrder = DmcsCategories.AdvancedOrder,
            order = DmcsCategories.DisarmStrikeOrder * 100 + 21)]
        [ModOptionSlider]
        public static float SmallerMargin { get; set; } = DisarmStrikeSettings.SmallerMargin.Default;


        public static ModOptionInt[] MinHitsValues() =>
            PathHitSettings.Values().Select(v => new ModOptionInt(v.ToString(CultureInfo.InvariantCulture), v)).ToArray();

        public static ModOptionInt[] ChanceOptionValues() =>
            DisarmStrikeSettings.ChanceValues().Select(v => new ModOptionInt(v.ToString(CultureInfo.InvariantCulture) + " %", v)).ToArray();

        /// <summary>Relative chances (no %: they are weighed against each other).</summary>
        public static ModOptionInt[] ReactionChanceValues() =>
            DisarmStrikeSettings.ChanceValues().Select(v => new ModOptionInt(v.ToString(CultureInfo.InvariantCulture), v)).ToArray();

        public static ModOptionFloat[] ShockTimeValues() => Seconds(DisarmStrikeSettings.ShockTime);

        public static ModOptionFloat[] BackOffTimeValues() => Seconds(DisarmStrikeSettings.BackOffTime);

        public static ModOptionFloat[] CowerTimeValues() => Seconds(DisarmStrikeSettings.CowerTime);

        private static ModOptionFloat[] Seconds(SliderSpec spec) =>
            spec.Values().Select(v => new ModOptionFloat(v.ToString("0", CultureInfo.InvariantCulture) + " s", v)).ToArray();

        public static ModOptionFloat[] SmallerMarginValues() =>
            DisarmStrikeSettings.SmallerMargin.Values()
                .Select(v => new ModOptionFloat(v.ToString("0", CultureInfo.InvariantCulture) + " cm", v)).ToArray();

        [ModOption(
            name = BladeHitSettings.EnabledName,
            tooltip = "Blade hit: hit a staggered enemy's weapon with yours, hard enough, and it drops it. Parry first, then hit its blade.",
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 15)]
        public static bool BladeHitEnabled { get; set; } = BladeHitSettings.DefaultEnabled;

        [ModOption(
            name = BladeHitSettings.ChanceName,
            tooltip = "Blade hit: chance (%) that a hit on a staggered enemy's weapon makes it drop it.",
            valueSourceName = nameof(BladeHitChanceValues),
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 16)]
        [ModOptionSlider]
        public static float BladeHitChance { get; set; } = BladeHitSettings.Chance.Default;

        [ModOption(
            name = PathHitSettings.BladeName,
            tooltip = "Blade hit: a hard hit on a staggered enemy's weapon can disarm only from this hit on, counted within one stagger. 1: the first hit can.",
            valueSourceName = nameof(MinHitsValues),
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 17)]
        [ModOptionSlider]
        public static int BladeHitMinHits { get; set; } = PathHitSettings.DefaultBlade;

        [ModOption(
            name = BladeHitSettings.MinSpeedName,
            tooltip = "Blade hit: how hard your blade must hit its weapon to count as a hit. A slower touch is a bind, which only a twist can break.",
            valueSourceName = nameof(BladeHitMinSpeedValues),
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 18)]
        [ModOptionSlider]
        public static float BladeHitMinSpeed { get; set; } = BladeHitSettings.MinSpeed.Default;

        public static ModOptionFloat[] BladeHitChanceValues() =>
            BladeHitSettings.Chance.Values().Select(v => new ModOptionFloat(v.ToString("0", CultureInfo.InvariantCulture) + " %", v)).ToArray();

        public static ModOptionFloat[] BladeHitMinSpeedValues() =>
            BladeHitSettings.MinSpeed.Values().Select(v => new ModOptionFloat(v.ToString("0.0", CultureInfo.InvariantCulture) + " m/s", v)).ToArray();

        [ModOption(
            name = TwistSettings.EnabledName,
            tooltip = "Twist: press your blade against a staggered enemy's weapon, then twist your wrist: it drops it. A hard hit does not count, that is Blade Hit Disarm.",
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 19)]
        public static bool TwistEnabled { get; set; } = TwistSettings.DefaultEnabled;

        [ModOption(
            name = TwistSettings.ChanceName,
            tooltip = "Twist: chance (%) that a twist makes a staggered enemy drop its weapon.",
            valueSourceName = nameof(TwistChanceValues),
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 20)]
        [ModOptionSlider]
        public static float TwistChance { get; set; } = TwistSettings.Chance.Default;

        [ModOption(
            name = TwistSettings.MinRollSpeedName,
            tooltip = "Twist: how fast you must twist your wrist while your blade rests on its weapon.",
            valueSourceName = nameof(TwistMinRollSpeedValues),
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 21)]
        [ModOptionSlider]
        public static float TwistMinRollSpeed { get; set; } = TwistSettings.MinRollSpeed.Default;

        public static ModOptionFloat[] TwistChanceValues() =>
            TwistSettings.Chance.Values().Select(v => new ModOptionFloat(v.ToString("0", CultureInfo.InvariantCulture) + " %", v)).ToArray();

        public static ModOptionFloat[] TwistMinRollSpeedValues() =>
            TwistSettings.MinRollSpeed.Values().Select(v => new ModOptionFloat(v.ToString("0", CultureInfo.InvariantCulture) + "°/s", v)).ToArray();

        [ModOption(
            name = SwingEndSettings.EnabledName,
            tooltip = "Swing end: when an enemy finishes a big swing and still holds it, hit its weapon hard and it flies out of its hand.",
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 22)]
        public static bool SwingEndEnabled { get; set; } = SwingEndSettings.DefaultEnabled;

        [ModOption(
            name = SwingEndSettings.MinSpeedName,
            tooltip = "Swing end: how hard your blade must hit its weapon.",
            valueSourceName = nameof(SwingEndMinSpeedValues),
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 23)]
        [ModOptionSlider]
        public static float SwingEndMinSpeed { get; set; } = SwingEndSettings.MinSpeed.Default;

        [ModOption(
            name = SwingEndSettings.ChanceName,
            tooltip = "Swing end: chance (%) that a hard enough hit on its weapon makes it drop it.",
            valueSourceName = nameof(SwingEndChanceValues),
            category = DmcsCategories.DisarmStrike,
            categoryOrder = DmcsCategories.DisarmStrikeOrder,
            order = 24)]
        [ModOptionSlider]
        public static float SwingEndChance { get; set; } = SwingEndSettings.Chance.Default;

        public static ModOptionFloat[] SwingEndChanceValues() =>
            SwingEndSettings.Chance.Values().Select(v => new ModOptionFloat(v.ToString("0", CultureInfo.InvariantCulture) + " %", v)).ToArray();

        [ModOption(
            name = SwingEndSettings.HoldName,
            tooltip = "Swing end: seconds after a big swing in which the enemy still holds its end and can be disarmed.",
            valueSourceName = nameof(SwingEndHoldValues),
            category = DmcsCategories.Advanced,
            categoryOrder = DmcsCategories.AdvancedOrder,
            order = DmcsCategories.DisarmStrikeOrder * 100 + 22)]
        [ModOptionSlider]
        public static float SwingEndHold { get; set; } = SwingEndSettings.Hold.Default;

        [ModOption(
            name = SwingEndSettings.MinArcName,
            tooltip = "Swing end: how wide an enemy's swing must be (degrees its blade sweeps) to be disarmed at its end.",
            valueSourceName = nameof(SwingEndMinArcValues),
            category = DmcsCategories.Advanced,
            categoryOrder = DmcsCategories.AdvancedOrder,
            order = DmcsCategories.DisarmStrikeOrder * 100 + 23)]
        [ModOptionSlider]
        public static float SwingEndMinArc { get; set; } = SwingEndSettings.MinArc.Default;

        public static ModOptionFloat[] SwingEndMinArcValues() =>
            SwingEndSettings.MinArc.Values().Select(v => new ModOptionFloat(v.ToString("0", CultureInfo.InvariantCulture) + "°", v)).ToArray();

        public static ModOptionFloat[] SwingEndMinSpeedValues() =>
            SwingEndSettings.MinSpeed.Values().Select(v => new ModOptionFloat(v.ToString("0.0", CultureInfo.InvariantCulture) + " m/s", v)).ToArray();

        public static ModOptionFloat[] SwingEndHoldValues() =>
            SwingEndSettings.Hold.Values().Select(v => new ModOptionFloat(v.ToString("0.0", CultureInfo.InvariantCulture) + " s", v)).ToArray();

        public static ModOptionFloat[] FlingForceValues() =>
            DisarmStrikeSettings.FlingForce.Values()
                .Select(v => new ModOptionFloat(v.ToString("0.0", CultureInfo.InvariantCulture) + " m/s", v)).ToArray();

        /// <summary>True while the NPC is disarmed by DMCS.</summary>
        public static bool IsDisarmed(Creature creature)
        {
            return creature != null && DisarmedWindows.IsStaggered(creature.GetInstanceID(), Time.time);
        }

        public static void Start()
        {
            Toggle.Changed -= OnToggle;
            Toggle.Changed += OnToggle;
            if (!_hooked)
            {
                EventManager.onCreatureHit += OnCreatureHit;
                EventManager.onCreatureDespawn += OnCreatureDespawn;
                TwistDisarm.Hook();
                SwingEndDisarm.Hook();
                _hooked = true;
            }
        }

        public static void Stop()
        {
            Toggle.Changed -= OnToggle;
            if (_hooked)
            {
                EventManager.onCreatureHit -= OnCreatureHit;
                EventManager.onCreatureDespawn -= OnCreatureDespawn;
                TwistDisarm.Unhook();
                SwingEndDisarm.Unhook();
                _hooked = false;
            }
            RestoreAll();
        }

        /// <summary>Feature off or level unloading: every disarmed NPC gets its own brain back.</summary>
        public static void RestoreAll()
        {
            foreach (var id in DisarmedWindows.TakeAll())
            {
                Restore(id);
            }
            BodyHits.Clear();
            HandHits.Clear();
            BladeHits.Clear();
            BodyHitCreatures.Clear();
        }

        /// <summary>Every frame: keep the disarmed hands empty (a hand that kept its weapon keeps it), give back brains whose time is up.</summary>
        public static void Update()
        {
            TwistDisarm.Update();
            SwingEndDisarm.Update();
            foreach (var id in DisarmedWindows.TakeExpired(Time.time))
            {
                Restore(id);
            }
            UpdateReactions();
            EndHitCounts();
            foreach (var pair in Creatures)
            {
                var creature = pair.Value;
                if (creature == null || creature.isKilled)
                {
                    continue;
                }
                if (!EmptyHands.TryGetValue(pair.Key, out var empty))
                {
                    continue;
                }
                if (empty.Left)
                {
                    ReleaseIfHolding(creature, creature.handLeft, "picked up or drew");
                }
                if (empty.Right)
                {
                    ReleaseIfHolding(creature, creature.handRight, "picked up or drew");
                }
            }
        }

        /// <summary>
        /// Hit counts (Body/Hand/Blade Hit Min Hits) end with the stagger; with Disarm Only When Staggered off no stagger ends
        /// them, so hand and blade counts lapse after <see cref="PathHitSettings.UnstaggeredWindowSeconds"/> without a hit.
        /// </summary>
        private static void EndHitCounts()
        {
            if (BodyHits.Count == 0 && HandHits.Count == 0 && BladeHits.Count == 0)
            {
                return;
            }
            BodyHits.EndStaggers(StillStaggered);
            if (RequireStagger)
            {
                HandHits.EndStaggers(StillStaggered);
                BladeHits.EndStaggers(StillStaggered);
            }
            else
            {
                HandHits.EndExpired(Time.unscaledTime, PathHitSettings.UnstaggeredWindowSeconds);
                BladeHits.EndExpired(Time.unscaledTime, PathHitSettings.UnstaggeredWindowSeconds);
            }
            foreach (var id in BodyHitCreatures.Keys.Where(id => BodyHits.Get(id) == 0 && !HandHits.Has(id) && !BladeHits.Has(id)).ToList())
            {
                BodyHitCreatures.Remove(id);
            }
        }

        private static float HitWindow => PathHitSettings.WindowSeconds(RequireStagger);

        /// <summary>Blade hits of this enemy so far in its stagger (or window); used by Blade Hit Disarm.</summary>
        internal static int BladeHitsBefore(Creature enemy) => enemy == null ? 0 : BladeHits.Get(enemy.GetInstanceID(), Time.unscaledTime, HitWindow);

        internal static void CountBladeHit(Creature enemy)
        {
            BodyHitCreatures[enemy.GetInstanceID()] = enemy;
            BladeHits.Add(enemy.GetInstanceID(), Time.unscaledTime, HitWindow);
        }

        internal static void ForgetBladeHits(Creature enemy)
        {
            if (enemy != null)
            {
                BladeHits.Forget(enemy.GetInstanceID());
            }
        }

        private static void OnToggle(bool enabled)
        {
            if (!enabled)
            {
                RestoreAll();
            }
        }

        private static void OnCreatureHit(Creature target, CollisionInstance hit, EventTime eventTime)
        {
            try
            {
                if (target == null || hit == null)
                {
                    return;
                }
                if (eventTime == EventTime.OnStart)
                {
                    HitInfo.RecordStart(target, hit);
                    return;
                }
                Handle(target, hit, HitInfo.WasStaggeredBefore(target, hit));
            }
            catch (Exception ex)
            {
                Dmcs.Log.Info("Disarm Strike error: " + ex);
            }
        }

        private static void Handle(Creature target, CollisionInstance hit, bool staggered)
        {
            var part = HitInfo.PartOf(hit);
            var source = HitInfo.SourceOf(hit);
            if (!DisarmRule.IsDisarmPart(part, IncludeForearm))
            {
                HandleBodyHit(target, hit, source, part, staggered);
                return;
            }
            var reach = DisarmHands.ToRelease(part, DropBothHands);
            var hands = new DisarmHands(
                reach.Left && !DisarmShield.Keeps(IsShield(target.handLeft), ShieldsCanBeDisarmed),
                reach.Right && !DisarmShield.Keeps(IsShield(target.handRight), ShieldsCanBeDisarmed));
            var holds = (hands.Left && Holds(target.handLeft)) || (hands.Right && Holds(target.handRight));
            var handId = target.GetInstanceID();
            var handEarlier = HandHits.Get(handId, Time.unscaledTime, HitWindow);
            var decision = DisarmRule.Decide(new DisarmHit(
                Toggle.Enabled,
                true,
                source,
                target.isPlayer,
                target.isKilled,
                part,
                IncludeForearm,
                RequireStagger,
                staggered,
                holds,
                (float)Dice.NextDouble(),
                Chance / 100f,
                Parry.InDisarmGrace(target),
                HandHit,
                handEarlier,
                HandHitMinHits));
            if (DisarmRule.IsQuiet(decision))
            {
                return;
            }
            if (decision != DisarmDecision.Disarm)
            {
                if (DisarmRule.CountsAsEarlierHit(decision))
                {
                    BodyHitCreatures[handId] = target;
                    HandHits.Add(handId, Time.unscaledTime, HitWindow);
                }
                if (part != HitPart.Other)
                {
                    Dmcs.Log.Debug(Channel, "no hand hit disarm on " + target.name + ": " + decision + " (" + part + ", staggered " + staggered + ")"
                        + (decision == DisarmDecision.TooFewHits ? ", hit " + (handEarlier + 1) + " of " + HandHitMinHits : string.Empty));
                }
                return;
            }
            HandHits.Forget(handId);

            var dropped = new List<string>();
            if (hands.Left)
            {
                Release(target, target.handLeft, hit, dropped, true);
            }
            if (hands.Right)
            {
                Release(target, target.handRight, hit, dropped, true);
            }
            MarkDisarmed(target, hands, "hand hit, " + part, dropped);
        }

        /// <summary>
        /// After any disarm (user 2026-11-22: they "just stood there"): the dice pick a reaction (a short shock, backing
        /// off, or cowering) and its time; the hands stay empty for that time, then the enemy gets its own brain back and
        /// goes for a weapon with the game's own behaviour (BehaviorTree_HumanUnarmed: find, walk to, pick up). With Stays
        /// Permanent it stands still for good after the reaction. The reaction starts once a running stagger is over (most
        /// disarms hit a staggered enemy), at most <see cref="DisarmReactions.MaxStaggerWait"/> later.
        /// </summary>
        private static void MarkDisarmed(Creature target, DisarmHands hands, string how, List<string> dropped)
        {
            var id = target.GetInstanceID();
            Creatures[id] = target;
            EmptyHands[id] = EmptyHands.TryGetValue(id, out var earlier) ? earlier.With(hands) : hands;
            string reacts;
            if (Reactions.TryGetValue(id, out var running))
            {
                // The other hand dropped while it still reacts: the same reaction runs on.
                reacts = "still " + Describe(running.Kind);
            }
            else
            {
                var reaction = DisarmReactions.Pick(Dice.NextDouble(), ShockChance, BackOffChance, CowerChance);
                var reactSeconds = DisarmReactions.Seconds(reaction, ShockTime, BackOffTime, CowerTime);
                if (reaction == DisarmReaction.None)
                {
                    DisarmedWindows.Mark(id, Time.time, DisarmStrikeSettings.NoRegrabSeconds(StayDisarmed, 0f));
                    if (StayDisarmed)
                    {
                        MakePassive(target, id);
                    }
                }
                else
                {
                    Reactions[id] = Reaction.Pending(target, reaction, reactSeconds, Time.time);
                    DisarmedWindows.Mark(id, Time.time, DisarmStrikeSettings.NoRegrabSeconds(StayDisarmed, reactSeconds + DisarmReactions.MaxStaggerWait));
                }
                reacts = Describe(reaction) + (reaction == DisarmReaction.None ? "" : " for " + reactSeconds.ToString("0", CultureInfo.InvariantCulture) + " s");
            }
            Dmcs.Log.Debug(Channel, "disarmed " + target.name + " (" + how + "): dropped " + string.Join(", ", dropped) + ", " + reacts
                + (StayDisarmed ? ", then stands still for good" : ", then goes for a weapon"));
            Disarmed?.Invoke(target);
        }

        private static string Describe(DisarmReaction reaction)
        {
            switch (reaction)
            {
                case DisarmReaction.Shock: return "freezes in shock";
                case DisarmReaction.BackOff: return "backs off";
                case DisarmReaction.Cower: return "cowers";
                default: return "no reaction";
            }
        }

        /// <summary>Starts the reaction with the game's own means; a reaction the brain cannot do falls back to the shock.</summary>
        private static DisarmReaction StartReaction(Creature target, int id, DisarmReaction reaction, float seconds)
        {
            var instance = target.brain != null ? target.brain.instance : null;
            switch (reaction)
            {
                case DisarmReaction.BackOff:
                    var move = instance?.GetModule<BrainModuleMove>(false);
                    if (move == null || instance.tree == null || CurrentPlayer.Body == null)
                    {
                        break;
                    }
                    // Its behaviour tree pauses (as BrainModuleFear.Panic does) while DMCS walks it backwards, facing the player.
                    instance.tree.Reset();
                    instance.updateTree = false;
                    move.TurnTo(CurrentPlayer.Body.transform, BackOffTurn);
                    return reaction;
                case DisarmReaction.Cower:
                    var fear = instance?.GetModule<BrainModuleFear>(false);
                    if (fear == null)
                    {
                        break;
                    }
                    // The game's own panic: a scream, the HumanCower animation, ended early by a hit or a push.
                    fear.Panic(seconds);
                    return reaction;
                case DisarmReaction.None:
                    return reaction;
            }
            return MakePassive(target, id) ? DisarmReaction.Shock : DisarmReaction.None;
        }

        /// <summary>
        /// Every frame: starts a waiting reaction once its stagger is over, walks a backing-off enemy, ends a reaction whose
        /// time is up.
        /// </summary>
        private static void UpdateReactions()
        {
            if (Reactions.Count == 0)
            {
                return;
            }
            var now = Time.time;
            foreach (var pair in Reactions.ToList())
            {
                var r = pair.Value;
                if (r.Creature == null || r.Creature.isKilled)
                {
                    Reactions.Remove(pair.Key);
                    continue;
                }
                if (!r.Started)
                {
                    if (DisarmReactions.ReadyToReact(HitInfo.IsStaggered(r.Creature), now - r.MarkedAt))
                    {
                        var kind = StartReaction(r.Creature, pair.Key, r.Kind, r.Seconds);
                        Reactions[pair.Key] = r.Start(kind, now);
                        // The no-regrab window now ends exactly with the reaction.
                        DisarmedWindows.Remove(pair.Key);
                        DisarmedWindows.Mark(pair.Key, now, DisarmStrikeSettings.NoRegrabSeconds(StayDisarmed, r.Seconds));
                        Dmcs.Log.Debug(Channel, r.Creature.name + " " + Describe(kind) + " now (" + r.Seconds.ToString("0", CultureInfo.InvariantCulture)
                            + " s, waited " + (now - r.MarkedAt).ToString("0.0", CultureInfo.InvariantCulture) + " s for its stagger)");
                    }
                    continue;
                }
                if (now >= r.EndsAt)
                {
                    EndReaction(pair.Key);
                    continue;
                }
                if (r.Kind == DisarmReaction.BackOff)
                {
                    r.Creature.brain?.instance?.GetModule<BrainModuleMove>(false)?.UpdateMoveCycleDirection(Vector3.back, DisarmReactions.BackOffSpeedRatio, 0.5f);
                }
            }
        }

        /// <summary>The reaction is over: the enemy moves on its own again, or with Stays Permanent stands still for good.</summary>
        private static void EndReaction(int id)
        {
            if (!Reactions.TryGetValue(id, out var r))
            {
                return;
            }
            Reactions.Remove(id);
            var creature = r.Creature;
            if (!r.Started || creature == null || creature.isKilled || creature.brain == null || creature.brain.instance == null)
            {
                return;
            }
            var instance = creature.brain.instance;
            if (r.Kind == DisarmReaction.BackOff)
            {
                var move = instance.GetModule<BrainModuleMove>(false);
                move?.StopTurn(BackOffTurn);
                move?.StopMove();
                instance.updateTree = true;
            }
            if (r.Kind == DisarmReaction.Cower && StayDisarmed)
            {
                var fear = instance.GetModule<BrainModuleFear>(false);
                if (fear != null && fear.isCowering)
                {
                    fear.StopPanic();
                }
            }
            if (StayDisarmed)
            {
                MakePassive(creature, id);
            }
            Dmcs.Log.Debug(Channel, creature.name + " is done with its reaction (" + Describe(r.Kind) + ")");
        }

        /// <summary>Body Hit Disarm: a body hit on a staggered NPC drops its weapons with a chance that rises per earlier hit.</summary>
        private static void HandleBodyHit(Creature target, CollisionInstance hit, HitSource source, HitPart part, bool staggered)
        {
            var id = target.GetInstanceID();
            var hands = new DisarmHands(
                !DisarmShield.Keeps(IsShield(target.handLeft), ShieldsCanBeDisarmed),
                !DisarmShield.Keeps(IsShield(target.handRight), ShieldsCanBeDisarmed));
            var droppable = (hands.Left && Holds(target.handLeft)) || (hands.Right && Holds(target.handRight));
            var earlier = BodyHits.Get(id);
            var result = BodyHitDropRule.Decide(new BodyHit(
                Toggle.Enabled,
                BodyHitDrop,
                source,
                target.isPlayer,
                target.isKilled,
                part,
                IncludeForearm,
                staggered,
                droppable,
                earlier,
                (float)Dice.NextDouble(),
                BodyHitDropRule.NpcChance(
                    BodyHitDropChance / 100f,
                    target.data != null && target.data.gender == CreatureData.Gender.Female,
                    FemaleChance / 100f,
                    IsSmaller(target),
                    SmallerChance / 100f),
                DropChancePerExtraHit / 100f,
                Parry.InDisarmGrace(target),
                BodyHitMinHits));
            if (BodyHitDropRule.IsQuiet(result.Decision))
            {
                return;
            }
            var where = hit.damageStruct.hitRagdollPart != null ? hit.damageStruct.hitRagdollPart.type.ToString() : part.ToString();
            if (result.Decision != BodyHitDecision.Drop)
            {
                var signal = string.Empty;
                if (BodyHitDropRule.CountsAsEarlierHit(result.Decision))
                {
                    BodyHits.Add(id);
                    BodyHitCreatures[id] = target;
                    signal = Signal(target, hit);
                }
                Dmcs.Log.Debug(Channel, "no body hit disarm on " + target.name + " (" + where + "): " + result.Decision
                    + (result.Decision == BodyHitDecision.ChanceFailed ? " at " + Percent(result.Chance) + ", hit " + (earlier + 1) + " in this stagger" : string.Empty)
                    + (result.Decision == BodyHitDecision.TooFewHits ? ", hit " + (earlier + 1) + " of " + BodyHitMinHits : string.Empty)
                    + signal);
                return;
            }
            BodyHits.Forget(id);
            BodyHitCreatures.Remove(id);
            var dropped = new List<string>();
            if (hands.Left)
            {
                Release(target, target.handLeft, hit, dropped, true);
            }
            if (hands.Right)
            {
                Release(target, target.handRight, hit, dropped, true);
            }
            MarkDisarmed(target, hands, "body hit, " + where + ", " + Percent(result.Chance) + ", hit " + (earlier + 1) + " in this stagger", dropped);
        }

        /// <summary>The grip loosened but held: sparks at the held weapons and a pulse in the hitting hand, as set.</summary>
        private static string Signal(Creature target, CollisionInstance hit)
        {
            var sparks = LoosenedSpark ? Spark(target.handLeft) + Spark(target.handRight) : 0;
            var hand = LoosenedHaptics ? PlayerHandOf(hit) : null;
            if (hand != null)
            {
                hand.HapticTick(1f);
            }
            return (sparks > 0 ? ", sparks " + sparks : string.Empty) + (hand != null ? ", haptic pulse" : string.Empty);
        }

        private static int Spark(RagdollHand hand)
        {
            if (!Holds(hand))
            {
                return 0;
            }
            return OneShotEffect.Play(DisarmStrikeSettings.SparkEffectId, hand.grabbedHandle.transform.position) ? 1 : 0;
        }

        /// <summary>The player's hand behind a hit: the hand holding (or last holding) the item, or the punching hand.</summary>
        private static RagdollHand PlayerHandOf(CollisionInstance hit)
        {
            var player = CurrentPlayer.Body;
            var handler = hit.damageStruct.damager != null ? hit.damageStruct.damager.collisionHandler : null;
            if (handler == null && hit.sourceColliderGroup != null)
            {
                handler = hit.sourceColliderGroup.collisionHandler;
            }
            if (player == null || handler == null)
            {
                return null;
            }
            if (handler.item != null)
            {
                var holding = handler.item.handlers.FirstOrDefault(h => h != null && h.creature == player);
                return holding ?? (handler.item.lastHandler != null && handler.item.lastHandler.creature == player ? handler.item.lastHandler : null);
            }
            return handler.ragdollPart is RagdollHand punching && punching.creature == player ? punching : null;
        }

        /// <summary>Creature.GetHeight = morphology.height * lossyScale.y, for the NPC and the player's body alike.</summary>
        private static bool IsSmaller(Creature target)
        {
            var player = CurrentPlayer.Body;
            return player != null && SizeFilter.IsSmaller(target.GetHeight(), player.GetHeight(), SmallerMargin / 100f);
        }

        private static bool StillStaggered(int id)
        {
            return BodyHitCreatures.TryGetValue(id, out var creature) && creature != null && !creature.isKilled
                && HitInfo.IsStaggered(creature);
        }

        private static string Percent(float chance)
        {
            return (chance * 100f).ToString("0", CultureInfo.InvariantCulture) + " %";
        }

        private static bool IsShield(RagdollHand hand)
        {
            return Holds(hand) && IsShieldItem(hand.grabbedHandle.item);
        }

        /// <summary>As the game's own hand-hit disarm tells a shield (BrainModuleEquipment.OnDamage).</summary>
        internal static bool IsShieldItem(Item item)
        {
            return item != null && item.data != null && item.data.moduleAI != null
                && item.data.moduleAI.primaryClass == ItemModuleAI.WeaponClass.Shield;
        }

        private static bool Holds(RagdollHand hand)
        {
            return hand != null && hand.grabbedHandle != null && hand.grabbedHandle.item != null;
        }

        /// <summary>
        /// A disarm along a direction, for Clash of Might (a won lock, the simple variant's block at the star; runs while
        /// Disarm Strike itself is off too, as it is Clash of Might's own outcome) and Twist Disarm: the hand lets go, the
        /// weapon flies off along the direction (Fling Force), then the same no-regrab lock as every other disarm path.
        /// </summary>
        internal static bool DisarmAlong(Creature target, RagdollHand hand, Vector3 direction, string how, CollisionInstance hit = null, bool fling = true)
        {
            if (target == null || target.isKilled || !Holds(hand))
            {
                return false;
            }
            var dropped = new List<string>();
            Release(target, hand, hit, dropped, fling, direction);
            if (dropped.Count == 0)
            {
                return false;
            }
            MarkDisarmed(target, new DisarmHands(hand.side == Side.Left, hand.side == Side.Right), how, dropped);
            return true;
        }

        private static void Release(Creature target, RagdollHand hand, CollisionInstance hit, List<string> dropped, bool fling, Vector3? along = null)
        {
            if (!Holds(hand))
            {
                return;
            }
            var handle = hand.grabbedHandle;
            var item = handle.item;
            hand.TryRelease();
            EventManager.InvokeDisarm(target, hand, handle, hit);
            var name = item.data != null ? item.data.id : item.name;
            if (fling && (hit != null || along.HasValue) && FlingForce > 0f && item.handlers.Count == 0 && item.physicBody != null)
            {
                var direction = along.HasValue && along.Value.sqrMagnitude > 0.0001f ? along.Value.normalized
                    : hit != null && hit.impactVelocity.sqrMagnitude > 0.0001f
                    ? hit.impactVelocity.normalized
                    : (item.transform.position - target.transform.position).normalized;
                item.physicBody.AddForce(direction * FlingForce, ForceMode.VelocityChange);
                name += " (flung at " + FlingForce.ToString("0.0", CultureInfo.InvariantCulture) + " m/s)";
            }
            dropped.Add(name);
            if (item.handlers.Count == 0)
            {
                KnockedAway?.Invoke(item);
            }
        }

        private static void ReleaseIfHolding(Creature creature, RagdollHand hand, string what)
        {
            if (!Holds(hand))
            {
                return;
            }
            var item = hand.grabbedHandle.item;
            hand.TryRelease();
            Dmcs.Log.Debug(Channel, creature.name + " " + what + " '" + (item.data != null ? item.data.id : item.name) + "' while disarmed: released");
        }

        /// <summary>The game's passive brain (Brain.Load swaps brains at runtime); the original id is kept to give it back.</summary>
        private static bool MakePassive(Creature target, int id)
        {
            var brain = target.brain;
            var current = brain != null && brain.instance != null ? brain.instance.id : null;
            if (brain == null || current == null)
            {
                return false;
            }
            if (current == DisarmStrikeSettings.PassiveBrainId)
            {
                return true;
            }
            if (!OriginalBrains.ContainsKey(id))
            {
                OriginalBrains[id] = current;
            }
            brain.Load(DisarmStrikeSettings.PassiveBrainId);
            return brain.instance != null && brain.instance.id == DisarmStrikeSettings.PassiveBrainId;
        }

        private static void Restore(int id)
        {
            EndReaction(id);
            Creatures.TryGetValue(id, out var creature);
            Creatures.Remove(id);
            EmptyHands.Remove(id);
            if (!OriginalBrains.TryGetValue(id, out var original))
            {
                if (creature != null && !creature.isKilled)
                {
                    Dmcs.Log.Debug(Channel, creature.name + " may re-arm");
                }
                return;
            }
            OriginalBrains.Remove(id);
            if (creature == null || creature.isKilled || creature.brain == null)
            {
                return;
            }
            creature.brain.Load(original);
            Dmcs.Log.Debug(Channel, creature.name + " may re-arm: brain '" + original + "' back");
        }

        private static void OnCreatureDespawn(Creature creature, EventTime eventTime)
        {
            if (creature == null || eventTime != EventTime.OnStart)
            {
                return;
            }
            // Pooled creatures load their own brain again on reuse (Creature.Load -> brain.Load(data.brainId)).
            var id = creature.GetInstanceID();
            DisarmedWindows.Remove(id);
            Creatures.Remove(id);
            EmptyHands.Remove(id);
            OriginalBrains.Remove(id);
            Reactions.Remove(id);
            BodyHits.Forget(id);
            HandHits.Forget(id);
            BladeHits.Forget(id);
            BodyHitCreatures.Remove(id);
        }

        /// <summary>A disarmed enemy's reaction: waiting for its stagger to end, then running until EndsAt (game time).</summary>
        private readonly struct Reaction
        {
            private Reaction(Creature creature, DisarmReaction kind, float seconds, float markedAt, bool started, float endsAt)
            {
                Creature = creature;
                Kind = kind;
                Seconds = seconds;
                MarkedAt = markedAt;
                Started = started;
                EndsAt = endsAt;
            }

            public Creature Creature { get; }
            public DisarmReaction Kind { get; }
            public float Seconds { get; }
            public float MarkedAt { get; }
            public bool Started { get; }
            public float EndsAt { get; }

            public static Reaction Pending(Creature creature, DisarmReaction kind, float seconds, float now) =>
                new Reaction(creature, kind, seconds, now, false, float.PositiveInfinity);

            public Reaction Start(DisarmReaction kind, float now) => new Reaction(Creature, kind, Seconds, MarkedAt, true, now + Seconds);
        }
    }
}
