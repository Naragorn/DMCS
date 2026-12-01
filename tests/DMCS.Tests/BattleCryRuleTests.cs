using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

/// <summary>
/// Headset run 2026-12-01 (Nadi: "der player schrei bei full adrenaline kommt immernoch nicht"): 18 of the 20 battle cries
/// in Player.log were played while their clip was still loading ("load Loading"): the player's voice clips are not
/// loaded until first used. Now they load when the meter fills, and a cry plays a loaded clip or waits for one.
/// </summary>
public class BattleCryRuleTests
{
    [Fact]
    public void The_picked_clip_plays_when_it_is_loaded()
    {
        Assert.Equal(2, BattleCryRule.Pick(new[] { true, false, true }, 2));
    }

    [Fact]
    public void A_clip_still_loading_gives_way_to_a_loaded_one()
    {
        Assert.Equal(0, BattleCryRule.Pick(new[] { true, false, true }, 1));
        Assert.Equal(2, BattleCryRule.Pick(new[] { false, false, true }, 0));
    }

    [Fact]
    public void Without_a_loaded_clip_the_cry_waits()
    {
        Assert.Equal(-1, BattleCryRule.Pick(new[] { false, false }, 0));
        Assert.Equal(-1, BattleCryRule.Pick(new bool[0], 0));
        Assert.Equal(-1, BattleCryRule.Pick(null, 0));
    }

    [Theory]
    [InlineData(10f, 10f, true)]
    [InlineData(10f, 10.49f, true)]
    [InlineData(10f, 10.51f, false)]
    public void It_waits_half_a_second_at_most(float since, float now, bool waits)
    {
        Assert.Equal(waits, BattleCryRule.StillWaits(since, now));
    }
}
