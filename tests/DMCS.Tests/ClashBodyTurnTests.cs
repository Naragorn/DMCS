using System;
using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

public class ClashBodyTurnTests
{
    private static readonly Vec3 Up = new Vec3(0f, 1f, 0f);
    private static readonly Vec3 Pivot = Vec3.Zero;

    // Left shoulder, the handle in front and to the right (x right, z forward): 0.648 m apart before any turn.
    private static readonly Vec3 LeftShoulder = new Vec3(-0.2f, 0.4f, 0f);
    private static readonly Vec3 FrontRight = new Vec3(0.3f, 0.3f, 0.4f);

    /// <summary>Unity's Quaternion.AngleAxis(degrees, up) * v for up = +y (clockwise seen from above).</summary>
    private static Vec3 TurnAboutUp(Vec3 v, float degrees)
    {
        var r = degrees * Math.PI / 180.0;
        var c = (float)Math.Cos(r);
        var s = (float)Math.Sin(r);
        return new Vec3((v.X * c) + (v.Z * s), v.Y, (-v.X * s) + (v.Z * c));
    }

    [Fact]
    public void Turns_just_far_enough_to_bring_the_shoulder_within_reach()
    {
        var yaw = ClashBodyTurn.Needed(Pivot, Up, LeftShoulder, FrontRight, 0.6f, 50f);

        Assert.Equal(19.41f, yaw, 1);
        Assert.Equal(0.6f, (TurnAboutUp(LeftShoulder, yaw) - FrontRight).Length, 3);
    }

    [Fact]
    public void The_right_hand_turns_the_other_way()
    {
        var yaw = ClashBodyTurn.Needed(Pivot, Up, new Vec3(0.2f, 0.4f, 0f), new Vec3(-0.3f, 0.3f, 0.4f), 0.6f, 50f);

        Assert.Equal(-19.41f, yaw, 1);
    }

    [Fact]
    public void No_turn_when_the_handle_is_within_reach_already()
    {
        Assert.Equal(0f, ClashBodyTurn.Needed(Pivot, Up, LeftShoulder, FrontRight, 0.7f, 50f));
    }

    [Fact]
    public void Out_of_reach_whatever_the_turn_it_turns_as_close_as_it_may()
    {
        // Facing the handle fully would take 126.9°; the limit holds it at 50°.
        Assert.Equal(50f, ClashBodyTurn.Needed(Pivot, Up, LeftShoulder, FrontRight, 0.3f, 50f));
        Assert.Equal(126.87f, ClashBodyTurn.Needed(Pivot, Up, LeftShoulder, FrontRight, 0.3f, 180f), 1);
    }

    [Fact]
    public void A_handle_too_far_below_counts_as_out_of_reach()
    {
        var low = new Vec3(0.3f, -0.4f, 0.4f);

        Assert.Equal(50f, ClashBodyTurn.Needed(Pivot, Up, LeftShoulder, low, 0.6f, 50f));
    }

    [Fact]
    public void The_limit_caps_a_turn_that_would_reach()
    {
        Assert.Equal(10f, ClashBodyTurn.Needed(Pivot, Up, LeftShoulder, FrontRight, 0.6f, 10f));
    }

    [Fact]
    public void A_shoulder_or_handle_on_the_axis_needs_no_turn()
    {
        Assert.Equal(0f, ClashBodyTurn.Needed(Pivot, Up, new Vec3(0f, 0.4f, 0f), FrontRight, 0.1f, 50f));
        Assert.Equal(0f, ClashBodyTurn.Needed(Pivot, Up, LeftShoulder, new Vec3(0f, 2f, 0f), 0.1f, 50f));
    }

    [Fact]
    public void A_limit_of_zero_never_turns()
    {
        Assert.Equal(0f, ClashBodyTurn.Needed(Pivot, Up, LeftShoulder, FrontRight, 0.3f, 0f));
    }

    [Fact]
    public void Rotate_matches_unity_s_angle_axis()
    {
        var v = ClashBodyTurn.Rotate(new Vec3(1f, 0f, 0f), Up, 90f);

        Assert.Equal(0f, v.X, 4);
        Assert.Equal(-1f, v.Z, 4);
        Assert.Equal(TurnAboutUp(LeftShoulder, 33f).X, ClashBodyTurn.Rotate(LeftShoulder, Up, 33f).X, 4);
        Assert.Equal(TurnAboutUp(LeftShoulder, 33f).Z, ClashBodyTurn.Rotate(LeftShoulder, Up, 33f).Z, 4);
    }

    [Fact]
    public void Where_the_turn_falls_short_the_body_leans_towards_the_handle()
    {
        // Out of reach at the 50° limit (0.607 m against 0.47 m in the harness): the lean closes what is left.
        var far = new Vec3(0.45f, 0.2f, 0.45f);
        var goal = ClashBodyTurn.NeededTurnAndLean(Pivot, Up, LeftShoulder, far, 0.5f, 50f, 25f);

        Assert.Equal(50f, goal.Yaw, 3);
        Assert.True(goal.Lean > 0f && goal.Lean <= 25f);
        var turned = ClashBodyTurn.Rotate(ClashBodyTurn.Rotate(LeftShoulder, Up, goal.Yaw), goal.LeanAxis, goal.Lean);
        var before = (ClashBodyTurn.Rotate(LeftShoulder, Up, goal.Yaw) - far).Length;
        Assert.True((turned - far).Length < before - 0.05f);
    }

    [Fact]
    public void No_lean_when_the_turn_reaches()
    {
        var goal = ClashBodyTurn.NeededTurnAndLean(Pivot, Up, LeftShoulder, FrontRight, 0.6f, 50f, 25f);

        Assert.Equal(19.41f, goal.Yaw, 1);
        Assert.Equal(0f, goal.Lean, 2);
    }

    [Fact]
    public void The_body_never_leans_away_from_the_handle()
    {
        // The shoulder already out past the handle: leaning back (-26.9°) would be the way, and it is not taken.
        var goal = ClashBodyTurn.NeededTurnAndLean(Pivot, Up, new Vec3(0f, 0.4f, 0.3f), new Vec3(0f, 0.4f, 0.05f), 0.1f, 0f, 25f);

        Assert.Equal(0f, goal.Lean);
    }

    [Fact]
    public void A_lean_limit_of_zero_never_leans()
    {
        var far = new Vec3(0.45f, 0.2f, 0.45f);

        Assert.Equal(0f, ClashBodyTurn.NeededTurnAndLean(Pivot, Up, LeftShoulder, far, 0.5f, 50f, 0f).Lean);
    }

    [Fact]
    public void Follow_moves_no_faster_than_the_rate()
    {
        Assert.Equal(12f, ClashBodyTurn.Follow(0f, 40f, 1f, 120f, 0.1f, 45f), 3);
        Assert.Equal(-12f, ClashBodyTurn.Follow(0f, -40f, 1f, 120f, 0.1f, 45f), 3);
    }

    [Fact]
    public void Follow_stops_on_the_goal()
    {
        Assert.Equal(40f, ClashBodyTurn.Follow(39f, 40f, 1f, 120f, 0.1f, 45f), 3);
    }

    [Fact]
    public void The_grip_weight_scales_the_goal()
    {
        Assert.Equal(20f, ClashBodyTurn.Follow(0f, 40f, 0.5f, 120f, 1f, 45f), 3);
    }

    [Fact]
    public void While_the_grip_lets_go_the_turn_never_outlasts_it()
    {
        // Within limit × weight: at weight 0 the body is back where the animation has it.
        Assert.Equal(11.25f, ClashBodyTurn.Follow(40f, 40f, 0.25f, 120f, 0.01f, 45f), 3);
        Assert.Equal(0f, ClashBodyTurn.Follow(40f, 40f, 0f, 120f, 0.01f, 45f), 3);
    }

    [Fact]
    public void No_time_no_move()
    {
        Assert.Equal(5f, ClashBodyTurn.Follow(5f, 40f, 1f, 120f, 0f, 45f), 3);
    }

    [Fact]
    public void Follow_never_steps_more_than_rate_times_dt_while_the_weight_holds()
    {
        var shown = 0f;
        var needed = new[] { 40f, -40f, 45f, 0f, 30f, -45f, 45f };
        foreach (var n in needed)
        {
            var next = ClashBodyTurn.Follow(shown, n, 1f, 120f, 1f / 90f, 45f);
            Assert.True(Math.Abs(next - shown) <= (120f / 90f) + 1e-4f);
            shown = next;
        }
    }

    [Theory]
    [InlineData(0, new float[0])]
    [InlineData(1, new[] { 1f })]
    [InlineData(2, new[] { 0.5f, 0.5f })]
    [InlineData(3, new[] { 0.3f, 0.4f, 0.3f })]
    public void The_turn_is_spread_over_the_spine(int bones, float[] shares)
    {
        Assert.Equal(shares, ClashBodyTurn.Shares(bones));
    }

    [Fact]
    public void The_whole_turn_when_the_sword_hand_still_reaches()
    {
        Assert.Equal(1f, ClashBodyTurn.LargestShare(share => true));
    }

    [Fact]
    public void The_largest_share_of_the_turn_that_keeps_the_sword_hand_in_reach()
    {
        var share = ClashBodyTurn.LargestShare(s => s <= 0.4f);

        Assert.InRange(share, 0.375f, 0.4f);
    }

    [Fact]
    public void No_turn_when_any_turn_pulls_the_sword_hand_away()
    {
        Assert.Equal(0f, ClashBodyTurn.LargestShare(s => false));
    }

    [Fact]
    public void More_than_ten_degrees_in_one_frame_is_a_jolt()
    {
        Assert.False(ClashBodyTurn.IsJolt(10f));
        Assert.True(ClashBodyTurn.IsJolt(10.1f));
    }
}

public class ClashBodyTurnSettingsTests
{
    [Fact]
    public void Defaults()
    {
        var s = ClashBodyTurnSettings.Parse(null);

        Assert.Equal(ClashBodyTurnSettings.DefaultMaxDegrees, s.MaxDegrees);
        Assert.Equal(ClashBodyTurnSettings.DefaultDegreesPerSecond, s.DegreesPerSecond);
        Assert.Equal(ClashBodyTurnSettings.DefaultReachShare, s.ReachShare);
        Assert.Equal(ClashBodyTurnSettings.DefaultMaxLeanDegrees, s.MaxLeanDegrees);
    }

    [Fact]
    public void A_probe_sets_each_value()
    {
        var s = ClashBodyTurnSettings.Parse("max=30; rate=90, reach=0.9;lean=10");

        Assert.Equal(30f, s.MaxDegrees);
        Assert.Equal(90f, s.DegreesPerSecond);
        Assert.Equal(0.9f, s.ReachShare);
        Assert.Equal(10f, s.MaxLeanDegrees);
        Assert.Equal("max=30;lean=10;rate=90;reach=0.9", s.ToString());
    }

    [Fact]
    public void Out_of_range_is_clamped_and_garbage_left_out()
    {
        var s = ClashBodyTurnSettings.Parse("max=200;rate=1;reach=x;foo=3;reach;lean=60");

        Assert.Equal(45f, s.MaxLeanDegrees);
        Assert.Equal(90f, s.MaxDegrees);
        Assert.Equal(10f, s.DegreesPerSecond);
        Assert.Equal(ClashBodyTurnSettings.DefaultReachShare, s.ReachShare);
    }

    [Fact]
    public void Max_zero_is_the_arm_alone()
    {
        Assert.Equal(0f, ClashBodyTurnSettings.Parse("max=0").MaxDegrees);
    }
}
