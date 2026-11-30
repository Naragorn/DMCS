using System.Linq;
using DMCS.Core;
using Xunit;

namespace DMCS.Tests;

/// <summary>
/// Nadi 2026-11-30: the power parry gets "den sekiro sound so wie die from software parry mod". The clips are that mod's
/// own (FSParry Rekindled, its catalog addresses read in version 1.0); DMCS ships none.
/// </summary>
public class PowerParrySoundTests
{
    [Theory]
    [InlineData(PowerParrySoundSettings.SekiroHuge, "FromSoftwareParryRekindled.SekiroParryHugeSFX")]
    [InlineData(PowerParrySoundSettings.Sekiro, "FromSoftwareParryRekindled.SekiroParryNormalSFX")]
    [InlineData(PowerParrySoundSettings.SekiroDeathblow, "FromSoftwareParryRekindled.DeathBlowSFX")]
    [InlineData(PowerParrySoundSettings.DarkSouls, "FromSoftwareParryRekindled.DS1ParrySFX")]
    [InlineData(PowerParrySoundSettings.DarkSouls2, "FromSoftwareParryRekindled.DS2ParrySFX")]
    [InlineData(PowerParrySoundSettings.DarkSouls3, "FromSoftwareParryRekindled.DS3Parry2SFX")]
    [InlineData(PowerParrySoundSettings.Bloodborne, "FromSoftwareParryRekindled.BloodborneParrySFX")]
    [InlineData(PowerParrySoundSettings.DemonsSouls, "FromSoftwareParryRekindled.DeSRParrySFX")]
    [InlineData(PowerParrySoundSettings.EldenRing, "FromSoftwareParryRekindled.EldenRingParrySFX")]
    public void Each_choice_is_one_of_FSParrys_clips(string choice, string address)
    {
        Assert.Equal(address, PowerParrySoundSettings.Address(choice));
    }

    [Theory]
    [InlineData(PowerParrySoundSettings.Off)]
    [InlineData(PowerParrySoundSettings.Own)]
    [InlineData("something else")]
    [InlineData(null)]
    public void Off_own_or_unknown_has_no_FSParry_clip(string choice)
    {
        Assert.Null(PowerParrySoundSettings.Address(choice));
    }

    [Fact]
    public void Every_choice_but_off_sounds_with_or_without_FSParry()
    {
        foreach (var c in PowerParrySoundSettings.Choices)
        {
            foreach (var loaded in new[] { true, false })
            {
                Assert.Equal(c == PowerParrySoundSettings.Off, PowerParrySoundSettings.Source(c, loaded, false) == PowerParrySoundSource.None);
            }
        }
    }

    [Theory]
    [InlineData(PowerParrySoundSettings.SekiroHuge, true, false, PowerParrySoundSource.FsParryClip)]
    [InlineData(PowerParrySoundSettings.SekiroHuge, false, false, PowerParrySoundSource.Own)]
    [InlineData(PowerParrySoundSettings.SekiroHuge, true, true, PowerParrySoundSource.Own)]
    [InlineData(PowerParrySoundSettings.EldenRing, false, false, PowerParrySoundSource.Own)]
    [InlineData(PowerParrySoundSettings.Own, true, false, PowerParrySoundSource.Own)]
    [InlineData(PowerParrySoundSettings.Own, false, false, PowerParrySoundSource.Own)]
    [InlineData(PowerParrySoundSettings.Off, true, false, PowerParrySoundSource.None)]
    [InlineData(PowerParrySoundSettings.Off, false, false, PowerParrySoundSource.None)]
    [InlineData("something else", true, false, PowerParrySoundSource.None)]
    public void Without_FSParry_or_its_clip_DMCS_plays_its_own(string choice, bool fsParryLoaded, bool clipMissing, PowerParrySoundSource source)
    {
        Assert.Equal(source, PowerParrySoundSettings.Source(choice, fsParryLoaded, clipMissing));
    }

    [Fact]
    public void Defaults()
    {
        Assert.Equal(PowerParrySoundSettings.SekiroHuge, PowerParrySoundSettings.Default);
        Assert.Equal(PowerParrySoundSettings.Off, PowerParrySoundSettings.Choices[0]);
        Assert.Contains(PowerParrySoundSettings.Default, PowerParrySoundSettings.Choices);
        Assert.Equal(0.5f, PowerParrySoundSettings.Volume.Default, 3);
        Assert.Equal("FromSoftwareParryRekindled", PowerParrySoundSettings.FsParryFolder);
    }

    [Theory]
    [InlineData(ParryDecision.PowerParry, PowerParrySoundSettings.SekiroHuge, true, 0.5f, true)]
    [InlineData(ParryDecision.PowerParry, PowerParrySoundSettings.SekiroHuge, false, 0.5f, true)]
    [InlineData(ParryDecision.PowerParry, PowerParrySoundSettings.Own, false, 0.5f, true)]
    [InlineData(ParryDecision.PowerParry, PowerParrySoundSettings.Off, true, 0.5f, false)]
    [InlineData(ParryDecision.PowerParry, PowerParrySoundSettings.SekiroHuge, true, 0f, false)]
    [InlineData(ParryDecision.Counter, PowerParrySoundSettings.SekiroHuge, true, 0.5f, false)]
    [InlineData(ParryDecision.PowerChanceFailed, PowerParrySoundSettings.SekiroHuge, true, 0.5f, false)]
    [InlineData(ParryDecision.TakenByClash, PowerParrySoundSettings.SekiroHuge, true, 0.5f, false)]
    [InlineData(ParryDecision.TooSlow, PowerParrySoundSettings.SekiroHuge, true, 0.5f, false)]
    public void Only_a_power_parry_rings(ParryDecision decision, string choice, bool fsParryLoaded, float volume, bool plays)
    {
        Assert.Equal(plays, PowerParrySoundSettings.Plays(decision, choice, fsParryLoaded, false, volume));
    }

    /// <summary>Nadi 2026-11-30: "nicht beide mods den sound abspielen".</summary>
    [Theory]
    [InlineData(ParryDecision.PowerParry, PowerParrySoundSettings.SekiroHuge, true, false, 0.5f, true)]
    [InlineData(ParryDecision.PowerParry, PowerParrySoundSettings.SekiroHuge, true, true, 0.5f, true)]
    [InlineData(ParryDecision.PowerParry, PowerParrySoundSettings.Own, true, false, 0.5f, true)]
    [InlineData(ParryDecision.PowerParry, PowerParrySoundSettings.SekiroHuge, false, false, 0.5f, false)]
    [InlineData(ParryDecision.PowerParry, PowerParrySoundSettings.Off, true, false, 0.5f, false)]
    [InlineData(ParryDecision.PowerParry, PowerParrySoundSettings.SekiroHuge, true, false, 0f, false)]
    [InlineData(ParryDecision.Counter, PowerParrySoundSettings.SekiroHuge, true, false, 0.5f, false)]
    [InlineData(ParryDecision.TooSlow, PowerParrySoundSettings.SekiroHuge, true, false, 0.5f, false)]
    [InlineData(ParryDecision.PowerChanceFailed, PowerParrySoundSettings.SekiroHuge, true, false, 0.5f, false)]
    public void When_DMCS_rings_FSParrys_sound_of_that_parry_is_silenced(ParryDecision decision, string choice, bool fsParryLoaded, bool clipMissing, float volume, bool silences)
    {
        Assert.Equal(silences, PowerParrySoundSettings.SilencesFsParry(decision, choice, fsParryLoaded, clipMissing, volume));
    }

    /// <summary>
    /// The own ring against FSParry's SekiroParryHugeSFX, measured 2026-11-30 (RMS in 0.1 s steps, dB of the peak):
    /// 0 s -8, 0.25 -5, 0.5 -6, 0.75 -13, 1.0 -18, 1.5 -25, 2.0 -33, 2.5 -41, 3.0 -51. The own one stays within 3 dB to 3 s.
    /// </summary>
    [Fact]
    public void The_own_ring_holds_to_half_a_second_and_fades_like_the_Sekiro_deflect()
    {
        var spec = PowerParrySoundSettings.OwnSpec();
        var stereo = FlashSound.Generate(48000, 1, spec);
        var m = new float[stereo.Length / 2];
        for (var i = 0; i < m.Length; i++)
        {
            m[i] = (stereo[2 * i] + stereo[(2 * i) + 1]) / 2f;
        }
        var peak = 0f;
        foreach (var x in m)
        {
            peak = System.Math.Max(peak, System.Math.Abs(x));
        }
        double Db(double t)
        {
            double sum = 0;
            var a = (int)(t * 48000);
            for (var i = a; i < a + 4800; i++)
            {
                sum += m[i] * m[i];
            }
            return 20 * System.Math.Log10(System.Math.Sqrt(sum / 4800) / peak);
        }
        var reference = new[] { (0.0, -8.0), (0.25, -5.0), (0.5, -6.0), (0.75, -13.0), (1.0, -18.0), (1.5, -25.0), (2.0, -33.0), (2.5, -41.0), (3.0, -51.0) };
        foreach (var (t, db) in reference)
        {
            Assert.InRange(Db(t), db - 3.5, db + 3.5);
        }
        Assert.Equal(4.2f, spec.Duration, 3);
        Assert.Equal(spec.Peak, stereo.Max(System.Math.Abs), 3);
    }

    [Fact]
    public void A_swelling_partial_peaks_at_its_rise()
    {
        var spec = new FlashSoundSpec { Duration = 1f, Peak = 1f, Ring = new[] { new Partial(1000f, 1f, 0.2f, 0.4f) }, RingLevel = 1f };
        var s = FlashSound.Generate(48000, 1, spec);
        float Max(double from, double to)
        {
            var best = 0f;
            for (var i = (int)(from * 48000); i < (int)(to * 48000); i++)
            {
                best = System.Math.Max(best, System.Math.Abs(s[2 * i]));
            }
            return best;
        }
        Assert.True(Max(0.0, 0.1) < 0.3f * Max(0.38, 0.42));
        Assert.True(Max(0.8, 0.9) < 0.3f * Max(0.38, 0.42));
    }

    [Fact]
    public void Drive_off_leaves_a_sound_as_it_was()
    {
        var spec = FlashSoundSpec.Version2();
        Assert.Equal(0f, spec.Drive);
        Assert.Equal(0f, FlashSoundSpec.Version1().Drive);
    }
}
