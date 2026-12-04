using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

/// <summary>
/// Headset run 2026-11-28, lock with HumanMale25: a kick at 7.3 m/s 4.9 s into the lock threw the enemy 1.8 m off, the lock
/// went on and was "won" a second later. A hit on the locked enemy now ends the lock without winner.
/// </summary>
public class ClashInterruptTests
{
    [Theory]
    [InlineData(HitSource.PlayerBody)]
    [InlineData(HitSource.HeldWeapon)]
    [InlineData(HitSource.PlayerThrown)]
    [InlineData(HitSource.PlayerSpell)]
    public void A_player_hit_on_the_locked_enemy_ends_the_lock(HitSource source)
    {
        Assert.True(ClashRules.Interrupts(locked: true, hitsLockedEnemy: true, source, byLockedWeapon: false));
    }

    [Fact]
    public void The_locked_blade_touching_the_enemy_does_not_end_it()
    {
        Assert.False(ClashRules.Interrupts(true, true, HitSource.HeldWeapon, byLockedWeapon: true));
    }

    [Fact]
    public void A_hit_on_someone_else_does_not_end_it()
    {
        Assert.False(ClashRules.Interrupts(true, hitsLockedEnemy: false, HitSource.PlayerBody, false));
    }

    [Fact]
    public void A_hit_that_is_not_the_players_does_not_end_it()
    {
        Assert.False(ClashRules.Interrupts(true, true, HitSource.NotPlayer, false));
    }

    [Fact]
    public void Nothing_to_end_without_a_lock()
    {
        Assert.False(ClashRules.Interrupts(locked: false, true, HitSource.PlayerBody, false));
    }

    // The enemy blade runs along X through the origin; the player stands at -Z.
    private static readonly Vec3 Axis = new Vec3(1f, 0f, 0f);
    private static readonly Vec3 Player = new Vec3(0f, -0.3f, -1f);

    [Fact]
    public void A_blade_on_the_players_side_is_in_front()
    {
        var side = ClashGeometry.SideOfBlade(Vec3.Zero, Axis, Player, new Vec3(0.2f, 0f, -0.05f));
        Assert.True(side.HasValue && side.Value > 0f);
    }

    [Fact]
    public void A_blade_past_the_enemy_blade_is_behind_by_its_distance()
    {
        // Straight behind along the player's direction, square to the blade: 0.3/1 down-forward normal, 5 cm along it.
        var normal = new Vec3(0f, -0.3f, -1f) * (1f / new Vec3(0f, -0.3f, -1f).Length);
        var side = ClashGeometry.SideOfBlade(Vec3.Zero, Axis, Player, normal * -0.05f);
        Assert.Equal(-0.05f, side.Value, 4);
    }

    [Fact]
    public void Sliding_along_the_enemy_blade_changes_nothing()
    {
        var a = ClashGeometry.SideOfBlade(Vec3.Zero, Axis, Player, new Vec3(0f, 0f, -0.04f));
        var b = ClashGeometry.SideOfBlade(Vec3.Zero, Axis, Player, new Vec3(0.5f, 0f, -0.04f));
        Assert.Equal(a.Value, b.Value, 4);
    }

    [Fact]
    public void No_side_when_the_blade_points_at_the_player()
    {
        Assert.Null(ClashGeometry.SideOfBlade(Vec3.Zero, Axis, new Vec3(-2f, 0f, 0f), new Vec3(0f, 0f, 0.1f)));
        Assert.Null(ClashGeometry.SideOfBlade(Vec3.Zero, Vec3.Zero, Player, new Vec3(0f, 0f, 0.1f)));
    }

    [Fact]
    public void The_closest_point_of_a_blade_is_clamped_to_it()
    {
        var a = new Vec3(0f, 0f, 0f);
        var b = new Vec3(1f, 0f, 0f);
        Assert.Equal(0.4f, ClashGeometry.ClosestOnSegment(new Vec3(0.4f, 0.3f, 0f), a, b).X, 4);
        Assert.Equal(1f, ClashGeometry.ClosestOnSegment(new Vec3(3f, 0.3f, 0f), a, b).X, 4);
        Assert.Equal(0f, ClashGeometry.ClosestOnSegment(new Vec3(-3f, 0.3f, 0f), a, b).X, 4);
        Assert.Equal(0f, ClashGeometry.ClosestOnSegment(new Vec3(3f, 0.3f, 0f), a, a).X, 4);
    }

    [Fact]
    public void Behind_starts_past_the_blades_thickness_and_ends_once_clearly_in_front()
    {
        Assert.False(ClashFront.IsBehind(-0.01f));
        Assert.True(ClashFront.IsBehind(-0.03f));
        Assert.False(ClashFront.IsBackInFront(0f));
        Assert.True(ClashFront.IsBackInFront(0.02f));
        Assert.False(ClashFront.IsBehind(null));
        Assert.False(ClashFront.IsBackInFront(null));
    }

    [Theory]
    [InlineData(-0.03f, false, true)]
    [InlineData(-0.03f, true, false)]
    [InlineData(-0.01f, false, false)]
    [InlineData(0.05f, false, false)]
    public void LetsThrough_OnlyBehindAndApart(float side, bool touching, bool expected) =>
        Assert.Equal(expected, ClashFront.LetsThrough(side, touching));

    [Fact]
    public void LetsThrough_NeedsASide() => Assert.False(ClashFront.LetsThrough(null, false));

    [Fact]
    public void Keeping_the_blade_in_front_is_on_by_default()
    {
        Assert.True(ClashSettings.DefaultKeepInFront);
    }
}
