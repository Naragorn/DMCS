using System.Linq;
using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

/// <summary>
/// The frame watch (rule "State changes without glitches", Nadi 2026-11-28): what DMCS shows or plays is read every frame
/// before it is drawn; anything that pops in, snaps off or shows before it is ready is reported.
/// </summary>
public class FadeWatchTests
{
    private const float Frame = 1f / 90f;

    [Fact]
    public void Fading_in_over_its_fade_in_time_is_fine()
    {
        var w = new FadeWatch(riseSeconds: 0.25f, fallSeconds: 0.6f);
        for (var level = Frame / 0.25f; level <= 1f; level += Frame / 0.25f)
        {
            Assert.Equal(GlitchKind.None, w.Step(level, Frame));
        }
    }

    [Fact]
    public void Appearing_at_full_strength_in_one_frame_is_a_pop_in()
    {
        var w = new FadeWatch(0.25f, 0.6f);

        Assert.Equal(GlitchKind.PopIn, w.Step(0.6f, Frame));
    }

    [Fact]
    public void Appearing_faint_is_fine_even_without_a_fade()
    {
        var w = new FadeWatch(0.25f, 0.6f);

        Assert.Equal(GlitchKind.None, w.Step(0.03f, Frame));
    }

    [Fact]
    public void Vanishing_from_full_strength_in_one_frame_is_a_snap_off()
    {
        var w = new FadeWatch(0.25f, 0.6f);
        w.Step(0.02f, Frame);
        for (var i = 0; i < 40; i++)
        {
            w.Step(0.02f + (i * 0.02f), Frame);
        }

        Assert.Equal(GlitchKind.SnapOff, w.Step(0f, Frame));
    }

    [Fact]
    public void Dropping_halfway_in_one_frame_is_a_snap_off_too()
    {
        var w = new FadeWatch(0f, 0.6f);
        w.Step(0.5f, Frame);

        Assert.Equal(GlitchKind.SnapOff, w.Step(0.05f, Frame));
    }

    [Fact]
    public void Fading_out_over_its_fade_out_time_is_fine()
    {
        var w = new FadeWatch(0f, 0.6f);
        var level = 1f;
        w.Step(level, Frame);
        while (level > 0f)
        {
            level = System.Math.Max(0f, level - (Frame / 0.6f));
            Assert.Equal(GlitchKind.None, w.Step(level, Frame));
        }
    }

    [Fact]
    public void Rising_while_visible_is_not_judged()
    {
        // A meter gain, a flare or a pulse may brighten what is already there.
        var w = new FadeWatch(0.25f, 0.6f);
        w.Step(0.05f, Frame);

        Assert.Equal(GlitchKind.None, w.Step(1f, Frame));
    }

    [Fact]
    public void No_fade_in_time_allows_any_appearance()
    {
        var w = new FadeWatch(0f, 0.6f);

        Assert.Equal(GlitchKind.None, w.Step(1f, Frame));
    }

    [Fact]
    public void A_frame_without_time_is_not_judged()
    {
        var w = new FadeWatch(0.25f, 0.6f);

        Assert.Equal(GlitchKind.None, w.Step(1f, 0f));
        Assert.Equal(GlitchKind.None, w.Step(0f, 0f));
    }

    [Fact]
    public void An_unjudged_frame_still_remembers_the_level()
    {
        var w = new FadeWatch(0.25f, 0.6f);

        Assert.Equal(GlitchKind.None, w.Step(1f, Frame, judged: false));
        Assert.Equal(1f, w.Last);
        Assert.Equal(GlitchKind.SnapOff, w.Step(0f, Frame));
    }

    [Fact]
    public void Slow_frames_allow_bigger_steps()
    {
        var w = new FadeWatch(0.25f, 0.6f);

        // 30 fps: one frame of a 0.25 s fade-in is 0.133.
        Assert.Equal(GlitchKind.None, w.Step(0.14f, 1f / 30f));
    }
}

public class GlitchWatchTests
{
    private const float Frame = 1f / 90f;

    [Fact]
    public void A_thing_that_is_destroyed_while_bright_snaps_off()
    {
        var watch = new GlitchWatch();
        watch.BeginFrame(Frame);
        watch.See(1, "ring R", 0.02f, 0.2f, 0.2f);
        Assert.Empty(watch.EndFrame());
        for (var i = 0; i < 30; i++)
        {
            watch.BeginFrame(Frame);
            watch.See(1, "ring R", System.Math.Min(0.6f, 0.02f + (i * 0.05f)), 0.2f, 0.2f);
            Assert.Empty(watch.EndFrame());
        }

        // Not seen this frame: destroyed.
        watch.BeginFrame(Frame);
        var found = watch.EndFrame();

        var g = Assert.Single(found);
        Assert.Equal("ring R", g.Channel);
        Assert.Equal(GlitchKind.SnapOff, g.Kind);
        Assert.Equal(0.6f, g.From, 3);
        Assert.Equal(0f, g.To);
    }

    [Fact]
    public void A_thing_that_appears_at_full_strength_pops_in()
    {
        var watch = new GlitchWatch();
        watch.BeginFrame(Frame);
        watch.See(7, "glint", 0.8f, 0.08f, 0.12f);

        var g = Assert.Single(watch.EndFrame());
        Assert.Equal(GlitchKind.PopIn, g.Kind);
        Assert.Equal(0f, g.From);
        Assert.Equal(0.8f, g.To, 3);
    }

    [Fact]
    public void A_thing_gone_after_fading_out_is_forgotten_quietly()
    {
        var watch = new GlitchWatch();
        watch.BeginFrame(Frame);
        watch.See(3, "glint", 0.005f, 0.08f, 0.12f);
        watch.EndFrame();
        watch.BeginFrame(Frame);

        Assert.Empty(watch.EndFrame());
        Assert.Equal(0, watch.Channels);
    }

    [Fact]
    public void Shown_before_it_is_ready_is_reported_every_frame()
    {
        var watch = new GlitchWatch();
        for (var i = 0; i < 2; i++)
        {
            watch.BeginFrame(Frame);
            watch.See(1, "vignette", 0.01f, 0.25f, 0.3f);
            watch.Unprepared(1, "vignette", "no frame texture");
            var g = Assert.Single(watch.EndFrame());
            Assert.Equal(GlitchKind.Unprepared, g.Kind);
            Assert.Equal("no frame texture", g.Detail);
        }
    }

    [Fact]
    public void An_expected_jump_is_not_reported_in_this_frame_and_the_next()
    {
        var watch = new GlitchWatch();
        watch.BeginFrame(Frame);
        watch.See(1, "vignette", 0.8f, 0f, 0.3f);
        watch.EndFrame();

        watch.Expect();
        watch.BeginFrame(Frame);
        Assert.Empty(watch.EndFrame());

        // The second quiet frame: a pop-in is not reported either.
        watch.BeginFrame(Frame);
        watch.See(2, "heartbeat", 1f, 0.25f, 0.6f);
        Assert.Empty(watch.EndFrame());

        // Judged again: its snap-off is.
        watch.BeginFrame(Frame);
        Assert.Equal(GlitchKind.SnapOff, Assert.Single(watch.EndFrame()).Kind);
    }

    [Fact]
    public void Something_visible_says_so()
    {
        var watch = new GlitchWatch();
        watch.BeginFrame(Frame);
        watch.See(1, "ring R", 0f, 0.2f, 0.2f);
        watch.EndFrame();
        Assert.False(watch.AnyVisible);

        watch.BeginFrame(Frame);
        watch.See(1, "ring R", 0.02f, 0.2f, 0.2f);
        watch.EndFrame();
        Assert.True(watch.AnyVisible);
    }

    [Fact]
    public void The_frame_line_names_every_channel_with_its_level()
    {
        var watch = new GlitchWatch();
        watch.BeginFrame(Frame);
        watch.See(1, "vignette", 0.5f, 0f, 0.3f);
        watch.See(9, "heartbeat", 0.25f, 0f, 0.6f);
        watch.EndFrame();

        Assert.Equal("vignette 0.500, heartbeat 0.250", watch.Describe());
    }

    [Theory]
    [InlineData(AdrenalineSettings.VignetteName)]
    [InlineData(AdrenalineSettings.VignetteIntensityName)]
    [InlineData(AdrenalineSettings.HeartbeatName)]
    [InlineData(AdrenalineSettings.HeartbeatVolumeName)]
    [InlineData(GaugeSettings.BrightnessName)]
    [InlineData(GaugeSettings.HeartbeatBuildUpName)]
    [InlineData(ClashFightSettings.DuelStarName)]
    public void Options_that_switch_or_dim_a_thing_may_make_it_jump(string option)
    {
        Assert.True(GlitchWatch.MayJump(option));
    }

    [Theory]
    [InlineData(AdrenalineSettings.VignetteSizeName)]
    [InlineData(AdrenalineSettings.VignetteHueName)]
    [InlineData(GaugeSettings.RingRadiusName)]
    [InlineData(GaugeSettings.RingName)]
    [InlineData("Adrenaline Window")]
    public void Other_options_must_not_make_anything_flicker(string option)
    {
        Assert.False(GlitchWatch.MayJump(option));
    }

    [Fact]
    public void Every_report_reads_as_one_log_line()
    {
        var watch = new GlitchWatch();
        watch.BeginFrame(Frame);
        watch.See(1, "ring R", 0.6f, 0.2f, 0.2f);

        var g = watch.EndFrame().Single();

        Assert.Equal("glitch: ring R pops in (0.000 -> 0.600 in 0.011 s)", g.ToString());
    }
}
