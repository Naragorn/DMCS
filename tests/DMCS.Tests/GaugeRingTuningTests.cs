using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

/// <summary>The wrist ring's place and size as Mod Menu sliders (headset 2026-11-28: "closer to the hand"; tuned in game, then made the defaults).</summary>
public class GaugeRingTuningTests
{
    [Fact]
    public void The_defaults_are_the_values_Nadi_set_in_the_headset_on_2026_11_28()
    {
        Assert.Equal(0.02f, GaugeSettings.RingDistance.Default, 4);
        Assert.Equal(0.04f, GaugeSettings.RingRadius.Default, 4);
        Assert.Equal(0.005f, GaugeSettings.RingWidth.Default, 4);
        Assert.Equal(0f, GaugeSettings.RingPalmOffset.Default, 4);
        Assert.Equal(0f, GaugeSettings.RingThumbOffset.Default, 4);
    }

    [Fact]
    public void The_distance_can_go_towards_the_fingers()
    {
        Assert.True(GaugeSettings.RingDistance.Min < 0f);
        Assert.True(GaugeSettings.RingDistance.Max > GaugeSettings.RingDistance.Default);
    }

    [Theory]
    [InlineData(nameof(GaugeSettings.RingDistance))]
    [InlineData(nameof(GaugeSettings.RingRadius))]
    [InlineData(nameof(GaugeSettings.RingWidth))]
    [InlineData(nameof(GaugeSettings.RingPalmOffset))]
    [InlineData(nameof(GaugeSettings.RingThumbOffset))]
    public void Each_default_is_one_of_the_sliders_values(string name)
    {
        var spec = (SliderSpec)typeof(GaugeSettings).GetField(name)!.GetValue(null)!;
        Assert.True(SliderValues.IndexOf(spec.Values(), spec.Default) >= 0);
    }

    [Fact]
    public void The_centre_lies_towards_the_forearm_along_the_hand_bones_x()
    {
        // RagdollHand.PointDir is -right: the fingers are at -X, the forearm at +X.
        var c = GaugeRule.RingCentre(0.07f, 0f, 0f, rightHand: true);
        Assert.Equal((0.07f, 0f, 0f), (c.X, c.Y, c.Z));
    }

    [Fact]
    public void The_palm_offset_goes_along_the_palm_direction()
    {
        // RagdollHand.PalmDir is -forward: the palm is at -Z.
        Assert.Equal(-0.02f, GaugeRule.RingCentre(0f, 0.02f, 0f, rightHand: true).Z, 4);
        Assert.Equal(-0.02f, GaugeRule.RingCentre(0f, 0.02f, 0f, rightHand: false).Z, 4);
    }

    [Fact]
    public void The_thumb_offset_is_mirrored_on_the_left_hand()
    {
        // RagdollHand.ThumbDir is +up on the right hand and -up on the left.
        Assert.Equal(0.02f, GaugeRule.RingCentre(0f, 0f, 0.02f, rightHand: true).Y, 4);
        Assert.Equal(-0.02f, GaugeRule.RingCentre(0f, 0f, 0.02f, rightHand: false).Y, 4);
    }

    [Fact]
    public void The_ring_is_rebuilt_only_when_a_value_changed()
    {
        var a = new GaugeRingShape(0.07f, 0.045f, 0.007f, 0f, 0f);
        Assert.True(a.Equals(new GaugeRingShape(0.07f, 0.045f, 0.007f, 0f, 0f)));
        Assert.False(a.Equals(new GaugeRingShape(0.065f, 0.045f, 0.007f, 0f, 0f)));
        Assert.False(a.Equals(new GaugeRingShape(0.07f, 0.05f, 0.007f, 0f, 0f)));
        Assert.False(a.Equals(new GaugeRingShape(0.07f, 0.045f, 0.008f, 0f, 0f)));
        Assert.False(a.Equals(new GaugeRingShape(0.07f, 0.045f, 0.007f, 0.005f, 0f)));
        Assert.False(a.Equals(new GaugeRingShape(0.07f, 0.045f, 0.007f, 0f, 0.005f)));
    }
}
