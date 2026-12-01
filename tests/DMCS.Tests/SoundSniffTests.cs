using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

public class SoundSniffTests
{
    [Fact]
    public void Nothing_is_reported_before_a_kill()
    {
        Assert.False(new SoundSniff().Report(1f, 1, 2, 0f));
    }

    [Fact]
    public void A_sound_that_starts_in_the_window_is_reported_once()
    {
        var s = new SoundSniff();
        s.Start(10f);
        Assert.True(s.Report(10.1f, 1, 2, 0.05f));
        Assert.False(s.Report(10.2f, 1, 2, 0.15f));
        Assert.True(s.Report(10.2f, 1, 3, 0f)); // another clip on the same source
        Assert.True(s.Report(10.2f, 4, 2, 0f)); // the same clip on another source
    }

    [Fact]
    public void A_sound_that_began_long_before_the_kill_is_not_the_kills()
    {
        var s = new SoundSniff();
        s.Start(10f);
        Assert.False(s.Report(10f, 1, 2, 3f)); // music, ambience
        Assert.True(s.Report(10f, 5, 6, 0.2f)); // the hit's own sound, a frame or two before the kill
    }

    [Fact]
    public void The_window_closes_and_a_new_kill_opens_a_new_one()
    {
        var s = new SoundSniff();
        s.Start(10f);
        Assert.True(s.Report(10f, 1, 2, 0f));
        Assert.False(s.Report(10f + SoundSniff.Window + 0.01f, 7, 8, 0f));
        s.Start(20f);
        Assert.True(s.Report(20f, 1, 2, 0f));
    }
}
