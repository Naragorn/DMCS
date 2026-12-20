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
    /// Adrenaline steps 4b/4c: the critical (Dark Messiah's fatality), the hit the full meter waits for.
    /// Time: the game's TimeManager.SetSlowMotion, with the Hyperfocus skill's player buffs in Hyperfocus mode
    /// (SpellPowerSlowTime.BuffPlayer: Creature.AddJointForceMultiplier, Locomotion.SetSpeedModifier/SetPhysicModifier).
    /// Chest stab: BrainModuleDeath picks its dying clip from stabAnimationData/defaultAnimationData synchronously
    /// inside Creature.Kill (TryPlayAnimation → DyingCoroutine → AnimationData.Pick before its first yield), so DMCS
    /// gives that NPC a kneeling-only copy for the kill and puts the game's data back right after.
    /// </summary>
    public static class AdrenalineCritical
    {
        private const string Channel = "Adrenaline";
        private const string StabDeathsId = "HumanStabDeaths";

        /// <summary>Handler key for the game's modifier lists (joint force, speed, physics).</summary>
        private static readonly object Handler = new object();

        private static readonly Dictionary<int, SwappedDeath> Swapped = new Dictionary<int, SwappedDeath>();

        /// <summary>Enemies dying on their knees after a chest stab: kick or behead them until the time.</summary>
        private static readonly Dictionary<int, Victim> Finishers = new Dictionary<int, Victim>();

        /// <summary>Enemies that gave up alive (step 4c; kneeling or cowering, SurrenderPoses): any hit executes them until the time.</summary>
        private static readonly Dictionary<int, Victim> Kneeling = new Dictionary<int, Victim>();

        private static readonly System.Random Dice = new System.Random();

        /// <summary>Cut-off heads waiting for the game's cut to finish before they get their push.</summary>
        private static readonly List<HeadPush> FlyingHeads = new List<HeadPush>();


        private static bool _timeOwned;
        private static bool _waitLogged;
        private static bool _playerBuffed;
        private static float _timeScale;
        private static float _timeEndsAt;

        [ModOption(name = AdrenalineSettings.CriticalTimeModeName, tooltip = "Slow-motion of the critical. Hyperfocus: the world slows, you keep moving fast (the game's Hyperfocus). Slow Time: everything slows, you too (the game's slow time).", valueSourceName = nameof(TimeModeValues), category = DmcsCategories.Adrenaline, categoryOrder = DmcsCategories.AdrenalineOrder, order = 17)]
        public static string TimeMode { get; set; } = AdrenalineSettings.DefaultTimeMode;

        [ModOption(name = AdrenalineSettings.HyperfocusScaleName, tooltip = "World speed during a Hyperfocus critical (the game's Hyperfocus: 0.1).", valueSourceName = nameof(HyperfocusScaleValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.AdrenalineOrder * 100 + 25)]
        [ModOptionSlider]
        public static float HyperfocusScale { get; set; } = AdrenalineSettings.HyperfocusScale.Default;

        [ModOption(name = AdrenalineSettings.HyperfocusDurationName, tooltip = "Real seconds a Hyperfocus critical lasts.", valueSourceName = nameof(HyperfocusDurationValues), category = DmcsCategories.Adrenaline, categoryOrder = DmcsCategories.AdrenalineOrder, order = 19)]
        [ModOptionSlider]
        public static float HyperfocusDuration { get; set; } = AdrenalineSettings.HyperfocusDuration.Default;

        [ModOption(name = AdrenalineSettings.SlowTimeScaleName, tooltip = "World and player speed during a Slow Time critical (the game's slow time: 0.5).", valueSourceName = nameof(SlowTimeScaleValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.AdrenalineOrder * 100 + 26)]
        [ModOptionSlider]
        public static float SlowTimeScale { get; set; } = AdrenalineSettings.SlowTimeScale.Default;

        [ModOption(name = AdrenalineSettings.SlowTimeDurationName, tooltip = "Real seconds a Slow Time critical lasts.", valueSourceName = nameof(SlowTimeDurationValues), category = DmcsCategories.Adrenaline, categoryOrder = DmcsCategories.AdrenalineOrder, order = 21)]
        [ModOptionSlider]
        public static float SlowTimeDuration { get; set; } = AdrenalineSettings.SlowTimeDuration.Default;

        [ModOption(name = AdrenalineSettings.NeedsHardSwingName, tooltip = "Only a hard hit is the critical; lighter hits are normal hits.", category = DmcsCategories.Adrenaline, categoryOrder = DmcsCategories.AdrenalineOrder, order = 22)]
        public static bool NeedsHardSwing { get; set; } = AdrenalineSettings.DefaultNeedsHardSwing;

        [ModOption(name = AdrenalineSettings.MinSwingSpeedName, tooltip = "How fast (m/s) the weapon, fist or kick must hit to be the critical.", valueSourceName = nameof(MinSwingSpeedValues), category = DmcsCategories.Adrenaline, categoryOrder = DmcsCategories.AdrenalineOrder, order = 23)]
        [ModOptionSlider]
        public static float MinSwingSpeed { get; set; } = AdrenalineSettings.MinSwingSpeed.Default;

        [ModOption(name = AdrenalineSettings.RangedCountsName, tooltip = "Thrown weapons and spells can be the critical too.", category = DmcsCategories.Adrenaline, categoryOrder = DmcsCategories.AdrenalineOrder, order = 24)]
        public static bool RangedCounts { get; set; } = AdrenalineSettings.DefaultRangedCounts;

        [ModOption(name = AdrenalineSettings.KillsName, tooltip = "The critical always kills, like Dark Messiah's fatality.", category = DmcsCategories.Adrenaline, categoryOrder = DmcsCategories.AdrenalineOrder, order = 25)]
        public static bool Kills { get; set; } = AdrenalineSettings.DefaultKills;

        [ModOption(name = AdrenalineSettings.DismemberName, tooltip = "A critical with a cutting edge (a slash) cuts off the hit head, arm or leg (where the game allows it). Blunt hits, stabs, fists and kicks kill without a cut.", category = DmcsCategories.Adrenaline, categoryOrder = DmcsCategories.AdrenalineOrder, order = 26)]
        public static bool Dismember { get; set; } = AdrenalineSettings.DefaultDismember;

        [ModOption(name = AdrenalineSettings.DismemberChanceName, tooltip = "Chance (%) that a critical with a cutting edge cuts something off. Lower it for fewer severed limbs.", valueSourceName = nameof(DismemberChanceValues), category = DmcsCategories.Adrenaline, categoryOrder = DmcsCategories.AdrenalineOrder, order = 27)]
        [ModOptionSlider]
        public static int DismemberChance { get; set; } = AdrenalineSettings.DefaultDismemberChance;

        [ModOption(name = AdrenalineSettings.KnockbackName, tooltip = "How hard (m/s) the critical throws the enemy along the hit. 0 = no throw.", valueSourceName = nameof(KnockbackValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.AdrenalineOrder * 100 + 27)]
        [ModOptionSlider]
        public static float Knockback { get; set; } = AdrenalineSettings.Knockback.Default;

        [ModOption(name = AdrenalineSettings.BattleCryName, tooltip = "You shout on the critical (your character's own attack shout).", category = DmcsCategories.Adrenaline, categoryOrder = DmcsCategories.AdrenalineOrder, order = 28)]
        public static bool BattleCry { get; set; } = AdrenalineSettings.DefaultBattleCry;

        [ModOption(name = AdrenalineSettings.ChestStabKneelsName, tooltip = "A critical stab into the chest makes the enemy sink to its knees and die. Kick it away or let it fall.", category = DmcsCategories.Adrenaline, categoryOrder = DmcsCategories.AdrenalineOrder, order = 29)]
        public static bool ChestStabKneels { get; set; } = AdrenalineSettings.DefaultChestStabKneels;

        [ModOption(name = AdrenalineSettings.ExecutionWindowName, tooltip = "Seconds a beaten enemy waits for you: after a chest stab, kick it away or behead it; after it gave up on its own, any hit executes it.", valueSourceName = nameof(ExecutionWindowValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.AdrenalineOrder * 100 + 30)]
        [ModOptionSlider]
        public static float ExecutionWindow { get; set; } = AdrenalineSettings.ExecutionWindow.Default;

        [ModOption(name = AdrenalineSettings.KneelEnabledName, tooltip = "With a full meter, the enemy gives up (kneels or cowers) when you land no hit for a while or only light hits.", category = DmcsCategories.Adrenaline, categoryOrder = DmcsCategories.AdrenalineOrder, order = 31)]
        public static bool KneelEnabled { get; set; } = AdrenalineSettings.DefaultKneelEnabled;

        [ModOption(name = AdrenalineSettings.KneelAfterNoHitName, tooltip = "Seconds without a hit (meter full) before the enemy kneels.", valueSourceName = nameof(KneelAfterNoHitValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.AdrenalineOrder * 100 + 32)]
        [ModOptionSlider]
        public static float KneelAfterNoHit { get; set; } = AdrenalineSettings.KneelAfterNoHit.Default;

        [ModOption(name = AdrenalineSettings.KneelAfterLightHitsName, tooltip = "Light hits (meter full) after which the enemy kneels.", valueSourceName = nameof(LightHitValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.AdrenalineOrder * 100 + 33)]
        [ModOptionSlider]
        public static int KneelAfterLightHits { get; set; } = AdrenalineSettings.DefaultKneelAfterLightHits;

        [ModOption(name = "Kneel Max Distance", tooltip = "Only an enemy this near you (m) kneels: the one you hit last, else the nearest one attacking you.", valueSourceName = nameof(KneelMaxDistanceValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.AdrenalineOrder * 100 + 34)]
        [ModOptionSlider]
        public static float KneelMaxDistance { get; set; } = AdrenalineSettings.KneelMaxDistance.Default;

        [ModOption(name = AdrenalineSettings.KneelDeathChanceName, tooltip = "Chance (%) that an enemy who gave up and was not executed dies instead of standing up.", valueSourceName = nameof(KneelDeathChanceValues), category = DmcsCategories.Adrenaline, categoryOrder = DmcsCategories.AdrenalineOrder, order = 35)]
        [ModOptionSlider]
        public static int KneelDeathChance { get; set; } = AdrenalineSettings.DefaultKneelDeathChance;

        public static ModOptionFloat[] ExecutionWindowValues() => Floats(AdrenalineSettings.ExecutionWindow, "0", " s");

        public static ModOptionFloat[] KneelAfterNoHitValues() => Floats(AdrenalineSettings.KneelAfterNoHit, "0.0", " s");

        public static ModOptionFloat[] KneelMaxDistanceValues() => Floats(AdrenalineSettings.KneelMaxDistance, "0.0", " m");

        public static ModOptionInt[] LightHitValues() =>
            AdrenalineSettings.LightHitValues().Select(v => new ModOptionInt(v.ToString(CultureInfo.InvariantCulture), v)).ToArray();

        public static ModOptionInt[] KneelDeathChanceValues() =>
            DisarmStrikeSettings.ChanceValues().Select(v => new ModOptionInt(v.ToString(CultureInfo.InvariantCulture) + " %", v)).ToArray();

        public static ModOptionInt[] DismemberChanceValues() => KneelDeathChanceValues();

        public static ModOptionString[] TimeModeValues() => CriticalTimeModes.Names.Select(n => new ModOptionString(n, null, n)).ToArray();

        public static ModOptionFloat[] HyperfocusScaleValues() => Floats(AdrenalineSettings.HyperfocusScale, "0.00", "×");

        public static ModOptionFloat[] HyperfocusDurationValues() => Floats(AdrenalineSettings.HyperfocusDuration, "0.0", " s");

        public static ModOptionFloat[] SlowTimeScaleValues() => Floats(AdrenalineSettings.SlowTimeScale, "0.00", "×");

        public static ModOptionFloat[] SlowTimeDurationValues() => Floats(AdrenalineSettings.SlowTimeDuration, "0.0", " s");

        public static ModOptionFloat[] MinSwingSpeedValues() => Floats(AdrenalineSettings.MinSwingSpeed, "0.00", " m/s");

        public static ModOptionFloat[] KnockbackValues() => Floats(AdrenalineSettings.Knockback, "0", " m/s");

        /// <summary>Whether this hit is the critical (the meter's state is passed in).</summary>
        public static CriticalDecision Decide(bool enabled, bool ready, Creature target, CollisionInstance hit, HitSource source, bool armed = true)
        {
            return CriticalRule.Decide(new CriticalHit(
                enabled, ready, source, RangedCounts, target.isPlayer, target.isKilled,
                NeedsHardSwing, hit.impactVelocity.magnitude, MinSwingSpeed, armed));
        }

        private static bool IsStab(CollisionInstance hit) => CriticalRule.IsStab(hit.damageStruct.damageType == DamageType.Pierce);

        public static bool IsKneeling(Creature target) => target != null && Kneeling.ContainsKey(target.GetInstanceID());

        public static bool IsFinishable(Creature target) => target != null && Finishers.ContainsKey(target.GetInstanceID());

        /// <summary>An enemy kneels (alive, or dying after a chest stab) and waits for the execution or the finish.</summary>
        public static bool HasExecutionWindow => Finishers.Count > 0 || Kneeling.Count > 0;

        public static bool IsChestStab(CollisionInstance hit)
        {
            var part = hit.damageStruct.hitRagdollPart;
            return ChestStabKneels && CriticalRule.IsChestStab(
                part != null && part.type == RagdollPart.Type.Torso,
                hit.damageStruct.damageType == DamageType.Pierce);
        }

        /// <summary>
        /// At the hit's start, before the game's damage may kill: a chest-stab critical gets the kneeling deaths,
        /// so the kneel also happens when the stab's own damage kills.
        /// </summary>
        public static void Prepare(Creature target, CollisionInstance hit)
        {
            if (IsChestStab(hit) || (IsKneeling(target) && IsStab(hit)))
            {
                SwapToKneel(target);
            }
        }

        /// <summary>At the hit's end: the critical itself.</summary>
        public static void Execute(Creature target, CollisionInstance hit, HitSource source, bool stabKneels = false)
        {
            var part = hit.damageStruct.hitRagdollPart;
            var partName = part != null ? part.type.ToString() : "?";
            Dmcs.Log.Debug(Channel, "CRITICAL on " + target.name + " (" + partName + ", " + source + ", swing "
                + hit.impactVelocity.magnitude.ToString("0.00", CultureInfo.InvariantCulture) + " m/s)");
            if (BattleCry)
            {
                Shout();
            }
            if (IsChestStab(hit) || (stabKneels && IsStab(hit)))
            {
                // The slow-motion waits for the finish: the kick or the beheading.
                ChestStab(target, hit);
                return;
            }
            StartTime();
            Restore(target);
            var type = hit.damageStruct.damageType;
            var weapon = hit.damageStruct.damager != null && hit.damageStruct.damager.collisionHandler != null ? hit.damageStruct.damager.collisionHandler.item : null;
            var touched = "no weapon";
            var edge = weapon != null && ClashOfMight.Touching(hit, weapon, out touched);
            var bluntByEdge = CriticalRule.BluntByEdge(type == DamageType.Blunt, edge);
            var mayCut = CriticalRule.Cuts(Dismember, part != null, type == DamageType.Slash, bluntByEdge);
            var roll = (float)Dice.NextDouble();
            if (mayCut && !CriticalRule.CutRolls(DismemberChance, roll))
            {
                Dmcs.Log.Debug(Channel, "no cut (Critical Dismember Chance " + DismemberChance + " %, rolled " + Mathf.RoundToInt(roll * 100f) + ")");
            }
            else if (mayCut)
            {
                var cut = Cut(part, out var where);
                Dmcs.Log.Debug(Channel, cut
                    ? "cut off " + where + (bluntByEdge ? " (blunt contact of the edge: " + touched + ")" : string.Empty)
                    : "no cut (" + where + ")");
            }
            else if (Dismember && part != null)
            {
                Dmcs.Log.Debug(Channel, "no cut (" + type + " hit by " + touched + ": only a cutting edge cuts)");
            }
            if (Kills && !target.isKilled)
            {
                target.Kill(hit);
                Dmcs.Log.Debug(Channel, "killed " + target.name);
            }
            Throw(target, hit);
        }

        /// <summary>
        /// Cuts the hit part off: the game's own safe cut first (head and neck at the neck, an arm or leg as a whole), and
        /// where that has none (a hand, a foot) the part the game's slicing would take: the hit part if it may be sliced,
        /// else the one above it (CriticalRule.CutTarget; headset run 2026-11-28: three hand hits cut nothing).
        /// </summary>
        private static bool Cut(RagdollPart part, out string where)
        {
            where = part.type.ToString();
            if (part.SafeSlice())
            {
                return true;
            }
            var parent = part.parentPart;
            switch (CriticalRule.CutTarget(part.sliceAllowed, parent != null, parent != null && parent.sliceAllowed))
            {
                case CutAt.Part:
                    if (part.TrySlice())
                    {
                        return true;
                    }
                    where = part.type + ": the game refused";
                    return false;
                case CutAt.Parent:
                    if (parent.TrySlice())
                    {
                        where = parent.type + " (above the " + part.type + ")";
                        return true;
                    }
                    where = part.type + " and " + parent.type + " above it: the game refused";
                    return false;
                default:
                    where = part.type + " cannot be cut off";
                    return false;
            }
        }

        public static void Update()
        {
            if (_shoutPicked >= 0)
            {
                TryShout(ShoutClips(out _));
            }
            var now = Time.unscaledTime;
            if (_timeOwned && now >= _timeEndsAt)
            {
                EndTime();
            }
            for (var i = FlyingHeads.Count - 1; i >= 0; i--)
            {
                var push = FlyingHeads[i];
                if (push.Head == null || now >= push.GiveUpAt)
                {
                    FlyingHeads.RemoveAt(i);
                    continue;
                }
                if (push.Head.isSliced)
                {
                    push.Head.physicBody?.AddForce(push.Velocity, ForceMode.VelocityChange);
                    FlyingHeads.RemoveAt(i);
                    Dmcs.Log.Debug(Channel, "the head flies");
                }
            }
            foreach (var id in Finishers.Where(f => now >= f.Value.Until || f.Value.Creature == null).Select(f => f.Key).ToList())
            {
                Finishers.Remove(id);
            }
            // As BrainModuleFear.OnUpdate keeps a cowering NPC's animation: the creature's own UpdateDynamicAnimation
            // clears the flag when the animator is not busy for a frame, while the loop still runs.
            foreach (var victim in Kneeling.Values)
            {
                var c = victim.Creature;
                if (c != null && !c.isKilled && !c.isPlayingDynamicAnimation && c.animator != null && c.animator.GetBool(Creature.hashDynamicLoop3))
                {
                    c.isPlayingDynamicAnimation = true;
                }
            }
            foreach (var pair in Kneeling.Where(k => now >= k.Value.Until || k.Value.Creature == null || k.Value.Creature.isKilled).ToList())
            {
                EndKneel(pair.Key, pair.Value);
            }
            SurrenderPoses.Update();
        }

        /// <summary>A hit on an enemy dying on its knees after a chest stab: kick it away or behead it (slow-motion).</summary>
        public static bool TryFinish(Creature target, CollisionInstance hit, HitSource source)
        {
            if (!Finishers.TryGetValue(target.GetInstanceID(), out var victim))
            {
                return false;
            }
            var part = hit.damageStruct.hitRagdollPart;
            var headOrNeck = part != null && (part.type == RagdollPart.Type.Head || part.type == RagdollPart.Type.Neck);
            var move = FinishRule.Decide(Time.unscaledTime < victim.Until, source, HitInfo.IsByFootOrLeg(hit), headOrNeck,
                hit.damageStruct.damageType == DamageType.Slash);
            if (move == FinishMove.None)
            {
                return false;
            }
            Finishers.Remove(target.GetInstanceID());
            if (move == FinishMove.Kick)
            {
                StartTime();
                Throw(target, hit);
                Dmcs.Log.Debug(Channel, "kicked " + target.name + " away");
                return true;
            }
            // Ragdoll.TrySlice only starts the cut (SliceCoroutine sets isSliced later): the push waits for it in Update.
            var head = target.ragdoll != null ? target.ragdoll.headPart : null;
            var cut = head != null && (head.isSliced || head.SafeSlice());
            if (!cut)
            {
                Dmcs.Log.Debug(Channel, "no beheading on " + target.name + ": the game refused the cut");
                return true;
            }
            StartTime();
            if (Knockback > 0f)
            {
                FlyingHeads.Add(new HeadPush(head, Direction(target, hit) * Knockback, Time.unscaledTime + 1f));
            }
            Dmcs.Log.Debug(Channel, "beheaded " + target.name);
            return true;
        }

        /// <summary>
        /// Step 4c: the enemy gives up, alive, in one of the surrender poses (SurrenderPoses: kneel, kneel looking up,
        /// cower). Held the way the game's own BrainModuleFear.Panic holds a cowering NPC: brain incapacitated, behaviour
        /// tree reset and paused, stance idle, then the animation (a running behaviour tree stops dynamic animations, e.g.
        /// BrainModuleMove.StopAnimation while moving). Every pose is "kneeling" to the rest of DMCS (IsKneeling).
        /// </summary>
        public static bool KneelAlive(Creature target, KneelReason reason)
        {
            if (target == null || target.isKilled || target.brain == null || target.brain.instance == null || IsKneeling(target))
            {
                return false;
            }
            var brain = target.brain;
            brain.isIncapacitated = true;
            brain.instance.tree.Reset();
            brain.instance.updateTree = false;
            brain.instance.GetModule<BrainModuleStance>(false)?.SetStance(BrainModuleStance.Stance.Idle);
            target.StopAnimation(true);
            var pose = SurrenderPoses.Pick(out var data);
            if (data == null || data.animationClips.Any(c => c.animationClip == null))
            {
                Dmcs.Log.Debug(Channel, "surrender animation " + SurrenderPoseRule.Name(pose) + " not loaded: "
                    + (data == null ? "no catalog entry" : string.Join(", ", data.animationClips.Select(c => c.address + "=" + (c.animationClip != null ? "ok" : "null")))));
            }
            if (data != null)
            {
                target.PlayAnimation(data);
            }
            SurrenderPoses.Begin(target, pose);
            Kneeling[target.GetInstanceID()] = new Victim(target, Time.unscaledTime + ExecutionWindow, data);
            Dmcs.Log.Debug(Channel, target.name + " kneels (" + reason + "): execute within "
                + ExecutionWindow.ToString("0", CultureInfo.InvariantCulture) + " s (dynamic animation "
                + (target.isPlayingDynamicAnimation ? "playing" : "NOT playing") + "; clips "
                + (data != null ? string.Join(", ", data.animationClips.Select(c => c.step + " " + (c.animationClip != null
                    ? c.animationClip.length.ToString("0.00", CultureInfo.InvariantCulture) + " s" : "null"))) : "-")
                + "; pose " + SurrenderPoseRule.Name(pose) + ")");
            return true;
        }

        /// <summary>
        /// As BrainModuleFear.StopPanic: the pose ends (StopAnimation plays its End clip). Standing up, the brain's tree
        /// wakes when that clip is over, as BrainModuleFear.OnCycle does, so nothing it starts cuts the stand-up short;
        /// executed, dying or stopped, it wakes at once.
        /// </summary>
        private static void Release(Creature creature, AnimationData data, bool standUp)
        {
            if (creature == null || creature.brain == null)
            {
                SurrenderPoses.Forget(creature);
                return;
            }
            creature.brain.isIncapacitated = false;
            if (!creature.isKilled)
            {
                creature.StopAnimation();
            }
            if (standUp && !creature.isKilled && SurrenderPoses.StandUp(creature, data))
            {
                return;
            }
            SurrenderPoses.Forget(creature);
            if (creature.brain.instance != null)
            {
                creature.brain.instance.updateTree = true;
            }
        }

        /// <summary>Any player hit on a kneeling enemy is the execution: the critical (a stab kneels it into death).</summary>
        public static bool TryExecute(Creature target, CollisionInstance hit, HitSource source)
        {
            var id = target.GetInstanceID();
            if (source == HitSource.NotPlayer || !Kneeling.TryGetValue(id, out var victim))
            {
                return false;
            }
            Kneeling.Remove(id);
            Release(target, victim.Data, standUp: false);
            Dmcs.Log.Debug(Channel, "execution of " + target.name);
            Execute(target, hit, source, stabKneels: true);
            return true;
        }

        /// <summary>An enemy kneels alive and still holds the fatality the meter was spent on (CriticalRule.Fund).</summary>
        public static bool KneelerWaits => Kneeling.Values.Any(v => v.Creature != null && !v.Creature.isKilled);

        /// <summary>
        /// A hard hit on another enemy takes the kneeling one's fatality: the kneel ends as if its time ran out (it gets
        /// up, or dies by Kneel Death Chance). False if nobody kneels alive.
        /// </summary>
        public static bool HandOverKneel(Creature hit)
        {
            foreach (var pair in Kneeling.ToList())
            {
                var kneeler = pair.Value.Creature;
                if (kneeler == null || kneeler.isKilled || kneeler == hit)
                {
                    continue;
                }
                Dmcs.Log.Debug(Channel, "the fatality of " + kneeler.name + " (kneeling) goes to " + (hit != null ? hit.name : "?"));
                EndKneel(pair.Key, pair.Value);
                return true;
            }
            return false;
        }

        private static void EndKneel(int id, Victim victim)
        {
            Kneeling.Remove(id);
            var creature = victim.Creature;
            if (creature == null || creature.isKilled)
            {
                SurrenderPoses.Forget(creature);
                return;
            }
            var dies = KneelOutcome.AfterWindow((float)Dice.NextDouble(), KneelDeathChance / 100f) == KneelEnd.Dies;
            Release(creature, victim.Data, standUp: !dies);
            if (dies)
            {
                creature.Kill();
                Dmcs.Log.Debug(Channel, creature.name + " was not executed and dies");
                return;
            }
            Dmcs.Log.Debug(Channel, creature.name + " was not executed and stands up");
        }

        /// <summary>Feature off, level unload, script stop: time back, buffs off, every NPC's death data back.</summary>
        public static void StopAll()
        {
            EndTime();
            ReleaseShouts();
            _shoutPicked = -1;
            RestorePrepared();
            Finishers.Clear();
            FlyingHeads.Clear();
            foreach (var pair in Kneeling.ToList())
            {
                Kneeling.Remove(pair.Key);
                Release(pair.Value.Creature, pair.Value.Data, standUp: false);
            }
            SurrenderPoses.StopAll();
        }

        private static void ChestStab(Creature target, CollisionInstance hit)
        {
            if (!Swapped.ContainsKey(target.GetInstanceID()))
            {
                SwapToKneel(target);
            }
            if (!target.isKilled)
            {
                target.Kill(hit);
            }
            var picked = Swapped.TryGetValue(target.GetInstanceID(), out var swap)
                ? swap.Kneel.animationClips.FirstOrDefault(c => c.lastPicked)
                : null;
            Dmcs.Log.Debug(Channel, "chest-stab fatality: " + target.name + " kneels ("
                + (picked != null ? picked.address : "no kneeling clip picked: the game played none") + "), kick or behead within "
                + ExecutionWindow.ToString("0", CultureInfo.InvariantCulture) + " s");
            Restore(target);
            Finishers[target.GetInstanceID()] = new Victim(target, Time.unscaledTime + ExecutionWindow);
        }

        private static void SwapToKneel(Creature target)
        {
            var death = target.brain?.instance?.GetModule<BrainModuleDeath>(false);
            if (death == null)
            {
                Dmcs.Log.Debug(Channel, "no kneel: " + target.name + " has no death module");
                return;
            }
            var id = target.GetInstanceID();
            if (Swapped.ContainsKey(id))
            {
                return;
            }
            var source = death.stabAnimationData ?? Catalog.GetData<AnimationData>(StabDeathsId, false);
            var kneel = KneelData(source);
            if (kneel == null)
            {
                Dmcs.Log.Debug(Channel, "no kneel: no kneeling clips in " + (source != null ? source.id : "null"));
                return;
            }
            Swapped[id] = new SwappedDeath(death, death.stabAnimationData, death.defaultAnimationData, kneel);
            death.stabAnimationData = kneel;
            death.defaultAnimationData = kneel;
        }

        private static AnimationData KneelData(AnimationData source)
        {
            if (source?.animationClips == null)
            {
                return null;
            }
            var kneel = new AnimationData
            {
                id = "DMCS.Kneel",
                useDeathCurve = source.useDeathCurve,
                allowRootMotion = source.allowRootMotion,
            };
            var addresses = source.animationClips.Select(c => c.address).ToList();
            foreach (DeathDirection direction in Enum.GetValues(typeof(DeathDirection)))
            {
                foreach (var address in KneelClips.For(direction, addresses))
                {
                    var original = source.animationClips.First(c => c.address == address);
                    if (original.animationClip == null)
                    {
                        continue;
                    }
                    kneel.animationClips.Add(new AnimationData.Clip
                    {
                        address = original.address,
                        animationClip = original.animationClip,
                        step = original.step,
                        animationSpeed = original.animationSpeed,
                        moveDirection = ToClipDirection(direction),
                        aimDirection = original.aimDirection,
                        weight = original.weight,
                        chance = original.chance,
                        container = kneel,
                    });
                }
            }
            return kneel.animationClips.Count > 0 ? kneel : null;
        }

        private static AnimationData.Clip.Direction ToClipDirection(DeathDirection direction)
        {
            switch (direction)
            {
                case DeathDirection.Forward: return AnimationData.Clip.Direction.Forward;
                case DeathDirection.Backward: return AnimationData.Clip.Direction.Backward;
                case DeathDirection.Left: return AnimationData.Clip.Direction.Left;
                default: return AnimationData.Clip.Direction.Right;
            }
        }

        // Damage is synchronous. Anything still prepared next frame was cancelled without an end event.
        public static void RestorePrepared()
        {
            if (Swapped.Count > 0)
            {
                foreach (var id in Swapped.Keys.ToList())
                {
                    Restore(id);
                }
            }
        }

        public static void Restore(Creature target)
        {
            if (target != null)
            {
                Restore(target.GetInstanceID());
            }
        }

        private static void Restore(int id)
        {
            if (!Swapped.TryGetValue(id, out var swap))
            {
                return;
            }
            Swapped.Remove(id);
            if (swap.Module != null)
            {
                swap.Module.stabAnimationData = swap.Stab;
                swap.Module.defaultAnimationData = swap.Default;
            }
        }

        /// <summary>Along the hit: a dying NPC first leaves its dying animation (the game's own StopDying), then every part gets the push.</summary>
        private static void Throw(Creature target, CollisionInstance hit)
        {
            if (Knockback <= 0f || target.ragdoll == null)
            {
                return;
            }
            Fling(target, Direction(target, hit), Knockback);
            Dmcs.Log.Debug(Channel, "threw " + target.name + " at " + Knockback.ToString("0", CultureInfo.InvariantCulture) + " m/s");
        }

        /// <summary>
        /// The critical's moment without the melee part (the adrenaline magic): the battle cry and the time mode.
        /// </summary>
        internal static void Moment(string what)
        {
            Dmcs.Log.Debug(Channel, what.ToUpperInvariant().Substring(0, 1) + what.Substring(1));
            if (BattleCry)
            {
                Shout();
            }
            StartTime();
        }

        /// <summary>Every part of the creature gets <paramref name="speed"/> m/s along <paramref name="direction"/>; a living one is destabilized first, a dying one leaves its dying animation.</summary>
        internal static void Fling(Creature target, Vector3 direction, float speed)
        {
            if (target == null || target.ragdoll == null || speed <= 0f)
            {
                return;
            }
            var death = target.brain?.instance?.GetModule<BrainModuleDeath>(false);
            if (target.isKilled && death != null)
            {
                death.StopDying();
            }
            else if (!target.isKilled)
            {
                target.ragdoll.SetState(Ragdoll.State.Destabilized);
            }
            foreach (var p in target.ragdoll.parts)
            {
                p.physicBody?.AddForce(direction * speed, ForceMode.VelocityChange);
            }
        }

        private static Vector3 Direction(Creature target, CollisionInstance hit) =>
            hit.impactVelocity.sqrMagnitude > 0.0001f
                ? hit.impactVelocity.normalized
                : (target.transform.position - Player.local.transform.position).normalized;

        private static readonly int AttackMeleeHash = Animator.StringToHash("attackmelee");
        private static GameObject _shoutHost;
        private static AudioSource _shout;
        private static int _shoutPicked = -1;
        private static float _shoutSince = float.NegativeInfinity;

        private static readonly object ShoutUser = new object();
        private static VoiceData.Dialog _heldDialog;

        /// <summary>The player's voice's "attackmelee" dialog, or null.</summary>
        private static VoiceData.Dialog ShoutDialog(out string voice)
        {
            voice = null;
            var speak = CurrentPlayer.Body?.brain?.instance?.GetModule<BrainModuleSpeak>(false);
            if (speak == null || speak.voiceData == null)
            {
                return null;
            }
            voice = speak.voiceData.id;
            return speak.voiceData.TryGetDialog(AttackMeleeHash, out var dialog) ? dialog : null;
        }

        /// <summary>The player's attack shouts, or null: no such dialog, or its sounds are not there yet (<see cref="HoldShouts"/>).</summary>
        private static System.Collections.Generic.List<AudioClip> ShoutClips(out string voice)
        {
            return ShoutDialog(out voice)?.audioContainer?.sounds;
        }

        /// <summary>
        /// Asks the game for the dialog's sounds and holds them (BattleCryRule.AsksForShouts): game 1.4.0 loads a dialog's
        /// sounds only while someone uses it.
        /// </summary>
        private static void HoldShouts(VoiceData.Dialog dialog)
        {
            if (!BattleCryRule.AsksForShouts(dialog != null, ReferenceEquals(dialog, _heldDialog)) || GameManager.local == null)
            {
                return;
            }
            ReleaseShouts();
            _heldDialog = dialog;
            GameManager.local.StartCoroutine(LoadShouts(dialog));
        }

        private static System.Collections.IEnumerator LoadShouts(VoiceData.Dialog dialog)
        {
            yield return dialog.LazyLoadContainer(ShoutUser);
            var sounds = dialog.audioContainer?.sounds;
            var started = 0;
            if (sounds != null)
            {
                foreach (var clip in sounds)
                {
                    if (clip != null && clip.loadState == AudioDataLoadState.Unloaded)
                    {
                        clip.LoadAudioData();
                        started++;
                    }
                }
            }
            Dmcs.Log.Debug(Channel, "battle cry: the voice's attack shouts are here (" + (sounds != null ? sounds.Count : 0) + " shouts, loading " + started + ")");
        }

        /// <summary>Level unload, feature off: the held shouts go back to the game.</summary>
        private static void ReleaseShouts()
        {
            var dialog = _heldDialog;
            _heldDialog = null;
            if (dialog == null)
            {
                return;
            }
            try
            {
                dialog.ReleaseAddressableAssets(ShoutUser);
            }
            catch (Exception ex)
            {
                Dmcs.Log.Debug(Channel, "battle cry: giving the shouts back failed: " + ex.Message);
            }
        }

        /// <summary>
        /// The meter is full: the player's attack shouts start loading now, so the critical's cry has one ready (headset
        /// run 2026-12-01: 18 of 20 cries were played while their clip was still loading, and none was heard).
        /// </summary>
        public static void PrepareBattleCry()
        {
            if (!BattleCry)
            {
                return;
            }
            HoldShouts(ShoutDialog(out _));
            var clips = ShoutClips(out _);
            if (clips == null)
            {
                return;
            }
            var started = 0;
            foreach (var clip in clips)
            {
                if (clip != null && clip.loadState == AudioDataLoadState.Unloaded)
                {
                    clip.LoadAudioData();
                    started++;
                }
            }
            if (started > 0)
            {
                Dmcs.Log.Debug(Channel, "battle cry: loading " + started + " of " + clips.Count + " shouts");
            }
        }

        /// <summary>
        /// The battle cry: one of the attack shouts of the player's own voice, played on DMCS's own 2D source (the game's
        /// voice playback reported Success on all 14 criticals of the runs of 2026-11-30 and 2026-12-01 and none was
        /// heard: a 3D sound on the jaw through the Voice mixer, with the slow-motion snapshot starting in the same
        /// frame). A loaded clip plays at once; if none is loaded yet the cry waits for one, at most BattleCryRule.MaxWait.
        /// </summary>
        private static void Shout()
        {
            var dialog = ShoutDialog(out var voice);
            if (dialog == null)
            {
                Dmcs.Log.Debug(Channel, "battle cry: the player has no attack shout" + (voice != null ? " (" + voice + ")" : string.Empty));
                return;
            }
            PrepareBattleCry();
            var clips = dialog.audioContainer?.sounds;
            // No sounds yet (asked for just now): any index, the cry takes the first one that is loaded in time.
            _shoutPicked = clips != null && clips.Count > 0 ? UnityEngine.Random.Range(0, clips.Count) : 0;
            _shoutSince = Time.unscaledTime;
            TryShout(clips);
        }

        /// <summary>Plays the waiting cry if a shout is loaded; gives it up after BattleCryRule.MaxWait.</summary>
        private static void TryShout(System.Collections.Generic.List<AudioClip> clips)
        {
            if (_shoutPicked < 0)
            {
                return;
            }
            var loaded = clips?.Select(c => c != null && c.loadState == AudioDataLoadState.Loaded).ToArray();
            var index = BattleCryRule.Pick(loaded, _shoutPicked);
            if (index < 0)
            {
                if (!BattleCryRule.StillWaits(_shoutSince, Time.unscaledTime))
                {
                    Dmcs.Log.Debug(Channel, "battle cry: no shout loaded within " + BattleCryRule.MaxWait.ToString("0.0", CultureInfo.InvariantCulture) + " s, none");
                    _shoutPicked = -1;
                }
                return;
            }
            var waited = Time.unscaledTime - _shoutSince;
            _shoutPicked = -1;
            var clip = clips[index];
            if (_shout == null)
            {
                _shoutHost = new GameObject("DMCS Battle Cry");
                UnityEngine.Object.DontDestroyOnLoad(_shoutHost);
                _shout = _shoutHost.AddComponent<AudioSource>();
                _shout.spatialBlend = 0f;
                _shout.playOnAwake = false;
                _shout.loop = false;
            }
            _shout.Stop();
            _shout.clip = clip;
            _shout.volume = 1f;
            _shout.pitch = 1f;
            _shout.Play();
            Dmcs.Log.Debug(Channel, "battle cry: " + clip.name + " (" + clip.length.ToString("0.00", CultureInfo.InvariantCulture) + " s"
                + (waited > 0.001f ? ", after " + waited.ToString("0.00", CultureInfo.InvariantCulture) + " s of loading" : string.Empty)
                + ") on DMCS's own source, playing " + _shout.isPlaying);
        }

        /// <summary>
        /// The critical's slow-motion (SlowMotionRules): a new one when none runs; ours extended when one more critical lands
        /// in it (Double Fatality, the chest-stab finish), in the mode it runs in; another one is left alone.
        /// </summary>
        private static void StartTime()
        {
            var hyperfocus = CriticalTimeModes.BuffsPlayer(TimeMode);
            var duration = hyperfocus ? HyperfocusDuration : SlowTimeDuration;
            var now = Time.unscaledTime;
            var ours = _timeOwned && StillOurs();
            switch (SlowMotionRules.Start(ours, TimeManager.slowMotionState == TimeManager.SlowMotionState.Disabled))
            {
                case SlowMotionStart.Extend:
                    _timeEndsAt = SlowMotionRules.ExtendedEnd(_timeEndsAt, now, duration);
                    Dmcs.Log.Debug(Channel, "slow-motion extended: " + _timeScale.ToString("0.00", CultureInfo.InvariantCulture) + "× for "
                        + (_timeEndsAt - now).ToString("0.0", CultureInfo.InvariantCulture) + " s more");
                    return;
                case SlowMotionStart.Busy:
                    if (_timeOwned)
                    {
                        // Ours was taken over (the player's Focus, the game's death slow-motion): let go of it.
                        RemoveBuffs();
                        _timeOwned = false;
                    }
                    Dmcs.Log.Debug(Channel, "no slow-motion: another one runs (" + TimeManager.slowMotionState + ")");
                    return;
            }
            _timeScale = hyperfocus ? HyperfocusScale : SlowTimeScale;
            var effect = Catalog.GetData<EffectData>(hyperfocus ? "Hyperfocus" : "SpellSlowTime", false);
            TimeManager.SetSlowMotion(true, _timeScale, AnimationCurve.EaseInOut(0f, 0f, 0.25f, 1f), effect);
            _timeOwned = true;
            _waitLogged = false;
            _timeEndsAt = now + duration;
            var player = CurrentPlayer.Body;
            if (hyperfocus && player != null && player.currentLocomotion != null)
            {
                var (joint, speed, drag) = CriticalTimeModes.Buffs(_timeScale);
                player.AddJointForceMultiplier(Handler, joint, joint);
                player.currentLocomotion.SetSpeedModifier(Handler, speed, speed, speed, speed, 2f, speed);
                player.currentLocomotion.SetPhysicModifier(Handler, null, -1f, drag);
                _playerBuffed = true;
            }
            Dmcs.Log.Debug(Channel, "slow-motion " + TimeMode + ": " + _timeScale.ToString("0.00", CultureInfo.InvariantCulture)
                + "× for " + duration.ToString("0.0", CultureInfo.InvariantCulture) + " s" + (_playerBuffed ? ", you keep your speed" : ""));
        }

        /// <summary>
        /// Ends our slow-motion (SlowMotionRules.End): eased back when it is still ours; let go when another one took over
        /// or the player is gone (the game's death slow-motion; a level load stops every slow-motion itself); kept while
        /// the game is paused and ended right after the pause (Update tries again each frame).
        /// </summary>
        private static void EndTime()
        {
            if (!_timeOwned)
            {
                RemoveBuffs();
                return;
            }
            var playerGone = CurrentPlayer.Body == null || CurrentPlayer.Body.isKilled;
            var verdict = SlowMotionRules.End(TimeManager.isPaused, playerGone, StillOurs());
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
            RemoveBuffs();
            _timeOwned = false;
            if (verdict == SlowMotionEnd.LeaveToOther)
            {
                Dmcs.Log.Debug(Channel, "slow-motion over; another slow-motion took over, left running");
                return;
            }
            TimeManager.SetSlowMotion(false, _timeScale, AnimationCurve.EaseInOut(0f, 0f, 0.25f, 1f));
            Dmcs.Log.Debug(Channel, "slow-motion over: time back to normal");
        }

        private static bool StillOurs() =>
            SlowMotionRules.StillOurs(TimeManager.slowMotionState == TimeManager.SlowMotionState.Starting, Time.timeScale, _timeScale);

        private static void RemoveBuffs()
        {
            if (!_playerBuffed)
            {
                return;
            }
            _playerBuffed = false;
            var player = CurrentPlayer.Body;
            if (player == null)
            {
                return;
            }
            player.RemoveJointForceMultiplier(Handler);
            if (player.currentLocomotion != null)
            {
                player.currentLocomotion.RemoveSpeedModifier(Handler);
                player.currentLocomotion.RemovePhysicModifier(Handler);
                // As the game's Hyperfocus does when it ends (SpellPowerSlowTime.DebuffPlayer, maxSpeedCap 10).
                player.currentLocomotion.velocity = Vector3.ClampMagnitude(player.currentLocomotion.velocity, 10f);
            }
        }

        private static ModOptionFloat[] Floats(SliderSpec spec, string format, string unit) =>
            spec.Values().Select(v => new ModOptionFloat(v.ToString(format, CultureInfo.InvariantCulture) + unit, v)).ToArray();

        private sealed class HeadPush
        {
            public HeadPush(RagdollPart head, Vector3 velocity, float giveUpAt)
            {
                Head = head;
                Velocity = velocity;
                GiveUpAt = giveUpAt;
            }

            public RagdollPart Head { get; }
            public Vector3 Velocity { get; }
            public float GiveUpAt { get; }
        }

        private sealed class Victim
        {
            public Victim(Creature creature, float until, AnimationData data = null)
            {
                Creature = creature;
                Until = until;
                Data = data;
            }

            public Creature Creature { get; }
            public float Until { get; }

            /// <summary>The surrender pose's animation (its End clip is the stand-up); null for a chest-stab finisher.</summary>
            public AnimationData Data { get; }
        }

        private sealed class SwappedDeath
        {
            public SwappedDeath(BrainModuleDeath module, AnimationData stab, AnimationData @default, AnimationData kneel)
            {
                Module = module;
                Stab = stab;
                Default = @default;
                Kneel = kneel;
            }

            public BrainModuleDeath Module { get; }
            public AnimationData Stab { get; }
            public AnimationData Default { get; }
            public AnimationData Kneel { get; }
        }
    }
}
