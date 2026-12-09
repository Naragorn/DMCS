using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

// Swing End Disarm (Nadi 2026-12-04): at the end of a big enemy swing, or while it still holds the swing's end, a hit on its
// blade at 3 m/s or more knocks it out of its hand. Wide swings only (by the blade's arc, not the wind-up); part of Disarm Strike (its skill and master switch).
public class SwingEndDisarmTests
{
    private static SwingEndContact Contact(
        bool enabled = true, bool playerWeapon = true, bool enemyWeapon = true, bool deadOrPlayer = false,
        bool keepsShield = false, bool inLock = false, bool coolingDown = false, bool inSwingEnd = true, float speed = 3f,
        float minSpeed = 3f, float roll = 0f, float chance = 1f) =>
        new SwingEndContact(enabled, playerWeapon, enemyWeapon, deadOrPlayer, keepsShield, inLock, coolingDown, inSwingEnd, speed, minSpeed, roll, chance);

    [Theory]
    [InlineData(0.74f, 0.75f, SwingEndDecision.Disarm)]
    [InlineData(0.75f, 0.75f, SwingEndDecision.ChanceFailed)]
    [InlineData(0.99f, 1f, SwingEndDecision.Disarm)]
    [InlineData(0f, 0f, SwingEndDecision.ChanceFailed)]
    public void Chance_DecidesAHardEnoughHitAtASwingsEnd(float roll, float chance, SwingEndDecision expected) =>
        Assert.Equal(expected, SwingEndRule.Decide(Contact(roll: roll, chance: chance)));

    [Fact]
    public void Chance_IsNotRolledForATooSlowHitOrTheSameContact()
    {
        Assert.Equal(SwingEndDecision.TooSlow, SwingEndRule.Decide(Contact(speed: 2.9f, roll: 0.9f, chance: 0.5f)));
        Assert.Equal(SwingEndDecision.Cooldown, SwingEndRule.Decide(Contact(coolingDown: true, roll: 0.9f, chance: 0.5f)));
        Assert.Equal(SwingEndDecision.NotInSwingEnd, SwingEndRule.Decide(Contact(inSwingEnd: false, roll: 0.9f, chance: 0.5f)));
    }

    [Fact]
    public void AFailedChance_IsLogged() => Assert.False(SwingEndRule.IsQuiet(SwingEndDecision.ChanceFailed, 5f, 3f));

    [Fact]
    public void AHitAtTheMinSpeed_OnABigSwingsEnd_Disarms() =>
        Assert.Equal(SwingEndDecision.Disarm, SwingEndRule.Decide(Contact()));

    [Fact]
    public void TheRefusals_ComeInOrder()
    {
        Assert.Equal(SwingEndDecision.Disabled, SwingEndRule.Decide(Contact(enabled: false, playerWeapon: false)));
        Assert.Equal(SwingEndDecision.NotPlayerWeapon, SwingEndRule.Decide(Contact(playerWeapon: false, enemyWeapon: false)));
        Assert.Equal(SwingEndDecision.NotEnemyWeapon, SwingEndRule.Decide(Contact(enemyWeapon: false, deadOrPlayer: true)));
        Assert.Equal(SwingEndDecision.EnemyDeadOrPlayer, SwingEndRule.Decide(Contact(deadOrPlayer: true, keepsShield: true)));
        Assert.Equal(SwingEndDecision.KeepsShield, SwingEndRule.Decide(Contact(keepsShield: true, inLock: true)));
        Assert.Equal(SwingEndDecision.InLock, SwingEndRule.Decide(Contact(inLock: true, inSwingEnd: false)));
        Assert.Equal(SwingEndDecision.NotInSwingEnd, SwingEndRule.Decide(Contact(inSwingEnd: false, speed: 0f)));
        Assert.Equal(SwingEndDecision.TooSlow, SwingEndRule.Decide(Contact(speed: 2.99f, coolingDown: true)));
        Assert.Equal(SwingEndDecision.Cooldown, SwingEndRule.Decide(Contact(coolingDown: true)));
    }

    [Theory]
    [InlineData(SwingEndDecision.Disabled, 5f, true)]
    [InlineData(SwingEndDecision.NotPlayerWeapon, 5f, true)]
    [InlineData(SwingEndDecision.NotEnemyWeapon, 5f, true)]
    [InlineData(SwingEndDecision.EnemyDeadOrPlayer, 5f, true)]
    [InlineData(SwingEndDecision.Cooldown, 5f, true)]
    [InlineData(SwingEndDecision.NotInSwingEnd, 2.9f, true)]
    [InlineData(SwingEndDecision.NotInSwingEnd, 3f, false)]
    [InlineData(SwingEndDecision.KeepsShield, 5f, false)]
    [InlineData(SwingEndDecision.InLock, 5f, false)]
    [InlineData(SwingEndDecision.TooSlow, 1f, false)]
    [InlineData(SwingEndDecision.Disarm, 5f, false)]
    public void OnlyTheRefusalsThatTellSomething_AreLogged(SwingEndDecision decision, float speed, bool quiet) =>
        Assert.Equal(quiet, SwingEndRule.IsQuiet(decision, speed, 3f));

    private static SwingEndTracker<int> WideSwing(float arc = 120f)
    {
        var t = new SwingEndTracker<int>();
        t.WindUp(1);
        t.Attack(1);
        t.Widen(1, arc);
        return t;
    }

    [Fact]
    public void AWideSwing_IsOpenFromItsFollowThrough_UntilTheHoldAfterItsEnd()
    {
        var t = WideSwing();
        Assert.False(t.InSwingEnd(1, 0f, 0.5f, 90f));
        t.FollowThrough(1, 9f);
        Assert.True(t.InSwingEnd(1, 10f, 0.5f, 90f));
        t.End(1, 10f);
        Assert.True(t.InSwingEnd(1, 10.5f, 0.5f, 90f));
        Assert.False(t.InSwingEnd(1, 10.51f, 0.5f, 90f));
    }

    [Fact]
    public void ANarrowSwing_NeverOpens()
    {
        var t = WideSwing(arc: 89f);
        t.FollowThrough(1, 0f);
        Assert.False(t.InSwingEnd(1, 0f, 0.5f, 90f));
        t.End(1, 0f);
        Assert.False(t.InSwingEnd(1, 0f, 0.5f, 90f));
    }

    [Fact]
    public void TheArc_IsTheWidestAngle_AndKeepsGrowingThroughTheFollowThrough()
    {
        // A swing that becomes wide only in its follow-through opens then; coming back does not narrow it.
        var t = WideSwing(arc: 60f);
        t.FollowThrough(1, 0f);
        Assert.False(t.InSwingEnd(1, 0.1f, 0.5f, 90f));
        t.Widen(1, 100f);
        Assert.True(t.InSwingEnd(1, 0.2f, 0.5f, 90f));
        t.Widen(1, 20f);
        Assert.Equal(100f, t.Arc(1), 3);
    }

    [Fact]
    public void AnUnknownSwing_StaysZero()
    {
        var t = new SwingEndTracker<int>();
        t.Widen(2, 30f);
        Assert.Equal(0f, t.Arc(2));
    }

    [Fact]
    public void AFollowThroughWithoutEnd_ClosesAfterItsGuard()
    {
        var t = WideSwing();
        t.FollowThrough(1, 0f);
        Assert.True(t.InSwingEnd(1, SwingEndTracker<int>.MaxFollowThrough, 0.5f, 90f));
        Assert.False(t.InSwingEnd(1, SwingEndTracker<int>.MaxFollowThrough + 0.01f, 0.5f, 90f));
    }

    [Fact]
    public void AComboEndingTwice_HoldsFromItsLastEnd()
    {
        var t = WideSwing();
        t.FollowThrough(1, 0f);
        t.End(1, 1f);
        t.End(1, 1.3f);
        Assert.True(t.InSwingEnd(1, 1.8f, 0.5f, 90f));
        Assert.False(t.InSwingEnd(1, 1.81f, 0.5f, 90f));
    }

    [Fact]
    public void ACancelledSwing_Closes()
    {
        var t = WideSwing();
        t.FollowThrough(1, 0f);
        t.Cancel(1);
        Assert.False(t.InSwingEnd(1, 0f, 0.5f, 90f));
    }

    [Fact]
    public void ANewWindUp_ClosesTheLastSwingsEnd()
    {
        var t = WideSwing();
        t.FollowThrough(1, 0f);
        t.End(1, 0f);
        t.WindUp(1);
        Assert.False(t.InSwingEnd(1, 0.1f, 0.5f, 90f));
    }

    [Fact]
    public void AnEndWithoutAFollowThrough_DoesNotOpen()
    {
        // The game raises End without FollowThrough when the attack stopped early (BrainModuleMelee.StopAttack).
        var t = WideSwing();
        t.End(1, 0f);
        Assert.False(t.InSwingEnd(1, 0f, 0.5f, 90f));
    }

    [Fact]
    public void Stages_WithoutAStrike_AndUnknownNpcs_StayClosed()
    {
        var t = new SwingEndTracker<int>();
        t.FollowThrough(2, 0f);
        t.End(2, 0f);
        Assert.False(t.InSwingEnd(2, 0f, 0.5f, 0f));
        Assert.False(t.InSwingEnd(3, 0f, 0.5f, 0f));
    }

    [Fact]
    public void Forget_AndClear_CloseIt()
    {
        var t = WideSwing();
        t.FollowThrough(1, 0f);
        t.Forget(1);
        Assert.False(t.InSwingEnd(1, 0f, 0.5f, 90f));
        t = WideSwing();
        t.FollowThrough(1, 0f);
        t.Clear();
        Assert.False(t.InSwingEnd(1, 0f, 0.5f, 90f));
    }

    [Fact]
    public void AHoldOfZero_EndsWithTheSwing()
    {
        var t = WideSwing();
        t.FollowThrough(1, 4f);
        t.End(1, 5f);
        Assert.True(t.InSwingEnd(1, 5f, 0f, 90f));
        Assert.False(t.InSwingEnd(1, 5.01f, 0f, 90f));
    }

    [Fact]
    public void ASwing_IsFollowed_FromItsStrike_UntilItsHoldEnds()
    {
        var t = new SwingEndTracker<int>();
        Assert.False(t.IsFollowed(1, 0f, 0.5f));
        t.Attack(1);
        Assert.True(t.IsFollowed(1, 0f, 0.5f));
        t.FollowThrough(1, 1f);
        Assert.True(t.IsFollowed(1, 1.5f, 0.5f));
        t.End(1, 2f);
        Assert.True(t.IsFollowed(1, 2.5f, 0.5f));
        Assert.False(t.IsFollowed(1, 2.6f, 0.5f));
    }

    [Fact]
    public void ASwing_IsSwinging_FromItsStrike_UntilItsEnd_NotInItsHold()
    {
        // Overswing's pull is read only while the swing moves: in the hold after it the player's own hit or shove moves the
        // blade (harness 2026-12-05: a shove against the swing re-aimed the pull and threw the dummy).
        var t = new SwingEndTracker<int>();
        Assert.False(t.IsSwinging(1));
        t.Attack(1);
        Assert.True(t.IsSwinging(1));
        t.FollowThrough(1, 1f);
        Assert.True(t.IsSwinging(1));
        t.End(1, 2f);
        Assert.False(t.IsSwinging(1));
        t.WindUp(1);
        Assert.False(t.IsSwinging(1));
    }

    [Fact]
    public void Defaults_OnAt3MetresPerSecond()
    {
        Assert.True(SwingEndSettings.DefaultEnabled);
        Assert.Equal(3f, SwingEndSettings.MinSpeed.Default, 3);
        Assert.Equal(100f, SwingEndSettings.Chance.Default, 3);
        Assert.Equal(0.5f, SwingEndSettings.Hold.Default, 3);
        Assert.Equal(100f, SwingEndSettings.MinArc.Default, 3);
        Assert.All(SwingEndSettings.Sliders, s => Assert.InRange(s.Default, s.Min, s.Max));
    }
}
