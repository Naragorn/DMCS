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
    /// Overswing (Nadi 2026-12-05): at the end of an enemy's big swing (the window Swing End Disarm follows: a wide swing, from
    /// its follow-through on) the player adds to the swing and the enemy loses its balance and falls the way it swung.
    /// Three ways: a hit on its blade (TwistDisarm hands the contact over; Swing End Hold after the swing's end), a push of its
    /// body with a hand or a shield, or a pull of a part the player's hand holds (both up to Overswing Push Window after the
    /// swing's end). The move must go along the swing (Overswing Max Angle) and be fast enough. The fall: the game's
    /// destabilized ragdoll, its upper body pushed the swing's way, the faster the move the harder (up to Overswing Max Fall
    /// Speed); the legs get nothing, so it topples over its feet (headset 2026-12-05: the first build pushed every part at
    /// up to 5 m/s and catapulted the enemy).
    /// The game raises no collision event for a player hand slower than Ragdoll.collisionMinVelocity (2 m/s,
    /// CollisionHandler.IsRagdollNotMinimumVelocityForHit), so a hand push is found by distance each frame while a window is open.
    /// </summary>
    public static class Overswing
    {
        private const string Channel = "Overswing";

        /// <summary>Seconds one enemy is not thrown again, and a refusal not logged again.</summary>
        private const float Pause = 1f;

        public static readonly FeatureToggle Toggle = new FeatureToggle(DmcsCategories.Overswing, OverswingSettings.DefaultEnabled, Dmcs.Log);

        private static readonly System.Random Dice = new System.Random();
        private static readonly ContactCooldown<int> Thrown = new ContactCooldown<int>();
        private static readonly ContactCooldown<int> Logged = new ContactCooldown<int>();
        private static readonly List<Creature> Open = new List<Creature>();

        /// <summary>When each enemy in a swing's window was last seen standing (Time.time), for the "already falling" log.</summary>
        private static readonly Dictionary<int, float> StandingAt = new Dictionary<int, float>();

        /// <summary>Toppled enemies followed for the debug log: how low their head came and how they ended up.</summary>
        private static readonly List<Toppled> Watch = new List<Toppled>();

        /// <summary>Fallen enemies kept down (Brain.AddNoStandUpModifier, which BrainModuleHitReaction.OnCycle checks), and since when.</summary>
        private static readonly Dictionary<Creature, float> Down = new Dictionary<Creature, float>();
        private static readonly List<Creature> Up = new List<Creature>();

        /// <summary>Seconds after the topple over which the debug log follows the enemy's head.</summary>
        private const float WatchAfter = 1.5f;

        [ModOption(
            name = OverswingSettings.EnabledName,
            nameLocalizationId = DmcsCategories.EnabledLocalizationId,
            tooltip = "At the end of an enemy's big swing, hit its blade, push it or grab and pull it the way it swung: it loses its balance and falls that way.",
            category = DmcsCategories.Overswing,
            categoryOrder = DmcsCategories.OverswingOrder,
            order = 0)]
        public static bool Enabled
        {
            get => Toggle.MenuEnabled;
            set => Toggle.Set(value);
        }

        [ModOption(name = OverswingSettings.ChanceName, tooltip = "A hit on its blade that could also knock its weapon away (Swing End Disarm): chance (%) that it makes the enemy fall instead.", valueSourceName = nameof(PercentValues), category = DmcsCategories.Overswing, categoryOrder = DmcsCategories.OverswingOrder, order = 1)]
        [ModOptionSlider]
        public static float Chance { get; set; } = OverswingSettings.Chance.Default;

        [ModOption(name = OverswingSettings.DropChanceName, tooltip = "Chance (%) that the falling enemy loses its weapon.", valueSourceName = nameof(PercentValues), category = DmcsCategories.Overswing, categoryOrder = DmcsCategories.OverswingOrder, order = 2)]
        [ModOptionSlider]
        public static float DropChance { get; set; } = OverswingSettings.DropChance.Default;

        [ModOption(name = OverswingSettings.BladeSpeedName, tooltip = "How fast (m/s) your blade must hit its blade.", valueSourceName = nameof(BladeSpeedValues), category = DmcsCategories.Overswing, categoryOrder = DmcsCategories.OverswingOrder, order = 3)]
        [ModOptionSlider]
        public static float BladeSpeed { get; set; } = OverswingSettings.BladeSpeed.Default;

        [ModOption(name = OverswingSettings.PushSpeedName, tooltip = "How fast (m/s) your hand must push it, or pull it when you hold it.", valueSourceName = nameof(PushSpeedValues), category = DmcsCategories.Overswing, categoryOrder = DmcsCategories.OverswingOrder, order = 4)]
        [ModOptionSlider]
        public static float PushSpeed { get; set; } = OverswingSettings.PushSpeed.Default;

        [ModOption(name = OverswingSettings.WindowName, tooltip = "How long (s) after its swing a push or a pull still throws it. A hit on its blade keeps Swing End Hold.", valueSourceName = nameof(WindowValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.OverswingOrder * 100 + 5)]
        [ModOptionSlider]
        public static float Window { get; set; } = OverswingSettings.Window.Default;

        [ModOption(name = OverswingSettings.MaxAngleName, tooltip = "How far (°) your move may be off the way it swung. 180: any direction.", valueSourceName = nameof(MaxAngleValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.OverswingOrder * 100 + 6)]
        [ModOptionSlider]
        public static float MaxAngle { get; set; } = OverswingSettings.MaxAngle.Default;

        [ModOption(name = OverswingSettings.StrengthName, tooltip = "How hard its upper body is pushed over: its speed for each m/s of your move. Its feet stay, so it stumbles and falls.", valueSourceName = nameof(StrengthValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.OverswingOrder * 100 + 7)]
        [ModOptionSlider]
        public static float Strength { get; set; } = OverswingSettings.Strength.Default;

        [ModOption(name = OverswingSettings.MinFallName, tooltip = "How hard (m/s) its upper body is pushed over at least. Below about 1.5 it may only sag instead of falling.", valueSourceName = nameof(MinFallValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.OverswingOrder * 100 + 8)]
        [ModOptionSlider]
        public static float MinFall { get; set; } = OverswingSettings.MinFall.Default;

        public static ModOptionFloat[] MinFallValues() => Floats(OverswingSettings.MinFall, "0.00", " m/s");

        [ModOption(name = OverswingSettings.MaxFallName, tooltip = "How fast (m/s) its upper body is pushed over at most.", valueSourceName = nameof(MaxFallValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.OverswingOrder * 100 + 9)]
        [ModOptionSlider]
        public static float MaxFall { get; set; } = OverswingSettings.MaxFall.Default;

        public static ModOptionFloat[] PercentValues() => Floats(OverswingSettings.Chance, "0", " %");

        public static ModOptionFloat[] BladeSpeedValues() => Floats(OverswingSettings.BladeSpeed, "0.0", " m/s");

        public static ModOptionFloat[] PushSpeedValues() => Floats(OverswingSettings.PushSpeed, "0.0", " m/s");

        public static ModOptionFloat[] WindowValues() => Floats(OverswingSettings.Window, "0.0", " s");

        public static ModOptionFloat[] MaxAngleValues() => Floats(OverswingSettings.MaxAngle, "0", "°");

        public static ModOptionFloat[] StrengthValues() => Floats(OverswingSettings.Strength, "0.00", "×");

        [ModOption(name = OverswingSettings.DownTimeName, tooltip = "How long (s) the fallen enemy stays down before it gets up. 0: it gets up as soon as the game lets it.", valueSourceName = nameof(DownTimeValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = DmcsCategories.OverswingOrder * 100 + 10)]
        [ModOptionSlider]
        public static float DownTime { get; set; } = OverswingSettings.DownTime.Default;

        public static ModOptionFloat[] DownTimeValues() => Floats(OverswingSettings.DownTime, "0.0", " s");

        public static ModOptionFloat[] MaxFallValues() => Floats(OverswingSettings.MaxFall, "0.00", " m/s");

        private static ModOptionFloat[] Floats(SliderSpec spec, string format, string unit) =>
            spec.Values().Select(v => new ModOptionFloat(v.ToString(format, CultureInfo.InvariantCulture) + unit, v)).ToArray();

        /// <summary>Feature off, level unloading or the mod stopping: nothing of this level may stay.</summary>
        public static void Clear()
        {
            Thrown.Clear();
            Logged.Clear();
            Open.Clear();
            StandingAt.Clear();
            Watch.Clear();
            foreach (var enemy in Down.Keys)
            {
                enemy?.brain?.RemoveNoStandUpModifier(Toggle);
            }
            Down.Clear();
        }

        /// <summary>
        /// A blade contact at a swing's end, handed over by TwistDisarm: judges the player's blade (its own velocity at the
        /// contact point just before the impact, CollisionHandler.CalculateLastPointVelocity) against the swing's pull.
        /// </summary>
        internal static OverswingDecision JudgeBlade(CollisionInstance hit, Item mine, Creature enemy, out Move move)
        {
            move = new Move(enemy, OverswingWay.Blade, HitInfo.OwnVelocity(hit, mine));
            return Decide(move, SwingEndDisarm.InSwingEnd(enemy), BladeSpeed);
        }

        /// <summary>
        /// A contact of a player's held item: a shield on an enemy's body at its swing's end is a push. True when it threw.
        /// </summary>
        internal static bool OnHeldContact(CollisionInstance hit)
        {
            if (!Toggle.Enabled || hit == null)
            {
                return false;
            }
            var source = hit.sourceColliderGroup?.collisionHandler;
            var target = hit.targetColliderGroup?.collisionHandler;
            var shield = ShieldOfPlayer(source) ? source : ShieldOfPlayer(target) ? target : null;
            var body = shield == source ? target : source;
            var enemy = body != null && body.isRagdollPart ? body.ragdollPart?.ragdoll?.creature : null;
            if (shield == null || enemy == null || enemy.isPlayer)
            {
                return false;
            }
            var move = new Move(enemy, OverswingWay.Push, shield.CalculateLastPointVelocity(hit.contactPoint));
            var decision = Decide(move, SwingEndDisarm.InWindow(enemy, Window), PushSpeed);
            if (decision == OverswingDecision.Overswing)
            {
                Throw(move, "shield");
                return true;
            }
            if (decision != OverswingDecision.NotInWindow)
            {
                // A shield bash outside any swing's end is an ordinary hit, not a missed overswing.
                LogRefusal(move, decision, PushSpeed, "shield");
            }
            return false;
        }

        /// <summary>Each frame: while an enemy's swing is open, a player hand that pushes it or pulls a part it holds.</summary>
        public static void Update()
        {
            ReleaseDown();
            if (!Toggle.Enabled)
            {
                return;
            }
            try
            {
                ReportTopples();
                SwingEndDisarm.OpenSwings(Open, Window);
                if (Open.Count == 0)
                {
                    return;
                }
                var player = CurrentPlayer.Body;
                if (player == null)
                {
                    return;
                }
                foreach (var enemy in Open)
                {
                    if (enemy.state != Creature.State.Destabilized)
                    {
                        StandingAt[enemy.GetInstanceID()] = Time.time;
                    }
                    if (!JudgeHand(player.handRight, enemy))
                    {
                        JudgeHand(player.handLeft, enemy);
                    }
                }
            }
            catch (Exception ex)
            {
                Open.Clear();
                Dmcs.Log.Info("Overswing error: " + ex);
            }
        }

        /// <summary>The blade hit throws (the roll, if any, is done): the fall, the weapon's chance, the log.</summary>
        internal static void ThrowByBlade(Move move, string rolled) => Throw(move, rolled);

        internal static void LogBladeRefusal(Move move, OverswingDecision decision) => LogRefusal(move, decision, BladeSpeed, "blade");

        private static bool JudgeHand(RagdollHand hand, Creature enemy)
        {
            if (hand == null || hand.physicBody == null)
            {
                return false;
            }
            var holds = hand.grabbedHandle is HandleRagdoll held && held.ragdollPart?.ragdoll?.creature == enemy;
            if (!holds && !Touches(hand, enemy))
            {
                return false;
            }
            // The player's move is the controller's (the game measures a telekinesis throw the same way): a hand holding an
            // enemy's arm lags behind it (harness 2026-12-05: the controller at 3 m/s, the held arm at most 1.9 m/s).
            var move = new Move(enemy, holds ? OverswingWay.Throw : OverswingWay.Push, HandSpeeds.WorldVelocity(hand.side));
            var decision = Decide(move, SwingEndDisarm.InWindow(enemy, Window), PushSpeed);
            var how = (holds ? "pull" : "push") + " with the " + hand.side.ToString().ToLowerInvariant() + " hand";
            if (decision == OverswingDecision.Overswing)
            {
                Throw(move, how);
                return true;
            }
            // A touch too slow is logged too (once a second at most): harness 2026-12-06, a push in step3i left no line at all
            // while the dummy fell, and the log could not tell a slow touch from none.
            if (decision == OverswingDecision.AlreadyDown && move.Speed >= PushSpeed)
            {
                LogTooLate(move, how);
            }
            LogRefusal(move, decision, PushSpeed, how);
            return false;
        }

        /// <summary>The hand's palm is within <see cref="OverswingSettings.TouchReach"/> of a collider of the enemy's body.</summary>
        private static bool Touches(RagdollHand hand, Creature enemy)
        {
            var parts = enemy.ragdoll?.parts;
            if (parts == null)
            {
                return false;
            }
            var palm = hand.palmCollider != null ? hand.palmCollider.bounds.center : hand.grip != null ? hand.grip.position : hand.transform.position;
            const float reach = OverswingSettings.TouchReach * OverswingSettings.TouchReach;
            foreach (var part in parts)
            {
                var colliders = part?.colliderGroup?.colliders;
                if (colliders == null)
                {
                    continue;
                }
                foreach (var c in colliders)
                {
                    if (c == null || !c.enabled || (c is MeshCollider mesh && !mesh.convex))
                    {
                        continue;
                    }
                    if ((c.ClosestPoint(palm) - palm).sqrMagnitude <= reach)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static bool ShieldOfPlayer(CollisionHandler handler)
        {
            var item = handler?.item;
            return item != null && DisarmStrike.IsShieldItem(item) && item.handlers.Any(h => h != null && h.creature != null && h.creature.isPlayer);
        }

        private static OverswingDecision Decide(Move move, bool inWindow, float minSpeed)
        {
            var enemy = move.Enemy;
            return OverswingRule.Decide(new OverswingContact(
                Toggle.Enabled,
                enemy == null || enemy.isKilled || enemy.isPlayer,
                enemy != null && enemy.state == Creature.State.Destabilized,
                ClashOfMight.IsLockedWith(enemy),
                inWindow,
                move.Angle,
                MaxAngle,
                move.Speed,
                minSpeed,
                enemy != null && Thrown.IsCoolingDown(enemy.GetInstanceID(), Time.unscaledTime)));
        }

        private static void Throw(Move move, string how)
        {
            var enemy = move.Enemy;
            var weapon = SwingEndDisarm.Weapon(enemy);
            var speed = OverswingRule.FallSpeed(move.Speed, Strength, MinFall, MaxFall);
            Thrown.Mark(enemy.GetInstanceID(), Time.unscaledTime, Pause);
            SwingEndDisarm.Forget(enemy);
            Topple(enemy, move.Pull, speed);
            if (Dmcs.Log.DebugEnabled)
            {
                Watch.Add(new Toppled(enemy, Time.time + WatchAfter, HeadAboveGround(enemy), move.Pull));
            }
            var drop = "keeps its weapon";
            if (OverswingRule.Drops((float)Dice.NextDouble(), DropChance / 100f))
            {
                var hand = weapon != null ? weapon.mainHandler : null;
                drop = hand != null && hand.creature == enemy && DisarmStrike.DisarmAlong(enemy, hand, move.Pull, "overswing, " + move.Facts(PushOrBladeSpeed(move)))
                    ? "drops its weapon"
                    : "would drop its weapon, holds none";
            }
            Dmcs.Log.Debug(Channel, "threw " + enemy.name + " along its swing (" + how + ", " + move.Facts(PushOrBladeSpeed(move))
                + "): topples, upper body pushed at " + F(speed, "0.0") + " m/s, " + drop);
        }

        /// <summary>
        /// Debug log: follows each toppled enemy's head for <see cref="WatchAfter"/> s, then says how low it came and how the
        /// enemy ended up. The game stands a destabilized creature up again once its root has moved slower than 1 m/s near
        /// the ground for 0.5-2 s (Creature.UpdateFall, BrainModuleHitReaction.OnCycle), so the state alone does not tell
        /// whether it fell.
        /// </summary>
        private static void ReportTopples()
        {
            for (var i = Watch.Count - 1; i >= 0; i--)
            {
                var t = Watch[i];
                if (t.Enemy == null || t.Enemy.ragdoll == null || t.Enemy.isKilled || t.Enemy.name != t.Name)
                {
                    // Dead, gone, or its pooled body already spawned as someone else (harness 2026-12-05).
                    Watch.RemoveAt(i);
                    continue;
                }
                t.Lowest = Math.Min(t.Lowest, HeadAboveGround(t.Enemy));
                if (Time.time < t.Until)
                {
                    continue;
                }
                Watch.RemoveAt(i);
                var moved = t.Enemy.ragdoll.headPart != null ? t.Enemy.ragdoll.headPart.transform.position - t.HeadFrom : Vector3.zero;
                Dmcs.Log.Debug(Channel, t.Enemy.name + " after the topple: head from " + F(t.Start, "0.00") + " m down to "
                    + F(t.Lowest, "0.00") + " m above the ground within " + F(WatchAfter, "0.0") + " s, moved "
                    + F(Vector3.Dot(moved, t.Pull), "0.00") + " m along the swing and " + F(Vector3.Cross(t.Pull, moved).y, "0.00")
                    + " m to its side, now " + t.Enemy.state);
            }
        }

        /// <summary>Lets the fallen enemies get up once their down time is over (or they are gone, dead or the feature off).</summary>
        private static void ReleaseDown()
        {
            if (Down.Count == 0)
            {
                return;
            }
            Up.Clear();
            foreach (var pair in Down)
            {
                if (pair.Key == null || pair.Key.isKilled || !Toggle.Enabled || !OverswingRule.KeepsDown(pair.Value, Time.time, DownTime))
                {
                    Up.Add(pair.Key);
                }
            }
            foreach (var enemy in Up)
            {
                enemy?.brain?.RemoveNoStandUpModifier(Toggle);
                Down.Remove(enemy);
            }
        }

        /// <summary>The head's height above the ground below it (the game's ground layer), 9 m when there is none within 3 m.</summary>
        private static float HeadAboveGround(Creature enemy)
        {
            var head = enemy.ragdoll?.headPart;
            if (head == null)
            {
                return 9f;
            }
            var from = head.transform.position;
            return Physics.Raycast(from, Vector3.down, out var hit, 3f, ThunderRoadSettings.current.groundLayer) ? from.y - hit.point.y : 9f;
        }

        /// <summary>One toppled enemy followed for the debug log.</summary>
        private sealed class Toppled
        {
            public Toppled(Creature enemy, float until, float start, Vector3 pull)
            {
                Enemy = enemy;
                Name = enemy.name;
                Until = until;
                Start = start;
                Lowest = start;
                Pull = pull;
                HeadFrom = enemy.ragdoll?.headPart != null ? enemy.ragdoll.headPart.transform.position : enemy.transform.position;
            }

            public Vector3 Pull { get; }
            public Vector3 HeadFrom { get; }

            public Creature Enemy { get; }
            public string Name { get; }
            public float Until { get; }
            public float Start { get; }
            public float Lowest { get; set; }
        }

        /// <summary>Destabilized, and only its upper body pushed along the pull: it topples over its feet.</summary>
        private static void Topple(Creature enemy, Vector3 direction, float speed)
        {
            if (enemy.ragdoll == null)
            {
                return;
            }
            enemy.ragdoll.SetState(Ragdoll.State.Destabilized);
            if (DownTime > 0f && enemy.brain != null && !Down.ContainsKey(enemy))
            {
                enemy.brain.AddNoStandUpModifier(Toggle);
                Down[enemy] = Time.time;
            }
            if (speed <= 0f)
            {
                return;
            }
            foreach (var part in enemy.ragdoll.parts)
            {
                if (part != null && part.physicBody != null && OverswingRule.Topples(HitInfo.KindOf(part.type, out _)))
                {
                    part.physicBody.AddForce(direction * speed, ForceMode.VelocityChange);
                }
            }
        }

        private static float PushOrBladeSpeed(Move move) => move.Way == OverswingWay.Blade ? BladeSpeed : PushSpeed;

        private static void LogRefusal(Move move, OverswingDecision decision, float minSpeed, string how)
        {
            if (OverswingRule.IsQuiet(decision, move.Speed, minSpeed) || move.Enemy == null)
            {
                return;
            }
            var id = move.Enemy.GetInstanceID();
            if (Logged.IsCoolingDown(id, Time.unscaledTime))
            {
                return;
            }
            Logged.Mark(id, Time.unscaledTime, Pause);
            Dmcs.Log.Debug(Channel, "no overswing on " + move.Enemy.name + " (" + how + "): " + decision + " (" + move.Facts(minSpeed) + ")");
        }

        /// <summary>
        /// A push or pull that reached an enemy already falling, standing a moment before: the game's own reaction to the
        /// hand's contact came first (it is otherwise a quiet refusal).
        /// </summary>
        private static void LogTooLate(Move move, string how)
        {
            var id = move.Enemy.GetInstanceID();
            if (!StandingAt.TryGetValue(id, out var standing) || Time.time - standing > 0.5f || Logged.IsCoolingDown(id, Time.unscaledTime))
            {
                return;
            }
            Logged.Mark(id, Time.unscaledTime, Pause);
            Dmcs.Log.Debug(Channel, "no overswing on " + move.Enemy.name + " (" + how + "): it was already falling, standing "
                + F(Time.time - standing, "0.000") + " s before (" + move.Facts(PushSpeed) + ")");
        }

        private static string F(float value, string format) => value.ToString(format, CultureInfo.InvariantCulture);

        /// <summary>One move of the player against an enemy's swing: its speed and how far it is off the swing's pull.</summary>
        internal readonly struct Move
        {
            public Move(Creature enemy, OverswingWay way, Vector3 velocity)
            {
                Enemy = enemy;
                Way = way;
                Pull = SwingEndDisarm.Pull(enemy, out var measured);
                PullMeasured = measured;
                Speed = velocity.magnitude;
                Angle = velocity.sqrMagnitude > 0.0001f ? Vector3.Angle(velocity, Pull) : 180f;
            }

            public Creature Enemy { get; }
            public OverswingWay Way { get; }

            /// <summary>The swing's pull, world space, level.</summary>
            public Vector3 Pull { get; }

            public bool PullMeasured { get; }
            public float Speed { get; }
            public float Angle { get; }

            public string Facts(float minSpeed) =>
                F(Speed, "0.00") + " m/s (min " + F(minSpeed, "0.0") + "), " + F(Angle, "0") + "° off its swing (max "
                + F(MaxAngle, "0") + (PullMeasured ? ")" : ", its facing)");
        }
    }
}
