using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

// Overswing (Nadi 2026-12-05): an enemy that finished a big swing can be thrown on along it, by a hit on its blade, a push or
// a grab and throw in the swing's direction; it loses its balance and falls that way. A blade hit that could also disarm it
// (Swing End Disarm) rolls Overswing Chance; the fall drops its weapon with Overswing Drop Chance. Push and throw keep the
// window open 1 s after the swing's end.
public class OverswingTests
{
    private static OverswingContact Contact(
        bool enabled = true, bool deadOrPlayer = false, bool down = false, bool inLock = false, bool inWindow = true,
        float angle = 0f, float maxAngle = 45f, float speed = 3f, float minSpeed = 3f, bool coolingDown = false) =>
        new OverswingContact(enabled, deadOrPlayer, down, inLock, inWindow, angle, maxAngle, speed, minSpeed, coolingDown);

    [Fact]
    public void AMoveAlongTheSwing_AtTheMinSpeed_InItsWindow_ThrowsItOn() =>
        Assert.Equal(OverswingDecision.Overswing, OverswingRule.Decide(Contact()));

    [Fact]
    public void TheRefusals_ComeInOrder()
    {
        Assert.Equal(OverswingDecision.Disabled, OverswingRule.Decide(Contact(enabled: false, deadOrPlayer: true)));
        Assert.Equal(OverswingDecision.EnemyDeadOrPlayer, OverswingRule.Decide(Contact(deadOrPlayer: true, down: true)));
        Assert.Equal(OverswingDecision.AlreadyDown, OverswingRule.Decide(Contact(down: true, inLock: true)));
        Assert.Equal(OverswingDecision.InLock, OverswingRule.Decide(Contact(inLock: true, inWindow: false)));
        Assert.Equal(OverswingDecision.NotInWindow, OverswingRule.Decide(Contact(inWindow: false, angle: 90f)));
        Assert.Equal(OverswingDecision.OffDirection, OverswingRule.Decide(Contact(angle: 46f, speed: 0f)));
        Assert.Equal(OverswingDecision.TooSlow, OverswingRule.Decide(Contact(speed: 2.99f, coolingDown: true)));
        Assert.Equal(OverswingDecision.Cooldown, OverswingRule.Decide(Contact(coolingDown: true)));
    }

    [Theory]
    [InlineData(45f, 45f, OverswingDecision.Overswing)]
    [InlineData(45.1f, 45f, OverswingDecision.OffDirection)]
    [InlineData(179f, 180f, OverswingDecision.Overswing)]
    [InlineData(180f, 180f, OverswingDecision.Overswing)]
    public void TheMaxAngle_IsInclusive_And180_TakesAnyDirection(float angle, float maxAngle, OverswingDecision expected) =>
        Assert.Equal(expected, OverswingRule.Decide(Contact(angle: angle, maxAngle: maxAngle)));

    [Theory]
    [InlineData(OverswingDecision.Disabled, 5f, true)]
    [InlineData(OverswingDecision.EnemyDeadOrPlayer, 5f, true)]
    [InlineData(OverswingDecision.AlreadyDown, 5f, true)]
    [InlineData(OverswingDecision.Cooldown, 5f, true)]
    [InlineData(OverswingDecision.NotInWindow, 2.9f, true)]
    [InlineData(OverswingDecision.NotInWindow, 3f, false)]
    [InlineData(OverswingDecision.OffDirection, 2.9f, true)]
    [InlineData(OverswingDecision.OffDirection, 3f, false)]
    [InlineData(OverswingDecision.InLock, 5f, false)]
    [InlineData(OverswingDecision.TooSlow, 1f, false)]
    [InlineData(OverswingDecision.Overswing, 5f, false)]
    public void OnlyTheRefusalsThatTellSomething_AreLogged(OverswingDecision decision, float speed, bool quiet) =>
        Assert.Equal(quiet, OverswingRule.IsQuiet(decision, speed, 3f));

    [Theory]
    // Both could happen: the roll decides (Nadi: "wir machen ein percentage roll").
    [InlineData(true, true, 0.49f, 0.5f, BladeOutcome.Overswing)]
    [InlineData(true, true, 0.5f, 0.5f, BladeOutcome.Disarm)]
    [InlineData(true, true, 0.99f, 1f, BladeOutcome.Overswing)]
    [InlineData(true, true, 0f, 0f, BladeOutcome.Disarm)]
    // Only one could: it happens, no roll.
    [InlineData(true, false, 0.99f, 0.5f, BladeOutcome.Disarm)]
    [InlineData(false, true, 0.99f, 0.5f, BladeOutcome.Overswing)]
    [InlineData(false, true, 0.99f, 0f, BladeOutcome.Overswing)]
    [InlineData(false, false, 0f, 1f, BladeOutcome.None)]
    public void ABladeHit_ThatCouldDoBoth_RollsOverswingChance(bool disarms, bool overswings, float roll, float chance, BladeOutcome expected) =>
        Assert.Equal(expected, OverswingRule.Blade(disarms, overswings, roll, chance));

    [Theory]
    [InlineData(0.24f, 0.25f, true)]
    [InlineData(0.25f, 0.25f, false)]
    [InlineData(0f, 0f, false)]
    [InlineData(0.99f, 1f, true)]
    public void TheFall_DropsTheWeapon_WithItsChance(float roll, float chance, bool expected) =>
        Assert.Equal(expected, OverswingRule.Drops(roll, chance));

    [Theory]
    // Harness 2026-12-05 (step3i-b): at 1 m/s on the upper body a dummy once only sagged and once fell sideways; from 1.5
    // m/s it fell along the swing every time. So the push is at least Overswing Min Fall Speed.
    [InlineData(3f, 0.3f, 1.5f, 2f, 1.5f)]
    [InlineData(6f, 0.3f, 1.5f, 2f, 1.8f)]
    // Headset 2026-12-05: a blade hit at 5.9 m/s threw the whole body at 5 m/s, "zu sehr katapultiert".
    [InlineData(27.7f, 0.3f, 1.5f, 2f, 2f)]
    [InlineData(0f, 0.3f, 1.5f, 2f, 1.5f)]
    // A max below the min wins: the push never exceeds the max.
    [InlineData(6f, 0.3f, 1.5f, 1f, 1f)]
    public void TheFall_GrowsWithYourSpeed_BetweenItsMinAndMax(float speed, float strength, float min, float max, float expected) =>
        Assert.Equal(expected, OverswingRule.FallSpeed(speed, strength, min, max), 3);

    [Theory]
    // Harness 2026-12-05 (step3i-b): a dummy pushed at 1-2.8 m/s fell (head 1.4 m -> 0.1 m) and the game stood it up again
    // within 1.5 s; Nadi had "kaum bemerkt" it. It now stays down Overswing Down Time.
    [InlineData(10f, 10f, 2f, true)]
    [InlineData(10f, 12f, 2f, true)]
    [InlineData(10f, 12.01f, 2f, false)]
    [InlineData(10f, 10f, 0f, false)]
    public void TheFallen_StaysDown_ForItsDownTime(float since, float now, float downTime, bool expected) =>
        Assert.Equal(expected, OverswingRule.KeepsDown(since, now, downTime));

    [Theory]
    // Only the upper body is pushed: the feet stay and it topples over them, it does not fly (Nadi 2026-12-05: "eher ein
    // aus balance kommen ... statt ein starker stubser").
    [InlineData(BodyPartKind.Other, true)]
    [InlineData(BodyPartKind.HandOrArm, true)]
    [InlineData(BodyPartKind.FootOrLeg, false)]
    public void TheFall_PushesTheUpperBody_NotTheLegs(BodyPartKind kind, bool expected) =>
        Assert.Equal(expected, OverswingRule.Topples(kind));

    [Fact]
    public void ThePull_IsTheSwordHandsPath_FromTheStrikesStart_ToWhereItIsNow()
    {
        var pull = new SwingPull(1f, 1f);
        pull.Track(2f, 1f);
        pull.Track(4f, 5f);
        Assert.True(pull.Measured);
        Assert.Equal(3f, pull.X, 3);
        Assert.Equal(4f, pull.Z, 3);
        Assert.Equal(5f, pull.Length, 3);
    }

    [Fact]
    public void ThePull_IsWhereTheHandEnded_NotTheFarthestItWent()
    {
        // Harness 2026-12-06: the first build kept the blade tip's fastest sideways moment, which for the same attack pointed
        // up to 160° apart; the hand's path from the strike's start varied 4-16°.
        var pull = new SwingPull(0f, 0f);
        pull.Track(-2f, 0f);
        pull.Track(0f, 1f);
        Assert.Equal(0f, pull.X, 3);
        Assert.Equal(1f, pull.Z, 3);
    }

    [Fact]
    public void AnUnmovedHand_HasNoPull_AndTheCallerUsesTheEnemysFacing()
    {
        var pull = new SwingPull(0f, 0f);
        Assert.False(pull.Measured);
        pull.Track(0.1f, 0.1f);
        Assert.False(pull.Measured);
        pull.Track(OverswingSettings.MinPullLength, 0f);
        Assert.True(pull.Measured);
    }

    [Fact]
    public void Defaults_OnWith50And25Percent_TheWindowOneSecond()
    {
        Assert.True(OverswingSettings.DefaultEnabled);
        Assert.Equal(50f, OverswingSettings.Chance.Default, 3);
        Assert.Equal(25f, OverswingSettings.DropChance.Default, 3);
        Assert.Equal(3f, OverswingSettings.BladeSpeed.Default, 3);
        Assert.Equal(2f, OverswingSettings.PushSpeed.Default, 3);
        Assert.Equal(1f, OverswingSettings.Window.Default, 3);
        Assert.Equal(45f, OverswingSettings.MaxAngle.Default, 3);
        Assert.Equal(180f, OverswingSettings.MaxAngle.Max, 3);
        Assert.Equal(0.3f, OverswingSettings.Strength.Default, 3);
        Assert.Equal(2f, OverswingSettings.MaxFall.Default, 3);
        Assert.Equal(2f, OverswingSettings.DownTime.Default, 3);
        Assert.Equal(1.5f, OverswingSettings.MinFall.Default, 3);
        Assert.Equal("Overswing Min Fall Speed", OverswingSettings.MinFall.Name);
        Assert.Equal("Overswing Down Time", OverswingSettings.DownTime.Name);
        // New names, so the first build's saved 1x / 5 m/s do not carry over.
        Assert.Equal("Overswing Fall Strength", OverswingSettings.Strength.Name);
        Assert.Equal("Overswing Max Fall Speed", OverswingSettings.MaxFall.Name);
        Assert.All(OverswingSettings.Sliders, s => Assert.InRange(s.Default, s.Min, s.Max));
    }
}
