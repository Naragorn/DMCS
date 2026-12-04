using System;
using System.Collections.Generic;
using System.Linq;

namespace DMCS.Core
{
    public enum CriticalDecision
    {
        Critical,
        Disabled,
        NotReady,
        NotByPlayer,
        TargetIsPlayer,
        TargetDead,

        /// <summary>A thrown weapon or spell while "Critical Thrown And Spells" is off.</summary>
        Ranged,

        /// <summary>Slower than the hard-swing speed while "Critical Needs Hard Swing" is on.</summary>
        TooLight,

        /// <summary>A later contact of the swing that filled the meter (<see cref="CriticalArming"/>): the critical is the next swing.</summary>
        SameSwing,
    }

    /// <summary>What pays for a critical (CriticalRule.Fund).</summary>
    public enum CriticalFund
    {
        None,

        /// <summary>The full meter.</summary>
        Meter,

        /// <summary>The fatality an enemy kneeling alive holds: it gets up, the hit enemy takes it.</summary>
        Kneeler,
    }

    /// <summary>The facts and settings that decide whether a hit is the critical (plain values, read by the caller).</summary>
    public readonly struct CriticalHit
    {
        public CriticalHit(
            bool enabled, bool ready, HitSource source, bool rangedCounts, bool targetIsPlayer, bool targetDead,
            bool needsHardSwing, float impactSpeed, float minSwingSpeed, bool armed = true)
        {
            Armed = armed;
            Enabled = enabled;
            Ready = ready;
            Source = source;
            RangedCounts = rangedCounts;
            TargetIsPlayer = targetIsPlayer;
            TargetDead = targetDead;
            NeedsHardSwing = needsHardSwing;
            ImpactSpeed = impactSpeed;
            MinSwingSpeed = minSwingSpeed;
        }

        public bool Enabled { get; }

        /// <summary>The meter is full (window open).</summary>
        public bool Ready { get; }

        public HitSource Source { get; }
        public bool RangedCounts { get; }
        public bool TargetIsPlayer { get; }

        /// <summary>Dead before this hit.</summary>
        public bool TargetDead { get; }

        public bool NeedsHardSwing { get; }
        public float ImpactSpeed { get; }
        public float MinSwingSpeed { get; }

        /// <summary>The swing that filled the meter is over (<see cref="CriticalArming"/>).</summary>
        public bool Armed { get; }
    }

    /// <summary>The critical: the next qualifying player hit while the adrenaline window is open.</summary>
    public static class CriticalRule
    {
        public static CriticalDecision Decide(CriticalHit h)
        {
            if (!h.Enabled)
            {
                return CriticalDecision.Disabled;
            }
            if (h.Source == HitSource.NotPlayer)
            {
                return CriticalDecision.NotByPlayer;
            }
            if (h.TargetIsPlayer)
            {
                return CriticalDecision.TargetIsPlayer;
            }
            if (h.TargetDead)
            {
                return CriticalDecision.TargetDead;
            }
            if (!h.Ready)
            {
                return CriticalDecision.NotReady;
            }
            if (!h.Armed)
            {
                return CriticalDecision.SameSwing;
            }
            if (!h.RangedCounts && (h.Source == HitSource.PlayerThrown || h.Source == HitSource.PlayerSpell))
            {
                return CriticalDecision.Ranged;
            }
            if (h.NeedsHardSwing && h.ImpactSpeed < h.MinSwingSpeed)
            {
                return CriticalDecision.TooLight;
            }
            return CriticalDecision.Critical;
        }

        /// <summary>
        /// The chest-stab fatality: a stab into the torso. A stab is a Pierce hit (the point): the game gives a slash
        /// that bites a penetration too (Damager: a Slash damager may skewer), so penetration alone is no stab (headset
        /// run 2026-12-04: a 16.9 m/s torso slash knelt the enemy instead of cutting it).
        /// </summary>
        public static bool IsChestStab(bool hitTorso, bool pierceDamage) => hitTorso && IsStab(pierceDamage);

        /// <summary>A stab: a Pierce hit, the point going in (not a slash that sank in).</summary>
        public static bool IsStab(bool pierceDamage) => pierceDamage;

        /// <summary>
        /// What pays for a critical: a full meter, else the fatality an enemy kneeling alive still holds (the kneel spent
        /// the meter on it). A hard hit on another enemy then takes the fatality, and the kneeling one gets up.
        /// </summary>
        public static CriticalFund Fund(bool meterReady, bool kneelerWaits)
        {
            if (meterReady)
            {
                return CriticalFund.Meter;
            }
            return kneelerWaits ? CriticalFund.Kneeler : CriticalFund.None;
        }

        /// <summary>
        /// Whether the critical cuts the hit part off: only a slash, the hit of a cutting edge (user 2026-11-26; the
        /// Windows log of that day had a fist and a blunt critical take heads off). As Dark Messiah: a sword's fatality
        /// beheads or dismembers, a staff's breaks the neck. Blunt, pierce, fist and kick criticals still kill and throw.
        /// </summary>
        public static bool Cuts(bool dismember, bool hasPart, bool slash) => dismember && hasPart && slash;

        /// <summary>
        /// As above, and a blunt contact of a cutting edge cuts too (headset run 2026-11-28: with the katana in hand 17 of
        /// 26 criticals were "Blunt hit, no cut"; the game calls a blade's contact Blunt when it does not bite). A mace, a
        /// pommel, a fist and a kick still do not cut, and a stab does not either.
        /// </summary>
        public static bool Cuts(bool dismember, bool hasPart, bool slash, bool bluntByEdge) => dismember && hasPart && (slash || bluntByEdge);

        /// <summary>A critical that may cut does by its chance: <paramref name="roll"/> in [0, 1) under the percent.</summary>
        public static bool CutRolls(int chancePercent, float roll) => roll * 100f < chancePercent;

        /// <summary>The hit was Blunt and the weapon part that touched is one of its slash damagers' colliders.</summary>
        public static bool BluntByEdge(bool blunt, bool touchesEdge) => blunt && touchesEdge;

        /// <summary>
        /// Where the cut goes, as the game's own slicing picks it (Damager: hitRagdollPart.sliceAllowed, else
        /// parentPart.sliceAllowed): the hit part, else the part above it (a hand: the forearm), else nothing (a torso).
        /// </summary>
        public static CutAt CutTarget(bool partSliceable, bool hasParent, bool parentSliceable)
        {
            if (partSliceable)
            {
                return CutAt.Part;
            }
            return hasParent && parentSliceable ? CutAt.Parent : CutAt.None;
        }
    }

    public enum CutAt
    {
        None,
        Part,
        Parent,
    }

    /// <summary>
    /// The critical belongs to the next swing, not to the one that filled the meter (user 2026-11-28). One swing touches
    /// several times within about 0.1 s (headset run 2026-11-28: 16 criticals 0.001–0.109 s after "meter full", the other
    /// six 0.56 s and more), so the critical is armed once the meter is full and no player hit landed for
    /// <see cref="QuietTime"/>. Times in game time (a slowed world stretches a swing).
    /// </summary>
    public sealed class CriticalArming
    {
        public const float QuietTime = 0.25f;

        private float _filledAt = float.NegativeInfinity;
        private float _lastHitAt = float.NegativeInfinity;

        public void Filled(float now) => _filledAt = now;

        /// <summary>Every player hit on an enemy, after it was judged itself.</summary>
        public void PlayerHit(float now) => _lastHitAt = now;

        public bool Armed(float now) => now - Math.Max(_filledAt, _lastHitAt) >= QuietTime - 1e-4f;

        /// <summary>Seconds since the meter filled or the last player hit, whichever is later (for the log).</summary>
        public float Quiet(float now) => now - Math.Max(_filledAt, _lastHitAt);

        public void Reset()
        {
            _filledAt = float.NegativeInfinity;
            _lastHitAt = float.NegativeInfinity;
        }
    }

    /// <summary>The death-animation direction the game picks from the hit (AnimationData.Clip.Direction).</summary>
    public enum DeathDirection
    {
        Forward,
        Backward,
        Left,
        Right,
    }

    /// <summary>
    /// Which kneeling death clips (by catalog address) play for each direction, so the chest-stab fatality always kneels.
    /// The game's HumanStabDeaths holds Death_KneelBackward, Death_KneelMid (moveDirection Backward) and
    /// Death_KneelForward, …2, …3 (Forward); Left and Right have none, so they get the middle one.
    /// </summary>
    public static class KneelClips
    {
        public static bool IsKneel(string address) =>
            address != null && address.IndexOf("Kneel", StringComparison.OrdinalIgnoreCase) >= 0;

        public static List<string> For(DeathDirection direction, IEnumerable<string> addresses)
        {
            var kneels = (addresses ?? Enumerable.Empty<string>()).Where(IsKneel).Distinct().ToList();
            List<string> fitting;
            switch (direction)
            {
                case DeathDirection.Forward:
                    fitting = kneels.Where(a => Contains(a, "KneelForward")).ToList();
                    break;
                case DeathDirection.Backward:
                    fitting = kneels.Where(a => Contains(a, "KneelBackward") || Contains(a, "KneelMid")).ToList();
                    break;
                default:
                    fitting = kneels.Where(a => Contains(a, "KneelMid")).ToList();
                    break;
            }
            return fitting.Count > 0 ? fitting : kneels;
        }

        private static bool Contains(string s, string part) => s.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>Which slow-motion the critical uses.</summary>
    public static class CriticalTimeModes
    {
        public const string Hyperfocus = "Hyperfocus";
        public const string SlowTime = "Slow Time";

        public static readonly string[] Names = { Hyperfocus, SlowTime };

        /// <summary>Hyperfocus keeps the player near normal speed; Slow Time slows the player too.</summary>
        public static bool BuffsPlayer(string mode) => mode != SlowTime;

        /// <summary>
        /// Player buffs for a world slowed to <paramref name="scale"/>, after the game's Hyperfocus skill
        /// (catalog Skill_HyperFocus at timeScale 0.1: joints ×10, speed ×20, drag ×10), scaled with 1/scale.
        /// </summary>
        public static (float joint, float speed, float drag) Buffs(float scale)
        {
            var s = Math.Max(0.01f, scale);
            return (1f / s, 2f / s, 1f / s);
        }
    }
}

namespace DMCS.Core
{
    public enum FinishMove
    {
        None,

        /// <summary>A kick sends the kneeling enemy flying (slow-motion).</summary>
        Kick,

        /// <summary>A cut to the neck or head takes the head off (slow-motion).</summary>
        Behead,
    }

    /// <summary>
    /// What a player hit on an enemy kneeling after a chest-stab fatality does, while its window is open.
    /// Kick: a player body hit with a foot or leg. Behead: a slash on the head or neck.
    /// </summary>
    public static class FinishRule
    {
        public static FinishMove Decide(bool inWindow, HitSource source, bool byFootOrLeg, bool hitHeadOrNeck, bool slash)
        {
            if (!inWindow || source == HitSource.NotPlayer)
            {
                return FinishMove.None;
            }
            if (source == HitSource.PlayerBody && byFootOrLeg)
            {
                return FinishMove.Kick;
            }
            return hitHeadOrNeck && slash ? FinishMove.Behead : FinishMove.None;
        }
    }
}
