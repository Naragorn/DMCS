using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

/// <summary>
/// Clash of Might rewrite (Nadi 2026-12-02): the push rounds are gone. In the lock the player winds the enemy's blade
/// out (circling around it, either way) or forces it past 90° against the enemy's forearm; the enemy winds too.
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
        Assert.Equal(180f, System.Math.Abs(ClashWind.Azimuth(new Vec3(-1f, 0f, 0f), Axis, Reference)), 3);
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

    [Theory]
    [InlineData(95f, 95f, 0f)]
    [InlineData(95f, 185f, 90f)]
    [InlineData(95f, 20f, 75f)]
    public void Leverage_is_the_change_of_the_blade_against_the_forearm_since_the_lock(float atLock, float now, float leverage)
    {
        Assert.Equal(leverage, ClashWind.Leverage(atLock, now), 3);
    }
}

public class ClashBindTests
{
    private const float Frame = 1f / 90f;

    private static ClashBind Bind(float enemyRate = 60f) => new ClashBind(windTarget: 270f, leverTarget: 90f, enemyRate: enemyRate, contactGrace: 0.3f);

    private static ClashBindStep Wind(ClashBind b, float degreesPerSecond, float seconds, bool contact = true, float leverage = 0f)
    {
        var step = ClashBindStep.None;
        for (var t = 0f; t < seconds && step == ClashBindStep.None; t += Frame)
        {
            step = b.Tick(Frame, degreesPerSecond * Frame, contact, leverage);
        }
        return step;
    }

    [Fact]
    public void Three_quarters_of_a_circle_winds_the_blade_out()
    {
        var b = Bind(enemyRate: 0f);
        Assert.Equal(ClashBindStep.WoundOut, Wind(b, 360f, 1f));
        Assert.True(b.SignedWind >= 270f);
        Assert.True(b.Over);
    }

    [Fact]
    public void Either_way_round_counts()
    {
        var b = Bind(enemyRate: 0f);
        Assert.Equal(ClashBindStep.WoundOut, Wind(b, -360f, 1f));
        Assert.True(b.SignedWind <= -270f);
    }

    [Fact]
    public void Wiggling_back_and_forth_winds_nothing()
    {
        var b = Bind(enemyRate: 0f);
        for (var i = 0; i < 20; i++)
        {
            Assert.Equal(ClashBindStep.None, Wind(b, 300f, 0.2f));
            Assert.Equal(ClashBindStep.None, Wind(b, -300f, 0.2f));
        }
        Assert.True(System.Math.Abs(b.SignedWind) < 10f);
    }

    [Fact]
    public void A_short_loss_of_contact_keeps_the_winding()
    {
        var b = Bind(enemyRate: 0f);
        Wind(b, 360f, 0.5f);
        var before = b.SignedWind;
        Wind(b, 0f, 0.2f, contact: false);
        Assert.Equal(before, b.SignedWind, 3);
    }

    [Fact]
    public void Losing_contact_for_longer_starts_the_winding_over()
    {
        var b = Bind(enemyRate: 0f);
        Wind(b, 360f, 0.5f);
        Wind(b, 0f, 0.5f, contact: false);
        Assert.Equal(0f, b.SignedWind);
    }

    [Fact]
    public void Turning_without_contact_does_not_wind()
    {
        var b = Bind(enemyRate: 0f);
        Wind(b, 360f, 0.2f, contact: false);
        Assert.Equal(0f, b.SignedWind);
    }

    [Fact]
    public void Doing_nothing_lets_the_enemy_wind_you_out()
    {
        var b = Bind(enemyRate: 90f);
        var step = Wind(b, 0f, 5f);
        Assert.Equal(ClashBindStep.EnemyWound, step);
        Assert.True(b.EnemyWind >= 270f);
    }

    [Fact]
    public void Winding_as_fast_as_the_enemy_holds_him_back()
    {
        var b = Bind(enemyRate: 60f);
        Wind(b, 60f, 2f);
        Assert.True(b.EnemyWind < 1f);
    }

    [Fact]
    public void The_enemy_never_winds_at_rate_zero()
    {
        var b = Bind(enemyRate: 0f);
        Assert.Equal(ClashBindStep.None, Wind(b, 0f, 30f));
    }

    [Fact]
    public void Ninety_degrees_against_the_forearm_wins()
    {
        var b = Bind();
        Assert.Equal(ClashBindStep.None, b.Tick(Frame, 0f, true, 89f));
        Assert.Equal(ClashBindStep.Levered, b.Tick(Frame, 0f, true, 90f));
    }

    [Fact]
    public void The_player_wins_a_tie_in_the_same_frame()
    {
        var b = new ClashBind(270f, 90f, enemyRate: 270f / Frame, contactGrace: 0.3f);
        Assert.Equal(ClashBindStep.WoundOut, b.Tick(Frame, 300f, true, 0f));
    }

    [Fact]
    public void Once_decided_nothing_more_happens()
    {
        var b = Bind(enemyRate: 0f);
        Wind(b, 360f, 1f);
        Assert.Equal(ClashBindStep.None, b.Tick(Frame, 360f, true, 120f));
    }

    [Fact]
    public void The_advantage_shows_who_is_closer_to_winning()
    {
        var b = Bind(enemyRate: 0f);
        Assert.Equal(0f, b.Advantage);
        Wind(b, 135f, 1f);
        Assert.Equal(0.5f, b.Advantage, 1);

        var e = Bind(enemyRate: 135f);
        Wind(e, 0f, 1f);
        Assert.Equal(-0.5f, e.Advantage, 1);

        var l = Bind(enemyRate: 0f);
        l.Tick(Frame, 0f, true, 45f);
        Assert.Equal(0.5f, l.Advantage, 1);
    }

    [Fact]
    public void Defaults()
    {
        Assert.Equal(270f, ClashBindSettings.WindAngle.Default);
        Assert.Equal(90f, ClashBindSettings.LeverAngle.Default);
        Assert.Equal(60f, ClashBindSettings.EnemyWindSpeed.Default);
        Assert.Equal(100f, ClashSettings.WeaponWeight.Default);
        Assert.Equal(200f, ClashSettings.WeaponWeight.Max);
    }
}
