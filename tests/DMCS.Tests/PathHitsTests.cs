using System.Linq;
using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

/// <summary>The three Min Hits rows (Nadi 2026-12-04): a disarm on a path needs the Nth qualifying hit of that path in one stagger.</summary>
public class PathHitsTests
{
    private static DisarmHit Hand(int earlier = 0, int min = 1, bool staggered = true, bool grace = false, bool holds = true, float roll = 0f, float chance = 1f, bool require = true) =>
        new DisarmHit(true, true, HitSource.HeldWeapon, false, false, HitPart.RightHand, false, require, staggered, holds, roll, chance, grace, true, earlier, min);

    private static BodyHit Body(int earlier = 0, int min = 1, bool staggered = true, bool grace = false, bool droppable = true, float roll = 0f, float baseChance = 0f, float extra = 0.25f) =>
        new BodyHit(true, true, HitSource.HeldWeapon, false, false, HitPart.Other, false, staggered, droppable, earlier, roll, baseChance, extra, grace, min);

    private static BladeHitContact Blade(int earlier = 0, int min = 1, bool staggered = true, bool grace = false, bool cooling = false, float speed = 5f, float roll = 0f, float chance = 1f) =>
        new BladeHitContact(true, true, true, false, false, false, cooling, grace, speed, 3f, true, staggered, roll, chance, earlier, min);

    [Fact]
    public void Defaults_AreOneHandTwoBodyOneBlade_InARangeOfOneToFive()
    {
        Assert.Equal(1, PathHitSettings.DefaultHand);
        Assert.Equal(2, PathHitSettings.DefaultBody);
        Assert.Equal(1, PathHitSettings.DefaultBlade);
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, PathHitSettings.Values());
        Assert.All(new[] { PathHitSettings.DefaultHand, PathHitSettings.DefaultBody, PathHitSettings.DefaultBlade }, d => Assert.Contains(d, PathHitSettings.Values()));
    }

    [Theory]
    [InlineData(0, 1, true)]
    [InlineData(0, 2, false)]
    [InlineData(1, 2, true)]
    [InlineData(2, 2, true)]
    [InlineData(3, 5, false)]
    [InlineData(4, 5, true)]
    [InlineData(0, 0, true)]
    [InlineData(-3, 1, true)]
    public void Enough_IsHitNumberAtLeastMin(int earlier, int min, bool expected) => Assert.Equal(expected, PathHitSettings.Enough(earlier, min));

    [Theory]
    [InlineData(0, 3, DisarmDecision.TooFewHits)]
    [InlineData(1, 3, DisarmDecision.TooFewHits)]
    [InlineData(2, 3, DisarmDecision.Disarm)]
    [InlineData(5, 3, DisarmDecision.Disarm)]
    [InlineData(0, 1, DisarmDecision.Disarm)]
    public void Hand_BelowAtAboveN(int earlier, int min, DisarmDecision expected) => Assert.Equal(expected, DisarmRule.Decide(Hand(earlier, min)));

    [Theory]
    [InlineData(0, 3, BodyHitDecision.TooFewHits)]
    [InlineData(1, 3, BodyHitDecision.TooFewHits)]
    [InlineData(2, 3, BodyHitDecision.Drop)]
    [InlineData(6, 3, BodyHitDecision.Drop)]
    [InlineData(0, 1, BodyHitDecision.Drop)]
    public void Body_BelowAtAboveN(int earlier, int min, BodyHitDecision expected) => Assert.Equal(expected, BodyHitDropRule.Decide(Body(earlier, min, baseChance: 1f)).Decision);

    [Theory]
    [InlineData(0, 3, BladeHitDecision.TooFewHits)]
    [InlineData(1, 3, BladeHitDecision.TooFewHits)]
    [InlineData(2, 3, BladeHitDecision.Disarm)]
    [InlineData(5, 3, BladeHitDecision.Disarm)]
    [InlineData(0, 1, BladeHitDecision.Disarm)]
    public void Blade_BelowAtAboveN(int earlier, int min, BladeHitDecision expected) => Assert.Equal(expected, BladeHitRule.Decide(Blade(earlier, min)));

    [Fact]
    public void ATooEarlyHit_NeverRolls_EvenAtCertainChance()
    {
        Assert.Equal(DisarmDecision.TooFewHits, DisarmRule.Decide(Hand(0, 2, chance: 1f)));
        Assert.Equal(0f, BodyHitDropRule.Decide(Body(0, 2, baseChance: 1f)).Chance);
        Assert.Equal(BladeHitDecision.TooFewHits, BladeHitRule.Decide(Blade(0, 2, chance: 1f)));
    }

    [Fact]
    public void TheRollComesAfterTheGate_ChanceFailedOnlyFromTheNthHitOn()
    {
        Assert.Equal(DisarmDecision.ChanceFailed, DisarmRule.Decide(Hand(1, 2, roll: 0.9f, chance: 0.5f)));
        Assert.Equal(BodyHitDecision.ChanceFailed, BodyHitDropRule.Decide(Body(1, 2, roll: 0.9f, baseChance: 0.1f)).Decision);
        Assert.Equal(BladeHitDecision.ChanceFailed, BladeHitRule.Decide(Blade(1, 2, roll: 0.9f, chance: 0.5f)));
    }

    [Fact]
    public void TheDefaults_GiveBodyHitsZeroThenTwentyFiveThenFiftyPercent()
    {
        var baseChance = DisarmStrikeSettings.DefaultBodyHitDropChance / 100f;
        var extra = DisarmStrikeSettings.DefaultDropChancePerExtraHit / 100f;
        var min = PathHitSettings.DefaultBody;
        var chances = Enumerable.Range(0, 3).Select(e => BodyHitDropRule.Decide(Body(e, min, roll: 0.99f, baseChance: baseChance, extra: extra))).ToList();

        Assert.Equal(BodyHitDecision.TooFewHits, chances[0].Decision);
        Assert.Equal(BodyHitDecision.ChanceFailed, chances[1].Decision);
        Assert.Equal(0.25f, chances[1].Chance, 5);
        Assert.Equal(0.5f, chances[2].Chance, 5);
    }

    [Fact]
    public void ABodyHitWithMinOne_AtBaseZero_RollsAtZeroOnTheFirstHit()
    {
        var first = BodyHitDropRule.Decide(Body(0, 1, roll: 0f, baseChance: 0f));
        Assert.Equal(BodyHitDecision.ChanceFailed, first.Decision);
        Assert.Equal(0f, first.Chance);
    }

    [Fact]
    public void TheGateComesAfterTheGuards_NoCountForAHitThatWouldNotQualifyAnyway()
    {
        Assert.Equal(DisarmDecision.NotStaggered, DisarmRule.Decide(Hand(0, 3, staggered: false)));
        Assert.Equal(DisarmDecision.ParryGrace, DisarmRule.Decide(Hand(0, 3, grace: true)));
        Assert.Equal(DisarmDecision.NothingHeld, DisarmRule.Decide(Hand(0, 3, holds: false)));
        Assert.Equal(BodyHitDecision.NotStaggered, BodyHitDropRule.Decide(Body(0, 3, staggered: false)).Decision);
        Assert.Equal(BodyHitDecision.ParryGrace, BodyHitDropRule.Decide(Body(0, 3, grace: true)).Decision);
        Assert.Equal(BodyHitDecision.NothingToDrop, BodyHitDropRule.Decide(Body(0, 3, droppable: false)).Decision);
        Assert.Equal(BladeHitDecision.NotStaggered, BladeHitRule.Decide(Blade(0, 3, staggered: false)));
        Assert.Equal(BladeHitDecision.ParryGrace, BladeHitRule.Decide(Blade(0, 3, grace: true)));
        Assert.Equal(BladeHitDecision.Cooldown, BladeHitRule.Decide(Blade(0, 3, cooling: true)));
        Assert.Equal(BladeHitDecision.TooSlow, BladeHitRule.Decide(Blade(0, 3, speed: 1f)));
    }

    [Fact]
    public void WithoutStaggerRequired_TheHandGateStillCounts()
    {
        Assert.Equal(DisarmDecision.TooFewHits, DisarmRule.Decide(Hand(0, 2, staggered: false, require: false)));
        Assert.Equal(DisarmDecision.Disarm, DisarmRule.Decide(Hand(1, 2, staggered: false, require: false)));
    }

    [Fact]
    public void OnlyTooEarlyAndFailedHits_CountAsEarlierHits()
    {
        Assert.True(DisarmRule.CountsAsEarlierHit(DisarmDecision.TooFewHits));
        Assert.True(DisarmRule.CountsAsEarlierHit(DisarmDecision.ChanceFailed));
        Assert.True(BodyHitDropRule.CountsAsEarlierHit(BodyHitDecision.TooFewHits));
        Assert.True(BodyHitDropRule.CountsAsEarlierHit(BodyHitDecision.ChanceFailed));
        Assert.True(BladeHitRule.CountsAsEarlierHit(BladeHitDecision.TooFewHits));
        Assert.True(BladeHitRule.CountsAsEarlierHit(BladeHitDecision.ChanceFailed));
        Assert.False(DisarmRule.CountsAsEarlierHit(DisarmDecision.Disarm));
        Assert.False(DisarmRule.CountsAsEarlierHit(DisarmDecision.NothingHeld));
        Assert.False(BodyHitDropRule.CountsAsEarlierHit(BodyHitDecision.ParryGrace));
        Assert.False(BladeHitRule.CountsAsEarlierHit(BladeHitDecision.Cooldown));
        Assert.False(BladeHitRule.CountsAsEarlierHit(BladeHitDecision.Disarm));
    }

    [Fact]
    public void ATooEarlyBladeHit_StartsTheCooldown_SoOneContactIsOneHit() => Assert.True(BladeHitRule.StartsCooldown(BladeHitDecision.TooFewHits));

    [Fact]
    public void TooFewHits_IsLogged_NotQuiet()
    {
        Assert.False(DisarmRule.IsQuiet(DisarmDecision.TooFewHits));
        Assert.False(BodyHitDropRule.IsQuiet(BodyHitDecision.TooFewHits));
        Assert.False(BladeHitRule.IsQuiet(BladeHitDecision.TooFewHits));
    }

    [Fact]
    public void TheCount_RisesPerHit_AndAStaggerEndRestartsIt()
    {
        var counts = new PathHitCounts<int>();
        var inf = PathHitSettings.WindowSeconds(true);

        Assert.Equal(0, counts.Get(1, 0f, inf));
        counts.Add(1, 0f, inf);
        counts.Add(1, 50f, inf);
        Assert.Equal(2, counts.Get(1, 100f, inf));
        Assert.Equal(0, counts.Get(2, 100f, inf));

        counts.EndStaggers(id => id != 1);
        Assert.Equal(0, counts.Get(1, 100f, inf));
        Assert.Equal(0, counts.Count);
    }

    [Fact]
    public void EndStaggers_KeepsTheStaggered_AndForgetsTheRest()
    {
        var counts = new PathHitCounts<int>();
        counts.Add(1, 0f, 4f);
        counts.Add(2, 0f, 4f);
        counts.EndStaggers(id => id == 2);
        Assert.False(counts.Has(1));
        Assert.True(counts.Has(2));
    }

    [Fact]
    public void WithoutStagger_ACountLapsesAfterTheWindowWithoutAHit_AndRestartsFromOne()
    {
        var window = PathHitSettings.WindowSeconds(false);
        var counts = new PathHitCounts<int>();

        Assert.Equal(PathHitSettings.UnstaggeredWindowSeconds, window);
        counts.Add(1, 0f, window);
        counts.Add(1, window, window);
        Assert.Equal(2, counts.Get(1, window + 1f, window));
        Assert.Equal(0, counts.Get(1, (2 * window) + 1f, window));
        counts.Add(1, (2 * window) + 1f, window);
        Assert.Equal(1, counts.Get(1, (2 * window) + 1f, window));
    }

    [Fact]
    public void EndExpired_RemovesOnlyLapsedCounts()
    {
        var counts = new PathHitCounts<int>();
        counts.Add(1, 0f, 4f);
        counts.Add(2, 3f, 4f);
        counts.EndExpired(5f, 4f);
        Assert.False(counts.Has(1));
        Assert.True(counts.Has(2));
    }

    [Fact]
    public void ADisarm_Forgets_ThenTheNextStaggerStartsAtHitOne()
    {
        var counts = new PathHitCounts<int>();
        counts.Add(1, 0f, float.PositiveInfinity);
        counts.Forget(1);
        Assert.Equal(0, counts.Get(1, 1f, float.PositiveInfinity));
        counts.Add(1, 1f, float.PositiveInfinity);
        counts.Clear();
        Assert.Equal(0, counts.Count);
    }

    [Fact]
    public void TheWindow_IsNeverEndingWhileStaggerEndsTheCount() => Assert.True(float.IsPositiveInfinity(PathHitSettings.WindowSeconds(true)));
}
