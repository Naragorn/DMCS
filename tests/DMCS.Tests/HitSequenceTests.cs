using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

public class HitSequenceTests
{
    [Fact]
    public void ContactThatDownsTheTargetCannotFinishItEvenWithFurtherPierceContacts()
    {
        var strikes = new FinisherStrikes();
        strikes.Begin(1, 0, down: false);
        Assert.False(strikes.CanFinish(1, 0, down: true));
        foreach (float time in new[] { .006f, .20f, .36f })
        {
            strikes.Begin(1, time, down: true);
            Assert.False(strikes.CanFinish(1, time, down: true));
        }
        strikes.Begin(2, .37f, down: true);
        Assert.True(strikes.CanFinish(2, .37f, down: true));
        strikes.Begin(1, .7f, down: true);
        Assert.True(strikes.CanFinish(1, .7f, down: true));
        Assert.False(strikes.CanFinish(1, .7f, down: false));
    }

    [Fact]
    public void LethalHitConsumesSameCriticalOnceRegardlessOfWhichEndEventComesFirst()
    {
        var pending = new PendingCriticals<object>();
        var hit = new object();
        pending.Begin(hit, 7, HitSource.HeldWeapon);
        Assert.False(pending.Take(hit, 8, out _));
        Assert.False(pending.Take(new object(), 7, out _));
        Assert.True(pending.Take(hit, 7, out var critical));
        Assert.Equal(HitSource.HeldWeapon, critical.Source);
        Assert.False(pending.Take(hit, 7, out _));
    }

    [Fact]
    public void PooledOrCancelledHitsCannotInheritAnExecutionOrSpell()
    {
        var pending = new PendingCriticals<object>();
        var hit = new object();
        pending.Begin(hit, 7, HitSource.PlayerSpell, MagicElement.Fire);
        Assert.True(pending.Take(hit, 7, out var spell));
        Assert.Equal(MagicElement.Fire, spell.Element);
        pending.Begin(hit, 7, HitSource.PlayerBody, execution: true);
        pending.Cancel(hit);
        Assert.False(pending.Take(hit, 7, out _));
        pending.Begin(hit, 7, HitSource.PlayerBody, execution: true);
        pending.Clear();
        Assert.False(pending.Take(hit, 7, out _));
    }
}
