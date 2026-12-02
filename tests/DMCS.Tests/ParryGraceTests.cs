using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

/// <summary>
/// Nadi 2026-12-02: "es passiert zu oft dass ich gegner mit dem leichten parry blocke und diese verlieren sofort ihre
/// waffe durch disarm". A light counter parry marks the enemy staggered at once, and the same blade contact sliding on
/// to the enemy's hand or body then disarms it. For a short time after a parry, no hand hit, body hit or twist disarms.
/// </summary>
public class ParryGraceTests
{
    private static DisarmHit Hand(bool grace, HitPart part = HitPart.RightHand, bool requireStagger = true, bool staggered = true) =>
        new DisarmHit(true, true, HitSource.HeldWeapon, false, false, part, false, requireStagger, staggered, true, 0f, 1f, grace);

    private static BodyHit Body(bool grace, HitPart part = HitPart.Other, bool staggered = true) =>
        new BodyHit(true, true, HitSource.HeldWeapon, false, false, part, false, staggered, true, 0, 0f, 1f, 0.25f, grace);

    private static TwistContact Twist(bool grace, float rate = 500f, bool cooling = false) =>
        new TwistContact(true, true, true, false, false, false, cooling, rate, 400f, true, true, 0f, 1f, grace);

    [Fact]
    public void AHandHit_RightAfterAParry_DoesNotDisarm()
    {
        Assert.Equal(DisarmDecision.ParryGrace, DisarmRule.Decide(Hand(grace: true)));
        Assert.Equal(DisarmDecision.Disarm, DisarmRule.Decide(Hand(grace: false)));
    }

    [Fact]
    public void TheGrace_HoldsEvenWithoutTheStaggerRequirement()
    {
        Assert.Equal(DisarmDecision.ParryGrace, DisarmRule.Decide(Hand(grace: true, requireStagger: false, staggered: false)));
    }

    [Fact]
    public void AHitElsewhere_IsStillTheWrongPart_NotTheGrace()
    {
        Assert.Equal(DisarmDecision.WrongPart, DisarmRule.Decide(Hand(grace: true, part: HitPart.Other)));
        Assert.False(DisarmRule.IsQuiet(DisarmDecision.ParryGrace));
    }

    [Fact]
    public void ABodyHit_RightAfterAParry_DropsNothing_AndDoesNotRaiseTheNextChance()
    {
        var r = BodyHitDropRule.Decide(Body(grace: true));

        Assert.Equal(BodyHitDecision.ParryGrace, r.Decision);
        Assert.False(BodyHitDropRule.CountsAsEarlierHit(r.Decision));
        Assert.False(BodyHitDropRule.IsQuiet(r.Decision));
        Assert.Equal(BodyHitDecision.Drop, BodyHitDropRule.Decide(Body(grace: false)).Decision);
    }

    [Fact]
    public void ABodyHit_OnTheHand_StaysTheHandRules()
    {
        Assert.Equal(BodyHitDecision.DisarmPart, BodyHitDropRule.Decide(Body(grace: true, part: HitPart.LeftHand)).Decision);
    }

    [Fact]
    public void ATwist_RightAfterAParry_DoesNotDisarm()
    {
        Assert.Equal(TwistDecision.ParryGrace, TwistRule.Decide(Twist(grace: true)));
        Assert.Equal(TwistDecision.Disarm, TwistRule.Decide(Twist(grace: false)));
        Assert.False(TwistRule.IsQuiet(TwistDecision.ParryGrace));
    }

    [Fact]
    public void ATwist_TooSlowOrCoolingDown_SaysSo_BeforeTheGrace()
    {
        Assert.Equal(TwistDecision.TooSlow, TwistRule.Decide(Twist(grace: true, rate: 100f)));
        Assert.Equal(TwistDecision.Cooldown, TwistRule.Decide(Twist(grace: true, cooling: true)));
    }

    [Fact]
    public void ATwistInTheGrace_StartsNoCooldown()
    {
        Assert.False(TwistRule.StartsCooldown(TwistDecision.ParryGrace));
        Assert.False(TwistRule.StartsCooldown(TwistDecision.TooSlow));
        Assert.True(TwistRule.StartsCooldown(TwistDecision.Disarm));
        Assert.True(TwistRule.StartsCooldown(TwistDecision.ChanceFailed));
        Assert.True(TwistRule.StartsCooldown(TwistDecision.NotStaggered));
    }

    [Theory]
    [InlineData(ParryDecision.PowerParry, true)]
    [InlineData(ParryDecision.Counter, true)]
    [InlineData(ParryDecision.TooSlow, true)]
    [InlineData(ParryDecision.TakenByClash, true)]
    [InlineData(ParryDecision.KeepsShield, true)]
    [InlineData(ParryDecision.Disabled, false)]
    [InlineData(ParryDecision.NotPlayerParry, false)]
    public void EveryPlayerParry_StartsTheGrace(ParryDecision d, bool starts)
    {
        Assert.Equal(starts, ParryRule.StartsDisarmGrace(d));
    }

    [Fact]
    public void TheGrace_IsShort_AndCanBeTurnedOff()
    {
        Assert.Equal(0.5f, ParrySettings.DisarmGrace.Default);
        Assert.Equal(0f, ParrySettings.DisarmGrace.Values()[0]);
        Assert.True(ParrySettings.DisarmGrace.Default < ParrySettings.StaggerDuration.Default);
        Assert.Contains(ParrySettings.DisarmGrace, ParrySettings.Sliders);
    }
}

/// <summary>
/// Nadi 2026-12-02: "außerdem brauchen wir wohl nen compat mode mit dark souls parry mod". FSParry Rekindled answers a
/// parry with its own animation and stops every stagger on that enemy for its first second (StopStagger each frame, read
/// in its version 1.0); DMCS's counter stagger pushed on top fights it. With the compatibility on, FSParry's animation is
/// the reaction and DMCS pushes no stagger of its own (the counter window for disarms still counts).
/// </summary>
public class FsParryCompatTests
{
    [Theory]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, false, true)]
    public void DmcsPushesItsStagger_UnlessFsParryAnimatedThisParry(bool compat, bool fsAnimated, bool pushes)
    {
        Assert.Equal(pushes, FsParryRule.DmcsPushesStagger(compat, fsAnimated));
    }

    [Fact]
    public void TheCompatibility_IsOnByDefault() => Assert.True(FsParrySettings.DefaultCompat);
}
