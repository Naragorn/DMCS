using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

/// <summary>Adrenaline for parries of the mod FSParry Rekindled (Nexus 13622), read from its state after each parry.</summary>
public class FsParryTests
{
    [Theory]
    [InlineData("clipDeathBlowHigh", FsParryKind.Deathblow)]
    [InlineData("clipDeathBlowMidToLeft", FsParryKind.Deathblow)]
    [InlineData("clipDS2Low", FsParryKind.Stagger)]
    [InlineData("clip1HParryHigh", FsParryKind.Parry)]
    [InlineData("clip2HParryLowToLeft", FsParryKind.Parry)]
    [InlineData("clip1HShieldMid", FsParryKind.Parry)]
    [InlineData("lastPostureClip", FsParryKind.None)]
    [InlineData("", FsParryKind.None)]
    [InlineData(null, FsParryKind.None)]
    public void A_clip_field_tells_the_kind(string field, FsParryKind kind)
    {
        Assert.Equal(kind, FsParryRule.ClipKind(field));
    }

    [Fact]
    public void An_animation_started_by_this_parry_counts_as_its_clip()
    {
        Assert.Equal(FsParryKind.Deathblow, FsParryRule.Classify(true, FsParryKind.Deathblow, postureMode: true, poiseChanged: false));
        Assert.Equal(FsParryKind.Stagger, FsParryRule.Classify(true, FsParryKind.Stagger, postureMode: false, poiseChanged: false));
        Assert.Equal(FsParryKind.Parry, FsParryRule.Classify(true, FsParryKind.Parry, postureMode: false, poiseChanged: false));
    }

    [Fact]
    public void An_animation_with_an_unknown_clip_counts_as_nothing()
    {
        Assert.Equal(FsParryKind.None, FsParryRule.Classify(true, FsParryKind.None, postureMode: false, poiseChanged: false));
    }

    [Fact]
    public void A_posture_parry_without_animation_is_a_deflect()
    {
        Assert.Equal(FsParryKind.PostureDeflect, FsParryRule.Classify(false, FsParryKind.None, postureMode: true, poiseChanged: true));
    }

    [Fact]
    public void A_stale_clip_of_an_earlier_parry_does_not_count()
    {
        // No animation by this parry: whatever clip still sits in the slot is old.
        Assert.Equal(FsParryKind.None, FsParryRule.Classify(false, FsParryKind.Deathblow, postureMode: false, poiseChanged: false));
        Assert.Equal(FsParryKind.PostureDeflect, FsParryRule.Classify(false, FsParryKind.Deathblow, postureMode: true, poiseChanged: true));
    }

    [Fact]
    public void A_parry_the_mod_ignored_counts_as_nothing()
    {
        // Too slow, wrong hand, shield only: no animation, posture count untouched.
        Assert.Equal(FsParryKind.None, FsParryRule.Classify(false, FsParryKind.None, postureMode: true, poiseChanged: false));
        Assert.Equal(FsParryKind.None, FsParryRule.Classify(false, FsParryKind.None, postureMode: false, poiseChanged: true));
    }

    [Fact]
    public void The_animation_belongs_to_this_parry_when_the_mod_stamped_it_now()
    {
        Assert.True(FsParryRule.AnimationThisParry(hasLock: true, lockTime: 12.5f, parryTime: 12.5f));
        Assert.False(FsParryRule.AnimationThisParry(hasLock: true, lockTime: 11.9f, parryTime: 12.5f));
        Assert.False(FsParryRule.AnimationThisParry(hasLock: false, lockTime: 12.5f, parryTime: 12.5f));
    }

    [Fact]
    public void The_posture_count_changed_when_it_is_new_or_different()
    {
        Assert.True(FsParryRule.PoiseChanged(hadBefore: false, before: 0, hasNow: true, now: 2));
        Assert.True(FsParryRule.PoiseChanged(hadBefore: true, before: 2, hasNow: true, now: 1));
        Assert.False(FsParryRule.PoiseChanged(hadBefore: true, before: 1, hasNow: true, now: 1));
        Assert.False(FsParryRule.PoiseChanged(hadBefore: true, before: 1, hasNow: false, now: 0));
        Assert.False(FsParryRule.PoiseChanged(hadBefore: false, before: 0, hasNow: false, now: 0));
    }

    [Fact]
    public void Each_kind_has_its_own_gain()
    {
        var gains = new FsParryGains(parry: 1, stagger: 2, deflect: 3, deathblow: 4);
        Assert.Equal(1, gains.For(FsParryKind.Parry));
        Assert.Equal(2, gains.For(FsParryKind.Stagger));
        Assert.Equal(3, gains.For(FsParryKind.PostureDeflect));
        Assert.Equal(4, gains.For(FsParryKind.Deathblow));
        Assert.Equal(0, gains.For(FsParryKind.None));
    }

    [Fact]
    public void Only_the_deathblow_gives_adrenaline_by_default()
    {
        Assert.Equal(25, FsParrySettings.DefaultGainDeathblow);
        Assert.Equal(0, FsParrySettings.DefaultGainDeflect);
        Assert.Equal(0, FsParrySettings.DefaultGainParry);
        Assert.Equal(0, FsParrySettings.DefaultGainStagger);
    }

    [Fact]
    public void Nothing_to_watch_while_every_gain_is_zero()
    {
        Assert.False(new FsParryGains(0, 0, 0, 0).Any);
        Assert.True(new FsParryGains(0, 0, 0, 25).Any);
    }

    // Player.log 2026-12-02 15:14:15 (game 1.4.0): FSParry's deathblow threw a TypeLoadException after stamping its
    // animation time; DMCS logged "FSParry plays its parry animation, no DMCS stagger on top" and nothing happened.
    [Theory]
    [InlineData(true, true, true, true)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, false, true)]
    [InlineData(false, true, true, false)]
    [InlineData(false, false, false, false)]
    public void AnAnimationRuns_OnlyWhenFsParryReallyStartedIt(bool stamped, bool readable, bool active, bool runs)
    {
        Assert.Equal(runs, FsParryRule.AnimationRuns(stamped, readable, active));
    }
}
