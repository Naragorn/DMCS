using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

/// <summary>
/// Push through (Nadi 2026-12-07: "hab einfach durchgedrückt einmal bis in seinem Körper rein. Dann hätte ich eigentlich
/// erwartet zu gewinnen. Stattdessen spazzed es out"). Headset log of that day, lock 1: the blade went 17-27 cm past his,
/// the weapons passed through each other and collided again four times, then his sword fell out of his hand and the lock
/// ended without a winner.
/// </summary>
public class ClashPushThroughTests
{
    [Fact]
    public void The_swing_that_locked_the_blades_does_not_arm_it()
    {
        // Lock 2 of that log: the follow-through carried the blade 31 cm behind his 0.11 s into the lock.
        var push = new ClashPushThrough();

        Assert.False(push.TryArm(0.11f, 0.03f));
        Assert.False(push.TryArm(0.3f, 0.10f));
        Assert.False(push.Armed);
    }

    [Fact]
    public void It_arms_once_the_bind_has_settled_with_the_blade_on_its_own_side()
    {
        var push = new ClashPushThrough();

        Assert.True(push.TryArm(ClashPushThrough.SettleSeconds, 0.08f));
        Assert.True(push.Armed);
        Assert.False(push.TryArm(ClashPushThrough.SettleSeconds + 0.1f, 0.08f));
    }

    [Fact]
    public void A_blade_still_behind_after_the_settle_waits_until_it_is_back()
    {
        var push = new ClashPushThrough();

        Assert.False(push.TryArm(0.6f, -0.10f));
        Assert.False(push.TryArm(0.8f, null));
        Assert.True(push.TryArm(0.93f, -0.02f));
    }

    [Theory]
    [InlineData(0.14f, false)]
    [InlineData(0.15f, true)]
    [InlineData(0.27f, true)]
    public void Fifteen_centimetres_past_his_blade_wins(float depth, bool through)
    {
        Assert.Equal(through, ClashPushThrough.Through(armed: true, depth, distance: 0.15f));
    }

    [Fact]
    public void Nothing_wins_before_it_is_armed_or_when_switched_off()
    {
        Assert.False(ClashPushThrough.Through(armed: false, 0.4f, 0.15f));
        Assert.False(ClashPushThrough.Through(armed: true, 0.4f, 0f));
        Assert.False(ClashPushThrough.IntoBody(armed: false, 0.15f));
        Assert.False(ClashPushThrough.IntoBody(armed: true, 0f));
    }

    [Fact]
    public void Reaching_his_hand_or_body_wins_once_armed()
    {
        Assert.True(ClashPushThrough.IntoBody(armed: true, 0.15f));
    }

    [Fact]
    public void The_big_sweep_over_his_blade_stays_short_of_it()
    {
        // A 150° sweep ends about 0.87 of the blades' distance behind his blade: 4-6 cm in that log, at most 9 cm at the
        // contact distance of 10 cm.
        Assert.False(ClashPushThrough.Through(armed: true, 0.087f, ClashBindSettings.PushThrough.Default));
    }

    [Fact]
    public void Reset_disarms()
    {
        var push = new ClashPushThrough();
        push.TryArm(1f, 0f);

        push.Reset();

        Assert.False(push.Armed);
    }
}

public class ClashFrontCollidesAgainTests
{
    [Theory]
    [InlineData(0.02f, 0.05f, true)]
    [InlineData(0.02f, 0.02f, false)]
    [InlineData(0.005f, 0.2f, false)]
    [InlineData(-0.05f, 0.2f, false)]
    public void The_weapons_collide_again_only_when_the_blade_is_in_front_and_clear_of_his(float side, float apart, bool collides)
    {
        // Before: back on the player's side by 1 cm was enough, while the blades could still cross further along: the
        // collision came back with the weapons inside each other.
        Assert.Equal(collides, ClashFront.CollidesAgain(side, apart));
    }

    [Fact]
    public void Unknown_side_or_distance_keeps_them_passing_through()
    {
        Assert.False(ClashFront.CollidesAgain(null, 0.2f));
        Assert.False(ClashFront.CollidesAgain(0.05f, float.NaN));
    }
}

public class ClashWindOutTests
{
    private const float Frame = 1f / 90f;

    [Fact]
    public void The_sword_goes_when_the_sweep_stops()
    {
        // Headset lock 8 of 2026-12-07: 86° at 1.91 s, 108° at 2.02 s, 157° at 2.10 s; the sword flew at 150°, mid-sweep.
        var w = new ClashWindOut();
        w.Start();

        for (var i = 0; i < 9; i++)
        {
            Assert.False(w.Tick(Frame, 500f * Frame, touching: true));
        }
        var frames = 0;
        while (!w.Tick(Frame, 10f * Frame, touching: true))
        {
            frames++;
        }

        Assert.InRange(frames * Frame, ClashWindOut.StopFor - Frame, ClashWindOut.StopFor + Frame);
        Assert.Equal((9 * 500f * Frame) + ((frames + 1) * 10f * Frame), w.Extra, 2);
    }

    [Fact]
    public void A_sweep_that_goes_on_and_on_lets_go_after_the_longest_wait()
    {
        var w = new ClashWindOut();
        w.Start();
        var waited = 0f;
        while (!w.Tick(Frame, 300f * Frame, touching: true))
        {
            waited += Frame;
        }

        Assert.InRange(waited, ClashWindOut.MaxSeconds - (2 * Frame), ClashWindOut.MaxSeconds);
    }

    [Fact]
    public void A_blade_that_leaves_his_lets_it_go()
    {
        var w = new ClashWindOut();
        w.Start();
        Assert.False(w.Tick(Frame, 500f * Frame, touching: true));

        var waited = 0f;
        while (!w.Tick(Frame, 500f * Frame, touching: false))
        {
            waited += Frame;
        }

        Assert.InRange(waited, ClashWindOut.PartedFor - (2 * Frame), ClashWindOut.PartedFor);
    }

    [Fact]
    public void Not_started_it_never_lets_go()
    {
        var w = new ClashWindOut();

        Assert.False(w.Tick(1f, 0f, touching: false));
        Assert.False(w.Active);
    }

    [Fact]
    public void It_says_why_the_sword_went()
    {
        var stopped = new ClashWindOut();
        stopped.Start();
        while (!stopped.Tick(Frame, 0f, touching: true))
        {
        }

        var parted = new ClashWindOut();
        parted.Start();
        while (!parted.Tick(Frame, 500f * Frame, touching: false))
        {
        }

        var timeUp = new ClashWindOut();
        timeUp.Start();
        while (!timeUp.Tick(Frame, 500f * Frame, touching: true))
        {
        }

        Assert.Equal(ClashWindOutEnd.SweepStopped, stopped.Ended);
        Assert.Equal(ClashWindOutEnd.Parted, parted.Ended);
        Assert.Equal(ClashWindOutEnd.TimeUp, timeUp.Ended);
        Assert.False(timeUp.Active);
    }

    [Fact]
    public void A_new_start_forgets_the_last_one()
    {
        var w = new ClashWindOut();
        w.Start();
        while (!w.Tick(Frame, 0f, touching: true))
        {
        }

        w.Start();

        Assert.True(w.Active);
        Assert.Equal(ClashWindOutEnd.None, w.Ended);
        Assert.Equal(0f, w.Extra);
        Assert.Equal(0f, w.Elapsed);
    }

    [Fact]
    public void Stopped_from_outside_it_never_lets_go()
    {
        var w = new ClashWindOut();
        w.Start();

        w.Stop();

        Assert.False(w.Active);
        Assert.False(w.Tick(1f, 0f, touching: false));
    }
}
