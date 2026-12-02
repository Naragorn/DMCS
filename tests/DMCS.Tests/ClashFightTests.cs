using System;
using System.Linq;
using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

public class ClashModeTests
{
    [Fact]
    public void Default_IsSimple_AndTheListIsOffSimpleOn()
    {
        // Nadi 2026-12-01, after the headset run: "standard wird ..."
        Assert.Equal(ClashModes.On, ClashModes.Default);
        Assert.Equal(new[] { "Off", "Simple", "On" }, ClashModes.All);
    }

    [Theory]
    [InlineData("Off", false, false)]
    [InlineData("Simple", true, false)]
    [InlineData("On", true, true)]
    // An unknown value is the default, On since 2026-12-01.
    [InlineData("whatever", true, true)]
    [InlineData(null, true, true)]
    public void Mode_DecidesActiveAndLock(string mode, bool active, bool locks)
    {
        Assert.Equal(active, ClashModes.IsActive(mode));
        Assert.Equal(locks, ClashModes.Locks(mode));
    }

    [Theory]
    [InlineData("Disarm + Hit", true, true)]
    [InlineData("Disarm", true, false)]
    [InlineData("Hit", false, true)]
    [InlineData("None", false, false)]
    public void LoseOutcome_SaysWhatHappens(string outcome, bool disarms, bool hits)
    {
        Assert.Equal(disarms, ClashLoseOutcomes.Disarms(outcome));
        Assert.Equal(hits, ClashLoseOutcomes.Hits(outcome));
    }

    [Fact]
    public void Settings_DefaultsAsDecided()
    {
        Assert.Equal(50f, ClashFightSettings.Difficulty.Default);
        Assert.Equal(0f, ClashFightSettings.Difficulty.Min);
        Assert.Equal(200f, ClashFightSettings.Difficulty.Max);
        Assert.Equal(50f, ClashFightSettings.FemaleStrength.Default);
        Assert.Equal(25f, ClashFightSettings.WinKneelChance.Default);
        Assert.Equal(20f, ClashFightSettings.LoseDamage.Default);
        Assert.Equal(ClashLoseOutcomes.DisarmAndHit, ClashFightSettings.DefaultLoseOutcome);
        // Nadi 2026-12-01, after the headset run: "standard wird ..."
        Assert.True(ClashFightSettings.DefaultWinDisarms);
        Assert.True(ClashFightSettings.DefaultScalesWithHeight);
        Assert.True(ClashFightSettings.DefaultScalesWithGender);
        Assert.True(ClashFightSettings.DefaultDuelStar);
        Assert.True(ClashFightSettings.DefaultOutcomeCues);
    }

    [Fact]
    public void EverySlider_DefaultLiesOnItsSteps()
    {
        foreach (var s in ClashFightSettings.Sliders)
        {
            Assert.Contains(s.Values(), v => Math.Abs(v - s.Default) < 0.0001f);
        }
    }
}

public class ClashStrengthTests
{
    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(50f, 1f)]
    [InlineData(100f, 2f)]
    [InlineData(200f, 4f)]
    public void Difficulty_IsLinear_50IsOne(float difficulty, float factor)
    {
        Assert.Equal(factor, ClashStrength.Factor(difficulty, false, 2f, 1.8f, false, true, 50f), 4);
    }

    [Fact]
    public void Height_TallerStronger_SmallerWeaker_OnlyWhenOn()
    {
        Assert.Equal(1.1f, ClashStrength.Factor(50f, true, 1.98f, 1.8f, false, false, 50f), 3);
        Assert.Equal(0.9f, ClashStrength.Factor(50f, true, 1.62f, 1.8f, false, false, 50f), 3);
        Assert.Equal(1f, ClashStrength.Factor(50f, false, 1.98f, 1.8f, false, false, 50f), 3);
        Assert.Equal(1f, ClashStrength.Factor(50f, true, 0f, 1.8f, false, false, 50f), 3);
    }

    [Fact]
    public void Gender_FemaleWeakerByTheReduction_OnlyWhenOn()
    {
        Assert.Equal(0.5f, ClashStrength.Factor(50f, false, 1.7f, 1.8f, true, true, 50f), 3);
        Assert.Equal(1f, ClashStrength.Factor(50f, false, 1.7f, 1.8f, true, false, 50f), 3);
        Assert.Equal(1f, ClashStrength.Factor(50f, false, 1.7f, 1.8f, false, true, 50f), 3);
        Assert.Equal(0.45f, ClashStrength.Factor(100f, true, 1.62f, 1.8f, true, true, 75f), 3);
    }
}

public class ClashDuelSignalTests
{
    [Fact]
    public void Even_IsTheWarmWhiteOfTheFlash_AtItsSize()
    {
        var (r, g, b) = ClashDuelSignal.Tint(0f);

        Assert.Equal(1f, r, 3);
        Assert.Equal(0.92f, g, 3);
        Assert.Equal(0.7f, b, 3);
        Assert.Equal(1f, ClashDuelSignal.Size(0f), 3);
    }

    [Fact]
    public void Ahead_TurnsGreen_AndGrows()
    {
        var (r, g, b) = ClashDuelSignal.Tint(1f);

        Assert.True(g > r && g > b);
        Assert.True(ClashDuelSignal.Size(1f) > ClashDuelSignal.Size(0.5f));
        Assert.True(ClashDuelSignal.Size(0.5f) > 1f);
    }

    [Fact]
    public void Behind_TurnsRed_AndShrinks()
    {
        var (r, g, b) = ClashDuelSignal.Tint(-1f);

        Assert.True(r > g && r > b);
        Assert.True(ClashDuelSignal.Size(-1f) < 1f);
    }

    [Fact]
    public void OutOfRange_IsClamped()
    {
        Assert.Equal(ClashDuelSignal.Tint(1f), ClashDuelSignal.Tint(3f));
        Assert.Equal(ClashDuelSignal.Size(-1f), ClashDuelSignal.Size(-7f));
    }

    [Fact]
    public void AheadPushingSideways_TurnsGold_BehindStaysRed()
    {
        var (r, g, b) = ClashDuelSignal.Tint(1f, sideways: true);

        Assert.True(r > b && g > b, "gold");
        Assert.NotEqual(ClashDuelSignal.Tint(1f), ClashDuelSignal.Tint(1f, sideways: true));
        Assert.Equal(ClashDuelSignal.Tint(-1f), ClashDuelSignal.Tint(-1f, sideways: true));
        Assert.Equal(ClashDuelSignal.Tint(0f), ClashDuelSignal.Tint(0f, sideways: true));
    }

    [Fact]
    public void WinHaptics_AreAFewStrongQuickBeats()
    {
        var ticks = ClashDuelSignal.Haptics(won: true);

        Assert.InRange(ticks.Count, 2, 4);
        Assert.All(ticks, t => Assert.Equal(1f, t.Strength));
        Assert.True(ticks.Last().Time <= 0.3f);
    }

    [Fact]
    public void LoseHaptics_AreALongerWeakerRumble()
    {
        var lose = ClashDuelSignal.Haptics(won: false);
        var win = ClashDuelSignal.Haptics(won: true);

        Assert.True(lose.Count > win.Count);
        Assert.True(lose.Last().Time > win.Last().Time);
        Assert.All(lose, t => Assert.True(t.Strength < 1f));
        Assert.Equal(lose.OrderBy(t => t.Time).Select(t => t.Time), lose.Select(t => t.Time));
    }
}
