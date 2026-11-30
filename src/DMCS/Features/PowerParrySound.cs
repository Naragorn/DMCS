using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using DMCS.Core;
using ThunderRoad;
using UnityEngine;

namespace DMCS
{
    /// <summary>
    /// A power parry rings (<see cref="PowerParrySoundSettings"/>): a clip of FSParry Rekindled, or DMCS's own deflect ring
    /// without it. Played on DMCS's own 2D AudioSource, as FSParry plays its parry clips, pitched with the game's time scale
    /// as FSParry does.
    ///
    /// One sound only: FSParry answers the same parry event with its own clip (parrySFXsource, deathblowSFXsource,
    /// postureSFXsource: static fields of its script, read in version 1.0; all played inside that event, none later). When
    /// DMCS rings, those three sources are muted in DMCS's handler (covers FSParry's handler running before or after
    /// DMCS's), and stopped and unmuted in DMCS's next update: whatever FSParry started for this parry never sounds.
    ///
    /// Loading: FSParry's clip from its catalog and the own ring (built on a worker thread) when a level has loaded, and
    /// again after a parry when the choice changed. Per frame: two checks, nothing else unless something is pending.
    /// </summary>
    internal static class PowerParrySound
    {
        private const string Channel = "Parry";
        private const int Rate = 48000;
        private const BindingFlags Statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly string[] FsParrySourceFields = { "parrySFXsource", "deathblowSFXsource", "postureSFXsource" };

        [ModOption(
            name = PowerParrySoundSettings.SoundName,
            tooltip = "The sound of a power parry. The game sounds come from the mod FSParry Rekindled; without it, DMCS plays its own deflect sound.",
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

        private static AudioClip _fsClip;
        private static string _fsClipAddress;
        private static string _fsLoadingAddress;
        private static string _fsMissingAddress;

        private static Task<float[]> _ownTask;
        private static AudioClip _ownClip;

        private static bool _fsMissLogged;
        private static Type _fsType;
        private static FieldInfo[] _fsSources = new FieldInfo[0];
        private static AudioSource[] _silenced = new AudioSource[0];

        /// <summary>FSParry Rekindled's script is loaded. A miss is looked up again (mods are added one by one), a hit is kept.</summary>
        private static bool FsParryLoaded
        {
            get
            {
                if (_fsType != null)
                {
                    return true;
                }
                foreach (var mod in ModManager.loadedMods)
                {
                    var script = mod?.thunderScripts?.FirstOrDefault(s => s != null && s.GetType().FullName == FsParryRule.ScriptTypeName);
                    if (script != null)
                    {
                        _fsType = script.GetType();
                        _fsSources = FsParrySourceFields.Select(n => _fsType.GetField(n, Statics)).Where(f => f != null && f.FieldType == typeof(AudioSource)).ToArray();
                        Dmcs.Log.Info("Power parry sound: FSParry Rekindled found, " + _fsSources.Length + " of its " + FsParrySourceFields.Length + " sound sources known (silenced while DMCS rings)");
                        return true;
                    }
                }
                if (!_fsMissLogged)
                {
                    _fsMissLogged = true;
                    Dmcs.Log.Debug(Channel, "power parry sound: FSParry Rekindled not loaded (yet): DMCS's own deflect sound");
                }
                return false;
            }
        }

        private static bool FsClipMissing => _fsMissingAddress != null && _fsMissingAddress == PowerParrySoundSettings.Address(Sound);

        /// <summary>Loads what the chosen sound needs, ahead of the first power parry (a level has loaded; every parry).</summary>
        public static void Preload()
        {
            switch (PowerParrySoundSettings.Source(Sound, FsParryLoaded, FsClipMissing))
            {
                case PowerParrySoundSource.FsParryClip:
                    LoadFsClip(PowerParrySoundSettings.Address(Sound));
                    break;
                case PowerParrySoundSource.Own:
                    if (_ownTask == null)
                    {
                        var spec = PowerParrySoundSettings.OwnSpec();
                        _ownTask = Task.Run(() => FlashSound.Generate(Rate, 1, spec));
                    }
                    break;
            }
        }

        private static void LoadFsClip(string address)
        {
            if (address == _fsClipAddress || address == _fsLoadingAddress || address == _fsMissingAddress)
            {
                return;
            }
            _fsLoadingAddress = address;
            Catalog.LoadAssetAsync<AudioClip>(address, loaded =>
            {
                if (_fsLoadingAddress == address)
                {
                    _fsLoadingAddress = null;
                }
                if (loaded == null)
                {
                    _fsMissingAddress = address;
                    Dmcs.Log.Info("Power parry sound: FSParry's clip " + address + " not found (another version of the mod?): DMCS's own deflect sound instead");
                    Preload();
                    return;
                }
                _fsClip = loaded;
                _fsClipAddress = address;
                Dmcs.Log.Debug(Channel, "power parry sound: " + address + " loaded");
            }, "DMCS");
        }

        /// <summary>The parry's decision is known: ring for a power parry, and keep FSParry's sound of it quiet.</summary>
        public static void OnParry(ParryDecision decision)
        {
            try
            {
                var fsLoaded = FsParryLoaded;
                var missing = FsClipMissing;
                if (PowerParrySoundSettings.SilencesFsParry(decision, Sound, fsLoaded, missing, Volume))
                {
                    MuteFsParry();
                }
                if (!PowerParrySoundSettings.Plays(decision, Sound, fsLoaded, missing, Volume))
                {
                    return;
                }
                var source = PowerParrySoundSettings.Source(Sound, fsLoaded, missing);
                var clip = source == PowerParrySoundSource.FsParryClip ? FsClipForChoice() : OwnClip();
                if (clip == null)
                {
                    // Still loading (the choice changed just now): this one stays silent, the next one rings.
                    Preload();
                    Dmcs.Log.Debug(Channel, "power parry sound: " + Sound + " (" + source + ") still loading, silent this time");
                    return;
                }
                EnsureSource();
                _source.Stop();
                _source.clip = clip;
                _source.volume = Volume;
                _source.pitch = Time.timeScale;
                _source.Play();
                Dmcs.Log.Debug(Channel, "power parry sound: " + Sound + " (" + source + ")" + (_silenced.Length > 0 ? ", FSParry's silenced" : string.Empty));
            }
            catch (Exception ex)
            {
                Dmcs.Log.Info("Power parry sound error: " + ex);
            }
        }

        /// <summary>Every frame: FSParry's silenced sources stopped and unmuted; the own clip made once built; pitch in slow motion.</summary>
        public static void Update()
        {
            if (_silenced.Length > 0)
            {
                ReleaseFsParry(stop: true);
            }
            if (_ownClip == null && _ownTask != null && _ownTask.IsCompleted)
            {
                OwnClip();
            }
            if (_source != null && _source.isPlaying)
            {
                _source.pitch = Time.timeScale;
            }
        }

        /// <summary>Feature off or level unloading: a ringing clip stops, FSParry's sources are given back.</summary>
        public static void Stop()
        {
            if (_source != null && _source.isPlaying)
            {
                _source.Stop();
            }
            if (_silenced.Length > 0)
            {
                ReleaseFsParry(stop: false);
            }
        }

        private static AudioClip FsClipForChoice() => _fsClipAddress == PowerParrySoundSettings.Address(Sound) ? _fsClip : null;

        /// <summary>The own ring as a clip, made on the main thread once its samples are built; null before.</summary>
        private static AudioClip OwnClip()
        {
            if (_ownClip != null)
            {
                return _ownClip;
            }
            if (_ownTask == null || !_ownTask.IsCompleted)
            {
                return null;
            }
            if (_ownTask.IsFaulted)
            {
                Dmcs.Log.Info("Power parry sound: building DMCS's own deflect sound failed: " + _ownTask.Exception);
                _ownTask = null;
                return null;
            }
            var samples = _ownTask.Result;
            _ownClip = AudioClip.Create("DMCS Power Parry (" + PowerParrySoundSettings.Own + ")", samples.Length / 2, 2, Rate, false);
            _ownClip.SetData(samples, 0);
            Dmcs.Log.Debug(Channel, "power parry sound: own deflect built (" + _ownClip.length.ToString("0.00", CultureInfo.InvariantCulture) + " s)");
            return _ownClip;
        }

        /// <summary>Mutes FSParry's sound sources for this parry: what it plays now (before or after this) stays silent.</summary>
        private static void MuteFsParry()
        {
            if (_fsSources.Length == 0)
            {
                return;
            }
            var sources = _fsSources.Select(f => f.GetValue(null) as AudioSource).Where(s => s != null && !s.mute).ToArray();
            foreach (var s in sources)
            {
                s.mute = true;
            }
            _silenced = _silenced.Concat(sources).ToArray();
        }

        /// <summary>
        /// Gives FSParry's sources back. With <paramref name="stop"/>: what they started for the silenced parry is stopped
        /// first (Stop ends PlayOneShot sounds too: the posture clips), so unmuting does not bring it back mid-clip.
        /// </summary>
        private static void ReleaseFsParry(bool stop)
        {
            foreach (var s in _silenced)
            {
                if (s == null)
                {
                    continue;
                }
                if (stop)
                {
                    s.Stop();
                }
                s.mute = false;
            }
            _silenced = new AudioSource[0];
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
