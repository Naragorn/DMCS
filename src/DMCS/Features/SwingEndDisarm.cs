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
    /// Overswing (2026-12-05) reads the same window and the swing's pull: the direction its blade tip moved fastest sideways.
    /// </summary>
    internal static class SwingEndDisarm
    {
        private const string Channel = "Disarm Strike";

        private static readonly SwingEndTracker<int> Swings = new SwingEndTracker<int>();
        private static readonly Dictionary<int, Sampled> Blades = new Dictionary<int, Sampled>();

        /// <summary>Each swing since its strike began: who swings, with what, and where it pulls (Overswing); kept until the next swing.</summary>
        private static readonly Dictionary<int, SwingInfo> Infos = new Dictionary<int, SwingInfo>();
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
            Infos.Clear();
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
                Infos.Remove(enemy.GetInstanceID());
            }
        }

        /// <summary>The enemy is at the end of a big swing, its window <paramref name="hold"/> seconds after the swing's end.</summary>
        internal static bool InWindow(Creature enemy, float hold) =>
            enemy != null && Swings.InSwingEnd(enemy.GetInstanceID(), Time.time, hold, DisarmStrike.SwingEndMinArc);

        /// <summary>Fills <paramref name="into"/> with the enemies whose big swing is open for <paramref name="hold"/> s after its end.</summary>
        internal static void OpenSwings(List<Creature> into, float hold)
        {
            into.Clear();
            if (Infos.Count == 0)
            {
                return;
            }
            var now = Time.time;
            foreach (var pair in Infos)
            {
                var npc = pair.Value.Npc;
                if (npc != null && !npc.isKilled && Swings.InSwingEnd(pair.Key, now, hold, DisarmStrike.SwingEndMinArc))
                {
                    into.Add(npc);
                }
            }
        }

        /// <summary>
        /// The way the enemy's swing pulls it, world space, level: its blade tip's fastest sideways motion, or, when the tip
        /// barely moved (a standing dummy, a straight chop), the way the enemy faces.
        /// </summary>
        internal static Vector3 Pull(Creature enemy, out bool measured)
        {
            measured = false;
            if (enemy == null)
            {
                return Vector3.forward;
            }
            if (Infos.TryGetValue(enemy.GetInstanceID(), out var info) && info.Pull.Measured)
            {
                measured = true;
                return new Vector3(info.Pull.X, 0f, info.Pull.Z).normalized;
            }
            var facing = Vector3.ProjectOnPlane(enemy.transform.forward, Vector3.up);
            return facing.sqrMagnitude > 0.0001f ? facing.normalized : Vector3.forward;
        }

        /// <summary>The weapon the enemy swings, read at the strike's start.</summary>
        internal static Item Weapon(Creature enemy) =>
            enemy != null && Infos.TryGetValue(enemy.GetInstanceID(), out var info) ? info.Weapon : null;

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
                // The pull only while the swing moves: in its hold the player's own hit or shove moves the blade.
                if (s.TipVelocity(now, out var velocity) && Swings.IsSwinging(pair.Key) && Infos.TryGetValue(pair.Key, out var info))
                {
                    info.Pull.Offer(velocity.x, velocity.z);
                }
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
                        Infos.Remove(id);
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
                        Blades[id] = new Sampled(attacker, weapon, tip, handle, Label(attacker), now);
                        Infos[id] = new SwingInfo(attacker, weapon);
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
                                    : ": narrow (min " + F(DisarmStrike.SwingEndMinArc, "0") + "°)")
                                + ", " + DescribePull(attacker));
                        }
                        Swings.End(id, now);
                        break;
                    case BrainModuleAttack.AttackStage.Cancel:
                        Swings.Cancel(id);
                        Blades.Remove(id);
                        Infos.Remove(id);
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

        /// <summary>Where the swing pulls, for the log: degrees right (+) or left (-) of the enemy's facing, and the tip's speed.</summary>
        private static string DescribePull(Creature attacker)
        {
            var pull = Pull(attacker, out var measured);
            if (!measured)
            {
                return "pulls the way it faces (its tip barely moved sideways)";
            }
            var facing = Vector3.ProjectOnPlane(attacker.transform.forward, Vector3.up);
            var speed = Infos.TryGetValue(attacker.GetInstanceID(), out var info) ? info.Pull.Speed : 0f;
            return "pulls " + F(Vector3.SignedAngle(facing, pull, Vector3.up), "0") + "° from its facing (+ right), tip " + F(speed, "0.0") + " m/s";
        }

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

            private Vector3 _lastTip;
            private float _lastTime;

            public Sampled(Creature npc, Item weapon, Collider tip, Transform handle, string label, float now)
            {
                Label = label;
                Npc = npc;
                Weapon = weapon;
                _tip = tip;
                _handle = handle;
                Start = Direction();
                _lastTip = TipWorld();
                _lastTime = now;
            }

            public Creature Npc { get; }
            public string Label { get; }
            public Item Weapon { get; }
            /// <summary>Where the blade pointed when the strike began.</summary>
            public Vector3 Start { get; }

            /// <summary>The tip's world velocity since the last call (m/s); false in the same moment as the last call.</summary>
            public bool TipVelocity(float now, out Vector3 velocity)
            {
                velocity = Vector3.zero;
                var dt = now - _lastTime;
                if (dt <= 0f)
                {
                    return false;
                }
                var tip = TipWorld();
                velocity = (tip - _lastTip) / dt;
                _lastTip = tip;
                _lastTime = now;
                return true;
            }

            private Vector3 TipWorld() => _tip != null ? _tip.bounds.center : Weapon.transform.position;

            public Vector3 Direction()
            {
                var world = _tip != null && _handle != null ? _tip.bounds.center - _handle.position : Weapon.transform.up;
                return Npc.transform.InverseTransformDirection(world);
            }
        }

        /// <summary>One swing from its strike on: the enemy, its weapon and where the swing pulls (Overswing).</summary>
        private sealed class SwingInfo
        {
            public SwingInfo(Creature npc, Item weapon)
            {
                Npc = npc;
                Weapon = weapon;
            }

            public Creature Npc { get; }
            public Item Weapon { get; }
            public SwingPull Pull { get; } = new SwingPull();
        }
    }
}
