using System;

namespace DMCS.Core
{
    /// <summary>Why an enemy does or does not take its sword in both hands for a clash.</summary>
    public enum TwoHandsVerdict
    {
        /// <summary>The off hand goes onto the handle.</summary>
        Go,

        /// <summary>Clash Enemy Both Hands is off.</summary>
        Off,

        /// <summary>The off hand holds something (a shield, a second weapon, a torch).</summary>
        OffHandBusy,

        /// <summary>Something else steers the off hand by IK already (the game's own two-handed grip, a grab).</summary>
        OffHandSteered,

        /// <summary>The handle has no grip pose for the off hand's side (a handle made for one hand only).</summary>
        NoGripPose,
    }

    /// <summary>
    /// Clash Enemy Both Hands (Nadi 2026-12-04: "wenn der gegner den clash of might ausholt dass er den beidhändig macht
    /// und beim clash auch"; after the probe: "ja bau nur im lock"). In a blade lock the enemy's free hand is steered onto
    /// its sword's handle by the game's own IK (IkController.SetHandAnchor, as the game does for an NPC holding one item in
    /// both hands: Handle.OnGrab, GripInfo.Type.IKOnly). No grab: a grab would change the enemy's held items and with them
    /// its stance (BrainModuleStance.EquipmentChange: a one-handed sword in both hands matches the dual-wield stance). Not
    /// in the swing before the lock: there the hand's physics trailed the handle by 13-42 cm (Windows harness 2026-12-04).
    /// </summary>
    public static class ClashTwoHandsSettings
    {
        /// <summary>Was "Clash Enemy Both Hands" until 2026-12-07: renamed when it went off for some hours, so a saved "on" would not carry over.</summary>
        public const string EnabledName = "Clash Enemy Two Hands";
        public const string HandSpacingName = "Clash Enemy Hand Spacing";
        public const string BlendName = "Clash Enemy Grip Blend";

        /// <summary>
        /// On again since 2026-12-07 evening (Nadi: "1 jetzt und dann 3", then "ja bau das"): off for some hours because the
        /// game's full-body IK turned the chest 27-34° in one frame in every lock; the grip now turns the body itself
        /// (ClashBodyTurn) and uses the limb IK.
        /// </summary>
        public const bool DefaultEnabled = true;

        /// <summary>Metres between the two hands' grip points along the handle: about one hand's width (a guess).</summary>
        public static readonly SliderSpec HandSpacing = new SliderSpec(HandSpacingName, 0.05f, 0.15f, 0.01f, 0.09f);

        /// <summary>
        /// Seconds the off hand (and its fingers) take to reach the handle or to let go. 0.15 s moved the hand about half a
        /// metre in at most 0.25 s, 2-3 m/s or more (Windows harness 2026-12-04; Nadi: does it snap or come at a real pace?).
        /// 0.35 s is a guess for a calm reach (headset).
        /// </summary>
        public static readonly SliderSpec Blend = new SliderSpec(BlendName, 0f, 1f, 0.05f, 0.35f);
    }

    public static class ClashTwoHands
    {
        /// <summary>Whether the enemy's free hand goes onto the handle.</summary>
        public static TwoHandsVerdict Judge(bool enabled, bool offHandHolds, bool offHandSteered, bool hasGripPose)
        {
            if (!enabled)
            {
                return TwoHandsVerdict.Off;
            }
            if (offHandHolds)
            {
                return TwoHandsVerdict.OffHandBusy;
            }
            if (offHandSteered)
            {
                return TwoHandsVerdict.OffHandSteered;
            }
            return hasGripPose ? TwoHandsVerdict.Go : TwoHandsVerdict.NoGripPose;
        }

        /// <summary>
        /// Where along the handle's axis (metres from its centre, as the game's axis position) the off hand grips: one
        /// <paramref name="spacing"/> from the main hand towards the pommel if the handle reaches that far, else towards the
        /// blade if it reaches that far, else one spacing towards the pommel anyway, cupping the pommel (OnPommel). The
        /// one-handed swords have a point handle (axis length 0: SwordShortCommon, Windows harness 2026-12-04), so they
        /// always end on the pommel. The handle reaches from −<paramref name="axisLength"/>/2 to +<paramref name="axisLength"/>/2;
        /// <paramref name="pommelSign"/> is the axis direction that points away from the blade (+1 or −1).
        /// </summary>
        public static (float Axis, bool OnPommel) OffHandAxis(float mainAxis, float axisLength, float spacing, float pommelSign)
        {
            var half = Math.Max(0f, axisLength) / 2f;
            var sign = pommelSign < 0f ? -1f : 1f;
            var gap = Math.Max(0f, spacing);
            var towardsPommel = mainAxis + (sign * gap);
            if (half > 0f && Math.Abs(towardsPommel) <= half)
            {
                return (towardsPommel, false);
            }
            var towardsBlade = mainAxis - (sign * gap);
            if (half > 0f && Math.Abs(towardsBlade) <= half)
            {
                return (towardsBlade, false);
            }
            return (towardsPommel, true);
        }

        /// <summary>
        /// The IK weight of the off hand: it rises from <paramref name="from"/> towards 1 while held, falls towards 0 while
        /// letting go, at 1/<paramref name="blend"/> per second (0: at once).
        /// </summary>
        public static float Weight(float from, bool holding, float elapsed, float blend)
        {
            var target = holding ? 1f : 0f;
            if (blend <= 0f)
            {
                return target;
            }
            var step = Math.Max(0f, elapsed) / blend;
            return holding ? Math.Min(1f, from + step) : Math.Max(0f, from - step);
        }

        /// <summary>
        /// Everything lets go at once (no blend) only when the enemy died: its ragdoll takes over. When the sword left the
        /// main hand the grip blends out like the end of the lock (<see cref="Holds"/>): the grip point rides on the main
        /// hand's animated bone since 2026-12-04, not on the sword, so the hand no longer follows a flying sword, and letting
        /// go at once would snap the turned body (ClashBodyTurn) and the off hand back in one frame (2026-12-07).
        /// </summary>
        public static bool LetGoAtOnce(bool npcAlive) => !npcAlive;

        /// <summary>The grip holds on while the blades are locked, the main hand still holds the sword and the off hand's IK is still ours.</summary>
        public static bool Holds(bool locked, bool mainHandStillHolds, bool offHandOurs) => locked && mainHandStillHolds && offHandOurs;

        /// <summary>
        /// The blend as the hand and fingers move: slow at the start and at the end (smoothstep), so neither the reach nor
        /// the letting go starts or stops with a jolt. 0 and 1 stay 0 and 1; outside them it is clamped.
        /// </summary>
        public static float Ease(float weight)
        {
            var w = Math.Max(0f, Math.Min(1f, weight));
            return w * w * (3f - (2f * w));
        }
    }
}
