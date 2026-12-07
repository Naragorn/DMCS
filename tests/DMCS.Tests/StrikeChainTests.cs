using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

/// <summary>
/// One strike per enemy (Nadi 2026-12-07: "adrenalin einmal pro schlag ja"): the game raises a hit for every contact,
/// and one swing touched an enemy several times 1 to 40 ms apart in the headset log of that day.
/// </summary>
public class StrikeChainTests
{
    [Fact]
    public void The_first_contact_on_an_enemy_starts_a_strike()
    {
        var chain = new StrikeChain();

        Assert.False(chain.Continues(1, 10f));
        Assert.True(chain.Starts(1, 10f));
    }

    [Theory]
    [InlineData(0.001f, false)]
    [InlineData(0.04f, false)]
    [InlineData(0.249f, false)]
    [InlineData(StrikeChain.Gap, true)]
    [InlineData(0.6f, true)]
    public void A_contact_under_the_gap_after_the_last_one_is_the_same_strike(float later, bool newStrike)
    {
        var chain = new StrikeChain();
        chain.Starts(1, 10f);

        Assert.Equal(newStrike, chain.Starts(1, 10f + later));
    }

    [Fact]
    public void A_blade_that_keeps_grinding_stays_one_strike()
    {
        var chain = new StrikeChain();
        chain.Starts(1, 0f);

        for (var t = 0.2f; t <= 2f; t += 0.2f)
        {
            Assert.False(chain.Starts(1, t));
        }
    }

    [Fact]
    public void The_charge_burst_of_the_headset_log_is_one_strike_and_the_next_swing_another()
    {
        // HumanMale93 at 12:31:40: knocked down at .127, .137, .160, .192 (each +15), then .572.
        var chain = new StrikeChain();

        Assert.True(chain.Starts(93, 40.127f));
        Assert.False(chain.Starts(93, 40.137f));
        Assert.False(chain.Starts(93, 40.160f));
        Assert.False(chain.Starts(93, 40.192f));
        Assert.True(chain.Starts(93, 40.572f));
    }

    [Fact]
    public void Enemies_have_their_own_strikes()
    {
        var chain = new StrikeChain();
        chain.Starts(1, 10f);

        Assert.True(chain.Starts(2, 10.01f));
        Assert.False(chain.Starts(1, 10.02f));
    }

    [Fact]
    public void Continues_only_asks_and_mark_moves_the_chain()
    {
        var chain = new StrikeChain();
        chain.Mark(1, 10f);

        Assert.True(chain.Continues(1, 10.2f));
        Assert.True(chain.Continues(1, 10.2f));
        Assert.False(chain.Continues(1, 10.3f));
        chain.Mark(1, 10.2f);
        Assert.True(chain.Continues(1, 10.3f));
    }

    [Fact]
    public void A_clock_that_went_back_starts_a_new_strike()
    {
        var chain = new StrikeChain();
        chain.Starts(1, 100f);

        Assert.True(chain.Starts(1, 2f));
    }

    [Fact]
    public void Forget_and_clear_drop_the_marks()
    {
        var chain = new StrikeChain();
        chain.Starts(1, 10f);
        chain.Starts(2, 10f);

        chain.Forget(1);
        Assert.True(chain.Starts(1, 10.01f));

        chain.Clear();
        Assert.Equal(0, chain.Count);
        Assert.True(chain.Starts(2, 10.02f));
    }

    [Fact]
    public void Many_enemies_drop_their_old_marks_and_keep_the_live_ones()
    {
        var chain = new StrikeChain();
        for (var id = 0; id < 40; id++)
        {
            chain.Starts(id, id);
        }

        // Only the last enemy's mark (39 s) is under the gap; the older ones decide nothing and were dropped.
        Assert.True(chain.Count < 40);
        Assert.False(chain.Starts(39, 39.1f));
        Assert.True(chain.Starts(0, 39.1f));
    }
}

public class HitGainTests
{
    [Fact]
    public void A_new_strike_on_a_living_enemy_counts()
    {
        Assert.Equal(HitGain.Counts, AdrenalineSources.JudgeHit(targetKilled: false, sameStrike: false));
    }

    [Fact]
    public void A_later_contact_of_the_same_strike_gives_nothing()
    {
        Assert.Equal(HitGain.SameStrike, AdrenalineSources.JudgeHit(targetKilled: false, sameStrike: true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_dead_enemy_gives_nothing(bool sameStrike)
    {
        Assert.Equal(HitGain.TargetDead, AdrenalineSources.JudgeHit(targetKilled: true, sameStrike: sameStrike));
    }
}
