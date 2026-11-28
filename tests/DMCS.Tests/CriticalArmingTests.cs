using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

/// <summary>
/// Headset run 2026-11-28: 16 of 22 criticals outside an execution came 0.001–0.109 s after the meter filled, from a later
/// contact of the very swing that filled it (the other six: 0.56 s and more). The critical is meant to be the next swing.
/// </summary>
public class CriticalArmingTests
{
    [Fact]
    public void A_contact_of_the_swing_that_filled_the_meter_is_not_armed()
    {
        var arm = new CriticalArming();
        arm.PlayerHit(10.000f);
        arm.Filled(10.000f);
        Assert.False(arm.Armed(10.002f));
        Assert.False(arm.Armed(10.109f));
    }

    [Fact]
    public void Every_contact_of_the_swing_pushes_the_arming_on()
    {
        var arm = new CriticalArming();
        arm.Filled(10f);
        arm.PlayerHit(10.10f);
        arm.PlayerHit(10.20f);
        Assert.False(arm.Armed(10.30f));
        Assert.False(arm.Armed(10.20f + CriticalArming.QuietTime - 0.01f));
        Assert.True(arm.Armed(10.20f + CriticalArming.QuietTime));
    }

    [Fact]
    public void The_next_swing_after_the_quiet_time_is_armed()
    {
        var arm = new CriticalArming();
        arm.PlayerHit(10f);
        arm.Filled(10f);
        Assert.True(arm.Armed(10.56f));
    }

    [Fact]
    public void A_meter_filled_by_a_parry_arms_after_the_quiet_time_too()
    {
        var arm = new CriticalArming();
        arm.PlayerHit(2f);
        arm.Filled(10f);
        Assert.False(arm.Armed(10.1f));
        Assert.True(arm.Armed(10f + CriticalArming.QuietTime));
    }

    [Fact]
    public void Reset_forgets_the_swing()
    {
        var arm = new CriticalArming();
        arm.Filled(10f);
        arm.PlayerHit(10f);
        arm.Reset();
        Assert.True(arm.Armed(10.01f));
    }

    [Fact]
    public void The_quiet_time_is_a_quarter_second()
    {
        Assert.Equal(0.25f, CriticalArming.QuietTime);
    }

    private static CriticalHit Hit(bool armed, float speed = 9f) =>
        new CriticalHit(true, true, HitSource.HeldWeapon, false, false, false, true, speed, 3f, armed);

    [Fact]
    public void A_ready_hit_that_is_not_armed_is_the_same_swing()
    {
        Assert.Equal(CriticalDecision.SameSwing, CriticalRule.Decide(Hit(armed: false)));
        Assert.Equal(CriticalDecision.Critical, CriticalRule.Decide(Hit(armed: true)));
    }

    [Fact]
    public void Same_swing_is_named_before_too_light()
    {
        Assert.Equal(CriticalDecision.SameSwing, CriticalRule.Decide(Hit(armed: false, speed: 1f)));
    }

    [Fact]
    public void Not_ready_still_comes_first()
    {
        var notReady = new CriticalHit(true, false, HitSource.HeldWeapon, false, false, false, true, 9f, 3f, false);
        Assert.Equal(CriticalDecision.NotReady, CriticalRule.Decide(notReady));
    }

    [Fact]
    public void Armed_is_the_default_for_callers_that_do_not_track_swings()
    {
        var hit = new CriticalHit(true, true, HitSource.HeldWeapon, false, false, false, true, 9f, 3f);
        Assert.Equal(CriticalDecision.Critical, CriticalRule.Decide(hit));
    }
}
