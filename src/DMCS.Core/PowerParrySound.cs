namespace DMCS.Core
{
    /// <summary>Where a power parry's sound comes from.</summary>
    public enum PowerParrySoundSource
    {
        None,

        /// <summary>A clip of FSParry Rekindled, loaded from its catalog.</summary>
        FsParryClip,

        /// <summary>DMCS's own deflect ring (<see cref="PowerParrySoundSettings.OwnSpec"/>), built in code.</summary>
        Own,
    }

    /// <summary>
    /// The sound of a power parry (Nadi 2026-11-30: "den sekiro sound so wie die from software parry mod"). The clips are
    /// the mod FSParry Rekindled's own (Nexus 13622), loaded from its catalog by the addresses its LoadSFX uses (read in
    /// version 1.0); DMCS ships none of them. Without that mod (or when its clip does not load) DMCS plays its own deflect
    /// ring, modelled on the Sekiro one (Nadi 2026-11-30: not bundled, an own sound instead). Only one mod sounds: while
    /// DMCS plays a power parry's sound, FSParry's own sound of that parry is silenced (Nadi: "nicht beide mods den sound").
    /// </summary>
    public static class PowerParrySoundSettings
    {
        public const string SoundName = "Power Parry Sound";
        public const string VolumeName = "Power Parry Sound Volume";

        /// <summary>The mod's folder under StreamingAssets/Mods (its ModData.folderName) and the prefix of its addresses.</summary>
        public const string FsParryFolder = "FromSoftwareParryRekindled";

        public const string Off = "Off";
        public const string Own = "DMCS Deflect";
        public const string SekiroHuge = "Sekiro Perfect Deflect";
        public const string Sekiro = "Sekiro Deflect";
        public const string SekiroDeathblow = "Sekiro Deathblow";
        public const string DarkSouls = "Dark Souls";
        public const string DarkSouls2 = "Dark Souls 2";
        public const string DarkSouls3 = "Dark Souls 3";
        public const string Bloodborne = "Bloodborne";
        public const string DemonsSouls = "Demon's Souls";
        public const string EldenRing = "Elden Ring";

        public static readonly string[] Choices = { Off, SekiroHuge, Own, Sekiro, SekiroDeathblow, DarkSouls, DarkSouls2, DarkSouls3, Bloodborne, DemonsSouls, EldenRing };

        /// <summary>The big ring of Sekiro's perfect deflect (a power parry knocks the weapon away); DMCS's own without FSParry.</summary>
        public const string Default = SekiroHuge;

        /// <summary>As FSParry's own SFX Volume default (50 %).</summary>
        public static readonly SliderSpec Volume = new SliderSpec(VolumeName, 0f, 1f, 0.05f, 0.5f);

        /// <summary>FSParry's catalog address of the clip, or null (Off, DMCS's own, unknown).</summary>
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

        /// <summary>
        /// DMCS's own deflect ring, played when FSParry is not there (or chosen): modelled on FSParry's "SekiroParryHugeSFX"
        /// (Sekiro's perfect deflect), measured 2026-11-30 from the clip in the installed mod (48 kHz mono, 4.16 s): a
        /// broadband strike in the first 50 ms with a short low thump (47-180 Hz); then a metallic ring that blooms
        /// 0.1-0.6 s after the hit, loud to ~0.6 s (-5 dB) and about 17 dB/s quieter after that. Its partials, with the
        /// time of their peak and their decay: high ones early and short (3345/4503/7533 Hz, 0.1-0.25 s, ~0.25 s), the
        /// middle ones later (1752/1877/2533 Hz, 0.3-0.5 s, 0.27-0.45 s), the low ones last and long (995/1086/1578 Hz,
        /// 0.4-0.6 s, 0.8-1.9 s). Nothing of the clip is shipped; only these numbers.
        /// </summary>
        public static FlashSoundSpec OwnSpec() => new FlashSoundSpec
        {
            Duration = 4.2f,
            Peak = 0.86f,
            Hold = 0.1f,
            Decay1 = 0.5f,
            Knee = 1.5f,
            Decay2 = 0.35f,
            LowSlower = 1f,
            PitchDrop = 0f,
            Subs = new[] { new Partial(47f, 1.2f, 0f), new Partial(100f, 0.8f, 0f), new Partial(140f, 0.5f, 0f), new Partial(180f, 0.6f, 0f) },
            SubsLevel = 0.08f,
            SubNoiseLevel = 0f,
            BodyHz = 400f,
            BodyLevel = 2f,
            BodyDecay = 0.08f,
            BodyFloor = 0.4f,
            BodyBurst = 1f,
            UpperHz = 6000f,
            UpperLevel = 0.9f,
            UpperDecay = 0.12f,
            UpperFloor = 0.02f,
            StrikeHz = 3000f,
            StrikeLevel = 1.2f,
            StrikeDecay = 0.035f,
            Ring = new[]
            {
                new Partial(995f, 0.22f, 0.55f, 0.4f), new Partial(1086f, 0.09f, 0.7f, 0.6f), new Partial(1301f, 0.05f, 0.6f, 0.3f),
                new Partial(1403f, 0.11f, 0.5f, 0.3f), new Partial(1543f, 0.09f, 0.5f, 0.5f), new Partial(1578f, 0.2f, 0.55f, 0.4f),
                new Partial(1752f, 0.35f, 0.4f, 0.5f), new Partial(1877f, 0.32f, 0.27f, 0.3f), new Partial(2168f, 0.18f, 0.4f, 0.4f),
                new Partial(2510f, 0.18f, 0.35f, 0.3f), new Partial(2533f, 0.35f, 0.32f, 0.4f), new Partial(2813f, 0.06f, 0.38f),
                new Partial(3345f, 0.25f, 0.27f, 0.12f), new Partial(3713f, 0.06f, 0.26f), new Partial(4503f, 0.25f, 0.22f, 0.25f),
                new Partial(7533f, 0.1f, 0.15f),
            },
            RingLevel = 1f,
            Drive = 2.5f,
        };

        /// <summary>
        /// Where the sound comes from: DMCS's own when chosen, and in place of an FSParry clip when that mod is not loaded or
        /// its clip did not load (<paramref name="fsClipMissing"/>); nothing for Off or an unknown choice.
        /// </summary>
        public static PowerParrySoundSource Source(string choice, bool fsParryLoaded, bool fsClipMissing)
        {
            if (choice == Own)
            {
                return PowerParrySoundSource.Own;
            }
            if (Address(choice) == null)
            {
                return PowerParrySoundSource.None;
            }
            return fsParryLoaded && !fsClipMissing ? PowerParrySoundSource.FsParryClip : PowerParrySoundSource.Own;
        }

        /// <summary>A power parry, a sound chosen and audible.</summary>
        public static bool Plays(ParryDecision decision, string choice, bool fsParryLoaded, bool fsClipMissing, float volume)
        {
            return decision == ParryDecision.PowerParry && volume > 0f && Source(choice, fsParryLoaded, fsClipMissing) != PowerParrySoundSource.None;
        }

        /// <summary>
        /// FSParry's own sound of this parry is silenced: DMCS plays one and FSParry is there. Off (or volume 0) leaves
        /// FSParry's sound alone, so a power parry is never silent while FSParry is installed.
        /// </summary>
        public static bool SilencesFsParry(ParryDecision decision, string choice, bool fsParryLoaded, bool fsClipMissing, float volume)
        {
            return fsParryLoaded && Plays(decision, choice, fsParryLoaded, fsClipMissing, volume);
        }
    }
}
