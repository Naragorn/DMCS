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
    public void SnapWatch_TheFirstSampleIsNeverASnap()
    {
        var watch = new PoseSnapWatch();
        Assert.Equal(0f, watch.Step(0f, 1.7f, 0f, 0.016f));
    }

    [Fact]
    public void SnapWatch_AHeadSinkingAsTheKneelDoes_IsNoSnap()
    {
        // KneelingStart: the head goes down about 0.5 m in 2.77 s.
        var watch = new PoseSnapWatch();
        var y = 1.76f;
        watch.Step(0f, y, 0f, 0.016f);
        for (var i = 0; i < 170; i++)
        {
            y -= 0.5f / 170f;
            Assert.Equal(0f, watch.Step(0f, y, 0f, 0.016f));
        }
        Assert.InRange(watch.FastestSpeed, 0.1f, 0.3f);
    }

    [Fact]
    public void SnapWatch_AHeadJumpingInOneFrame_IsASnap()
    {
        var watch = new PoseSnapWatch();
        watch.Step(0f, 1.27f, 0f, 0.016f);

        var jump = watch.Step(0f, 1.70f, 0f, 0.016f);

        Assert.Equal(0.43f, jump, 3);
        Assert.True(watch.FastestSpeed > PoseSnapWatch.MaxSpeed);
    }

    [Fact]
    public void SnapWatch_AFastButTinyMove_IsNoSnap()
    {
        // 3 cm in a 5 ms frame is 6 m/s, but too small to see as a jump.
        var watch = new PoseSnapWatch();
        watch.Step(0f, 1.5f, 0f, 0.016f);
        Assert.Equal(0f, watch.Step(0.03f, 1.5f, 0f, 0.005f));
    }

    [Fact]
    public void SnapWatch_APausedFrame_IsNotJudged_ButMovesTheReference()
    {
        var watch = new PoseSnapWatch();
        watch.Step(0f, 1.5f, 0f, 0.016f);
        Assert.Equal(0f, watch.Step(0f, 1.0f, 0f, 0f));
        Assert.Equal(0f, watch.Step(0f, 1.0f, 0f, 0.016f));
    }

    [Fact]
    public void SnapWatch_Reset_ForgetsTheLastSample()
    {
        var watch = new PoseSnapWatch();
        watch.Step(0f, 1.7f, 0f, 0.016f);
        watch.Reset();
        Assert.Equal(0f, watch.Step(0f, 0.5f, 0f, 0.016f));
        Assert.Equal(0f, watch.FastestSpeed);
    }
}
