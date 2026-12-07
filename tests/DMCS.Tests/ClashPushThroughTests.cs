using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

/// <summary>
/// Push through (Nadi 2026-12-07: "hab einfach durchgedrückt einmal bis in seinem Körper rein. Dann hätte ich eigentlich
/// erwartet zu gewinnen"). Second round the same day: "viel zu kurz und zu schnell gewonnen die ersten clashs" - armed at
/// 0.5 s while the blades jumped about, 3 of 11 locks were won at 0.65-0.69 s without a push.
/// </summary>
public class ClashPushThroughTests
{
    private const float Frame = 1f / 90f;

    private static ClashPushThrough Calm(float from = 0f, float until = 1.3f)
    {
        var push = new ClashPushThrough();
        for (var t = from; t <= until; t += Frame)
        {
            push.TryArm(t, Frame, 0.02f, touching: true, passing: false);
        }
        return push;
    }

    [Fact]
    public void The_blades_jumping_about_at_the_start_do_not_arm_it()
    {
        // 14:58:58: behind 2-10 cm and passing through at 0.1-0.5 s, armed at 0.50 s and won at 0.69 s.
        var push = new ClashPushThrough();
        var t = 0f;
        for (; t < 1.5f; t += Frame)
        {
            var jumping = ((int)(t / 0.1f) % 2) == 0;
            push.TryArm(t, Frame, jumping ? -0.05f : 0.02f, touching: !jumping, passing: jumping);
        }

        Assert.False(push.Armed);
    }

    [Fact]
    public void It_arms_after_a_second_once_the_blades_have_touched_calmly_for_a_moment()
    {
        var early = Calm(0f, ClashPushThrough.SettleSeconds - 0.05f);
        Assert.False(early.Armed);

        var push = Calm(0f, ClashPushThrough.SettleSeconds + Frame);
        Assert.True(push.Armed);
    }

    [Fact]
    public void A_calm_moment_must_last_before_it_arms()
    {
        var push = new ClashPushThrough();
        var t = 1f;
        for (; t < 1f + ClashPushThrough.CalmFor - (2 * Frame); t += Frame)
        {
            push.TryArm(t, Frame, 0.02f, touching: true, passing: false);
        }
        Assert.False(push.Armed);

        push.TryArm(t, Frame, -0.04f, touching: true, passing: false);
        for (var u = 0f; u < ClashPushThrough.CalmFor - (2 * Frame); u += Frame)
        {
            push.TryArm(t += Frame, Frame, 0.02f, touching: true, passing: false);
        }
        Assert.False(push.Armed);
    }

    [Theory]
    [InlineData(0.19f, false)]
    [InlineData(0.20f, true)]
    [InlineData(0.30f, true)]
    public void Twenty_centimetres_behind_his_blade_held_for_a_moment_wins(float behind, bool wins)
    {
        var push = Calm();
        var won = false;
        for (var t = 0f; t < ClashPushThrough.HoldFor + (2 * Frame); t += Frame)
        {
            won |= push.Tick(Frame, -behind, 0.2f, decidable: true);
        }

        Assert.Equal(wins, won);
    }

    [Fact]
    public void A_jolt_through_his_blade_is_no_push()
    {
        var push = Calm();
        var won = false;
        for (var i = 0; i < 10; i++)
        {
            won |= push.Tick(Frame, -0.3f, 0.2f, decidable: true);
            won |= push.Tick(Frame, 0.01f, 0.2f, decidable: true);
        }

        Assert.False(won);
    }

    [Fact]
    public void Before_the_lock_has_lasted_its_minimum_the_push_waits_and_overpowers()
    {
        var push = Calm();
        for (var t = 0f; t < 1f; t += Frame)
        {
            Assert.False(push.Tick(Frame, -0.3f, 0.2f, decidable: false));
        }
        Assert.True(push.Overpowering);

        Assert.True(push.Tick(Frame, -0.3f, 0.2f, decidable: true));
    }

    [Fact]
    public void Nothing_wins_unarmed_or_switched_off()
    {
        var unarmed = new ClashPushThrough();
        Assert.False(unarmed.Tick(1f, -0.4f, 0.2f, decidable: true));
        Assert.False(unarmed.Overpowering);

        var off = Calm();
        Assert.False(off.Tick(1f, -0.4f, 0f, decidable: true));
        Assert.False(ClashPushThrough.IntoBody(armed: true, 0f, decidable: true));
        Assert.False(ClashPushThrough.IntoBody(armed: false, 0.2f, decidable: true));
        Assert.False(ClashPushThrough.IntoBody(armed: true, 0.2f, decidable: false));
        Assert.True(ClashPushThrough.IntoBody(armed: true, 0.2f, decidable: true));
    }

    [Fact]
    public void The_big_sweep_over_his_blade_stays_short_of_it()
    {
        // A 150° sweep ends about 0.87 of the blades' distance behind his blade: 4-6 cm in the headset logs, at most 9 cm.
        var push = Calm();
        var won = false;
        for (var t = 0f; t < 1f; t += Frame)
        {
            won |= push.Tick(Frame, -0.087f, ClashBindSettings.PushThrough.Default, decidable: true);
        }

        Assert.False(won);
    }

    [Fact]
    public void Reset_disarms()
    {
        var push = Calm();

        push.Reset();

        Assert.False(push.Armed);
        Assert.Equal(0f, push.Past);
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
