using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

/// <summary>The meter shown while it fills: wrist ring, hand glow, weapon glow, heartbeat building up.</summary>
public class AdrenalineGaugeTests
{
    [Theory]
    [InlineData(0f, 100f, false, 0f)]
    [InlineData(25f, 100f, false, 0.25f)]
    [InlineData(100f, 100f, false, 1f)]
    [InlineData(150f, 100f, false, 1f)]
    [InlineData(-5f, 100f, false, 0f)]
    [InlineData(10f, 0f, false, 0f)]
    [InlineData(0f, 100f, true, 1f)]
    public void The_fraction_is_the_meter_over_its_max_and_full_while_ready(float value, float max, bool ready, float expected)
    {
        Assert.Equal(expected, GaugeRule.Fraction(value, max, ready), 4);
    }

    [Theory]
    [InlineData(0f, 0)]
    [InlineData(0.001f, 2)]
    [InlineData(0.25f, 13)]
    [InlineData(0.26f, 14)]
    [InlineData(1f, 49)]
    public void The_ring_arc_has_one_point_per_started_segment_plus_its_start(float fraction, int points)
    {
        Assert.Equal(points, GaugeRule.RingPoints(fraction, 48));
    }

    [Fact]
    public void The_ring_arc_ends_exactly_at_the_fraction()
    {
        // 26 % of 48 segments: 12.48 segments, so the 14th point (index 13) is cut at 93.6 degrees.
        Assert.Equal(0f, GaugeRule.RingAngle(0, 0.26f, 48), 3);
        Assert.Equal(90f, GaugeRule.RingAngle(12, 0.26f, 48), 3);
        Assert.Equal(93.6f, GaugeRule.RingAngle(13, 0.26f, 48), 3);
        Assert.Equal(360f, GaugeRule.RingAngle(48, 1f, 48), 3);
    }

    [Fact]
    public void While_filling_nothing_pulses_and_when_ready_it_pulses_between_full_and_dim()
    {
        // The pulse starts at full brightness, the level it had while filling (harness 2026-11-30: started at the
        // phase of the game's clock, the ring jumped from 0.60 to 0.34 in the frame the meter filled).
        Assert.Equal(1f, GaugeRule.Pulse(false, 0.3f));
        Assert.Equal(1f, GaugeRule.Pulse(true, 0f), 4);
        Assert.Equal(GaugeRule.PulseLow, GaugeRule.Pulse(true, 0.5f / GaugeRule.PulseHz), 4);
        Assert.Equal(1f, GaugeRule.Pulse(true, 1f / GaugeRule.PulseHz), 3);
    }

    [Fact]
    public void From_filling_into_the_pulse_the_ring_never_snaps()
    {
        const float frame = 1f / 90f;
        var display = new GaugeDisplay();
        var watch = new FadeWatch(WatchedFades.GaugeRise, WatchedFades.GaugeFall);
        watch.Step(1f, frame, judged: false);
        display.Update(true, 0.9f, false, 1f);
        for (var i = 0; i < 180; i++)
        {
            display.Update(true, i < 30 ? 0.9f : 1f, i >= 30, frame);
            Assert.Equal(GlitchKind.None, watch.Step(GaugeRule.Pulse(display.Ready, display.ReadySeconds), frame));
        }
    }

    [Fact]
    public void The_display_counts_the_seconds_since_the_meter_became_full()
    {
        var d = new GaugeDisplay();
        d.Update(true, 0.5f, false, 1f);
        Assert.Equal(0f, d.ReadySeconds);

        d.Update(true, 1f, true, 0.1f);
        Assert.Equal(0f, d.ReadySeconds);
        d.Update(true, 1f, true, 0.1f);
        Assert.Equal(0.1f, d.ReadySeconds, 4);

        // Spent: it fades out with its last look and keeps pulsing.
        d.Update(false, 0f, false, 0.1f);
        Assert.Equal(0.2f, d.ReadySeconds, 4);

        // Filling again before it has faded out: it fades out pulsing as it was.
        d.Update(true, 0.25f, false, 0.1f);
        Assert.Equal(0.3f, d.ReadySeconds, 4);

        // Gone, then filling again: no pulse.
        d.Update(true, 0.25f, false, GaugeDisplay.FadeOutSeconds);
        d.Update(true, 0.25f, false, 0.1f);
        Assert.Equal(0f, d.ReadySeconds);
    }

    [Fact]
    public void The_glow_starts_slowly_and_is_full_at_the_end()
    {
        Assert.Equal(0f, GaugeRule.GlowLevel(0f));
        Assert.Equal(0.25f, GaugeRule.GlowLevel(0.5f), 4);
        Assert.Equal(1f, GaugeRule.GlowLevel(1f));
        Assert.Equal(1f, GaugeRule.GlowLevel(1.4f));
        Assert.Equal(0f, GaugeRule.GlowLevel(-1f));
    }

    [Fact]
    public void The_colour_goes_from_pale_to_red()
    {
        var empty = GaugeRule.Colour(0f);
        var full = GaugeRule.Colour(1f);
        Assert.Equal((1f, 0.9f, 0.7f), (empty.R, empty.G, empty.B));
        Assert.Equal((1f, 0.12f, 0.05f), (full.R, full.G, full.B));
        var half = GaugeRule.Colour(0.5f);
        Assert.True(half.G < empty.G && half.G > full.G);
    }

    [Fact]
    public void The_heartbeat_starts_at_half_and_grows_but_stays_below_the_full_one()
    {
        Assert.Equal(0f, GaugeRule.HeartbeatVolume(0.49f, true));
        Assert.Equal(0f, GaugeRule.HeartbeatVolume(0.5f, true));
        Assert.Equal(GaugeRule.HeartbeatBuildMax / 2f, GaugeRule.HeartbeatVolume(0.75f, true), 4);
        Assert.Equal(GaugeRule.HeartbeatBuildMax, GaugeRule.HeartbeatVolume(1f, true), 4);
        Assert.True(GaugeRule.HeartbeatBuildMax < 1f);
    }

    [Fact]
    public void No_heartbeat_build_up_when_it_is_turned_off()
    {
        Assert.Equal(0f, GaugeRule.HeartbeatVolume(0.9f, false));
    }

    [Fact]
    public void The_heartbeat_gets_faster_towards_full()
    {
        Assert.Equal(GaugeRule.HeartbeatSlowPitch, GaugeRule.HeartbeatPitch(0.2f), 4);
        Assert.Equal(GaugeRule.HeartbeatSlowPitch, GaugeRule.HeartbeatPitch(0.5f), 4);
        Assert.Equal((GaugeRule.HeartbeatSlowPitch + 1f) / 2f, GaugeRule.HeartbeatPitch(0.75f), 4);
        Assert.Equal(1f, GaugeRule.HeartbeatPitch(1f), 4);
    }

    [Theory]
    [InlineData(GaugeSettings.RingOff, true, true, false, false)]
    [InlineData(GaugeSettings.RingLeft, false, false, true, false)]
    [InlineData(GaugeSettings.RingRight, true, false, false, true)]
    [InlineData(GaugeSettings.RingBoth, false, false, true, true)]
    [InlineData(GaugeSettings.RingWeaponHand, true, false, true, false)]
    [InlineData(GaugeSettings.RingWeaponHand, false, true, false, true)]
    [InlineData(GaugeSettings.RingWeaponHand, true, true, true, true)]
    [InlineData(GaugeSettings.RingWeaponHand, false, false, false, true)]
    [InlineData("something else", false, false, false, true)]
    public void The_ring_sits_on_the_chosen_hands(string choice, bool leftHolds, bool rightHolds, bool left, bool right)
    {
        var hands = GaugeRule.RingHands(choice, leftHolds, rightHolds);
        Assert.Equal(left, hands.Left);
        Assert.Equal(right, hands.Right);
    }

    [Fact]
    public void The_blade_runs_over_the_extent_of_its_points()
    {
        Assert.True(GaugeRule.TryExtent(new[] { 0.3f, 0.9f, 0.1f, 0.5f }, out var from, out var to));
        Assert.Equal(0.1f, from);
        Assert.Equal(0.9f, to);
    }

    [Fact]
    public void No_blade_without_points_or_without_length()
    {
        Assert.False(GaugeRule.TryExtent(new float[0], out _, out _));
        Assert.False(GaugeRule.TryExtent(new[] { 0.4f, 0.4f }, out _, out _));
    }

    [Fact]
    public void Defaults()
    {
        // Nadi 2026-12-01, after the headset run: "standard wird ..."
        Assert.Equal(GaugeSettings.RingRight, GaugeSettings.DefaultRing);
        Assert.False(GaugeSettings.DefaultHandGlow);
        Assert.True(GaugeSettings.DefaultWeaponGlow);
        Assert.True(GaugeSettings.DefaultHeartbeatBuildUp);
        Assert.Equal(0.6f, GaugeSettings.Brightness.Default, 3);
        Assert.Equal(new[] { GaugeSettings.RingOff, GaugeSettings.RingWeaponHand, GaugeSettings.RingLeft, GaugeSettings.RingRight, GaugeSettings.RingBoth }, GaugeSettings.RingChoices);
    }
}

/// <summary>
/// The weapon glow's line. Headset run 2026-11-28 21:26: the line sat off the blade or stuck out at a right angle,
/// sometimes it was right (one katana: 0.12 to 0.74 m). It was aimed from the handle at a collider's world bounds, which
/// are empty while the collider is off. Now it runs along the longest side of the edge's box in the weapon's own space.
/// </summary>
public class WeaponGlowLineTests
{
    [Theory]
    [InlineData(0.03f, 0.74f, 0.01f, 1)]
    [InlineData(0.74f, 0.03f, 0.01f, 0)]
    [InlineData(0.02f, 0.03f, 0.74f, 2)]
    [InlineData(0.3f, 0.3f, 0.1f, 0)]
    public void The_line_runs_along_the_longest_side_of_the_edge_box(float x, float y, float z, int axis)
    {
        Assert.Equal(axis, GaugeRule.LongestAxis(x, y, z));
    }

    [Fact]
    public void No_line_for_a_box_without_size()
    {
        Assert.Equal(-1, GaugeRule.LongestAxis(0f, 0f, 0f));
        Assert.Equal(-1, GaugeRule.LongestAxis(0.0005f, 0.0002f, 0f));
    }

    [Fact]
    public void The_ring_defaults_are_the_values_Nadi_set_in_the_headset()
    {
        Assert.Equal(0.02f, GaugeSettings.RingDistance.Default, 4);
        Assert.Equal(0.04f, GaugeSettings.RingRadius.Default, 4);
        Assert.Equal(0.005f, GaugeSettings.RingWidth.Default, 4);
        Assert.Equal(0f, GaugeSettings.RingPalmOffset.Default, 4);
        Assert.Equal(0f, GaugeSettings.RingThumbOffset.Default, 4);
    }
}
