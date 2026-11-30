using System;
using System.Globalization;
using System.Linq;
using DMCS.Core;
using ThunderRoad;
using UnityEngine;

namespace DMCS
{
    /// <summary>
    /// A power parry rings with a clip of FSParry Rekindled (<see cref="PowerParrySoundSettings"/>): on DMCS's own 2D
    /// AudioSource, as FSParry plays its parry clips, pitched with the game's time scale as FSParry does. The clip is
    /// loaded from FSParry's catalog when a level has loaded and again after a parry when the choice changed, so the first power parry is not
    /// silent while it loads. Without FSParry nothing is loaded and nothing plays. Per frame: nothing unless it is playing.
    /// </summary>
    internal static class PowerParrySound
    {
        private const string Channel = "Parry";

        [ModOption(
            name = PowerParrySoundSettings.SoundName,
            tooltip = "The sound of a power parry. Needs the mod FSParry Rekindled, whose sounds it plays.",
            valueSourceName = nameof(SoundValues),
            category = DmcsCategories.Parry,
            categoryOrder = DmcsCategories.ParryOrder,
            order = 7)]
        public static string Sound { get; set; } = PowerParrySoundSettings.Default;

        [ModOption(
            name = PowerParrySoundSettings.VolumeName,
            tooltip = "How loud the power parry's sound is.",
            valueSourceName = nameof(VolumeValues),
            category = DmcsCategories.Advanced,
            categoryOrder = DmcsCategories.AdvancedOrder,
            order = DmcsCategories.ParryOrder * 100 + 8)]
        [ModOptionSlider]
        public static float Volume { get; set; } = PowerParrySoundSettings.Volume.Default;

        public static ModOptionString[] SoundValues() => PowerParrySoundSettings.Choices.Select(n => new ModOptionString(n, null, n)).ToArray();

        public static ModOptionFloat[] VolumeValues() =>
            PowerParrySoundSettings.Volume.Values().Select(v => new ModOptionFloat(Mathf.RoundToInt(v * 100f).ToString(CultureInfo.InvariantCulture) + " %", v)).ToArray();

        private static GameObject _host;
        private static AudioSource _source;
        private static AudioClip _clip;
        private static string _clipAddress;
        private static string _loadingAddress;
        private static bool _fsParryFound;
        private static bool _fsParryMissingLogged;

        /// <summary>
        /// FSParry Rekindled is among the loaded mods. Only a hit is kept: mods are added one by one while DMCS's script
        /// may already run, so a miss is looked up again (on the level's start and on a power parry only, never per frame).
        /// </summary>
        private static bool FsParryLoaded
        {
            get
            {
                if (_fsParryFound)
                {
                    return true;
                }
                _fsParryFound = ModManager.loadedMods.Any(m => m != null && m.folderName == PowerParrySoundSettings.FsParryFolder);
                if (_fsParryFound || !_fsParryMissingLogged)
                {
                    _fsParryMissingLogged = !_fsParryFound;
                    Dmcs.Log.Debug(Channel, "power parry sound: FSParry Rekindled " + (_fsParryFound ? "found" : "not loaded (yet), no sound"));
                }
                return _fsParryFound;
            }
        }

        /// <summary>Loads the chosen clip ahead of the first power parry (called when a level has loaded and on every parry, so a new choice is ready for the next one).</summary>
        public static void Preload()
        {
            var address = PowerParrySoundSettings.Address(Sound);
            if (address == null || !FsParryLoaded || address == _clipAddress || address == _loadingAddress)
            {
                return;
            }
            _loadingAddress = address;
            Catalog.LoadAssetAsync<AudioClip>(address, loaded =>
            {
                if (_loadingAddress == address)
                {
                    _loadingAddress = null;
                }
                if (loaded == null)
                {
                    Dmcs.Log.Info("Power parry sound: FSParry's clip " + address + " not found (another version of the mod?)");
                    return;
                }
                _clip = loaded;
                _clipAddress = address;
                Dmcs.Log.Debug(Channel, "power parry sound: " + address + " loaded");
            }, "DMCS");
        }

        /// <summary>Plays the chosen clip for this parry's decision, when it is a power parry (the rule decides).</summary>
        public static void OnParry(ParryDecision decision)
        {
            try
            {
                if (!PowerParrySoundSettings.Plays(decision, Sound, FsParryLoaded, Volume))
                {
                    return;
                }
                var address = PowerParrySoundSettings.Address(Sound);
                if (_clip == null || _clipAddress != address)
                {
                    // Not loaded yet (choice changed just now): this one stays silent, the next one rings.
                    Preload();
                    Dmcs.Log.Debug(Channel, "power parry sound: " + address + " still loading, silent this time");
                    return;
                }
                EnsureSource();
                _source.Stop();
                _source.clip = _clip;
                _source.volume = Volume;
                _source.pitch = Time.timeScale;
                _source.Play();
                Dmcs.Log.Debug(Channel, "power parry sound: " + Sound);
            }
            catch (Exception ex)
            {
                Dmcs.Log.Info("Power parry sound error: " + ex);
            }
        }

        /// <summary>Every frame: while it plays, its pitch follows slow motion (as FSParry's own sources do).</summary>
        public static void Update()
        {
            if (_source != null && _source.isPlaying)
            {
                _source.pitch = Time.timeScale;
            }
        }

        /// <summary>Feature off or level unloading: a ringing clip stops.</summary>
        public static void Stop()
        {
            if (_source != null && _source.isPlaying)
            {
                _source.Stop();
            }
        }

        private static void EnsureSource()
        {
            if (_source != null)
            {
                return;
            }
            _host = new GameObject("DMCS Power Parry Audio");
            UnityEngine.Object.DontDestroyOnLoad(_host);
            _source = _host.AddComponent<AudioSource>();
            _source.spatialBlend = 0f;
            _source.playOnAwake = false;
            _source.loop = false;
        }
    }
}
