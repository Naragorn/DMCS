using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DMCS.Core;
using ThunderRoad;
using UnityEngine;

namespace DMCS
{
    /// <summary>
    /// Adrenaline for parries of the mod FSParry Rekindled (Nexus 13622), when it is installed. The mod raises no
    /// event, so its state is read by reflection one frame after the parry (<see cref="FsParryRule"/>): read in its
    /// version 1.0. If a field is missing (another version), this logs it once and gives nothing.
    /// Costs nothing per frame unless a parry is waiting; nothing at all while every gain is 0.
    /// </summary>
    internal static class AdrenalineFsParry
    {
        private const string Channel = "Adrenaline";
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        [ModOption(
            name = FsParrySettings.GainDeathblowName,
            tooltip = "Needs the mod FSParry Rekindled. Points for its deathblow: the last block of Posture (Sekiro) mode. 0 = off.",
            valueSourceName = nameof(GainValues),
            category = DmcsCategories.Advanced,
            categoryOrder = DmcsCategories.AdvancedOrder,
            order = DmcsCategories.AdrenalineOrder * 100 + 17)]
        [ModOptionSlider]
        public static int GainDeathblow { get; set; } = FsParrySettings.DefaultGainDeathblow;

        [ModOption(
            name = FsParrySettings.GainDeflectName,
            tooltip = "Needs the mod FSParry Rekindled. Points for each block that counts in Posture (Sekiro) mode, before the last one. 0 = off.",
            valueSourceName = nameof(GainValues),
            category = DmcsCategories.Advanced,
            categoryOrder = DmcsCategories.AdvancedOrder,
            order = DmcsCategories.AdrenalineOrder * 100 + 18)]
        [ModOptionSlider]
        public static int GainDeflect { get; set; } = FsParrySettings.DefaultGainDeflect;

        [ModOption(
            name = FsParrySettings.GainParryName,
            tooltip = "Needs the mod FSParry Rekindled. Points for each of its standard parries (Default mode). 0 = off.",
            valueSourceName = nameof(GainValues),
            category = DmcsCategories.Advanced,
            categoryOrder = DmcsCategories.AdvancedOrder,
            order = DmcsCategories.AdrenalineOrder * 100 + 19)]
        [ModOptionSlider]
        public static int GainParry { get; set; } = FsParrySettings.DefaultGainParry;

        [ModOption(
            name = FsParrySettings.GainStaggerName,
            tooltip = "Needs the mod FSParry Rekindled. Points for each of its stagger parries (Stagger mode). 0 = off.",
            valueSourceName = nameof(GainValues),
            category = DmcsCategories.Advanced,
            categoryOrder = DmcsCategories.AdvancedOrder,
            order = DmcsCategories.AdrenalineOrder * 100 + 20)]
        [ModOptionSlider]
        public static int GainStagger { get; set; } = FsParrySettings.DefaultGainStagger;

        public static ModOptionInt[] GainValues() => Adrenaline.GainValues();

        private static FsParryGains Gains => new FsParryGains(GainParry, GainStagger, GainDeflect, GainDeathblow);

        private struct Waiting
        {
            public Creature Creature;
            public float ParryTime;
        }

        private static readonly List<Waiting> Pending = new List<Waiting>();
        private static readonly Dictionary<int, int> LastPoise = new Dictionary<int, int>();

        private static bool _looked;
        private static object _script;
        private static FieldInfo _locks;
        private static FieldInfo _poise;
        private static FieldInfo _mode;
        private static FieldInfo _active;
        private static FieldInfo[] _clips;
        private static bool _hooked;

        public static void Start()
        {
            if (_hooked)
            {
                return;
            }
            EventManager.onCreatureKill += OnKill;
            EventManager.onCreatureDespawn += OnDespawn;
            _hooked = true;
        }

        public static void Stop()
        {
            if (_hooked)
            {
                EventManager.onCreatureKill -= OnKill;
                EventManager.onCreatureDespawn -= OnDespawn;
                _hooked = false;
            }
            ResetAll();
        }

        public static void ResetAll()
        {
            Pending.Clear();
            LastPoise.Clear();
        }

        /// <summary>EventManager.onCreatureAttackParry, the player parrying: looked at next frame, after the mod's own handler ran.</summary>
        public static void Parried(Creature parried)
        {
            if (parried == null || !Gains.Any || !Resolve())
            {
                return;
            }
            Pending.Add(new Waiting { Creature = parried, ParryTime = Time.time });
        }

        /// <summary>FSParry started its parry animation on this creature in the parry at <paramref name="parryTime"/> (Time.time).</summary>
        public static bool AnimatedThisParry(Creature creature, float parryTime)
        {
            if (creature == null || !Resolve())
            {
                return false;
            }
            var locks = _locks.GetValue(_script) as Dictionary<Creature, float>;
            var lockTime = 0f;
            var hasLock = locks != null && locks.TryGetValue(creature, out lockTime);
            return AnimationRuns(creature, FsParryRule.AnimationThisParry(hasLock, lockTime, parryTime));
        }

        /// <summary>The stamped animation really started (FsParryRule.AnimationRuns): the creature is in the mod's running set.</summary>
        private static bool AnimationRuns(Creature creature, bool stamped)
        {
            var set = _active != null ? _active.GetValue(_script) as HashSet<Creature> : null;
            return FsParryRule.AnimationRuns(stamped, set != null, set != null && set.Contains(creature));
        }

        public static void Update()
        {
            if (Pending.Count == 0)
            {
                return;
            }
            try
            {
                for (var i = 0; i < Pending.Count; i++)
                {
                    Evaluate(Pending[i]);
                }
            }
            catch (Exception ex)
            {
                Dmcs.Log.Info("FSParry adrenaline error: " + ex);
            }
            Pending.Clear();
        }

        private static void Evaluate(Waiting w)
        {
            var creature = w.Creature;
            if (creature == null)
            {
                return;
            }
            var id = creature.GetInstanceID();
            var locks = _locks.GetValue(_script) as Dictionary<Creature, float>;
            var poise = _poise.GetValue(_script) as Dictionary<Creature, int>;
            var lockTime = 0f;
            var hasLock = locks != null && locks.TryGetValue(creature, out lockTime);
            var now = 0;
            var hasNow = poise != null && poise.TryGetValue(creature, out now);
            var hadBefore = LastPoise.TryGetValue(id, out var before);
            if (hasNow)
            {
                LastPoise[id] = now;
            }
            else
            {
                LastPoise.Remove(id);
            }
            var animation = AnimationRuns(creature, FsParryRule.AnimationThisParry(hasLock, lockTime, w.ParryTime));
            var mode = _mode.GetValue(null);
            var posture = mode != null && mode.ToString() == FsParryRule.PostureModeName;
            var kind = FsParryRule.Classify(animation, animation ? PlayedClipKind(creature) : FsParryKind.None,
                posture, FsParryRule.PoiseChanged(hadBefore, before, hasNow, now));
            var gain = Gains.For(kind);
            if (kind == FsParryKind.None)
            {
                return;
            }
            if (gain <= 0)
            {
                Dmcs.Log.Debug(Channel, "FSParry " + kind + " on " + creature.name + ": its gain is 0");
                return;
            }
            Adrenaline.AddExternal(gain, "FSParry " + kind);
        }

        /// <summary>The one-shot clip the mod just played: Creature.PlayAnimation writes slot A when the counter becomes 1, else B.</summary>
        private static FsParryKind PlayedClipKind(Creature creature)
        {
            var shot = creature.animator != null ? creature.animator.GetInteger(Creature.hashDynamicOneShot) : 0;
            var first = shot == 2 ? Creature.clipIndex.dynamicStartClipB : Creature.clipIndex.dynamicStartClipA;
            var second = shot == 2 ? Creature.clipIndex.dynamicStartClipA : Creature.clipIndex.dynamicStartClipB;
            var kind = KindOf(creature.GetOverrideClip(first));
            return kind != FsParryKind.None ? kind : KindOf(creature.GetOverrideClip(second));
        }

        private static FsParryKind KindOf(AnimationClip clip)
        {
            if (clip == null)
            {
                return FsParryKind.None;
            }
            for (var i = 0; i < _clips.Length; i++)
            {
                if (ReferenceEquals(_clips[i].GetValue(_script), clip))
                {
                    return FsParryRule.ClipKind(_clips[i].Name);
                }
            }
            return FsParryKind.None;
        }

        /// <summary>Finds the mod's script once (mods are all loaded before the first parry). False: not installed or not readable.</summary>
        private static bool Resolve()
        {
            if (_looked)
            {
                return _script != null;
            }
            _looked = true;
            object script = null;
            foreach (var mod in ModManager.loadedMods)
            {
                script = mod.thunderScripts.FirstOrDefault(s => s != null && s.GetType().FullName == FsParryRule.ScriptTypeName);
                if (script != null)
                {
                    break;
                }
            }
            if (script == null)
            {
                Dmcs.Log.Info("FSParry Rekindled is not installed: no adrenaline for its parries");
                return false;
            }
            var type = script.GetType();
            _locks = type.GetField("animationLockTimestamps", Any);
            _poise = type.GetField("allCreaturePoise", Any);
            _mode = type.GetField("parryType", Any);
            var active = type.GetField("activeParryAnimations", Any);
            _active = active != null && active.FieldType == typeof(HashSet<Creature>) ? active : null;
            _clips = type.GetFields(Any).Where(f => f.FieldType == typeof(AnimationClip) && FsParryRule.ClipKind(f.Name) != FsParryKind.None).ToArray();
            var missing = (_locks == null || _locks.FieldType != typeof(Dictionary<Creature, float>) ? "animationLockTimestamps " : string.Empty)
                + (_poise == null || _poise.FieldType != typeof(Dictionary<Creature, int>) ? "allCreaturePoise " : string.Empty)
                + (_mode == null || !_mode.IsStatic ? "parryType " : string.Empty)
                + (_clips.Length == 0 ? "clip fields " : string.Empty);
            if (missing.Length > 0)
            {
                Dmcs.Log.Info("FSParry Rekindled found, but this version cannot be read (missing: " + missing.Trim() + "): no adrenaline for its parries");
                return false;
            }
            _script = script;
            Dmcs.Log.Info("FSParry Rekindled found: adrenaline for its parries (" + _clips.Length + " clips known)");
            return true;
        }

        private static void OnKill(Creature creature, Player player, CollisionInstance hit, EventTime time)
        {
            if (creature != null)
            {
                LastPoise.Remove(creature.GetInstanceID());
            }
        }

        private static void OnDespawn(Creature creature, EventTime time)
        {
            if (creature != null)
            {
                LastPoise.Remove(creature.GetInstanceID());
            }
        }
    }
}
