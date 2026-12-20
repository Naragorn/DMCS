using System;
using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

/// <summary>
/// Clash of Might bind (Nadi 2026-12-02, reworked 2026-12-03 after the headset run): the player winds the enemy's blade
/// out with a big arc over it or with small circles of the tip, presses its blade against its forearm (it staggers),
/// or forces it open past the lever angle; the enemy winds too.
/// </summary>
public class ClashWindGeometryTests
{
    private static readonly Vec3 Axis = new Vec3(0f, 1f, 0f);
    private static readonly Vec3 Reference = new Vec3(1f, 0f, 0f);

    [Fact]
    public void The_azimuth_is_measured_around_the_enemy_blade()
    {
        Assert.Equal(0f, ClashWind.Azimuth(new Vec3(1f, 0f, 0f), Axis, Reference), 3);
        Assert.Equal(90f, ClashWind.Azimuth(new Vec3(0f, 0f, -1f), Axis, Reference), 3);
        Assert.Equal(180f, Math.Abs(ClashWind.Azimuth(new Vec3(-1f, 0f, 0f), Axis, Reference)), 3);
        Assert.Equal(-90f, ClashWind.Azimuth(new Vec3(0f, 0f, 1f), Axis, Reference), 3);
    }

    [Fact]
    public void The_part_along_the_enemy_blade_does_not_change_the_azimuth()
    {
        Assert.Equal(0f, ClashWind.Azimuth(new Vec3(1f, 5f, 0f), Axis, Reference), 3);
    }

    [Fact]
    public void A_blade_along_the_enemy_blade_has_no_azimuth()
    {
        Assert.Null(ClashWind.TryAzimuth(new Vec3(0f, 1f, 0f), Axis, Reference));
    }

    [Theory]
    [InlineData(170f, -170f, 20f)]
    [InlineData(-170f, 170f, -20f)]
    [InlineData(10f, 40f, 30f)]
    [InlineData(40f, 10f, -30f)]
    public void Each_step_is_the_short_way_round(float from, float to, float delta)
    {
        Assert.Equal(delta, ClashWind.Delta(from, to), 3);
    }

    [Theory]
    [InlineData(1f, 0f, 0f, 1f)]
    [InlineData(0f, 1f, 0f, 0f)]
    [InlineData(1f, 1f, 0f, 0.7071f)]
    [InlineData(0f, 0f, 0f, 0f)]
    public void The_square_share_is_the_sine_to_the_enemy_blade(float x, float y, float z, float share)
    {
        Assert.Equal(share, ClashWind.SquareShare(new Vec3(x, y, z), Axis), 3);
    }

    [Fact]
    public void Crossing_blades_touch()
    {
        var d = ClashWind.SegmentDistance(new Vec3(-1f, 0f, 0f), new Vec3(1f, 0f, 0f), new Vec3(0f, -1f, 0f), new Vec3(0f, 1f, 0f));
        Assert.Equal(0f, d, 4);
    }

    [Fact]
    public void Blades_side_by_side_are_their_gap_apart()
    {
        var d = ClashWind.SegmentDistance(new Vec3(0f, 0f, 0f), new Vec3(1f, 0f, 0f), new Vec3(0f, 0.1f, 0f), new Vec3(1f, 0.1f, 0f));
        Assert.Equal(0.1f, d, 4);
    }
}

/// <summary>The big arc over the enemy's blade (W1), with the near-parallel jump filtered.</summary>
public class ClashArcTests
{
    private static readonly Vec3 Axis = new Vec3(0f, 1f, 0f);
    private static readonly Vec3 Reference = new Vec3(1f, 0f, 0f);

    /// <summary>A blade direction square to the enemy blade (Y) at this azimuth (as ClashWind.Azimuth measures it).</summary>
    private static Vec3 At(float azimuth)
    {
        var r = azimuth * Math.PI / 180.0;
        return new Vec3((float)Math.Cos(r), 0f, (float)-Math.Sin(r));
    }

    [Fact]
    public void The_first_frame_only_sets_the_start()
    {
        var arc = new ClashArc();
        Assert.Equal(0f, arc.Step(At(40f), Axis, Reference));
        Assert.Equal(10f, arc.Step(At(50f), Axis, Reference), 2);
    }

    [Fact]
    public void An_arc_over_the_blade_sums_its_degrees()
    {
        var arc = new ClashArc();
        var sum = 0f;
        for (var a = 0f; a <= 150f; a += 3f)
        {
            sum += arc.Step(At(a), Axis, Reference);
        }
        Assert.Equal(150f, sum, 1);
    }

    [Fact]
    public void A_frame_step_over_sixty_degrees_is_no_winding()
    {
        var arc = new ClashArc();
        arc.Step(At(0f), Axis, Reference);
        Assert.Equal(0f, arc.Step(At(61f), Axis, Reference));
        Assert.Equal(5f, arc.Step(At(66f), Axis, Reference), 2);
    }

    [Fact]
    public void A_blade_near_parallel_to_the_enemy_blade_counts_nothing_and_restarts_the_measure()
    {
        var arc = new ClashArc();
        arc.Step(At(0f), Axis, Reference);
        // 10° off the enemy blade: share 0.17, below the 0.3 needed.
        var nearParallel = new Vec3((float)Math.Sin(10 * Math.PI / 180), (float)Math.Cos(10 * Math.PI / 180), 0f);
        Assert.Equal(0f, arc.Step(nearParallel, Axis, Reference));
        Assert.Equal(0f, arc.Step(At(170f), Axis, Reference));
        Assert.Equal(-10f, arc.Step(At(160f), Axis, Reference), 2);
    }

    [Fact]
    public void A_restart_forgets_the_last_direction()
    {
        var arc = new ClashArc();
        arc.Step(At(0f), Axis, Reference);
        arc.Restart();
        Assert.Equal(0f, arc.Step(At(30f), Axis, Reference));
    }

    /// <summary>
    /// Lock 5 of the headset run 2026-12-03 (Player.log, t=20.15 → 20.26 s): "you wound -4°" → "-208°" in 0.1 s while the
    /// blade passed behind the enemy's, 2000°/s for a 100x heavy blade. Rebuilt here: the blade swings through the enemy
    /// blade's line (in the plane that holds it) in 9 frames, from azimuth −4° out at 176°. The raw short-way sum (the
    /// old measure) jumps by 180° like the log; the meter counts nothing.
    /// </summary>
    [Fact]
    public void Lock_five_swing_through_the_enemy_blade_line_winds_nothing()
    {
        var start = At(-4f);
        var raw = 0f;
        float? last = null;
        var arc = new ClashArc();
        var sum = 0f;
        for (var i = 0; i <= 9; i++)
        {
            var t = i / 9.0 * Math.PI;
            var d = (start * (float)Math.Cos(t)) + (Axis * (float)Math.Sin(t));
            var az = ClashWind.TryAzimuth(d, Axis, Reference);
            if (az.HasValue)
            {
                if (last.HasValue)
                {
                    raw += ClashWind.Delta(last.Value, az.Value);
                }
                last = az;
            }
            sum += arc.Step(d, Axis, Reference);
        }
        Assert.True(Math.Abs(raw) >= 170f, "the unfiltered sum jumps like the log: " + raw);
        Assert.Equal(0f, sum, 1);
    }
}

/// <summary>Small circles of the tip around the player's own blade (W2).</summary>
public class ClashCircleTests
{
    private const float Frame = 1f / 90f;
    private static readonly Vec3 Forward = new Vec3(0f, 0f, 1f);

    /// <summary>A blade direction on a cone around forward with this half-angle, at this phase.</summary>
    private static Vec3 Cone(float halfAngle, double phase)
    {
        var h = halfAngle * Math.PI / 180.0;
        return new Vec3((float)(Math.Sin(h) * Math.Cos(phase)), (float)(Math.Sin(h) * Math.Sin(phase)), (float)Math.Cos(h));
    }

    private static float Run(ClashCircle c, Func<double, Vec3> direction, float seconds)
    {
        var sum = 0f;
        for (var t = 0.0; t < seconds; t += Frame)
        {
            sum += c.Step(direction(t), Frame);
        }
        return sum;
    }

    [Theory]
    [InlineData(10f, 1.0, 1)]
    [InlineData(10f, 2.0, 1)]
    [InlineData(5f, 0.6, 1)]
    [InlineData(10f, 1.0, -1)]
    public void Each_circle_of_the_tip_counts_close_to_a_full_turn(float halfAngle, double period, int way)
    {
        var c = new ClashCircle();
        var sum = Run(c, t => Cone(halfAngle, way * 2 * Math.PI * t / period), (float)(3 * period));
        Assert.True(Math.Abs(sum) >= 2.5f * 360f, "sum " + sum);
        Assert.True(Math.Abs(sum) <= 3.05f * 360f, "sum " + sum);
        Assert.Equal(way, Math.Sign(sum));
    }

    [Fact]
    public void Wiggling_the_tip_back_and_forth_counts_nothing()
    {
        var c = new ClashCircle();
        var sum = Run(c, t => new Vec3((float)(0.17 * Math.Sin(2 * Math.PI * t * 2)), 0f, 1f).Normalized(), 4f);
        Assert.True(Math.Abs(sum) < 30f, "sum " + sum);
    }

    [Fact]
    public void A_blade_held_still_counts_nothing()
    {
        var c = new ClashCircle();
        Assert.Equal(0f, Run(c, _ => Forward, 2f));
    }

    [Fact]
    public void A_big_arc_in_one_plane_is_no_circle()
    {
        var c = new ClashCircle();
        var sum = Run(c, t => new Vec3((float)Math.Sin(t * 100 * Math.PI / 180), 0f, (float)Math.Cos(t * 100 * Math.PI / 180)), 1.5f);
        Assert.True(Math.Abs(sum) < 30f, "sum " + sum);
    }

    [Fact]
    public void A_restart_forgets_the_mean()
    {
        var c = new ClashCircle();
        Run(c, t => Cone(10f, 2 * Math.PI * t), 0.5f);
        c.Restart();
        Assert.Equal(0f, c.Step(new Vec3(1f, 0f, 0f), Frame));
        Assert.Equal(0f, c.Step(new Vec3(1f, 0f, 0f), Frame));
    }
}

public class ClashForearmTests
{
    [Theory]
    [InlineData(77f, 25f, true, 25f, ClashForearm.Pressed)]
    [InlineData(77f, 26f, true, 25f, ClashForearm.None)]
    [InlineData(77f, 10f, false, 25f, ClashForearm.None)]
    [InlineData(30f, 10f, true, 25f, ClashForearm.None)]
    [InlineData(77f, 10f, true, 0f, ClashForearm.None)]
    [InlineData(77f, 167f, true, 25f, ClashForearm.Opened)]
    [InlineData(77f, 166f, true, 25f, ClashForearm.None)]
    [InlineData(77f, 170f, false, 25f, ClashForearm.None)]
    public void Pressed_against_the_forearm_or_opened_past_the_lever_while_the_blades_touch(float atLock, float now, bool touching, float pressAngle, ClashForearm result)
    {
        Assert.Equal(result, ClashForearmRule.Judge(atLock, now, touching, pressAngle, leverAngle: 90f));
    }

    [Fact]
    public void An_unknown_angle_judges_nothing()
    {
        Assert.Equal(ClashForearm.None, ClashForearmRule.Judge(77f, float.NaN, true, 25f, 90f));
        Assert.Equal(ClashForearm.None, ClashForearmRule.Judge(float.NaN, 10f, true, 25f, 90f));
    }

    [Theory]
    [InlineData(77f, 77f, 0f)]
    [InlineData(77f, 51f, 0.5f)]
    [InlineData(77f, 25f, 1f)]
    [InlineData(77f, 100f, 0f)]
    public void Press_progress_runs_from_the_lock_angle_to_the_press_angle(float atLock, float now, float progress)
    {
        Assert.Equal(progress, ClashForearmRule.PressProgress(atLock, now, 25f), 2);
    }

    [Fact]
    public void Press_progress_is_zero_when_it_cannot_be_judged()
    {
        Assert.Equal(0f, ClashForearmRule.PressProgress(20f, 10f, 25f));
        Assert.Equal(0f, ClashForearmRule.PressProgress(77f, 10f, 0f));
        Assert.Equal(0f, ClashForearmRule.PressProgress(77f, float.NaN, 25f));
    }

    [Theory]
    [InlineData(77f, 122f, 0.5f)]
    [InlineData(77f, 30f, 0f)]
    [InlineData(77f, float.NaN, 0f)]
    public void Open_progress_runs_from_the_lock_angle_to_the_lever_angle(float atLock, float now, float progress)
    {
        Assert.Equal(progress, ClashForearmRule.OpenProgress(atLock, now, 90f), 2);
    }
}

public class ClashBindTests
{
    private const float Frame = 1f / 90f;

    private static ClashBind Bind(float enemyRate = 60f) =>
        new ClashBind(new ClashBindTargets(arc: 150f, circle: 360f, lever: 90f, press: 25f, enemyRate: enemyRate, contactGrace: 0.3f), forearmAtLock: 77f);

    private static ClashBindFrame F(float arc = 0f, float circle = 0f, bool touching = true, bool near = true, float forearm = 77f) =>
        new ClashBindFrame(Frame, arc, circle, touching, near, forearm);

    private static ClashBindStep Run(ClashBind b, float seconds, Func<ClashBindFrame> frame)
    {
        var step = ClashBindStep.None;
        for (var t = 0f; t < seconds && step == ClashBindStep.None; t += Frame)
        {
            step = b.Tick(frame());
        }
        return step;
    }

    private static ClashBindStep Arc(ClashBind b, float degreesPerSecond, float seconds, bool touching = true) =>
        Run(b, seconds, () => F(arc: degreesPerSecond * Frame, touching: touching, near: touching));

    private static ClashBindStep Circle(ClashBind b, float degreesPerSecond, float seconds, bool near = true) =>
        Run(b, seconds, () => F(circle: degreesPerSecond * Frame, touching: false, near: near));

    [Fact]
    public void An_arc_of_150_degrees_winds_the_blade_out()
    {
        var b = Bind(enemyRate: 0f);
        Assert.Equal(ClashBindStep.WoundOut, Arc(b, 150f, 1.5f));
        Assert.True(b.SignedArc >= 150f);
        Assert.True(b.Over);
    }

    [Fact]
    public void The_arcs_the_player_reached_in_the_headset_win_now()
    {
        // Player.log 2026-12-03, lock 4 t=7.44 s: 160°; lock 5 t=14.19 s: 183°. Both fell short of the old 270°.
        foreach (var reached in new[] { 160f, 183f })
        {
            var b = Bind(enemyRate: 60f);
            Assert.Equal(ClashBindStep.WoundOut, Arc(b, reached / 2f, 2.1f));
        }
    }

    [Fact]
    public void Either_way_round_counts()
    {
        var b = Bind(enemyRate: 0f);
        Assert.Equal(ClashBindStep.WoundOut, Arc(b, -360f, 1f));
        Assert.True(b.SignedArc <= -150f);
    }

    [Fact]
    public void Wiggling_back_and_forth_winds_nothing()
    {
        var b = Bind(enemyRate: 0f);
        for (var i = 0; i < 20; i++)
        {
            Assert.Equal(ClashBindStep.None, Arc(b, 300f, 0.2f));
            Assert.Equal(ClashBindStep.None, Arc(b, -300f, 0.2f));
        }
        Assert.True(Math.Abs(b.SignedArc) < 10f);
    }

    [Fact]
    public void A_short_loss_of_contact_keeps_the_arc()
    {
        var b = Bind(enemyRate: 0f);
        Arc(b, 180f, 0.5f);
        var before = b.SignedArc;
        Arc(b, 0f, 0.2f, touching: false);
        Assert.Equal(before, b.SignedArc, 3);
    }

    [Fact]
    public void Losing_contact_for_longer_starts_the_arc_over()
    {
        var b = Bind(enemyRate: 0f);
        Arc(b, 180f, 0.5f);
        Arc(b, 0f, 0.5f, touching: false);
        Assert.Equal(0f, b.SignedArc);
    }

    [Fact]
    public void Turning_without_contact_is_no_arc()
    {
        var b = Bind(enemyRate: 0f);
        Arc(b, 360f, 0.2f, touching: false);
        Assert.Equal(0f, b.SignedArc);
    }

    [Fact]
    public void One_full_circle_of_the_tip_winds_the_blade_out()
    {
        var b = Bind(enemyRate: 0f);
        Assert.Equal(ClashBindStep.WoundOut, Circle(b, 360f, 1.05f));
        Assert.True(b.SignedCircle >= 360f);
    }

    [Fact]
    public void Circles_count_while_the_blades_stay_near_his_blade_need_not_follow()
    {
        var b = Bind(enemyRate: 0f);
        Circle(b, 360f, 0.5f);
        Assert.Equal(180f, b.SignedCircle, 0);
        Assert.False(b.Over);
    }

    [Fact]
    public void Circles_away_from_his_blade_do_not_count_and_start_over_after_the_grace()
    {
        var b = Bind(enemyRate: 0f);
        Circle(b, 360f, 0.5f);
        Circle(b, 360f, 0.2f, near: false);
        Assert.Equal(180f, b.SignedCircle, 0);
        Circle(b, 360f, 0.2f, near: false);
        Assert.Equal(0f, b.SignedCircle);
    }

    [Fact]
    public void Arc_and_circle_do_not_add_up_the_one_nearer_its_target_counts()
    {
        var b = Bind(enemyRate: 0f);
        Assert.Equal(ClashBindStep.None, Run(b, 1f, () => F(arc: 90f * Frame, circle: 200f * Frame)));
        Assert.Equal(0.6f, b.Progress, 1);
        Assert.False(b.Over);
    }

    [Fact]
    public void Doing_nothing_loses_after_four_and_a_half_seconds()
    {
        var b = Bind(enemyRate: 60f);
        Assert.Equal(ClashBindStep.None, Run(b, 4.4f, () => F()));
        Assert.Equal(ClashBindStep.EnemyWound, Run(b, 0.2f, () => F()));
        Assert.True(b.EnemyWind >= ClashBindSettings.EnemyWindTarget);
    }

    [Fact]
    public void The_enemy_target_does_not_follow_the_arc_target()
    {
        var b = new ClashBind(new ClashBindTargets(arc: 90f, circle: 360f, lever: 90f, press: 25f, enemyRate: 60f, contactGrace: 0.3f), 77f);
        Assert.Equal(ClashBindStep.None, Run(b, 4.4f, () => F()));
    }

    [Fact]
    public void Winding_as_fast_as_the_enemy_holds_him_back()
    {
        var b = Bind(enemyRate: 60f);
        Arc(b, 60f, 2f);
        Assert.True(b.EnemyWind < 1f);
        var c = Bind(enemyRate: 60f);
        Circle(c, 60f, 2f);
        Assert.True(c.EnemyWind < 1f);
    }

    [Fact]
    public void The_enemy_never_winds_at_rate_zero()
    {
        var b = Bind(enemyRate: 0f);
        Assert.Equal(ClashBindStep.None, Run(b, 30f, () => F()));
    }

    [Fact]
    public void Pressing_his_blade_against_his_forearm_while_touching_wins()
    {
        var b = Bind();
        Assert.Equal(ClashBindStep.None, b.Tick(F(forearm: 26f)));
        Assert.Equal(ClashBindStep.Pressed, b.Tick(F(forearm: 25f)));
    }

    /// <summary>Headset lock 2 (2026-12-03): "its arm at 36°" within 0.4 s with the blades 0.23 m apart. Without contact nothing counts.</summary>
    [Fact]
    public void His_blade_settling_against_his_arm_without_contact_wins_nothing()
    {
        var b = Bind(enemyRate: 0f);
        Assert.Equal(ClashBindStep.None, b.Tick(F(touching: false, near: false, forearm: 10f)));
        Assert.Equal(ClashBindStep.None, b.Tick(F(touching: false, near: false, forearm: 170f)));
    }

    [Fact]
    public void Forcing_his_blade_open_past_the_lever_angle_wins()
    {
        var b = Bind();
        Assert.Equal(ClashBindStep.None, b.Tick(F(forearm: 166f)));
        Assert.Equal(ClashBindStep.Levered, b.Tick(F(forearm: 167f)));
    }

    [Fact]
    public void The_player_wins_a_tie_in_the_same_frame()
    {
        var b = new ClashBind(new ClashBindTargets(150f, 360f, 90f, 25f, enemyRate: 270f / Frame, contactGrace: 0.3f), 77f);
        Assert.Equal(ClashBindStep.WoundOut, b.Tick(F(arc: 160f)));
    }

    [Fact]
    public void Once_decided_nothing_more_happens()
    {
        var b = Bind(enemyRate: 0f);
        Arc(b, 360f, 1f);
        Assert.Equal(ClashBindStep.None, b.Tick(F(arc: 360f, forearm: 10f)));
    }

    [Fact]
    public void A_negative_step_is_ignored()
    {
        var b = Bind();
        Assert.Equal(ClashBindStep.None, b.Tick(new ClashBindFrame(-1f, 500f, 500f, true, true, 10f)));
        Assert.Equal(0f, b.SignedArc);
    }

    [Fact]
    public void The_advantage_shows_who_is_closer_to_winning()
    {
        var b = Bind(enemyRate: 0f);
        Assert.Equal(0f, b.Advantage);
        Arc(b, 75f, 1f);
        Assert.Equal(0.5f, b.Advantage, 1);

        var e = Bind(enemyRate: 135f);
        Run(e, 1f, () => F());
        Assert.Equal(-0.5f, e.Advantage, 1);

        var p = Bind(enemyRate: 0f);
        p.Tick(F(forearm: 51f));
        Assert.Equal(0.5f, p.Advantage, 1);

        var o = Bind(enemyRate: 0f);
        o.Tick(F(forearm: 122f));
        Assert.Equal(0.5f, o.Advantage, 1);
    }

    [Fact]
    public void Defaults()
    {
        Assert.Equal(150f, ClashBindSettings.WindArc.Default);
        Assert.Equal(360f, ClashBindSettings.CircleAngle.Default);
        Assert.Equal(0.2f, ClashBindSettings.PushThrough.Default);
        Assert.Equal(2f, ClashBindSettings.MinDuration.Default);
        Assert.Equal(90f, ClashBindSettings.LeverAngle.Default);
        Assert.Equal(60f, ClashBindSettings.EnemyWindSpeed.Default);
        Assert.Equal(270f, ClashBindSettings.EnemyWindTarget);
        Assert.Equal(100f, ClashSettings.WeaponWeight.Default);
        Assert.Equal(200f, ClashSettings.WeaponWeight.Max);
    }
}

/// <summary>
/// Clash Min Duration (Nadi 2026-12-07: "viel zu kurz und zu schnell gewonnen ... die letzten 2-3 waren ok aber ei auch zu
/// kurz"): no player win before the lock has lasted its minimum; the enemy's may come any time.
/// </summary>
public class ClashBindMinDurationTests
{
    private const float Frame = 1f / 90f;

    private static ClashBind Bind(float minSeconds, float enemyRate = 60f) =>
        new ClashBind(new ClashBindTargets(arc: 150f, circle: 360f, lever: 90f, press: 0f, enemyRate: enemyRate, contactGrace: 0.3f, minSeconds: minSeconds), forearmAtLock: 77f);

    [Fact]
    public void A_sweep_done_early_is_decided_when_the_minimum_is_over()
    {
        var b = Bind(minSeconds: 4f);
        var step = ClashBindStep.None;
        var t = 0f;
        for (; t < 1.5f; t += Frame)
        {
            step = b.Tick(new ClashBindFrame(Frame, 160f * Frame, 0f, true, true, 77f));
            Assert.Equal(ClashBindStep.None, step);
        }
        for (; step == ClashBindStep.None && t < 6f; t += Frame)
        {
            step = b.Tick(new ClashBindFrame(Frame, 0f, 0f, true, true, 77f));
        }

        Assert.Equal(ClashBindStep.WoundOut, step);
        Assert.InRange(b.Elapsed, 4f - Frame, 4f + Frame);
    }

    [Fact]
    public void The_enemy_can_still_win_before_the_minimum()
    {
        var b = Bind(minSeconds: 8f);
        var step = ClashBindStep.None;
        for (var t = 0f; step == ClashBindStep.None && t < 6f; t += Frame)
        {
            step = b.Tick(new ClashBindFrame(Frame, 0f, 0f, true, true, 77f));
        }

        Assert.Equal(ClashBindStep.EnemyWound, step);
        Assert.InRange(b.Elapsed, 4.5f - Frame, 4.5f + Frame);
    }

    [Fact]
    public void Overpowering_him_holds_his_winding()
    {
        var b = Bind(minSeconds: 4f);
        for (var t = 0f; t < 3f; t += Frame)
        {
            b.Tick(new ClashBindFrame(Frame, 0f, 0f, true, true, 77f, overpowering: true));
        }

        Assert.Equal(0f, b.EnemyWind, 3);
        Assert.False(b.Over);
    }

    [Fact]
    public void Without_a_minimum_it_is_decidable_at_once()
    {
        var b = Bind(minSeconds: 0f);

        Assert.True(b.Decidable);
        Assert.Equal(ClashBindStep.WoundOut, b.Tick(new ClashBindFrame(Frame, 151f, 0f, true, true, 77f)));
    }
}

public class ClashClockTests
{
    [Fact]
    public void Paused_time_neither_winds_the_enemy_blade_nor_expires_the_hold()
    {
        var clock = new ClashClock();
        clock.Start(5f);
        var bind = new ClashBind(new ClashBindTargets(150f, 360f, 90f, 0f, 60f, .3f, 1f), 77f);
        foreach (var (now, paused) in new[] { (5.1f, false), (5.2f, true), (15f, true), (16f, false), (16.1f, false) })
        {
            if (clock.Advance(now, paused, out var dt))
            {
                Assert.False(paused);
                Assert.Equal(ClashBindStep.None, bind.Tick(new ClashBindFrame(dt, 0f, 0f, true, true, 77f)));
            }
        }
        Assert.Equal(.2f, clock.Elapsed, 4);
        Assert.True(ClashHold.StillHolding(clock.Elapsed, true, .3f));
        Assert.Equal(12f, bind.EnemyWind, 3);
        Assert.False(bind.Decidable);
        clock.Start(20f);
        Assert.Equal(0f, clock.Elapsed);
    }
}
