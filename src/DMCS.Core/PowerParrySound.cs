namespace DMCS.Core
{
    /// <summary>
    /// The sound of a power parry (Nadi 2026-11-30: "den sekiro sound so wie die from software parry mod"). The clips are
    /// the mod FSParry Rekindled's own (Nexus 13622), loaded from its catalog by the addresses its LoadSFX uses (read in
    /// version 1.0); DMCS ships none, so without that mod the power parry stays silent as before.
    /// </summary>
    public static class PowerParrySoundSettings
    {
        public const string SoundName = "Power Parry Sound";
        public const string VolumeName = "Power Parry Sound Volume";

        /// <summary>The mod's folder under StreamingAssets/Mods (its ModData.folderName) and the prefix of its addresses.</summary>
        public const string FsParryFolder = "FromSoftwareParryRekindled";

        public const string Off = "Off";
        public const string SekiroHuge = "Sekiro Perfect Deflect";
        public const string Sekiro = "Sekiro Deflect";
        public const string SekiroDeathblow = "Sekiro Deathblow";
        public const string DarkSouls = "Dark Souls";
        public const string DarkSouls2 = "Dark Souls 2";
        public const string DarkSouls3 = "Dark Souls 3";
        public const string Bloodborne = "Bloodborne";
        public const string DemonsSouls = "Demon's Souls";
        public const string EldenRing = "Elden Ring";

        public static readonly string[] Choices = { Off, SekiroHuge, Sekiro, SekiroDeathblow, DarkSouls, DarkSouls2, DarkSouls3, Bloodborne, DemonsSouls, EldenRing };

        /// <summary>The big ring of Sekiro's perfect deflect: a power parry knocks the weapon away.</summary>
        public const string Default = SekiroHuge;

        /// <summary>As FSParry's own SFX Volume default (50 %).</summary>
        public static readonly SliderSpec Volume = new SliderSpec(VolumeName, 0f, 1f, 0.05f, 0.5f);

        /// <summary>FSParry's catalog address of the clip, or null (Off, unknown).</summary>
        public static string Address(string choice)
        {
            switch (choice)
            {
                case SekiroHuge: return FsParryFolder + ".SekiroParryHugeSFX";
                case Sekiro: return FsParryFolder + ".SekiroParryNormalSFX";
                case SekiroDeathblow: return FsParryFolder + ".DeathBlowSFX";
                case DarkSouls: return FsParryFolder + ".DS1ParrySFX";
                case DarkSouls2: return FsParryFolder + ".DS2ParrySFX";
                case DarkSouls3: return FsParryFolder + ".DS3Parry2SFX";
                case Bloodborne: return FsParryFolder + ".BloodborneParrySFX";
                case DemonsSouls: return FsParryFolder + ".DeSRParrySFX";
                case EldenRing: return FsParryFolder + ".EldenRingParrySFX";
                default: return null;
            }
        }

        /// <summary>A power parry that knocked (or tried to knock) the weapon away, a clip chosen, FSParry loaded, audible.</summary>
        public static bool Plays(ParryDecision decision, string choice, bool fsParryLoaded, float volume)
        {
            return decision == ParryDecision.PowerParry && fsParryLoaded && volume > 0f && Address(choice) != null;
        }
    }
}
