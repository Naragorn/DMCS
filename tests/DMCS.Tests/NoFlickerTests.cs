using System;
using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

/// <summary>
/// The fixes of the no-flicker scan (2026-11-30, rule "State changes without glitches"): every visible or audible change
/// starts from where it is and ends without a snap.
/// </summary>
public class GaugeDisplayTests
{
    private const float Frame = 1f / 90f;

    [Fact]
    public void Hidden_at_first()
    {
        var d = new GaugeDisplay();

        Assert.Equal(0f, d.Level);
        Assert.False(d.Visible);
    }

    [Fact]
    public void Fades_in_when_the_meter_starts_to_fill()
    {
        var d = new GaugeDisplay();

        d.Update(true, 0.25f, false, GaugeDisplay.FadeInSeconds / 2f);

        Assert.Equal(0.5f, d.Level, 3);
        Assert.True(d.Visible);
        Assert.Equal(0.25f, d.Fraction);
    }

    [Fact]
    public void Follows_the_meter_while_shown()
    {
        var d = new GaugeDisplay();
        d.Update(true, 0.25f, false, 1f);

        d.Update(true, 1f, true, GaugeDisplay.FadeInSeconds);

        Assert.Equal(1f, d.Level);
        Assert.Equal(1f, d.Fraction);
        Assert.True(d.Ready);
    }

    [Fact]
    public void A_big_gain_rises_over_the_fade_in_not_in_one_frame()
    {
        // Headset 2026-12-07: a charge stagger and its hits added 40 points in one frame; the glow came from nothing to
        // 0.20 in that frame (the watch: "weapon glow right pops in").
        var d = new GaugeDisplay();
        d.Update(true, 0.05f, false, 1f);

        d.Update(true, 0.45f, false, Frame);

        Assert.Equal(0.05f + (Frame / GaugeDisplay.FadeInSeconds), d.Fraction, 4);
    }

    [Fact]
    public void A_lowered_meter_falls_over_the_fade_out_not_in_one_frame()
    {
        var d = new GaugeDisplay();
        d.Update(true, 0.6f, false, 1f);

        d.Update(true, 0.4f, false, Frame);

        Assert.Equal(0.6f - (Frame / GaugeDisplay.FadeOutSeconds), d.Fraction, 4);
    }

    [Fact]
    public void Fades_out_with_the_last_look_when_the_meter_is_spent()
    {
        // The critical empties the meter: the full, pulsing ring fades out as it was; it neither turns pale nor empties.
        var d = new GaugeDisplay();
        d.Update(true, 1f, true, 1f);

        d.Update(false, 0f, false, GaugeDisplay.FadeOutSeconds / 2f);

        Assert.Equal(0.5f, d.Level, 3);
        Assert.Equal(1f, d.Fraction);
        Assert.True(d.Ready);
    }

    [Fact]
    public void Gone_once_faded_out()
    {
        var d = new GaugeDisplay();
        d.Update(true, 0.5f, false, 1f);

        d.Update(false, 0f, false, GaugeDisplay.FadeOutSeconds);

        Assert.False(d.Visible);
    }

    [Fact]
    public void Filling_again_while_it_fades_out_finishes_the_fade_with_the_last_look()
    {
        // Headset 2026-12-07: the critical's later contacts gave 5 points 0.02 s after it; the display took that look at
        // once and the full weapon glow went from 0.47 to 0 in one frame, 33 times in 40 minutes.
        var d = new GaugeDisplay();
        d.Update(true, 1f, true, 1f);
        d.Update(false, 0f, false, GaugeDisplay.FadeOutSeconds / 2f);

        d.Update(true, 0.05f, false, Frame);

        Assert.Equal(0.5f - (Frame / GaugeDisplay.FadeOutSeconds), d.Level, 3);
        Assert.Equal(1f, d.Fraction);
        Assert.True(d.Ready);
    }

    [Fact]
    public void Spent_and_filled_again_in_the_same_frame_still_fades_out_the_full_look()
    {
        // The critical spends the meter and a gain of the same hit lands before the display's next update: it never
        // sees the meter empty, only full and ready, then 15 points and not ready.
        var d = new GaugeDisplay();
        d.Update(true, 1f, true, 1f);

        d.Update(true, 0.15f, false, Frame);

        Assert.Equal(1f - (Frame / GaugeDisplay.FadeOutSeconds), d.Level, 3);
        Assert.Equal(1f, d.Fraction);
        Assert.True(d.Ready);
    }

    [Fact]
    public void Once_faded_out_it_fades_in_with_the_new_look()
    {
        var d = new GaugeDisplay();
        d.Update(true, 1f, true, 1f);
        d.Update(true, 0.15f, false, GaugeDisplay.FadeOutSeconds);
        Assert.False(d.Visible);

        d.Update(true, 0.2f, false, GaugeDisplay.FadeInSeconds / 2f);

        Assert.Equal(0.5f, d.Level, 3);
        Assert.Equal(0.2f, d.Fraction);
        Assert.False(d.Ready);
    }

    [Fact]
    public void The_critical_and_a_gain_right_after_it_stay_within_what_the_frame_watch_allows()
    {
        // The weapon glow as AdrenalineGauge paints it: the look's glow level, pulse and the display's fade.
        var d = new GaugeDisplay();
        var watch = new FadeWatch(WatchedFades.GaugeRise, WatchedFades.GaugeFall);
        d.Update(true, 1f, true, 1f);
        watch.Step(Glow(d), Frame, judged: false);
        for (var i = 0; i < 180; i++)
        {
            // Frame 0: the critical; frame 2: 5 points from its next contact; frame 60: a charge stagger burst of 40.
            var meter = i < 2 ? 0f : i < 60 ? 0.05f : 0.45f;
            d.Update(meter > 0f, meter, false, Frame);
            Assert.Equal(GlitchKind.None, watch.Step(Glow(d), Frame));
        }
    }

    private static float Glow(GaugeDisplay d) =>
        GaugeRule.GlowLevel(d.Fraction) * GaugeRule.Pulse(d.Ready, d.ReadySeconds) * d.Level;

    [Fact]
    public void Reset_drops_it_at_once()
    {
        var d = new GaugeDisplay();
        d.Update(true, 1f, true, 1f);

        d.Reset();

        Assert.False(d.Visible);
        Assert.Equal(0f, d.Fraction);
        Assert.False(d.Ready);
    }

    [Fact]
    public void Its_fades_stay_within_what_the_frame_watch_allows()
    {
        var d = new GaugeDisplay();
        var watch = new FadeWatch(WatchedFades.GaugeRise, WatchedFades.GaugeFall);
        for (var i = 0; i < 90; i++)
        {
            d.Update(i < 45, 1f, true, Frame);
            Assert.Equal(GlitchKind.None, watch.Step(d.Level * GaugeSettings.Brightness.Max, Frame));
        }
    }
}

public class HeartbeatMixTests
{
    private const float Frame = 1f / 90f;

    [Fact]
    public void Silent_below_half_full()
    {
        var mix = GaugeRule.Heartbeat(windowOpen: false, level: 0f, fraction: 0.4f, build: GaugeRule.HeartbeatVolume(0.4f, true));

        Assert.Equal(0f, mix.Volume);
        Assert.False(mix.Wanted);
    }

    [Fact]
    public void Builds_up_quieter_and_slower_towards_full()
    {
        var mix = GaugeRule.Heartbeat(false, 0f, 0.9f, GaugeRule.HeartbeatVolume(0.9f, true));

        Assert.Equal(GaugeRule.HeartbeatVolume(0.9f, true), mix.Volume, 4);
        Assert.Equal(GaugeRule.HeartbeatPitch(0.9f), mix.Pitch, 4);
        Assert.True(mix.Wanted);
    }

    [Fact]
    public void Does_not_dip_when_the_window_opens()
    {
        // The meter fills: the window's fade has only just begun. Before 2026-11-30 the volume fell from the build-up's
        // level to the fade's (0.48 -> 0.04) and climbed back over 0.25 s.
        var mix = GaugeRule.Heartbeat(windowOpen: true, level: Frame / 0.25f, fraction: 1f, build: GaugeRule.HeartbeatVolume(1f, true));

        Assert.Equal(GaugeRule.HeartbeatBuildMax, mix.Volume, 4);
        Assert.Equal(1f, mix.Pitch);
        Assert.True(mix.Wanted);
    }

    [Fact]
    public void Full_while_the_window_is_open()
    {
        var mix = GaugeRule.Heartbeat(true, 1f, 1f, GaugeRule.HeartbeatVolume(1f, true));

        Assert.Equal(1f, mix.Volume);
        Assert.Equal(1f, mix.Pitch);
    }

    [Fact]
    public void Fades_out_with_the_window_after_the_critical()
    {
        var mix = GaugeRule.Heartbeat(false, 0.5f, 0f, GaugeRule.HeartbeatVolume(0f, true));

        Assert.Equal(0.5f, mix.Volume);
        Assert.Equal(1f, mix.Pitch);
        Assert.False(mix.Wanted);
    }

    [Fact]
    public void Without_the_build_up_it_starts_with_the_window()
    {
        Assert.False(GaugeRule.Heartbeat(false, 0f, 0.9f, GaugeRule.HeartbeatVolume(0.9f, false)).Wanted);
        Assert.Equal(0.1f, GaugeRule.Heartbeat(true, 0.1f, 1f, GaugeRule.HeartbeatVolume(1f, false)).Volume, 4);
    }

    [Fact]
    public void From_half_full_through_the_window_to_its_end_it_never_snaps()
    {
        var fader = new SignalFader(0.25f, 0.6f);
        var watch = new FadeWatch(WatchedFades.HeartbeatRise, WatchedFades.HeartbeatFall);
        var fraction = 0.5f;
        var build = 0f;
        for (var i = 0; i < 360; i++)
        {
            var open = i >= 90 && i < 270;
            fraction = i < 90 ? 0.5f + (i / 180f) : open ? 1f : 0f;
            var level = fader.Update(open, Frame);
            build = GaugeRule.EaseBuild(build, GaugeRule.HeartbeatVolume(fraction, true), Frame);
            var mix = GaugeRule.Heartbeat(open, level, fraction, build);
            Assert.Equal(GlitchKind.None, watch.Step(mix.Volume, Frame));
        }
    }

    [Fact]
    public void Spent_right_after_the_window_opened_it_does_not_snap()
    {
        // Harness 2026-11-30, step8: a magic critical 0.1 s into the window: the window's fade was at 0.1, the
        // build-up's 0.60 vanished with the meter: 0.60 -> 0.12 in one frame.
        var fader = new SignalFader(0.25f, 0.6f);
        var watch = new FadeWatch(WatchedFades.HeartbeatRise, WatchedFades.HeartbeatFall);
        var build = GaugeRule.HeartbeatVolume(1f, true);
        for (var i = 0; i < 120; i++)
        {
            var open = i < 9;
            var fraction = open ? 1f : 0f;
            var level = fader.Update(open, Frame);
            build = GaugeRule.EaseBuild(build, GaugeRule.HeartbeatVolume(fraction, true), Frame);
            Assert.Equal(GlitchKind.None, watch.Step(GaugeRule.Heartbeat(open, level, fraction, build).Volume, Frame));
        }
    }

    [Fact]
    public void Damage_that_lowers_the_meter_makes_it_quieter_smoothly()
    {
        // Harness 2026-11-30, step5c: a lost clash's hit lowered the meter 60 -> 55: 0.12 -> 0.06 in one frame.
        var watch = new FadeWatch(WatchedFades.HeartbeatRise, WatchedFades.HeartbeatFall);
        var build = GaugeRule.HeartbeatVolume(0.6f, true);
        watch.Step(build, Frame, judged: false);
        for (var i = 0; i < 60; i++)
        {
            build = GaugeRule.EaseBuild(build, GaugeRule.HeartbeatVolume(0.55f, true), Frame);
            Assert.Equal(GlitchKind.None, watch.Step(GaugeRule.Heartbeat(false, 0f, 0.55f, build).Volume, Frame));
        }
        Assert.Equal(GaugeRule.HeartbeatVolume(0.55f, true), build, 4);
    }

    [Theory]
    [InlineData(0.1f, 0.5f, 0.01f, 0.5f)]
    [InlineData(0.6f, 0f, 0.06f, 0.5f)]
    [InlineData(0.6f, 0.5f, 1f, 0.5f)]
    [InlineData(0.3f, 0.3f, 0.1f, 0.3f)]
    public void The_build_up_rises_at_once_and_falls_no_faster_than_the_window_fades(float shown, float target, float dt, float expected)
    {
        Assert.Equal(expected, GaugeRule.EaseBuild(shown, target, dt), 4);
    }
}

public class SlowMotionRulesTests
{
    [Fact]
    public void Begins_when_no_slow_motion_runs()
    {
        Assert.Equal(SlowMotionStart.Begin, SlowMotionRules.Start(ours: false, gameIdle: true));
    }

    [Fact]
    public void A_second_critical_in_our_slow_motion_extends_it()
    {
        // Before 2026-11-30 the second critical ended the first's slow-motion and then found the game "Stopping": none.
        Assert.Equal(SlowMotionStart.Extend, SlowMotionRules.Start(ours: true, gameIdle: false));
    }

    [Fact]
    public void Another_slow_motion_is_left_alone()
    {
        Assert.Equal(SlowMotionStart.Busy, SlowMotionRules.Start(ours: false, gameIdle: false));
    }

    [Theory]
    [InlineData(10f, 9f, 3f, 12f)]
    [InlineData(20f, 9f, 3f, 20f)]
    public void Extending_never_shortens_it(float endsAt, float now, float duration, float expected)
    {
        Assert.Equal(expected, SlowMotionRules.ExtendedEnd(endsAt, now, duration));
    }

    [Fact]
    public void Ends_ours()
    {
        Assert.Equal(SlowMotionEnd.End, SlowMotionRules.End(paused: false, playerGone: false, stillOurs: true));
    }

    [Fact]
    public void Waits_while_the_game_is_paused()
    {
        // Paused, the time scale is 0: ours would look like someone else's and be left running after the pause.
        Assert.Equal(SlowMotionEnd.Wait, SlowMotionRules.End(paused: true, playerGone: false, stillOurs: false));
        Assert.Equal(SlowMotionEnd.Wait, SlowMotionRules.End(paused: true, playerGone: false, stillOurs: true));
    }

    [Fact]
    public void Leaves_a_slow_motion_that_took_over()
    {
        Assert.Equal(SlowMotionEnd.LeaveToOther, SlowMotionRules.End(paused: false, playerGone: false, stillOurs: false));
    }

    [Fact]
    public void Leaves_the_time_to_the_game_when_the_player_is_gone()
    {
        // The game's death slow-motion starts with the death; a level load stops every slow-motion itself.
        Assert.Equal(SlowMotionEnd.LeaveToOther, SlowMotionRules.End(paused: false, playerGone: true, stillOurs: true));
        Assert.Equal(SlowMotionEnd.LeaveToOther, SlowMotionRules.End(paused: true, playerGone: true, stillOurs: true));
    }

    [Theory]
    [InlineData(true, 0.68f, 0.3f, true)]
    [InlineData(false, 0.3f, 0.3f, true)]
    [InlineData(false, 0.305f, 0.3f, true)]
    [InlineData(false, 0.5f, 0.3f, false)]
    [InlineData(false, 1f, 0.3f, false)]
    [InlineData(false, 0f, 0.3f, false)]
    public void Ours_while_easing_in_or_at_our_scale(bool starting, float timeScale, float ourScale, bool ours)
    {
        Assert.Equal(ours, SlowMotionRules.StillOurs(starting, timeScale, ourScale));
    }
}

public class GlintLifeTests
{
    [Fact]
    public void Fades_out_after_the_swing_instead_of_vanishing()
    {
        Assert.Equal(1f, Glint.FadeOut(0f));
        Assert.Equal(0.5f, Glint.FadeOut(Glint.FadeOutSeconds / 2f), 3);
        Assert.Equal(0f, Glint.FadeOut(Glint.FadeOutSeconds));
        Assert.Equal(0f, Glint.FadeOut(1f));
    }

    [Fact]
    public void Its_fade_out_stays_within_what_the_frame_watch_allows()
    {
        var watch = new FadeWatch(WatchedFades.GlintRise, WatchedFades.GlintFall);
        const float frame = 1f / 90f;
        watch.Step(1f, frame, judged: false);
        for (var t = frame; t <= Glint.FadeOutSeconds + frame; t += frame)
        {
            Assert.Equal(GlitchKind.None, watch.Step(Glint.FadeOut(t), frame));
        }
    }

    [Fact]
    public void Glides_to_the_crossed_blades_instead_of_jumping()
    {
        Assert.Equal(0f, Glint.Glide(0f));
        Assert.Equal(0f, Glint.Glide(-1f));
        Assert.InRange(Glint.Glide(Glint.GlideSeconds / 2f), 0.45f, 0.55f);
        Assert.Equal(1f, Glint.Glide(Glint.GlideSeconds));
        Assert.Equal(1f, Glint.Glide(5f));
        Assert.True(Glint.Glide(Glint.GlideSeconds * 0.1f) < 0.1f);
    }
}

public class DuelStarLookTests
{
    private const float Frame = 1f / 90f;

    [Fact]
    public void Even_at_the_start()
    {
        var look = new DuelStarLook();

        Assert.Equal(0f, look.Advantage);
        Assert.Equal(0f, look.Sideways);
    }

    [Fact]
    public void A_push_flipping_between_sideways_and_forward_every_frame_does_not_flicker_the_colour()
    {
        // The old star switched between gold and green in the frame the push direction flipped.
        var look = new DuelStarLook();
        look.Reset(0.5f, 0f);
        var last = ClashDuelSignal.Tint(0.5f, 0f);
        for (var i = 0; i < 90; i++)
        {
            look.Update(Frame, 0.5f, pushing: true, sideways: i % 2 == 0);
            var now = ClashDuelSignal.Tint(look.Advantage, look.Sideways);
            Assert.True(Math.Abs(now.G - last.G) < 0.05f && Math.Abs(now.B - last.B) < 0.05f && Math.Abs(now.R - last.R) < 0.05f);
            last = now;
        }
    }

    [Fact]
    public void Steady_sideways_turns_gold()
    {
        var look = new DuelStarLook();
        for (var t = 0f; t < 0.4f; t += Frame)
        {
            look.Update(Frame, 1f, true, true);
        }

        Assert.True(look.Sideways > 0.95f);
        Assert.True(look.Advantage > 0.95f);
    }

    [Fact]
    public void Not_pushing_keeps_the_last_direction()
    {
        var look = new DuelStarLook();
        for (var t = 0f; t < 0.4f; t += Frame)
        {
            look.Update(Frame, 1f, true, true);
        }
        var gold = look.Sideways;

        for (var t = 0f; t < 0.4f; t += Frame)
        {
            look.Update(Frame, 1f, pushing: false, sideways: false);
        }

        Assert.Equal(gold, look.Sideways);
    }

    [Fact]
    public void A_new_round_eases_back_to_even()
    {
        var look = new DuelStarLook();
        look.Reset(0.8f, 0f);

        look.Update(Frame, 0f, true, false);
        Assert.True(look.Advantage > 0.65f);

        for (var t = 0f; t < 0.5f; t += Frame)
        {
            look.Update(Frame, 0f, true, false);
        }
        Assert.True(look.Advantage < 0.01f);
    }

    [Fact]
    public void The_tint_blends_green_and_gold_by_the_sideways_share()
    {
        Assert.Equal(ClashDuelSignal.Tint(1f), ClashDuelSignal.Tint(1f, 0f));
        Assert.Equal(ClashDuelSignal.Tint(1f, sideways: true), ClashDuelSignal.Tint(1f, 1f));
        var half = ClashDuelSignal.Tint(1f, 0.5f);
        var green = ClashDuelSignal.Tint(1f, 0f);
        var gold = ClashDuelSignal.Tint(1f, 1f);
        Assert.Equal((green.R + gold.R) / 2f, half.R, 4);
        Assert.Equal((green.G + gold.G) / 2f, half.G, 4);
        Assert.Equal((green.B + gold.B) / 2f, half.B, 4);
        Assert.Equal(ClashDuelSignal.Tint(-1f), ClashDuelSignal.Tint(-1f, 1f));
    }
}

public class VignetteShowTests
{
    [Fact]
    public void Hidden_when_not_wanted()
    {
        Assert.Equal(VignetteShow.Hidden, VignetteRule.Show(wanted: false, framesReady: true));
        Assert.Equal(VignetteShow.Hidden, VignetteRule.Show(false, false));
    }

    [Fact]
    public void Waits_for_its_frames_instead_of_showing_the_bare_material()
    {
        // Before 2026-11-30 the cap was built active before its frames existed: the material's white default for a frame
        // or, while Dark Messiah's files were read, longer.
        Assert.Equal(VignetteShow.Waiting, VignetteRule.Show(wanted: true, framesReady: false));
    }

    [Fact]
    public void Shown_with_its_frames()
    {
        Assert.Equal(VignetteShow.Shown, VignetteRule.Show(true, true));
    }

    [Fact]
    public void After_waiting_for_its_frames_it_fades_in_from_nothing()
    {
        // The window opened 0.4 s before the frames were ready: the window's own fade is at 1 by then, so the vignette
        // needs its own fade from the moment it can show, or it would appear at full strength in one frame.
        const float frame = 1f / 90f;
        var window = new SignalFader(0.25f, 0.6f);
        var own = new SignalFader(VignetteRule.FadeInSeconds, VignetteRule.FadeOutSeconds);
        var watch = new FadeWatch(WatchedFades.VignetteRise, WatchedFades.VignetteFall);
        for (var i = 0; i < 120; i++)
        {
            var level = window.Update(true, frame);
            var ready = i >= 36;
            var shown = VignetteRule.Show(level > 0f, ready) == VignetteShow.Shown;
            var fade = own.Update(shown, frame);
            Assert.Equal(GlitchKind.None, watch.Step(shown || fade > 0f ? level * fade : 0f, frame));
        }
        Assert.Equal(1f, own.Level);
    }

    [Fact]
    public void Switched_off_during_the_window_it_fades_out()
    {
        const float frame = 1f / 90f;
        var own = new SignalFader(VignetteRule.FadeInSeconds, VignetteRule.FadeOutSeconds);
        own.Update(true, 1f);
        var watch = new FadeWatch(WatchedFades.VignetteRise, WatchedFades.VignetteFall);
        watch.Step(1f, frame, judged: false);
        for (var i = 0; i < 90; i++)
        {
            var shown = VignetteRule.Show(wanted: false, framesReady: true) == VignetteShow.Shown;
            Assert.Equal(GlitchKind.None, watch.Step(own.Update(shown, frame), frame));
        }
        Assert.Equal(0f, own.Level);
    }

    [Fact]
    public void The_cap_is_rebuilt_in_place_when_its_size_changed()
    {
        Assert.True(VignetteRule.Rebuild(builtFor: 50f, size: 30f));
        Assert.False(VignetteRule.Rebuild(50f, 50f));
    }
}

public class HandGlowTests
{
    [Theory]
    [InlineData(true, true, true, true)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, true, false)]
    [InlineData(false, true, true, false)]
    public void A_hand_glows_while_the_window_is_open_and_it_holds_something(bool active, bool glowOn, bool holds, bool glows)
    {
        Assert.Equal(glows, AdrenalineSignalRule.HandGlows(active, glowOn, holds));
    }
}

public class BodyGoneTests
{
    [Theory]
    [InlineData(false, false, false, true)]
    [InlineData(false, true, true, true)]
    [InlineData(false, true, false, false)]
    [InlineData(true, false, false, false)]
    [InlineData(true, true, true, false)]
    public void Adrenaline_ends_when_the_body_is_gone(bool hasBody, bool meterEmpty, bool executionWindow, bool ends)
    {
        // The player died (Player.ReleaseCreature): the meter, the window and the kneeling enemies end, so the vignette and
        // the heartbeat fade out instead of running on over the game's death screen.
        Assert.Equal(ends, PossessedBody.AdrenalineEnds(hasBody, meterEmpty, executionWindow));
    }
}
