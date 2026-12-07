using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

public class ClashGripIkTests
{
    [Fact]
    public void Nothing_set_keeps_the_solver_s_own()
    {
        var t = ClashGripIk.Parse(null);

        Assert.False(t.Any);
        Assert.Equal("the solver's own", t.ToString());
    }

    [Fact]
    public void Every_key_is_read()
    {
        var t = ClashGripIk.Parse("pull=0.3; twist=0; stiff=1; vertical=-0.5");

        Assert.Equal(0.3f, t.OffPull);
        Assert.Equal(0f, t.SpineTwist);
        Assert.Equal(1f, t.SpineStiffness);
        Assert.Equal(-0.5f, t.PullBodyVertical);
        Assert.Equal("pull=0.3;twist=0;stiff=1;vertical=-0.5", t.ToString());
    }

    [Fact]
    public void Without_a_probe_the_grip_keeps_the_solver_as_the_game_sets_it()
    {
        // The two-handed grip is off by default since 2026-12-07; switched on, it is the full-body grip of 2026-12-04.
        Assert.False(ClashGripIk.Choose(null).Any);
        Assert.False(ClashGripIk.Choose("").Any);
        Assert.False(ClashGripIk.Choose("nonsense").Any);
    }

    [Fact]
    public void A_probe_replaces_the_default()
    {
        var probe = ClashGripIk.Choose("stiff=1");

        Assert.False(probe.LimbOnly);
        Assert.Equal(1f, probe.SpineStiffness);
    }

    [Fact]
    public void Bend_goal_and_limb_only_are_read()
    {
        var t = ClashGripIk.Parse("bend=1;limb=1");

        Assert.Equal(1f, t.Bend);
        Assert.True(t.LimbOnly);
        Assert.True(t.Any);
        Assert.Equal("bend=1;limb=1", t.ToString());
        Assert.False(ClashGripIk.Parse("limb=0").LimbOnly);
    }

    [Fact]
    public void Out_of_range_values_are_clamped_and_garbage_is_left_out()
    {
        var t = ClashGripIk.Parse("pull=2,twist=x,foo=1,stiff,vertical=-3");

        Assert.Equal(1f, t.OffPull);
        Assert.Null(t.SpineTwist);
        Assert.Null(t.SpineStiffness);
        Assert.Equal(-1f, t.PullBodyVertical);
    }
}
