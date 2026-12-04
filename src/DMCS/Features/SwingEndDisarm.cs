using System;
using System.Collections.Generic;
using System.Globalization;
using DMCS.Core;
using ThunderRoad;
using UnityEngine;

namespace DMCS
{
    /// <summary>
    /// Swing End Disarm (part of Disarm Strike): follows each enemy's melee swing through the game's attack events
    /// (EventManager.onCreatureAttacking, raised by BrainModuleMelee) and measures how wide it is: the angle its blade sweeps
    /// widest angle from where it pointed at the strike's start, in the enemy's own frame (its turning on the spot does not
    /// count), sampled each frame. A wide
    /// swing's end (follow-through, then Swing End Hold seconds) can be hit away. Width, not the wind-up that makes a swing
    /// flash: Nadi 2026-12-04, "es gibt auch schwünge ohne stern die weit sind". A swing caught in a Clash of Might lock is
    /// the clash's business and is forgotten. The blade contact itself is judged in TwistDisarm, beside the other blade disarms.
    /// </summary>
    internal static class SwingEndDisarm
    {
        private const string Channel = "Disarm Strike";

        private static readonly SwingEndTracker<int> Swings = new SwingEndTracker<int>();
        private static readonly Dictionary<int, Sampled> Blades = new Dictionary<int, Sampled>();
        private static readonly List<int> Done = new List<int>();
        private static bool _hooked;

        public static void Hook()
        {
            if (_hooked)
            {
                return;
            }
            EventManager.onCreatureAttacking += OnCreatureAttacking;
            _hooked = true;
        }

        public static void Unhook()
        {
            if (!_hooked)
            {
                return;
            }
            EventManager.onCreatureAttacking -= OnCreatureAttacking;
            Swings.Clear();
            Blades.Clear();
            _hooked = false;
        }

        public static bool InSwingEnd(Creature enemy) =>
            enemy != null && Swings.InSwingEnd(enemy.GetInstanceID(), Time.time, DisarmStrike.SwingEndHold, DisarmStrike.SwingEndMinArc);

        public static void Forget(Creature enemy)
        {
            if (enemy != null)
            {
                Swings.Forget(enemy.GetInstanceID());
                Blades.Remove(enemy.GetInstanceID());
            }
        }

        /// <summary>Each frame: the followed swings' blades add the angle they turned since the last frame.</summary>
        public static void Update()
        {
            if (Blades.Count == 0)
            {
                return;
            }
            var now = Time.time;
            Done.Clear();
            foreach (var pair in Blades)
            {
                var s = pair.Value;
                if (s.Npc == null || s.Npc.isKilled || s.Weapon == null || !Swings.IsFollowed(pair.Key, now, DisarmStrike.SwingEndHold)
                    || ClashOfMight.IsLockedWith(s.Npc))
                {
                    Done.Add(pair.Key);
                    continue;
                }
                Swings.Widen(pair.Key, Vector3.Angle(s.Start, s.Direction()));
            }
            foreach (var id in Done)
            {
                if (Blades.TryGetValue(id, out var s) && s.Npc != null && ClashOfMight.IsLockedWith(s.Npc))
                {
                    Swings.Forget(id);
                }
                Blades.Remove(id);
            }
        }

        private static void OnCreatureAttacking(Creature attacker, Creature target, Transform targetTransform,
            BrainModuleAttack.AttackType type, BrainModuleAttack.AttackStage stage)
        {
            try
            {
                if (attacker == null || attacker.isPlayer || type != BrainModuleAttack.AttackType.Melee)
                {
                    return;
                }
                var id = attacker.GetInstanceID();
                var now = Time.time;
                switch (stage)
                {
                    case BrainModuleAttack.AttackStage.WindUp:
                        Swings.WindUp(id);
                        Blades.Remove(id);
                        break;
                    case BrainModuleAttack.AttackStage.Attack:
                        var weapon = AttackWeapon(attacker);
                        if (weapon == null)
                        {
                            break;
                        }
                        weapon.GetFurthestDamagerCollider(out _, out var tip);
                        var handle = weapon.mainHandleRight != null ? weapon.mainHandleRight.transform : weapon.transform;
                        Swings.Attack(id);
                        Blades[id] = new Sampled(attacker, weapon, tip, handle, Label(attacker));
                        break;
                    case BrainModuleAttack.AttackStage.FollowThrough:
                        Swings.FollowThrough(id, now);
                        if (Swings.InSwingEnd(id, now, DisarmStrike.SwingEndHold, DisarmStrike.SwingEndMinArc))
                        {
                            Dmcs.Log.Debug(Channel, attacker.name + " follows through a wide swing (" + Describe(id) + "): its blade can be hit away");
                        }
                        break;
                    case BrainModuleAttack.AttackStage.End:
                        if (Swings.IsFollowed(id, now, DisarmStrike.SwingEndHold))
                        {
                            Dmcs.Log.Debug(Channel, attacker.name + " ends a swing " + Describe(id)
                                + (Swings.Arc(id) >= DisarmStrike.SwingEndMinArc
                                    ? ": wide, its blade can be hit away for " + F(DisarmStrike.SwingEndHold, "0.0") + " s"
                                    : ": narrow (min " + F(DisarmStrike.SwingEndMinArc, "0") + "°)"));
                        }
                        Swings.End(id, now);
                        break;
                    case BrainModuleAttack.AttackStage.Cancel:
                        Swings.Cancel(id);
                        Blades.Remove(id);
                        break;
                }
            }
            catch (Exception ex)
            {
                Dmcs.Log.Info("Swing End Disarm error: " + ex);
            }
        }

        /// <summary>The swing's attack, wind-up and blade arc, for the log (the measurement behind Swing End Min Arc).</summary>
        private static string Describe(int id) =>
            (Blades.TryGetValue(id, out var s) ? s.Label + ", " : string.Empty) + "arc " + F(Swings.Arc(id), "0") + "°";

        /// <summary>The running attack's id and wind-up, read at the strike's start (the game clears it by the end).</summary>
        private static string Label(Creature attacker)
        {
            var melee = attacker.brain?.instance?.GetModule<BrainModuleMelee>(false);
            var attack = melee?.attack;
            if (attack == null)
            {
                return "?";
            }
            var side = attack.attackSide == Interactable.HandSide.Left ? Side.Left : Side.Right;
            return attack.id + ", wind-up " + F(attack.GetRealStartTime(melee.GetBrainSpeedMultiplier(side)), "0.00") + " s";
        }

        private static Item AttackWeapon(Creature attacker)
        {
            var attack = attacker.brain?.instance?.GetModule<BrainModuleMelee>(false)?.attack;
            var side = attack != null && attack.attackSide == Interactable.HandSide.Left ? Side.Left : Side.Right;
            return attacker.equipment?.GetHeldItem(side);
        }

        private static string F(float value, string format) => value.ToString(format, CultureInfo.InvariantCulture);

        /// <summary>One followed swing's blade: handle → its furthest damager, read in the enemy's own frame.</summary>
        private sealed class Sampled
        {
            private readonly Collider _tip;
            private readonly Transform _handle;

            public Sampled(Creature npc, Item weapon, Collider tip, Transform handle, string label)
            {
                Label = label;
                Npc = npc;
                Weapon = weapon;
                _tip = tip;
                _handle = handle;
                Start = Direction();
            }

            public Creature Npc { get; }
            public string Label { get; }
            public Item Weapon { get; }
            /// <summary>Where the blade pointed when the strike began.</summary>
            public Vector3 Start { get; }

            public Vector3 Direction()
            {
                var world = _tip != null && _handle != null ? _tip.bounds.center - _handle.position : Weapon.transform.up;
                return Npc.transform.InverseTransformDirection(world);
            }
        }
    }
}
