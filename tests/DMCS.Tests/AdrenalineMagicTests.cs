using System.Linq;
using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

/// <summary>
/// Adrenaline magic (user 2026-11-20): while the adrenaline window is open, the next player spell that hits an enemy is
/// the critical, with a big version per element instead of the melee fatality.
/// </summary>
public class AdrenalineMagicTests
{
    private static MagicCast Cast(
        bool adrenalineOn = true, bool magicOn = true, bool ready = true, bool bySpell = true,
        MagicElement element = MagicElement.Fire, bool elementOn = true, bool targetIsPlayer = false, bool targetDead = false) =>
        new MagicCast(adrenalineOn, magicOn, ready, bySpell, element, elementOn, targetIsPlayer, targetDead);

    [Theory]
    [InlineData("Fire", MagicElement.Fire)]
    [InlineData("Lightning", MagicElement.Lightning)]
    [InlineData("Gravity", MagicElement.Gravity)]
    [InlineData("Telekinesis", MagicElement.None)]
    [InlineData("SlowTime", MagicElement.None)]
    [InlineData("fire", MagicElement.None)]
    [InlineData("", MagicElement.None)]
    [InlineData(null, MagicElement.None)]
    public void ElementOf_TheGamesSpellIds(string id, MagicElement expected)
    {
        Assert.Equal(expected, MagicRule.ElementOf(id));
    }

    [Fact]
    public void Magic_WhenEverythingFits()
    {
        Assert.Equal(MagicDecision.Magic, MagicRule.Decide(Cast()));
    }

    [Fact]
    public void NotASpell_ComesFirst()
    {
        Assert.Equal(MagicDecision.NotASpell, MagicRule.Decide(Cast(bySpell: false, adrenalineOn: false, ready: false)));
    }

    [Fact]
    public void AdrenalineOff_BeforeTheMagicToggle()
    {
        Assert.Equal(MagicDecision.AdrenalineOff, MagicRule.Decide(Cast(adrenalineOn: false, magicOn: false)));
    }

    [Fact]
    public void MagicOff()
    {
        Assert.Equal(MagicDecision.MagicOff, MagicRule.Decide(Cast(magicOn: false, element: MagicElement.None)));
    }

    [Fact]
    public void UnknownElement_BeforeItsToggle()
    {
        Assert.Equal(MagicDecision.UnknownElement, MagicRule.Decide(Cast(element: MagicElement.None, elementOn: false)));
    }

    [Fact]
    public void ElementOff()
    {
        Assert.Equal(MagicDecision.ElementOff, MagicRule.Decide(Cast(elementOn: false, ready: false)));
    }

    [Fact]
    public void TargetIsPlayer()
    {
        Assert.Equal(MagicDecision.TargetIsPlayer, MagicRule.Decide(Cast(targetIsPlayer: true, ready: false)));
    }

    [Fact]
    public void TargetDead()
    {
        Assert.Equal(MagicDecision.TargetDead, MagicRule.Decide(Cast(targetDead: true, ready: false)));
    }

    [Fact]
    public void NotReady_IsTheLastRefusal()
    {
        Assert.Equal(MagicDecision.NotReady, MagicRule.Decide(Cast(ready: false)));
    }

    [Theory]
    [InlineData(MagicDecision.Magic, true)]
    [InlineData(MagicDecision.NotReady, false)]
    [InlineData(MagicDecision.ElementOff, false)]
    [InlineData(MagicDecision.NotASpell, false)]
    public void IsMagic(MagicDecision decision, bool expected)
    {
        Assert.Equal(expected, MagicRule.IsMagic(decision));
    }

    [Fact]
    public void Around_LivingEnemiesInReach_NearestFirst()
    {
        var others = new[]
        {
            new MagicTarget(1, 4.0f, alive: true, isPlayer: false),
            new MagicTarget(2, 1.5f, alive: true, isPlayer: false),
            new MagicTarget(3, 2.0f, alive: false, isPlayer: false),
            new MagicTarget(4, 0.5f, alive: true, isPlayer: true),
            new MagicTarget(5, 5.01f, alive: true, isPlayer: false),
            new MagicTarget(6, 5.0f, alive: true, isPlayer: false),
        };

        Assert.Equal(new[] { 2, 1, 6 }, MagicRule.Around(others, 5f));
    }

    [Fact]
    public void Around_RadiusZero_Nobody()
    {
        Assert.Empty(MagicRule.Around(new[] { new MagicTarget(1, 0f, true, false) }, 0f));
        Assert.Empty(MagicRule.Around(null, 5f));
    }

    // Telekinesis (2026-11-23): while the window is open the player's telekinesis may grab and throw enemies.

    [Theory]
    [InlineData(true, true, true, true, true)]
    [InlineData(false, true, true, true, false)]
    [InlineData(true, false, true, true, false)]
    [InlineData(true, true, false, true, false)]
    [InlineData(true, true, true, false, false)]
    public void TelekinesisGrab_OnlyWhileTheWindowIsOpen_AndEverythingOn(bool adrenalineOn, bool magicOn, bool tkOn, bool ready, bool expected)
    {
        Assert.Equal(expected, MagicRule.TelekinesisGrab(adrenalineOn, magicOn, tkOn, ready));
    }

    [Fact]
    public void Telekinesis_IsAnElement_ButNoSpellHitIsOne()
    {
        Assert.Equal(MagicDecision.Magic, MagicRule.Decide(Cast(element: MagicElement.Telekinesis)));
        Assert.Equal(MagicElement.None, MagicRule.ElementOf("Telekinesis"));
    }

    [Fact]
    public void Settings_Telekinesis()
    {
        Assert.True(AdrenalineMagicSettings.DefaultTelekinesis);
        Assert.Equal(3f, AdrenalineMagicSettings.TelekinesisThrow.Default);
        Assert.Equal(3f, AdrenalineMagicSettings.TelekinesisImpactTime.Default);
    }

    [Fact]
    public void Settings_Defaults_AreAllOn_WithTheirSliders()
    {
        Assert.True(AdrenalineMagicSettings.DefaultEnabled);
        Assert.True(AdrenalineMagicSettings.DefaultFire);
        Assert.True(AdrenalineMagicSettings.DefaultLightning);
        Assert.True(AdrenalineMagicSettings.DefaultGravity);
        Assert.Equal(3f, AdrenalineMagicSettings.FireRadius.Default);
        Assert.Equal(50f, AdrenalineMagicSettings.FireSpreadHeat.Default);
        Assert.Equal(5f, AdrenalineMagicSettings.LightningRadius.Default);
        Assert.Equal(4f, AdrenalineMagicSettings.LightningShock.Default);
        Assert.Equal(4f, AdrenalineMagicSettings.GravityRadius.Default);
        Assert.Equal(12f, AdrenalineMagicSettings.GravityForce.Default);
        Assert.All(AdrenalineMagicSettings.Sliders, s => Assert.InRange(s.Default, s.Min, s.Max));
        Assert.Equal(8, AdrenalineMagicSettings.Sliders.Count());
    }
}

/// <summary>
/// The thrown enemy's impact window runs in game time (harness 2026-12-02, Windows, game 1.4.0): the critical's Hyperfocus
/// slows the world to 0.1x for 3 s, so a window in real time closed while the enemy was still in the air.
/// </summary>
public class TelekinesisImpactWindowTests
{
    [Theory]
    [InlineData(10f, 12.9f, 3f, true)]
    [InlineData(10f, 13f, 3f, true)]
    [InlineData(10f, 13.1f, 3f, false)]
    [InlineData(10f, 9f, 3f, false)]
    public void An_impact_counts_within_the_window_of_game_time_after_the_throw(float thrownAt, float now, float window, bool counts)
    {
        Assert.Equal(counts, MagicRule.ImpactCounts(thrownAt, now, window));
    }

    [Fact]
    public void Slow_motion_stretches_the_window_in_real_time()
    {
        // 2.5 real seconds of Hyperfocus at 0.1x are 0.25 s of game time: well inside a 3 s window.
        var gameTimeAfter = 10f + (2.5f * 0.1f);
        Assert.True(MagicRule.ImpactCounts(10f, gameTimeAfter, 3f));
    }
}
