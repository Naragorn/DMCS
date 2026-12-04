using System;
using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

/// <summary>
/// Blade Hit Disarm: a fast strike of the player's weapon on a staggered enemy's weapon disarms, the wrist does not matter.
/// Headset log 2026-12-03: 26 "twist" disarms, 24 of them an ordinary strike (impact 4-14 m/s, a normal swing already rolls
/// 410-1140°/s) on the blade of an enemy just countered; the player wants that hit, and real twists, as two paths.
/// </summary>
public class BladeHitRuleTests
{
    private static BladeHitContact C(
        bool enabled = true, bool playerWeapon = true, bool enemyWeapon = true, bool dead = false, bool shield = false,
        bool inLock = false, bool cooling = false, bool grace = false, float speed = 5f, float min = 3f, bool require = true,
        bool staggered = true, float roll = 0.1f, float chance = 0.5f) =>
        new BladeHitContact(enabled, playerWeapon, enemyWeapon, dead, shield, inLock, cooling, grace, speed, min, require, staggered, roll, chance);

    [Fact]
    public void AFastStrike_OnAStaggeredEnemysBlade_Disarms() => Assert.Equal(BladeHitDecision.Disarm, BladeHitRule.Decide(C()));

    [Theory]
    [InlineData(BladeHitDecision.Disabled)]
    [InlineData(BladeHitDecision.NotPlayerWeapon)]
    [InlineData(BladeHitDecision.NotEnemyWeapon)]
    [InlineData(BladeHitDecision.EnemyDeadOrPlayer)]
    [InlineData(BladeHitDecision.KeepsShield)]
    [InlineData(BladeHitDecision.InLock)]
    [InlineData(BladeHitDecision.TooSlow)]
    [InlineData(BladeHitDecision.Cooldown)]
    [InlineData(BladeHitDecision.ParryGrace)]
    [InlineData(BladeHitDecision.NotStaggered)]
    [InlineData(BladeHitDecision.ChanceFailed)]
    public void EachRefusal_HasItsReason(BladeHitDecision expected)
    {
        var c = expected switch
        {
            BladeHitDecision.Disabled => C(enabled: false),
            BladeHitDecision.NotPlayerWeapon => C(playerWeapon: false),
            BladeHitDecision.NotEnemyWeapon => C(enemyWeapon: false),
            BladeHitDecision.EnemyDeadOrPlayer => C(dead: true),
            BladeHitDecision.KeepsShield => C(shield: true),
            BladeHitDecision.InLock => C(inLock: true),
            BladeHitDecision.TooSlow => C(speed: 2.99f),
            BladeHitDecision.Cooldown => C(cooling: true),
            BladeHitDecision.ParryGrace => C(grace: true),
            BladeHitDecision.NotStaggered => C(staggered: false),
            _ => C(roll: 0.5f),
        };

        Assert.Equal(expected, BladeHitRule.Decide(c));
    }

    [Fact]
    public void ExactlyTheMinimumSpeed_IsAHit_AndTheTwistRuleCallsItFast()
    {
        Assert.Equal(BladeHitDecision.Disarm, BladeHitRule.Decide(C(speed: 3f, min: 3f)));
        Assert.True(BladeHitRule.IsFast(3f, 3f));
        Assert.False(BladeHitRule.IsFast(2.99f, 3f));
    }

    [Fact]
    public void Stagger_IsNeededOnlyWhileRequired()
    {
        Assert.Equal(BladeHitDecision.Disarm, BladeHitRule.Decide(C(require: false, staggered: false)));
        Assert.Equal(BladeHitDecision.NotStaggered, BladeHitRule.Decide(C(require: true, staggered: false)));
    }

    [Fact]
    public void ASlowContact_IsTooSlow_EvenUnstaggeredOrCoolingDown_SoItNeverBlocksAHit()
    {
        Assert.Equal(BladeHitDecision.TooSlow, BladeHitRule.Decide(C(speed: 1f, staggered: false, cooling: true, grace: true)));
    }

    [Fact]
    public void TheGrace_IsCheckedBeforeTheStagger_AfterTheCooldown()
    {
        Assert.Equal(BladeHitDecision.ParryGrace, BladeHitRule.Decide(C(grace: true, staggered: false)));
        Assert.Equal(BladeHitDecision.Cooldown, BladeHitRule.Decide(C(grace: true, cooling: true)));
    }

    [Fact]
    public void Chance_ZeroNeverDisarms_OneAlwaysDoes()
    {
        Assert.Equal(BladeHitDecision.ChanceFailed, BladeHitRule.Decide(C(roll: 0f, chance: 0f)));
        Assert.Equal(BladeHitDecision.Disarm, BladeHitRule.Decide(C(roll: 0.999f, chance: 1f)));
    }

    [Fact]
    public void TheWristRoll_DoesNotMatter_ItIsNotEvenAnInput()
    {
        // BladeHitContact has no roll rate: a hit decides on speed, stagger and chance only.
        Assert.DoesNotContain(typeof(BladeHitContact).GetProperties(), p => p.Name.Contains("RollRate"));
    }

    [Fact]
    public void OnlyRealBladeHits_AreLogged()
    {
        foreach (var quiet in new[] { BladeHitDecision.Disabled, BladeHitDecision.NotPlayerWeapon, BladeHitDecision.NotEnemyWeapon,
            BladeHitDecision.EnemyDeadOrPlayer, BladeHitDecision.Cooldown, BladeHitDecision.TooSlow })
        {
            Assert.True(BladeHitRule.IsQuiet(quiet), quiet.ToString());
        }
        foreach (var loud in new[] { BladeHitDecision.Disarm, BladeHitDecision.KeepsShield, BladeHitDecision.InLock,
            BladeHitDecision.ParryGrace, BladeHitDecision.NotStaggered, BladeHitDecision.ChanceFailed })
        {
            Assert.False(BladeHitRule.IsQuiet(loud), loud.ToString());
        }
    }

    [Fact]
    public void ADecidedHit_StartsTheCooldown_ButNotInsideTheGrace()
    {
        Assert.True(BladeHitRule.StartsCooldown(BladeHitDecision.Disarm));
        Assert.True(BladeHitRule.StartsCooldown(BladeHitDecision.NotStaggered));
        Assert.True(BladeHitRule.StartsCooldown(BladeHitDecision.ChanceFailed));
        Assert.False(BladeHitRule.StartsCooldown(BladeHitDecision.ParryGrace));
        Assert.False(BladeHitRule.StartsCooldown(BladeHitDecision.TooSlow));
    }

    [Fact]
    public void Settings_AsApproved()
    {
        Assert.True(BladeHitSettings.DefaultEnabled);
        Assert.Equal("Blade Hit Disarm", BladeHitSettings.EnabledName);
        Assert.Equal("Blade Hit Chance", BladeHitSettings.ChanceName);
        Assert.Equal("Blade Hit Min Speed", BladeHitSettings.MinSpeedName);
        Assert.Equal(100f, BladeHitSettings.Chance.Default);
        Assert.Equal(0f, BladeHitSettings.Chance.Min);
        Assert.Equal(5f, BladeHitSettings.Chance.Step);
        Assert.Equal(3f, BladeHitSettings.MinSpeed.Default);
        foreach (var s in BladeHitSettings.Sliders)
        {
            Assert.Contains(s.Values(), v => Math.Abs(v - s.Default) < 0.001f);
        }
    }
}

/// <summary>One shared threshold separates a hit from a bind: no gap, no double count.</summary>
public class BladeHitVersusTwistTests
{
    private static TwistContact T(float speed, float min = 3f, float rate = 900f) =>
        new TwistContact(true, true, true, false, false, false, false, rate, 400f, true, true, 0.1f, 0.5f,
            inParryGrace: false, impactSpeed: speed, bladeHitMinSpeed: min);

    private static BladeHitContact H(float speed, float min = 3f) =>
        new BladeHitContact(true, true, true, false, false, false, false, false, speed, min, true, true, 0.1f, 0.5f);

    [Theory]
    [InlineData(0.5f)]
    [InlineData(2.99f)]
    [InlineData(3f)]
    [InlineData(3.01f)]
    [InlineData(14f)]
    public void EachContactSpeed_IsOneOfTheTwo_NeverBoth_NeverNeither(float speed)
    {
        var hit = BladeHitRule.Decide(H(speed)) != BladeHitDecision.TooSlow;
        var twistJudges = TwistRule.Decide(T(speed)) != TwistDecision.FastContact;

        Assert.NotEqual(hit, twistJudges);
    }

    [Fact]
    public void ASlowContactWithARoll_Twists()
    {
        Assert.Equal(TwistDecision.Disarm, TwistRule.Decide(T(2f, rate: 900f)));
    }

    [Fact]
    public void ASlowContactWithoutARoll_IsKeptJudging_ForTheBind()
    {
        var d = TwistRule.Decide(T(2f, rate: 100f));

        Assert.Equal(TwistDecision.TooSlow, d);
        Assert.True(TwistRule.KeepsJudging(d, inParryGrace: false));
    }

    [Fact]
    public void AFastContactWithARoll_NeverTwists_AndIsNotKeptAsABind()
    {
        var d = TwistRule.Decide(T(8f, rate: 1100f));

        Assert.Equal(TwistDecision.FastContact, d);
        Assert.False(TwistRule.KeepsJudging(d, inParryGrace: false));
        Assert.True(TwistRule.IsQuiet(d));
        Assert.False(TwistRule.StartsCooldown(d));
    }

    [Fact]
    public void TheThreshold_FollowsTheSetting()
    {
        Assert.Equal(TwistDecision.FastContact, TwistRule.Decide(T(2f, min: 1.5f)));
        Assert.Equal(TwistDecision.Disarm, TwistRule.Decide(T(2f, min: 2.5f)));
    }

    [Fact]
    public void FastContactIsChecked_AfterTheLock_AndBeforeTheRoll()
    {
        var lockedFast = new TwistContact(true, true, true, false, false, true, false, 900f, 400f, true, true, 0.1f, 0.5f,
            impactSpeed: 8f, bladeHitMinSpeed: 3f);
        Assert.Equal(TwistDecision.InLock, TwistRule.Decide(lockedFast));
        Assert.Equal(TwistDecision.FastContact, TwistRule.Decide(T(8f, rate: 100f)));
    }
}
