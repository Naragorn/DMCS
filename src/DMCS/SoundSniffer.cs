using System;
using System.Globalization;
using DMCS.Core;
using ThunderRoad;
using UnityEngine;

namespace DMCS
{
    /// <summary>
    /// Debug Logging only: after the player kills a creature, logs every sound that starts within <see cref="SoundSniff.Window"/>
    /// seconds (clip, the object playing it, its mixer group), so a sound heard in the game can be named
    /// (<see cref="SoundSniff"/>). Costs nothing without Debug Logging or outside the window; inside it, one scan of the
    /// active audio sources per frame (a debug aid, for under a second after a kill).
    /// </summary>
    internal static class SoundSniffer
    {
        private const string Channel = "Sounds";
        private static readonly SoundSniff Sniff = new SoundSniff();
        private static bool _hooked;

        public static void Start()
        {
            if (!_hooked)
            {
                EventManager.onCreatureKill += OnKill;
                _hooked = true;
            }
        }

        public static void Stop()
        {
            if (_hooked)
            {
                EventManager.onCreatureKill -= OnKill;
                _hooked = false;
            }
        }

        private static void OnKill(Creature creature, Player player, CollisionInstance hit, EventTime time)
        {
            if (!Dmcs.Log.DebugEnabled || time != EventTime.OnStart || creature == null || creature.isPlayer)
            {
                return;
            }
            var attacker = hit?.sourceColliderGroup?.collisionHandler?.item?.mainHandler?.creature;
            Sniff.Start(Time.unscaledTime);
            Dmcs.Log.Debug(Channel, "kill of " + creature.name + " (" + (hit?.damageStruct.hitRagdollPart != null ? hit.damageStruct.hitRagdollPart.type.ToString() : "no part")
                + ", " + (hit != null ? hit.damageStruct.damageType.ToString() : "no hit") + (attacker != null && attacker.isPlayer ? ", by the player" : string.Empty)
                + "): sounds that start now");
            Scan();
        }

        /// <summary>Every frame: while a window is open, logs the sources that started in it.</summary>
        public static void Update()
        {
            if (Sniff.Open(Time.unscaledTime))
            {
                Scan();
            }
        }

        private static void Scan()
        {
            try
            {
                var now = Time.unscaledTime;
                foreach (var source in UnityEngine.Object.FindObjectsOfType<AudioSource>())
                {
                    var clip = source.clip;
                    if (clip == null || !source.isPlaying || !Sniff.Report(now, source.GetInstanceID(), clip.GetInstanceID(), source.time))
                    {
                        continue;
                    }
                    var parent = source.transform.parent != null ? source.transform.parent.name : "-";
                    var mixer = source.outputAudioMixerGroup != null ? source.outputAudioMixerGroup.name : "no mixer";
                    Dmcs.Log.Debug(Channel, "  '" + clip.name + "' (" + F(clip.length) + " s) on " + source.gameObject.name + " under " + parent
                        + ", mixer " + mixer + ", volume " + F(source.volume) + ", at " + F(source.time) + " s");
                }
            }
            catch (Exception ex)
            {
                Dmcs.Log.Info("Sound sniffer error: " + ex.Message);
            }
        }

        private static string F(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);
    }
}
