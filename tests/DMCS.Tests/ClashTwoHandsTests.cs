using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

// Clash Enemy Both Hands (Nadi 2026-12-04): the enemy's free hand goes onto its handle from the flash to the end of the lock.
public class ClashTwoHandsTests
{
    [Theory]
    [InlineData(false, false, false, true, TwoHandsVerdict.Off)]
    [InlineData(true, true, false, true, TwoHandsVerdict.OffHandBusy)]
    [InlineData(true, false, true, true, TwoHandsVerdict.OffHandSteered)]
    [InlineData(true, false, false, false, TwoHandsVerdict.NoGripPose)]
    [InlineData(true, false, false, true, TwoHandsVerdict.Go)]
    public void Judge_NamesTheFirstReasonThatStopsIt(bool enabled, bool holds, bool steered, bool pose, TwoHandsVerdict expected) =>
        Assert.Equal(expected, ClashTwoHands.Judge(enabled, holds, steered, pose));

    [Fact]
    public void Judge_OffWins_OverEverythingElse() =>
        Assert.Equal(TwoHandsVerdict.Off, ClashTwoHands.Judge(false, true, true, false));

    [Theory]
    // Room towards the pommel: the off hand goes there (axis pointing away from the blade: +1).
    [InlineData(0f, 0.30f, 0.09f, 1f, 0.09f)]
    [InlineData(0f, 0.30f, 0.09f, -1f, -0.09f)]
    // Main hand already near the pommel end: towards the blade instead.
    [InlineData(0.10f, 0.30f, 0.09f, 1f, 0.01f)]
    [InlineData(-0.10f, 0.30f, 0.09f, -1f, -0.01f)]
    // Exactly at the end still fits.
    [InlineData(0.06f, 0.30f, 0.09f, 1f, 0.15f)]
    public void OffHandAxis_OnTheHandle_OneSpacingFromTheMainHand(float main, float length, float spacing, float pommel, float expected)
    {
        var (axis, onPommel) = ClashTwoHands.OffHandAxis(main, length, spacing, pommel);
        Assert.False(onPommel);
        Assert.Equal(expected, axis, 4);
    }

    [Theory]
    // The one-handed swords' point handle (SwordShortCommon: axis length 0).
    [InlineData(0f, 0f, 0.09f, 1f, 0.09f)]
    [InlineData(0f, 0f, 0.09f, -1f, -0.09f)]
    // A handle too short for both: the pommel, not towards the blade.
    [InlineData(0f, 0.12f, 0.09f, 1f, 0.09f)]
    // A negative length counts as none.
    [InlineData(0f, -1f, 0.09f, 1f, 0.09f)]
    public void OffHandAxis_NoRoom_CupsThePommel(float main, float length, float spacing, float pommel, float expected)
    {
        var (axis, onPommel) = ClashTwoHands.OffHandAxis(main, length, spacing, pommel);
        Assert.True(onPommel);
        Assert.Equal(expected, axis, 4);
    }

    [Fact]
    public void OffHandAxis_AnyNegativeSign_PointsTheOtherWay() =>
        Assert.Equal(-0.09f, ClashTwoHands.OffHandAxis(0f, 0.30f, 0.09f, -5f).Axis, 4);

    [Fact]
    public void OffHandAxis_NegativeSpacing_StaysAtTheMainHand() =>
        Assert.Equal(0.02f, ClashTwoHands.OffHandAxis(0.02f, 0.30f, -0.09f, 1f).Axis, 4);

    [Theory]
    [InlineData(0f, true, 0.075f, 0.15f, 0.5f)]
    [InlineData(0.9f, true, 0.075f, 0.15f, 1f)]
    [InlineData(1f, false, 0.075f, 0.15f, 0.5f)]
    [InlineData(0.1f, false, 0.075f, 0.15f, 0f)]
    // Blend 0: at once.
    [InlineData(0f, true, 0.01f, 0f, 1f)]
    [InlineData(1f, false, 0.01f, 0f, 0f)]
    // A negative frame time changes nothing.
    [InlineData(0.4f, true, -1f, 0.15f, 0.4f)]
    public void Weight_RisesAndFallsAtTheBlend(float from, bool holding, float elapsed, float blend, float expected) =>
        Assert.Equal(expected, ClashTwoHands.Weight(from, holding, elapsed, blend), 4);

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void LetGoAtOnce_OnlyWhenTheEnemyDied(bool alive, bool atOnce) =>
        Assert.Equal(atOnce, ClashTwoHands.LetGoAtOnce(alive));

    [Theory]
    [InlineData(true, true, true, true)]
    // The lock is over, the sword left the main hand, or the game took the off hand: the grip blends out.
    [InlineData(false, true, true, false)]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, false, false)]
    [InlineData(false, false, false, false)]
    public void Holds_OnlyInTheLockWithTheSwordInHandAndTheOffHandOurs(bool locked, bool mainHolds, bool offOurs, bool holds) =>
        Assert.Equal(holds, ClashTwoHands.Holds(locked, mainHolds, offOurs));

    [Fact]
    public void Defaults_OnWithAHandsWidthAndACalmBlend()
    {
        // On: the body turn (ClashBodyTurn) replaced the full-body IK whose chest jumped (2026-12-07).
        Assert.True(ClashTwoHandsSettings.DefaultEnabled);
        Assert.Equal(0.09f, ClashTwoHandsSettings.HandSpacing.Default, 3);
        Assert.Equal(0.35f, ClashTwoHandsSettings.Blend.Default, 3);
    }

    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(1f, 1f)]
    [InlineData(0.5f, 0.5f)]
    [InlineData(0.25f, 0.15625f)]
    [InlineData(0.75f, 0.84375f)]
    [InlineData(-1f, 0f)]
    [InlineData(2f, 1f)]
    public void Ease_IsSmoothstep_Clamped(float weight, float expected) =>
        Assert.Equal(expected, ClashTwoHands.Ease(weight), 5);

    [Fact]
    public void Ease_StartsAndEndsSlowly()
    {
        // The first and last tenth of the blend move the hand less than a tenth each: no jolt at either end.
        Assert.True(ClashTwoHands.Ease(0.1f) < 0.1f);
        Assert.True(1f - ClashTwoHands.Ease(0.9f) < 0.1f);
    }
}
