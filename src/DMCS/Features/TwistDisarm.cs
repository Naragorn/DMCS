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
    /// Two disarm paths on a blade contact (spec 2b, part of Disarm Strike), split 2026-12-04 by one speed, *Blade Hit Min Speed*.
    /// Blade Hit Disarm: a contact at or above it on a staggered enemy's held weapon disarms with *Blade Hit Chance*; the wrist
    /// does not matter. Twist Disarm: a contact below it is a bind; while the blades keep touching, a wrist roll of the blade
    /// around its own long axis faster than *Twist Min Roll Rate* disarms with *Twist Disarm Chance*. Both only while the enemy
    /// is staggered (when Disarm Requires Stagger is on, as the hand hit).
    /// Blade contacts come from the player's weapons' own collision handlers (CollisionHandler.OnCollisionStartEvent, subscribed while the player holds them, as the game's own
    /// BladeDancer does); the roll from the controller's rig-local rotation (HandSpeeds.PeakRoll).
    /// </summary>
    internal static class TwistDisarm
    {
        private const string Channel = "Disarm Strike";

        private static readonly System.Random Dice = new System.Random();
        private static readonly ContactCooldown<int> Cooldown = new ContactCooldown<int>();
        private static readonly ContactCooldown<int> HitCooldown = new ContactCooldown<int>();
        private static readonly ContactCooldown<int> SlowLogged = new ContactCooldown<int>();
        private static readonly HashSet<Item> Watched = new HashSet<Item>();

        /// <summary>Contacts that were only too slow, judged again every frame until the blades part (bind, then twist).</summary>
        private static readonly Dictionary<CollisionInstance, float> Binds = new Dictionary<CollisionInstance, float>();
        private static bool _hooked;

        public static void Hook()
        {
            if (_hooked)
            {
                return;
            }
            EventManager.OnItemGrab += OnItemGrab;
            EventManager.OnItemRelease += OnItemRelease;
            _hooked = true;
            var player = CurrentPlayer.Body;
            if (player != null)
            {
                Watch(player.handLeft?.grabbedHandle?.item);
                Watch(player.handRight?.grabbedHandle?.item);
            }
        }

        public static void Unhook()
        {
            if (!_hooked)
            {
                return;
            }
            EventManager.OnItemGrab -= OnItemGrab;
            EventManager.OnItemRelease -= OnItemRelease;
            foreach (var item in Watched.ToList())
            {
                Unwatch(item);
            }
            Cooldown.Clear();
            HitCooldown.Clear();
            SlowLogged.Clear();
            Binds.Clear();
            _hooked = false;
        }

        private static void OnItemGrab(Handle handle, RagdollHand hand)
        {
            if (hand != null && hand.creature != null && hand.creature.isPlayer)
            {
                Watch(handle?.item);
            }
        }

        private static void OnItemRelease(Handle handle, RagdollHand hand, bool throwing)
        {
            var item = handle?.item;
            if (item != null && !item.handlers.Any(h => h != null && h.creature != null && h.creature.isPlayer))
            {
                Unwatch(item);
            }
        }

        private static void Watch(Item item)
        {
            if (item == null || !Watched.Add(item))
            {
                return;
            }
            foreach (var handler in item.collisionHandlers)
            {
                handler.OnCollisionStartEvent -= OnCollision;
                handler.OnCollisionStartEvent += OnCollision;
                handler.OnCollisionStopEvent -= OnCollisionStop;
                handler.OnCollisionStopEvent += OnCollisionStop;
            }
        }

        private static void Unwatch(Item item)
        {
            if (item == null || !Watched.Remove(item))
            {
                return;
            }
            foreach (var handler in item.collisionHandlers)
            {
                handler.OnCollisionStartEvent -= OnCollision;
                handler.OnCollisionStopEvent -= OnCollisionStop;
            }
        }

        private static void OnCollision(CollisionInstance hit)
        {
            try
            {
                if (hit == null)
                {
                    return;
                }
                if (Overswing.OnHeldContact(hit) || HandleSwingEnd(hit))
                {
                    return;
                }
                if (BladeHitRule.IsFast(hit.impactVelocity.magnitude, DisarmStrike.BladeHitMinSpeed))
                {
                    HandleBladeHit(hit);
                }
                else if (TwistRule.KeepsJudging(Handle(hit, out var inGrace), inGrace))
                {
                    Binds[hit] = Time.unscaledTime;
                }
            }
            catch (Exception ex)
            {
                Dmcs.Log.Info("Twist Disarm error: " + ex);
            }
        }

        private static void OnCollisionStop(CollisionInstance hit)
        {
            if (hit != null)
            {
                Binds.Remove(hit);
            }
        }

        /// <summary>Each frame: the binds are judged again with the roll now; one that is decided or too old ends.</summary>
        public static void Update()
        {
            if (Binds.Count == 0)
            {
                return;
            }
            try
            {
                var now = Time.unscaledTime;
                foreach (var pair in Binds.ToList())
                {
                    if (!TwistRule.BindStillJudged(pair.Value, now) || !TwistRule.KeepsJudging(Handle(pair.Key, out var inGrace), inGrace))
                    {
                        Binds.Remove(pair.Key);
                    }
                }
            }
            catch (Exception ex)
            {
                Binds.Clear();
                Dmcs.Log.Info("Twist Disarm error: " + ex);
            }
        }

        /// <summary>The two sides of one blade contact, resolved from the collision's plain game objects.</summary>
        private readonly struct Parties
        {
            public Parties(CollisionInstance hit)
            {
                var a = hit?.sourceColliderGroup?.collisionHandler?.item;
                var b = hit?.targetColliderGroup?.collisionHandler?.item;
                if (b != null && Watched.Contains(b) && (a == null || !Watched.Contains(a)))
                {
                    // The event's source is the other side: swap so "Mine" is the player's weapon.
                    (a, b) = (b, a);
                }
                Mine = a;
                Theirs = b;
                PlayerHand = a?.handlers.FirstOrDefault(h => h != null && h.creature != null && h.creature.isPlayer);
                EnemyHand = b?.mainHandler;
                Enemy = EnemyHand?.creature;
                Now = Time.unscaledTime;
                Id = Enemy != null ? Enemy.GetInstanceID() : 0;
                InGrace = Enemy != null && Parry.InDisarmGrace(Enemy);
                Speed = hit != null ? hit.impactVelocity.magnitude : 0f;
            }

            public Item Mine { get; }
            public Item Theirs { get; }
            public RagdollHand PlayerHand { get; }
            public RagdollHand EnemyHand { get; }
            public Creature Enemy { get; }
            public float Now { get; }
            public int Id { get; }
            public bool InGrace { get; }
            public float Speed { get; }

            public bool EnemyWeapon => EnemyHand != null && Theirs.data != null && Theirs.data.type == ItemData.Type.Weapon;
            public bool EnemyDeadOrPlayer => Enemy == null || Enemy.isKilled || Enemy.isPlayer;
            public bool KeepsShield => DisarmShield.Keeps(DisarmStrike.IsShieldItem(Theirs), DisarmStrike.ShieldsCanBeDisarmed);
        }

        private static string F(float value, string format) => value.ToString(format, CultureInfo.InvariantCulture);

        /// <summary>
        /// Swing End Disarm and Overswing: a hit on the weapon of an enemy at the end of a big swing (SwingEndDisarm). When
        /// both could take it, Overswing Chance decides (Nadi 2026-12-05); when only one can, it does. True when it disarmed
        /// or threw; any other outcome leaves the contact to the blade hit and the twist.
        /// </summary>
        private static bool HandleSwingEnd(CollisionInstance hit)
        {
            var p = new Parties(hit);
            // The player's blade's own speed, not the impact's: at a swing's end the enemy's blade may still move, and
            // impactVelocity counts it (harness 2026-12-06, step5e: an NPC's blade ran into the player's still sword,
            // "hit 18.39 m/s" with the hand at 0.00 m/s, and that disarmed it).
            var mine = p.PlayerHand != null ? HitInfo.OwnVelocity(hit, p.Mine).magnitude : 0f;
            var decision = SwingEndRule.Decide(new SwingEndContact(
                DisarmStrike.Toggle.Enabled && DisarmStrike.SwingEndEnabled,
                p.PlayerHand != null,
                p.EnemyWeapon,
                p.EnemyDeadOrPlayer,
                p.KeepsShield,
                ClashOfMight.IsLocked,
                p.Enemy != null && Cooldown.IsCoolingDown(p.Id, p.Now),
                SwingEndDisarm.InSwingEnd(p.Enemy),
                mine,
                DisarmStrike.SwingEndMinSpeed,
                (float)Dice.NextDouble(),
                DisarmStrike.SwingEndChance / 100f));
            if (decision == SwingEndDecision.ChanceFailed && p.Enemy != null)
            {
                // One roll a contact: without the cooldown the same touch would roll again in the next physics steps.
                Cooldown.Mark(p.Id, p.Now, TwistSettings.ContactCooldown);
            }
            var over = OverswingDecision.Disabled;
            var move = default(Overswing.Move);
            if (p.PlayerHand != null && p.EnemyWeapon)
            {
                over = Overswing.JudgeBlade(hit, p.Mine, p.Enemy, out move);
            }
            var roll = (float)Dice.NextDouble();
            var outcome = OverswingRule.Blade(decision == SwingEndDecision.Disarm, over == OverswingDecision.Overswing, roll, Overswing.Chance / 100f);
            var facts = "your blade " + F(mine, "0.00") + " m/s (min " + F(DisarmStrike.SwingEndMinSpeed, "0.0") + "), impact "
                + F(p.Speed, "0.00") + " m/s";
            var what = p.Enemy?.name + "'s " + p.Theirs?.data?.id;
            var both = decision == SwingEndDecision.Disarm && over == OverswingDecision.Overswing;
            var rolled = both ? ", rolled " + F(roll * 100f, "0") + " (overswing below " + F(Overswing.Chance, "0") + ")" : string.Empty;
            if (outcome == BladeOutcome.Overswing)
            {
                Cooldown.Mark(p.Id, p.Now, TwistSettings.ContactCooldown);
                HitCooldown.Mark(p.Id, p.Now, TwistSettings.ContactCooldown);
                Overswing.ThrowByBlade(move, "blade on " + p.Theirs?.data?.id + rolled);
                return true;
            }
            if (over != OverswingDecision.Overswing && over != OverswingDecision.Disabled)
            {
                Overswing.LogBladeRefusal(move, over);
            }
            if (outcome == BladeOutcome.None)
            {
                if (!SwingEndRule.IsQuiet(decision, mine, DisarmStrike.SwingEndMinSpeed))
                {
                    var chance = decision == SwingEndDecision.ChanceFailed ? ", chance " + F(DisarmStrike.SwingEndChance, "0") + " %" : string.Empty;
                    Dmcs.Log.Debug(Channel, "blade on " + what + ": no swing end disarm, " + decision + " (" + facts + chance + ")");
                }
                return false;
            }
            var along = hit.impactVelocity.sqrMagnitude > 0.0001f ? hit.impactVelocity : p.Theirs.transform.position - p.PlayerHand.transform.position;
            if (!DisarmStrike.DisarmAlong(p.Enemy, p.EnemyHand, along, "swing end, " + facts + rolled, hit))
            {
                return false;
            }
            Cooldown.Mark(p.Id, p.Now, TwistSettings.ContactCooldown);
            HitCooldown.Mark(p.Id, p.Now, TwistSettings.ContactCooldown);
            SwingEndDisarm.Forget(p.Enemy);
            Dmcs.Log.Debug(Channel, "swing end disarm on " + what + " (" + facts + rolled + ")");
            return true;
        }

        /// <summary>A fast contact: a blade hit, judged once per contact (no wrist roll involved).</summary>
        private static void HandleBladeHit(CollisionInstance hit)
        {
            var p = new Parties(hit);
            var decision = BladeHitRule.Decide(new BladeHitContact(
                DisarmStrike.Toggle.Enabled && DisarmStrike.BladeHitEnabled,
                p.PlayerHand != null,
                p.EnemyWeapon,
                p.EnemyDeadOrPlayer,
                p.KeepsShield,
                ClashOfMight.IsLocked,
                p.Enemy != null && HitCooldown.IsCoolingDown(p.Id, p.Now),
                p.InGrace,
                p.Speed,
                DisarmStrike.BladeHitMinSpeed,
                DisarmStrike.RequireStagger,
                p.Enemy != null && HitInfo.IsStaggered(p.Enemy),
                (float)Dice.NextDouble(),
                DisarmStrike.BladeHitChance / 100f,
                DisarmStrike.BladeHitsBefore(p.Enemy),
                DisarmStrike.BladeHitMinHits));
            if (BladeHitRule.IsQuiet(decision))
            {
                return;
            }
            if (BladeHitRule.StartsCooldown(decision))
            {
                HitCooldown.Mark(p.Id, p.Now, TwistSettings.ContactCooldown);
            }
            if (BladeHitRule.CountsAsEarlierHit(decision))
            {
                DisarmStrike.CountBladeHit(p.Enemy);
            }
            var roll = p.PlayerHand != null ? HandSpeeds.PeakRoll(p.PlayerHand.side, BladeAxis(p.Mine, p.PlayerHand), TwistSettings.RollWindow) : 0f;
            var facts = "hit " + F(p.Speed, "0.00") + " m/s (min " + F(DisarmStrike.BladeHitMinSpeed, "0.0") + "), roll " + F(roll, "0") + "°/s";
            var what = p.Enemy?.name + "'s " + p.Theirs.data?.id;
            if (decision != BladeHitDecision.Disarm)
            {
                var of = decision == BladeHitDecision.TooFewHits ? ", hit " + (DisarmStrike.BladeHitsBefore(p.Enemy)) + " of " + DisarmStrike.BladeHitMinHits : string.Empty;
                Dmcs.Log.Debug(Channel, "blade on " + what + ": no blade hit disarm, " + decision + of + " (" + facts + ")");
                return;
            }
            var along = hit.impactVelocity.sqrMagnitude > 0.0001f ? hit.impactVelocity : p.Theirs.transform.position - p.PlayerHand.transform.position;
            if (DisarmStrike.DisarmAlong(p.Enemy, p.EnemyHand, along, "blade hit, " + facts, hit))
            {
                Cooldown.Mark(p.Id, p.Now, TwistSettings.ContactCooldown);
                DisarmStrike.ForgetBladeHits(p.Enemy);
                Dmcs.Log.Debug(Channel, "blade hit disarm on " + what + " (" + facts + ")");
            }
        }

        /// <summary>A slow contact (a bind): judged for a twist, once at the contact and again every frame.</summary>
        private static TwistDecision Handle(CollisionInstance hit, out bool inGrace)
        {
            var p = new Parties(hit);
            var axis = BladeAxis(p.Mine, p.PlayerHand);
            var rate = p.PlayerHand != null ? HandSpeeds.PeakRoll(p.PlayerHand.side, axis, TwistSettings.RollWindow) : 0f;
            inGrace = p.InGrace;
            var decision = TwistRule.Decide(new TwistContact(
                DisarmStrike.Toggle.Enabled && DisarmStrike.TwistEnabled,
                p.PlayerHand != null,
                p.EnemyWeapon,
                p.EnemyDeadOrPlayer,
                p.KeepsShield,
                ClashOfMight.IsLocked,
                p.Enemy != null && Cooldown.IsCoolingDown(p.Id, p.Now),
                rate,
                DisarmStrike.TwistMinRollSpeed,
                DisarmStrike.RequireStagger,
                p.Enemy != null && HitInfo.IsStaggered(p.Enemy),
                (float)Dice.NextDouble(),
                DisarmStrike.TwistChance / 100f,
                p.InGrace,
                p.Speed,
                DisarmStrike.BladeHitMinSpeed));
            if (TwistRule.IsQuiet(decision))
            {
                return decision;
            }
            if (!TwistRule.StartsCooldown(decision))
            {
                // Logged once per enemy per cooldown, so a long blade bind does not flood the log; it starts no cooldown.
                if (SlowLogged.IsCoolingDown(p.Id, p.Now))
                {
                    return decision;
                }
                SlowLogged.Mark(p.Id, p.Now, TwistSettings.ContactCooldown);
            }
            else
            {
                Cooldown.Mark(p.Id, p.Now, TwistSettings.ContactCooldown);
            }
            var facts = "roll " + F(rate, "0") + "°/s (min " + F(DisarmStrike.TwistMinRollSpeed, "0") + "), touch "
                + F(p.Speed, "0.00") + " m/s (blade hit from " + F(DisarmStrike.BladeHitMinSpeed, "0.0") + ")";
            var what = p.Enemy.name + "'s " + p.Theirs.data?.id;
            if (decision != TwistDecision.Disarm)
            {
                Dmcs.Log.Debug(Channel, "blade on " + what + ": no twist disarm, " + decision + " (" + facts + ")");
                return decision;
            }
            var along = hit.impactVelocity.sqrMagnitude > 0.0001f ? hit.impactVelocity : p.Theirs.transform.position - p.PlayerHand.transform.position;
            if (DisarmStrike.DisarmAlong(p.Enemy, p.EnemyHand, along, "twist, " + facts, hit))
            {
                HitCooldown.Mark(p.Id, p.Now, TwistSettings.ContactCooldown);
                Dmcs.Log.Debug(Channel, "twist disarm on " + what + " (" + facts + ")");
            }
            return decision;
        }

        /// <summary>The held blade's long axis (handle → furthest damager), world space; the hand's forward when unknown.</summary>
        private static Vector3 BladeAxis(Item item, RagdollHand hand)
        {
            if (item == null || hand == null)
            {
                return Vector3.forward;
            }
            item.GetFurthestDamagerCollider(out _, out var tip);
            var grip = hand.grabbedHandle != null ? hand.grabbedHandle.transform.position : item.transform.position;
            var axis = tip != null ? tip.bounds.center - grip : hand.transform.forward;
            return axis.sqrMagnitude > 0.0001f ? axis.normalized : hand.transform.forward;
        }
    }
}
