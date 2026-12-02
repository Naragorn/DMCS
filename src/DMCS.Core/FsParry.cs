using System;

namespace DMCS.Core
{
    /// <summary>What the mod FSParry Rekindled (Nexus 13622, read in its version 1.0) did with a parry of the player.</summary>
    public enum FsParryKind
    {
        None,

        /// <summary>Its standard parry animation (Default mode, or Custom tier set to Default).</summary>
        Parry,

        /// <summary>Its stagger animation (Stagger mode, the DS2 style).</summary>
        Stagger,

        /// <summary>Posture mode: a parry that counted towards the posture break, without an animation.</summary>
        PostureDeflect,

        /// <summary>Its deathblow animation: the last parry of Posture mode (Parry Count reached), or Custom tier set to Deathblow.</summary>
        Deathblow,
    }

    public static class FsParrySettings
    {
        public const string GainDeathblowName = "Adrenaline Per FS Parry Deathblow";
        public const string GainDeflectName = "Adrenaline Per FS Parry Posture Block";
        public const string GainParryName = "Adrenaline Per FS Parry";
        public const string GainStaggerName = "Adrenaline Per FS Parry Stagger";

        /// <summary>As a Clash of Might win (Nadi, 2026-11-28: only the final Sekiro block on by default).</summary>
        public const int DefaultGainDeathblow = 25;
        public const int DefaultGainDeflect = 0;
        public const int DefaultGainParry = 0;
        public const int DefaultGainStagger = 0;

        public const string CompatName = "FSParry Compatibility";

        /// <summary>On: FSParry's parry animation is the enemy's reaction, DMCS adds no counter stagger to it.</summary>
        public const bool DefaultCompat = true;
    }

    /// <summary>
    /// The mod raises no event, so DMCS reads its state one frame after EventManager.onCreatureAttackParry:
    /// - every parry animation it starts stamps animationLockTimestamps[creature] = Time.time, and the clip it played is
    ///   one of its own clip fields (clipDeathBlow*, clipDS2*, clip1H*/clip2H*);
    /// - a Posture parry without animation lowers allCreaturePoise[creature].
    /// </summary>
    public static class FsParryRule
    {
        public const string ScriptTypeName = "FromSoftwareParryRekindled.FromSoftwareParryRekindled";
        public const string PostureModeName = "Posture";

        /// <summary>
        /// Whether DMCS pushes its counter stagger. FSParry (version 1.0) stops every stagger on the enemy for the first
        /// second of its parry animation (StopStagger each frame) and drops the animation into a ragdoll when a stagger
        /// is still running after that: a DMCS stagger on top fights it. With the compatibility on, its animation is the
        /// reaction.
        /// </summary>
        public static bool DmcsPushesStagger(bool compat, bool fsAnimatedThisParry) => !(compat && fsAnimatedThisParry);

        public static FsParryKind ClipKind(string fieldName)
        {
            if (string.IsNullOrEmpty(fieldName) || !fieldName.StartsWith("clip", StringComparison.Ordinal))
            {
                return FsParryKind.None;
            }
            if (fieldName.StartsWith("clipDeathBlow", StringComparison.Ordinal))
            {
                return FsParryKind.Deathblow;
            }
            return fieldName.StartsWith("clipDS2", StringComparison.Ordinal) ? FsParryKind.Stagger : FsParryKind.Parry;
        }

        /// <summary>The mod stamped the creature in the frame of this parry (both are Time.time of the same frame).</summary>
        public static bool AnimationThisParry(bool hasLock, float lockTime, float parryTime) => hasLock && Math.Abs(lockTime - parryTime) < 1e-4f;

        /// <summary>
        /// Its animation really runs: stamped in this parry, and the creature is in its set of running parry animations.
        /// On game 1.4.0 FSParry 1.0 stamps the time and then fails before it starts anything (TypeLoadException in
        /// LockCreatureForAnimation: Ragdoll.humanoidIk is gone; Player.log 2026-12-02 15:14:15), so the stamp alone
        /// made DMCS hold its own stagger back for an animation that never came. A version without that set (not
        /// readable): the stamp decides, as before.
        /// </summary>
        public static bool AnimationRuns(bool stampedThisParry, bool activeSetReadable, bool inActiveSet) =>
            stampedThisParry && (!activeSetReadable || inActiveSet);

        public static bool PoiseChanged(bool hadBefore, int before, bool hasNow, int now) => hasNow && (!hadBefore || before != now);

        public static FsParryKind Classify(bool animationThisParry, FsParryKind clip, bool postureMode, bool poiseChanged)
        {
            if (animationThisParry)
            {
                return clip;
            }
            return postureMode && poiseChanged ? FsParryKind.PostureDeflect : FsParryKind.None;
        }
    }

    /// <summary>The gain per kind, as set in the Mod Menu (0 = off).</summary>
    public readonly struct FsParryGains
    {
        public FsParryGains(int parry, int stagger, int deflect, int deathblow)
        {
            Parry = parry;
            Stagger = stagger;
            Deflect = deflect;
            Deathblow = deathblow;
        }

        public int Parry { get; }
        public int Stagger { get; }
        public int Deflect { get; }
        public int Deathblow { get; }

        public bool Any => Parry > 0 || Stagger > 0 || Deflect > 0 || Deathblow > 0;

        public int For(FsParryKind kind)
        {
            switch (kind)
            {
                case FsParryKind.Parry: return Parry;
                case FsParryKind.Stagger: return Stagger;
                case FsParryKind.PostureDeflect: return Deflect;
                case FsParryKind.Deathblow: return Deathblow;
                default: return 0;
            }
        }
    }
}
