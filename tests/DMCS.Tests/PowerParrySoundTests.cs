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
    [InlineData("something else")]
    [InlineData(null)]
    public void Off_or_an_unknown_choice_plays_nothing(string choice)
    {
        Assert.Null(PowerParrySoundSettings.Address(choice));
    }

    [Fact]
    public void Every_choice_but_off_has_a_clip()
    {
        foreach (var c in PowerParrySoundSettings.Choices)
        {
            Assert.Equal(c == PowerParrySoundSettings.Off, PowerParrySoundSettings.Address(c) == null);
        }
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
    [InlineData(ParryDecision.PowerParry, PowerParrySoundSettings.Off, true, 0.5f, false)]
    [InlineData(ParryDecision.PowerParry, PowerParrySoundSettings.SekiroHuge, false, 0.5f, false)]
    [InlineData(ParryDecision.PowerParry, PowerParrySoundSettings.SekiroHuge, true, 0f, false)]
    [InlineData(ParryDecision.Counter, PowerParrySoundSettings.SekiroHuge, true, 0.5f, false)]
    [InlineData(ParryDecision.PowerChanceFailed, PowerParrySoundSettings.SekiroHuge, true, 0.5f, false)]
    [InlineData(ParryDecision.TakenByClash, PowerParrySoundSettings.SekiroHuge, true, 0.5f, false)]
    [InlineData(ParryDecision.TooSlow, PowerParrySoundSettings.SekiroHuge, true, 0.5f, false)]
    public void Only_a_power_parry_rings_and_only_when_FSParry_is_there(ParryDecision decision, string choice, bool fsParryLoaded, float volume, bool plays)
    {
        Assert.Equal(plays, PowerParrySoundSettings.Plays(decision, choice, fsParryLoaded, volume));
    }
}
