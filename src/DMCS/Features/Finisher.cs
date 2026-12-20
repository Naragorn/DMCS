using System;
using DMCS.Core;
using ThunderRoad;

namespace DMCS
{
    /// <summary>
    /// Finisher on a downed enemy (user 2026-11-23, default on; rule FinisherRule): a stab with a weapon in the player's
    /// hand into the torso of a living enemy lying on the ground (its ragdoll destabilized or inert, as after Charge
    /// Stagger's knock-down, a gravity push or a fall) kills it, without adrenaline. A kneeling enemy is the adrenaline
    /// execution's (AdrenalineCritical) and is left alone.
    /// </summary>
    public static class Finisher
    {
        private const string Channel = "Finisher";
        private static bool _hooked;
        private static readonly FinisherStrikes Strikes = new FinisherStrikes();

        [ModOption(name = FinisherSettings.EnabledName, nameLocalizationId = DmcsCategories.EnabledLocalizationId, tooltip = "Stab an enemy lying on the ground in the chest and it dies, no adrenaline needed.", category = DmcsCategories.Finisher, categoryOrder = DmcsCategories.FinisherOrder, order = 0)]
        public static bool Enabled { get; set; } = FinisherSettings.DefaultEnabled;

        public static void Start()
        {
            if (_hooked)
            {
                return;
            }
            EventManager.onCreatureHit += OnCreatureHit;
            EventManager.onCreatureDespawn += OnDespawn;
            _hooked = true;
        }

        public static void Stop()
        {
            if (!_hooked)
            {
                return;
            }
            EventManager.onCreatureHit -= OnCreatureHit;
            EventManager.onCreatureDespawn -= OnDespawn;
            ResetAll();
            _hooked = false;
        }

        public static void ResetAll() => Strikes.Clear();

        private static void OnDespawn(Creature target, EventTime time)
        {
            if (target != null && time == EventTime.OnStart)
            {
                Strikes.Forget(target.GetInstanceID());
            }
        }

        private static void OnCreatureHit(Creature target, CollisionInstance hit, EventTime eventTime)
        {
            try
            {
                if (!Enabled || target == null || target.isPlayer || target.isKilled || hit == null || target.ragdoll == null)
                {
                    return;
                }
                var part = hit.damageStruct.hitRagdollPart;
                var state = target.ragdoll.state;
                var down = state == Ragdoll.State.Destabilized || state == Ragdoll.State.Inert;
                var source = HitInfo.SourceOf(hit);
                var id = target.GetInstanceID();
                var now = UnityEngine.Time.unscaledTime;
                if (eventTime == EventTime.OnStart)
                {
                    if (source != HitSource.NotPlayer && hit.damageStruct.active && hit.damageStruct.damage > 0f)
                    {
                        Strikes.Begin(id, now, down);
                    }
                    return;
                }
                var decision = FinisherRule.Decide(new FinisherHit(
                    Enabled,
                    source,
                    target.isPlayer,
                    target.isKilled,
                    Strikes.CanFinish(id, now, down),
                    AdrenalineCritical.IsKneeling(target) || AdrenalineCritical.IsFinishable(target),
                    part != null && part.type == RagdollPart.Type.Torso,
                    hit.damageStruct.damageType == DamageType.Pierce));
                if (decision == FinisherDecision.Finish)
                {
                    target.Kill(hit);
                    Dmcs.Log.Debug(Channel, "finished " + target.name + " on the ground with a stab into the chest");
                }
                else if (decision == FinisherDecision.NotTorso || decision == FinisherDecision.NotAStab || decision == FinisherDecision.Kneeling)
                {
                    Dmcs.Log.Debug(Channel, "no finisher on " + target.name + " (on the ground): " + decision);
                }
            }
            catch (Exception e)
            {
                Dmcs.Log.Info("Finisher error: " + e);
            }
        }
    }
}
