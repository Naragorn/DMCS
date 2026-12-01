using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

/// <summary>
/// Headset run 2026-11-28, 26 criticals that could have cut: 4 cut (2 heads, a neck, an arm), 17 "Blunt hit" and 1
/// "Pierce hit" with the katana in hand, 3 hands and 1 torso "the game refused".
/// </summary>
public class CriticalCutTests
{
    [Fact]
    public void A_slash_cuts()
    {
        Assert.True(CriticalRule.Cuts(true, true, slash: true, bluntByEdge: false));
    }

    [Fact]
    public void A_blunt_contact_of_a_cutting_edge_cuts_too()
    {
        // The game calls a blade's contact Blunt when it does not bite (angle, a later contact of the swing).
        Assert.True(CriticalRule.Cuts(true, true, slash: false, bluntByEdge: true));
    }

    [Fact]
    public void A_blunt_hit_without_an_edge_does_not_cut()
    {
        // Mace, pommel, fist, kick (user 2026-11-26: a punch must not take a head off).
        Assert.False(CriticalRule.Cuts(true, true, slash: false, bluntByEdge: false));
    }

    [Fact]
    public void Nothing_cuts_with_dismember_off_or_without_a_part()
    {
        Assert.False(CriticalRule.Cuts(false, true, true, true));
        Assert.False(CriticalRule.Cuts(true, false, true, true));
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public void Only_a_blunt_contact_by_the_edge_counts_as_the_edge(bool blunt, bool touchesEdge, bool expected)
    {
        // A stab (Pierce) with the blade is no blunt contact: it does not cut a limb off.
        Assert.Equal(expected, CriticalRule.BluntByEdge(blunt, touchesEdge));
    }

    [Fact]
    public void The_hit_part_is_cut_when_the_game_allows_it()
    {
        Assert.Equal(CutAt.Part, CriticalRule.CutTarget(partSliceable: true, hasParent: true, parentSliceable: true));
        Assert.Equal(CutAt.Part, CriticalRule.CutTarget(partSliceable: true, hasParent: false, parentSliceable: false));
    }

    [Fact]
    public void A_hand_is_cut_at_the_part_above_as_the_game_itself_does()
    {
        // Damager.cs: hitRagdollPart.sliceAllowed, else parentPart.sliceAllowed.
        Assert.Equal(CutAt.Parent, CriticalRule.CutTarget(partSliceable: false, hasParent: true, parentSliceable: true));
    }

    [Fact]
    public void A_torso_is_not_cut()
    {
        Assert.Equal(CutAt.None, CriticalRule.CutTarget(partSliceable: false, hasParent: true, parentSliceable: false));
        Assert.Equal(CutAt.None, CriticalRule.CutTarget(partSliceable: false, hasParent: false, parentSliceable: true));
    }
}

/// <summary>Nadi 2026-12-01: the cut's chance in the menu, so players can choose fewer severed limbs (more realism).</summary>
public class DismemberChanceTests
{
    [Theory]
    [InlineData(100, 0.999f, true)]
    [InlineData(100, 0f, true)]
    [InlineData(0, 0f, false)]
    [InlineData(0, 0.5f, false)]
    [InlineData(50, 0.49f, true)]
    [InlineData(50, 0.5f, false)]
    [InlineData(25, 0.2f, true)]
    [InlineData(25, 0.3f, false)]
    public void The_cut_happens_by_its_chance(int chancePercent, float roll, bool cuts)
    {
        Assert.Equal(cuts, CriticalRule.CutRolls(chancePercent, roll));
    }
}

