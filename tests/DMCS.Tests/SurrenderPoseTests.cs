using System.Linq;
using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

/// <summary>Step 4c, surrender poses (player wish 2026-12-04): which way a beaten enemy gives up, and its stand-up.</summary>
public class SurrenderPoseTests
{
    private static SurrenderChoice[] Choices(int kneel, int lookUp, int cower, bool lookUpLoaded = true, bool cowerLoaded = true) =>
        new[]
        {
            new SurrenderChoice(SurrenderPose.Kneel, kneel, true),
            new SurrenderChoice(SurrenderPose.KneelLookingUp, lookUp, lookUpLoaded),
            new SurrenderChoice(SurrenderPose.Cower, cower, cowerLoaded),
        };

    [Fact]
    public void Defaults_GiveEveryPoseTheSameWeight()
    {
        Assert.Equal(5, SurrenderSettings.DefaultKneelWeight);
        Assert.Equal(5, SurrenderSettings.DefaultLookingUpWeight);
        Assert.Equal(5, SurrenderSettings.DefaultCowerWeight);
        Assert.Equal(Enumerable.Range(0, 11), SurrenderSettings.WeightValues());
    }

    [Fact]
    public void MenuNames_AreUnique_AndKeepTheOldKneelRowsApart()
    {
        var names = new[] { SurrenderSettings.KneelWeightName, SurrenderSettings.LookingUpWeightName, SurrenderSettings.CowerWeightName,
            AdrenalineSettings.KneelEnabledName, AdrenalineSettings.KneelDeathChanceName };
        Assert.Equal(names.Length, names.Distinct().Count());
    }

    [Theory]
    [InlineData(0.0, SurrenderPose.Kneel)]
    [InlineData(0.32, SurrenderPose.Kneel)]
    [InlineData(0.34, SurrenderPose.KneelLookingUp)]
    [InlineData(0.65, SurrenderPose.KneelLookingUp)]
    [InlineData(0.67, SurrenderPose.Cower)]
    [InlineData(0.999, SurrenderPose.Cower)]
    public void EqualWeights_SplitTheRollInThirds(double roll, SurrenderPose expected)
    {
        Assert.Equal(expected, SurrenderPoseRule.Pick(Choices(5, 5, 5), roll));
    }

    [Theory]
    [InlineData(0.0, SurrenderPose.Kneel)]
    [InlineData(0.09, SurrenderPose.Kneel)]
    [InlineData(0.11, SurrenderPose.Cower)]
    [InlineData(0.99, SurrenderPose.Cower)]
    public void Weights_AreShares_ADisabledPoseIsNeverPicked(double roll, SurrenderPose expected)
    {
        // Kneel 1, Looking Up 0 (off), Cower 9: 10 % kneel, 90 % cower, never looking up.
        Assert.Equal(expected, SurrenderPoseRule.Pick(Choices(1, 0, 9), roll));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.5)]
    [InlineData(0.999)]
    public void OnlyOnePoseOn_IsAlwaysThatPose(double roll)
    {
        Assert.Equal(SurrenderPose.Cower, SurrenderPoseRule.Pick(Choices(0, 0, 3), roll));
        Assert.Equal(SurrenderPose.KneelLookingUp, SurrenderPoseRule.Pick(Choices(0, 10, 0), roll));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.7)]
    public void AllOff_FallsBackToTheClassicKneel(double roll)
    {
        Assert.Equal(SurrenderPose.Kneel, SurrenderPoseRule.Pick(Choices(0, 0, 0), roll));
    }

    [Fact]
    public void NegativeWeights_CountAsOff()
    {
        Assert.Equal(SurrenderPose.Cower, SurrenderPoseRule.Pick(Choices(-3, -1, 2), 0.0));
        Assert.Equal(SurrenderPose.Kneel, SurrenderPoseRule.Pick(Choices(-3, -1, -2), 0.5));
    }

    [Fact]
    public void APoseWhoseAnimationIsNotLoaded_IsSkipped()
    {
        // Looking Up's loop clip is DMCS's own load: until it is there, its share goes to the others.
        Assert.Equal(SurrenderPose.Cower, SurrenderPoseRule.Pick(Choices(0, 5, 5, lookUpLoaded: false), 0.1));
        Assert.Equal(SurrenderPose.Kneel, SurrenderPoseRule.Pick(Choices(5, 5, 5, lookUpLoaded: false), 0.49));
        Assert.Equal(SurrenderPose.Cower, SurrenderPoseRule.Pick(Choices(5, 5, 5, lookUpLoaded: false), 0.51));
    }

    [Fact]
    public void OnlyUnloadedPosesOn_FallsBackToTheClassicKneel()
    {
        Assert.Equal(SurrenderPose.Kneel, SurrenderPoseRule.Pick(Choices(0, 5, 5, lookUpLoaded: false, cowerLoaded: false), 0.5));
    }

    [Fact]
    public void NoChoices_FallsBackToTheClassicKneel()
    {
        Assert.Equal(SurrenderPose.Kneel, SurrenderPoseRule.Pick(null, 0.5));
        Assert.Equal(SurrenderPose.Kneel, SurrenderPoseRule.Pick(new SurrenderChoice[0], 0.5));
    }

    [Theory]
    [InlineData(-0.5, SurrenderPose.Kneel)]
    [InlineData(1.0, SurrenderPose.Cower)]
    [InlineData(7.0, SurrenderPose.Cower)]
    [InlineData(double.NaN, SurrenderPose.Kneel)]
    public void ARollOutsideZeroToOne_StaysOnTheEnds(double roll, SurrenderPose expected)
    {
        Assert.Equal(expected, SurrenderPoseRule.Pick(Choices(5, 5, 5), roll));
    }

    [Theory]
    [InlineData(SurrenderPose.Kneel, "Kneel")]
    [InlineData(SurrenderPose.KneelLookingUp, "Kneel Looking Up")]
    [InlineData(SurrenderPose.Cower, "Cower")]
    public void Names_ForTheLog(SurrenderPose pose, string name)
    {
        Assert.Equal(name, SurrenderPoseRule.Name(pose));
    }

    [Theory]
    [InlineData(10f, 2.77f, 12.77f)]
    [InlineData(10f, 0f, 10f)]
    [InlineData(10f, -1f, 10f)]
    [InlineData(10f, float.NaN, 10f)]
    public void TheBrainWakesWhenTheStandUpClipIsOver(float now, float endClip, float expected)
    {
        Assert.Equal(expected, SurrenderTiming.BrainWakesAt(now, endClip), 3);
    }

    [Fact]
    public void ADelayedStandUpKeepsItsOwnBrainPausedUntilTheClipFinishes()
    {
        var queue = new StandUpQueue<int>();
        queue.Add(1, SurrenderTiming.BrainWakesAt(10f, 2.77f));
        queue.Add(2, SurrenderTiming.BrainWakesAt(10f, 2.77f));
        Assert.Empty(queue.TakeDue(10.1f, _ => false));
        // A late start left the first enemy only 22% through the End clip at the nominal deadline.
        Assert.Equal(new[] { 2 }, queue.TakeDue(12.78f, id => id == 1));
        Assert.True(queue.Contains(1));
        Assert.Equal(new[] { 1 }, queue.TakeDue(14.98f, _ => false));
        Assert.Empty(queue.TakeDue(15f, _ => false));
    }

    [Fact]
    public void StandUpQueue_WakesOnlyWhatIsDue()
    {
        var queue = new StandUpQueue<int>();
        queue.Add(1, 12f);
        queue.Add(2, 14f);

        Assert.Empty(queue.TakeDue(11.9f));
        Assert.Equal(new[] { 1 }, queue.TakeDue(12f));
        Assert.True(queue.Contains(2));
        Assert.False(queue.Contains(1));
        Assert.Equal(new[] { 2 }, queue.TakeDue(20f));
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public void StandUpQueue_ASecondSurrenderCancelsThePendingWake()
    {
        // It gives up again while still standing up (a clash win right after): the old wake must not start its brain mid-pose.
        var queue = new StandUpQueue<int>();
        queue.Add(1, 12f);

        Assert.True(queue.Cancel(1));
        Assert.False(queue.Cancel(1));
        Assert.Empty(queue.TakeDue(20f));
    }

    [Fact]
    public void StandUpQueue_AddAgain_KeepsTheLaterTime()
    {
        var queue = new StandUpQueue<int>();
        queue.Add(1, 12f);
        queue.Add(1, 15f);

        Assert.Empty(queue.TakeDue(13f));
        Assert.Equal(new[] { 1 }, queue.TakeDue(15f));
    }

    [Fact]
    public void StandUpQueue_TakeAll_WakesEveryone_ForFeatureOffAndLevelUnload()
    {
        var queue = new StandUpQueue<int>();
        queue.Add(1, 12f);
        queue.Add(2, 99f);

        Assert.Equal(new[] { 1, 2 }, queue.TakeAll().OrderBy(k => k));
        Assert.Equal(0, queue.Count);
        Assert.Empty(queue.TakeAll());
    }

    [Fact]
    public void RunningIntoCower_SeparatesTheStrideFromAHeadSnap()
    {
        var watch = new PoseSnapWatch();
        watch.Sample(0d, 0f, 1.6f, 0f, 0f, 0f, 0f);
        // The NPC travels 8 cm in 20 ms while the head lowers by 2 cm.
        Assert.Equal(0f, watch.Sample(.020, .08f, 1.58f, 0f, .08f, 0f, 0f));
        Assert.True(watch.FastestSpeed > 4f);

        // The same stride must not hide a head jump in the opposite direction,
        // even if the two movements almost cancel out in world coordinates.
        Assert.Equal(.07f, watch.Sample(.040, .09f, 1.58f, 0f, .16f, 0f, 0f), 3);
    }

    [Fact]
    public void LookingBackAtCower_StillDetectsTheMissedBoneUpdates()
    {
        var watch = new PoseSnapWatch();
        watch.Sample(1.844, 8.657f, 1.623f, .003f, 8.631f, .07f, .007f);
        var jump = watch.Sample(1.855, 8.421f, 1.305f, -.063f, 8.631f, .07f, .007f);
        Assert.InRange(jump, .40f, .41f);
    }

    [Fact]
    public void RenderedHead_UsesTheIntervalBetweenPosesEvenWhenAFrameStalls()
    {
        var watch = new PoseSnapWatch();
        watch.Sample(10.000, 0f, 1f, 0f);
        Assert.Equal(0f, watch.Sample(10.060, 0f, 1.07f, 0f));
        Assert.Equal(0f, watch.Sample(10.066, 0f, 1.08f, 0f));
        Assert.Equal(1.667f, watch.FastestSpeed, 3);

        // A genuine seven-centimetre jump in six milliseconds must still trigger.
        Assert.Equal(.07f, watch.Sample(10.072, 0f, 1.15f, 0f), 3);
        Assert.Equal(.006f, watch.SampleSeconds, 4);
    }

    [Fact]
    public void SnapWatch_TheFirstSampleIsNeverASnap()
    {
        var watch = new PoseSnapWatch();
        Assert.Equal(0f, watch.Sample(0.016f, 0f, 1.7f, 0f));
    }

    [Fact]
    public void SnapWatch_AHeadSinkingAsTheKneelDoes_IsNoSnap()
    {
        // KneelingStart: the head goes down about 0.5 m in 2.77 s.
        var watch = new PoseSnapWatch();
        var y = 1.76f;
        watch.Sample(0d, 0f, y, 0f);
        for (var i = 0; i < 170; i++)
        {
            y -= 0.5f / 170f;
            Assert.Equal(0f, watch.Sample((i + 1) * 0.016, 0f, y, 0f));
        }
        Assert.InRange(watch.FastestSpeed, 0.1f, 0.3f);
    }

    [Fact]
    public void SnapWatch_AHeadJumpingInOneFrame_IsASnap()
    {
        var watch = new PoseSnapWatch();
        watch.Sample(0d, 0f, 1.27f, 0f);

        var jump = watch.Sample(0.016, 0f, 1.70f, 0f);

        Assert.Equal(0.43f, jump, 3);
        Assert.True(watch.FastestSpeed > PoseSnapWatch.MaxSpeed);
    }

    [Fact]
    public void SnapWatch_AFastButTinyMove_IsNoSnap()
    {
        // 3 cm in a 5 ms frame is 6 m/s, but too small to see as a jump.
        var watch = new PoseSnapWatch();
        watch.Sample(0d, 0f, 1.5f, 0f);
        Assert.Equal(0f, watch.Sample(0.005f, 0.03f, 1.5f, 0f));
    }

    [Fact]
    public void SnapWatch_APausedFrame_IsNotJudged_ButMovesTheReference()
    {
        var watch = new PoseSnapWatch();
        watch.Sample(0d, 0f, 1.5f, 0f);
        Assert.Equal(0f, watch.Sample(0f, 0f, 1.0f, 0f));
        Assert.Equal(0f, watch.Sample(0.016f, 0f, 1.0f, 0f));
    }

    [Fact]
    public void SnapWatch_Reset_ForgetsTheLastSample()
    {
        var watch = new PoseSnapWatch();
        watch.Sample(0d, 0f, 1.7f, 0f);
        watch.Reset();
        Assert.Equal(0f, watch.Sample(0.016f, 0f, 0.5f, 0f));
        Assert.Equal(0f, watch.FastestSpeed);
    }
}
