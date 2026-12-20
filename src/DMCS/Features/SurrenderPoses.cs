using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DMCS.Core;
using ThunderRoad;
using UnityEngine;

namespace DMCS
{
    /// <summary>
    /// Step 4c, the ways a beaten enemy gives up (player wish 2026-12-04). Picks one of the game's own Start/Loop/End
    /// trios by the Mod Menu weights (SurrenderPoseRule), holds the stand-up the way BrainModuleFear does (the brain's tree
    /// wakes when the End clip is over), and watches the animated head frame by frame for a snap from the moment the
    /// enemy gives up until its brain wakes.
    /// </summary>
    public static class SurrenderPoses
    {
        private const string Channel = "Adrenaline";
        private const string KneelId = "HumanIdleExamineKneel";
        private const string CowerId = "HumanCower";

        /// <summary>In the game's catalog (catalog_bas.json) but used by no AnimationData: DMCS loads it itself.</summary>
        private const string LookingUpLoopAddress = "Bas.Animation.Idle.KneelingLoop";

        private static readonly System.Random Dice = new System.Random();
        private static readonly StandUpQueue<int> Waking = new StandUpQueue<int>();
        private static readonly Dictionary<int, Watched> Watching = new Dictionary<int, Watched>();
        private static readonly List<AnimatorClipInfo> Clips = new List<AnimatorClipInfo>();
        private static readonly List<int> Done = new List<int>();
        private static readonly SurrenderChoice[] Choices = new SurrenderChoice[3];

        private static bool _loopRequested;
        private static AnimationClip _lookingUpLoop;
        private static AnimationData _lookingUp;

        [ModOption(name = SurrenderSettings.KneelWeightName, tooltip = "How often a beaten enemy goes down on its knees, eyes on the ground. 0 = never.", valueSourceName = nameof(WeightValues), category = DmcsCategories.Adrenaline, categoryOrder = DmcsCategories.AdrenalineOrder, order = 32)]
        [ModOptionSlider]
        public static int KneelWeight { get; set; } = SurrenderSettings.DefaultKneelWeight;

        [ModOption(name = SurrenderSettings.LookingUpWeightName, tooltip = "How often it kneels low and looks up at you. 0 = never.", valueSourceName = nameof(WeightValues), category = DmcsCategories.Adrenaline, categoryOrder = DmcsCategories.AdrenalineOrder, order = 33)]
        [ModOptionSlider]
        public static int LookingUpWeight { get; set; } = SurrenderSettings.DefaultLookingUpWeight;

        [ModOption(name = SurrenderSettings.CowerWeightName, tooltip = "How often it crouches and cowers with its arms up instead.\n0 = never. All three at 0: it kneels.", valueSourceName = nameof(WeightValues), category = DmcsCategories.Adrenaline, categoryOrder = DmcsCategories.AdrenalineOrder, order = 34)]
        [ModOptionSlider]
        public static int CowerWeight { get; set; } = SurrenderSettings.DefaultCowerWeight;

        public static ModOptionInt[] WeightValues() =>
            SurrenderSettings.WeightValues().Select(v => new ModOptionInt(v == 0 ? "Never" : v.ToString(CultureInfo.InvariantCulture), v)).ToArray();

        /// <summary>Level load: start loading the one clip the catalog does not load (async; until then that pose is skipped).</summary>
        public static void Preload()
        {
            if (_loopRequested)
            {
                return;
            }
            _loopRequested = true;
            Catalog.LoadAssetAsync<AnimationClip>(LookingUpLoopAddress, loaded =>
            {
                _lookingUpLoop = loaded;
                _lookingUp = null;
                if (loaded == null)
                {
                    Dmcs.Log.Info("Surrender: the game's clip " + LookingUpLoopAddress + " did not load: \"Kneel Looking Up\" is skipped");
                    return;
                }
                // Info, once a session: the harness waits for it before the first surrender, when Debug Logging is not on yet.
                Dmcs.Log.Info("Surrender: the game's clip " + LookingUpLoopAddress + " loaded ("
                    + loaded.length.ToString("0.00", CultureInfo.InvariantCulture) + " s)");
            }, "DMCS");
        }

        /// <summary>
        /// Script unload: every brain wakes. The loaded loop clip stays for the session (one small clip, as PowerParrySound
        /// keeps its sounds); releasing it would need Unity.ResourceManager, which DMCS does not reference.
        /// </summary>
        public static void Unload() => StopAll();

        /// <summary>Picks the pose for this surrender; its animation data, never null unless the classic kneel itself is missing.</summary>
        private static SurrenderPose Pick(out AnimationData data)
        {
            Preload();
            Choices[0] = new SurrenderChoice(SurrenderPose.Kneel, KneelWeight, Ready(DataFor(SurrenderPose.Kneel)));
            Choices[1] = new SurrenderChoice(SurrenderPose.KneelLookingUp, LookingUpWeight, Ready(DataFor(SurrenderPose.KneelLookingUp)));
            Choices[2] = new SurrenderChoice(SurrenderPose.Cower, CowerWeight, Ready(DataFor(SurrenderPose.Cower)));
            var pose = SurrenderPoseRule.Pick(Choices, Dice.NextDouble());
            data = DataFor(pose);
            return pose;
        }

        private static AnimationData DataFor(SurrenderPose pose)
        {
            switch (pose)
            {
                case SurrenderPose.KneelLookingUp: return LookingUp();
                case SurrenderPose.Cower: return Catalog.GetData<AnimationData>(CowerId, false);
                default: return Catalog.GetData<AnimationData>(KneelId, false);
            }
        }

        private static bool Ready(AnimationData data) =>
            data?.animationClips != null && data.animationClips.Count > 0 && data.animationClips.All(c => c.animationClip != null);

        /// <summary>The classic kneel's own Start and End around the game's plain kneeling loop (the Start ends where it begins).</summary>
        private static AnimationData LookingUp()
        {
            if (_lookingUp != null || _lookingUpLoop == null)
            {
                return _lookingUp;
            }
            var kneel = Catalog.GetData<AnimationData>(KneelId, false);
            var start = kneel?.animationClips?.FirstOrDefault(c => c.step == AnimationData.Clip.Step.Start);
            var end = kneel?.animationClips?.FirstOrDefault(c => c.step == AnimationData.Clip.Step.End);
            if (start?.animationClip == null || end?.animationClip == null)
            {
                return null;
            }
            var data = new AnimationData { id = "DMCS.KneelLookingUp", useDeathCurve = kneel.useDeathCurve, allowRootMotion = kneel.allowRootMotion };
            data.animationClips.Add(Copy(start, start.animationClip, start.address, data));
            data.animationClips.Add(new AnimationData.Clip
            {
                address = LookingUpLoopAddress,
                animationClip = _lookingUpLoop,
                step = AnimationData.Clip.Step.Loop,
                container = data,
            });
            data.animationClips.Add(Copy(end, end.animationClip, end.address, data));
            data.CalculateWeight();
            _lookingUp = data;
            return data;
        }

        private static AnimationData.Clip Copy(AnimationData.Clip original, AnimationClip clip, string address, AnimationData container) =>
            new AnimationData.Clip
            {
                address = address,
                animationClip = clip,
                step = original.step,
                animationSpeed = original.animationSpeed,
                weight = original.weight,
                chance = original.chance,
                container = container,
            };

        /// <summary>It gives up: a pending wake from an earlier surrender is dropped, the snap watch starts.</summary>
        public static void Begin(Creature creature, KneelReason reason, float window)
        {
            Forget(creature);
            var pose = Pick(out var data);
            if (!Ready(data))
            {
                Dmcs.Log.Debug(Channel, "surrender animation " + SurrenderPoseRule.Name(pose) + " not loaded: "
                    + (data?.animationClips == null ? "no catalog entry"
                        : string.Join(", ", data.animationClips.Select(c => c.address + "=" + (c.animationClip != null ? "ok" : "null")))));
            }
            var watched = new Watched(creature, pose, data, reason, window);
            Watching[creature.GetInstanceID()] = watched;
            watched.UpdatePose();
        }

        /// <summary>
        /// Not executed, it stands up: the End clip plays (Creature.StopAnimation), the brain's tree wakes when it is over.
        /// False when there is nothing to wait for: the caller wakes the brain at once.
        /// </summary>
        public static bool StandUp(Creature creature)
        {
            var id = creature.GetInstanceID();
            if (!Watching.TryGetValue(id, out var watched) || !watched.Started)
            {
                return false;
            }
            var end = watched.Data.animationClips.FirstOrDefault(c => c.step == AnimationData.Clip.Step.End)?.animationClip;
            if (end == null)
            {
                return false;
            }
            watched.StandingUp = true;
            Waking.Add(id, SurrenderTiming.BrainWakesAt(Time.time, end.length));
            return true;
        }

        /// <summary>Executed or dead: no stand-up, the watch ends.</summary>
        public static void Forget(Creature creature)
        {
            if (creature == null)
            {
                return;
            }
            var id = creature.GetInstanceID();
            if (Watching.TryGetValue(id, out var watched))
            {
                EndWatch(id);
                Dmcs.Log.Debug(Channel, "surrender of " + watched.Name + " (" + SurrenderPoseRule.Name(watched.Pose) + ") over: " + watched.Summary());
            }
        }

        private static void EndWatch(int id)
        {
            Waking.Cancel(id);
            Watching[id].ReleasePose();
            Watching.Remove(id);
        }

        // Creature.StopAnimation clears the loop request immediately. The animator can still
        // be in Start, blending into Loop or playing End. Track only this surrender's clips.
        private static bool StillPlaying(int id)
        {
            if (!Watching.TryGetValue(id, out var watched) || watched.Data == null
                || watched.Creature == null || watched.Creature.isKilled)
            {
                return false;
            }
            var animator = watched.Creature.animator;
            if (animator == null || !animator.isActiveAndEnabled || !animator.isInitialized)
            {
                return false;
            }
            var layer = animator.GetLayerIndex("FullBody");
            if (layer < 0)
            {
                return false;
            }
            animator.GetCurrentAnimatorClipInfo(layer, Clips);
            if (ContainsPose(watched.Data))
            {
                return true;
            }
            if (!animator.IsInTransition(layer))
            {
                return false;
            }
            animator.GetNextAnimatorClipInfo(layer, Clips);
            return ContainsPose(watched.Data);
        }

        private static bool ContainsPose(AnimationData data)
        {
            foreach (var active in Clips)
            {
                foreach (var pose in data.animationClips)
                {
                    if (active.clip != null && active.clip == pose.animationClip)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>After animation and IK, immediately before rendering (FrameWatch).</summary>
        internal static void Observe()
        {
            var now = Time.timeAsDouble;
            foreach (var watched in Watching.Values)
            {
                watched.Observe(now);
            }
        }

        /// <summary>Brain scheduling runs independently of rendering and debug logging.</summary>
        public static void Update()
        {
            if (Watching.Count == 0)
            {
                return;
            }
            Done.Clear();
            foreach (var pair in Watching)
            {
                var creature = pair.Value.Creature;
                if (creature == null || creature.isKilled || !creature.isActiveAndEnabled)
                {
                    Done.Add(pair.Key);
                    continue;
                }
                pair.Value.UpdatePose();
            }
            foreach (var id in Done)
            {
                EndWatch(id);
            }
            foreach (var id in Waking.TakeDue(Time.time, StillPlaying))
            {
                if (Watching.TryGetValue(id, out var watched))
                {
                    EndWatch(id);
                    Wake(watched.Creature);
                    Dmcs.Log.Debug(Channel, watched.Name + " stood up (" + SurrenderPoseRule.Name(watched.Pose) + "): it fights again; " + watched.Summary());
                }
            }
        }

        /// <summary>Feature off, level unload, script stop: every brain wakes now, every watch ends.</summary>
        public static void StopAll()
        {
            foreach (var watched in Watching.Values)
            {
                watched.ReleasePose();
            }
            foreach (var id in Waking.TakeAll())
            {
                if (Watching.TryGetValue(id, out var watched))
                {
                    Wake(watched.Creature);
                }
            }
            Watching.Clear();
        }

        /// <summary>Release our tree pause even during a stun. BrainData.isActive keeps the brain asleep until wake.</summary>
        private static void Wake(Creature creature)
        {
            if (creature == null || creature.isKilled || creature.brain?.instance == null || creature.brain.isIncapacitated)
            {
                return;
            }
            creature.brain.instance.updateTree = true;
        }

        private sealed class Watched
        {
            private readonly PoseSnapWatch _watch = new PoseSnapWatch();
            private readonly Transform _head;
            private readonly KneelReason _reason;
            private readonly float _window;
            private readonly BrainModuleLookAt _lockedGaze;
            private Animator _unculled;
            private int _snaps;

            public Watched(Creature creature, SurrenderPose pose, AnimationData data, KneelReason reason, float window)
            {
                Creature = creature;
                Pose = pose;
                Data = data;
                _reason = reason;
                _window = window;
                // Stopping gaze once still lets combat retarget during the pose. Once
                // StopAnimation clears the playing flag, that gaze straightens the spine.
                var gaze = creature.brain.instance.GetModule<BrainModuleLookAt>(false);
                if (gaze != null && !gaze.actionLock)
                {
                    gaze.StopLookAt();
                    gaze.actionLock = true;
                    _lockedGaze = gaze;
                }
                Name = creature.name;
                _head = creature.animator != null && creature.animator.isHuman ? creature.animator.GetBoneTransform(HumanBodyBones.Head) : null;
                Source = _head != null ? "animated head" : "ragdoll head";
                if (_head == null)
                {
                    _head = creature.ragdoll?.headPart?.transform;
                }
            }

            public Creature Creature { get; }
            public SurrenderPose Pose { get; }
            public string Name { get; }
            public AnimationData Data { get; }
            public bool Started { get; private set; }
            public bool StandingUp { get; set; }
            private string Phase => StandingUp ? "stands up" : "gives up";
            private string Source { get; }

            public void UpdatePose()
            {
                var animator = Creature.animator;
                if (animator == null || !animator.isInitialized)
                {
                    return;
                }
                // In NoPhysic, Unity may advance the clip offscreen without writing the
                // bones. Keep this pose animated through its End, even across range changes.
                if (Creature.ragdoll?.state == Ragdoll.State.NoPhysic
                    && animator.cullingMode == AnimatorCullingMode.CullUpdateTransforms)
                {
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    _unculled = animator;
                }

                // An attack and the surrender start can share dynamicStartClipA. PlayAnimation
                // resets the interrupt trigger, so let the previous one-shot finish blending out.
                if (Started || animator.GetInteger(ThunderRoad.Creature.hashDynamicOneShot) != 0 || !Ready(Data))
                {
                    return;
                }
                Creature.PlayAnimation(Data);
                Started = true;
                Dmcs.Log.Debug(Channel, Name + " kneels (" + _reason + "): execute within "
                    + _window.ToString("0", CultureInfo.InvariantCulture) + " s (dynamic animation "
                    + (Creature.isPlayingDynamicAnimation ? "playing" : "NOT playing") + "; clips "
                    + string.Join(", ", Data.animationClips.Select(c => c.step + " "
                        + c.animationClip.length.ToString("0.00", CultureInfo.InvariantCulture) + " s"))
                    + "; pose " + SurrenderPoseRule.Name(Pose) + ")");
            }

            public void ReleasePose()
            {
                // CreatureDeath takes over the gaze lock for its own animation.
                if (_lockedGaze != null && Creature != null && !Creature.isKilled)
                {
                    _lockedGaze.actionLock = false;
                }
                // Standing selects AlwaysAnimate itself. Leave a new rig or state alone.
                if (_unculled != null && Creature != null && Creature.animator == _unculled
                    && Creature.ragdoll?.state == Ragdoll.State.NoPhysic
                    && _unculled.cullingMode == AnimatorCullingMode.AlwaysAnimate)
                {
                    _unculled.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                }
            }

            public void Observe(double now)
            {
                if (Creature == null || Creature.isKilled || _head == null)
                {
                    return;
                }
                if (Creature.ragdoll != null && (Creature.ragdoll.state == Ragdoll.State.Destabilized || Creature.ragdoll.state == Ragdoll.State.Inert))
                {
                    // Pushed over or limp: the pose is the physics' now, not the animation's.
                    _watch.Reset();
                    return;
                }
                var p = _head.position;
                var root = Creature.transform.position;
                var jump = _watch.Sample(now, p.x, p.y, p.z, root.x, root.y, root.z);
                if (jump > 0f && _snaps++ == 0)
                {
                    Dmcs.Log.Debug(Channel, "glitch: surrender snap on " + Name + " (" + SurrenderPoseRule.Name(Pose) + ", " + Phase + "): "
                        + Source + " moved relative to the NPC by " + jump.ToString("0.00", CultureInfo.InvariantCulture) + " m in "
                        + _watch.SampleSeconds.ToString("0.000", CultureInfo.InvariantCulture) + " s");
                }
            }

            public string Summary() =>
                Source + " fastest " + _watch.FastestSpeed.ToString("0.00", CultureInfo.InvariantCulture) + " m/s, " + _snaps + " snaps";
        }
    }
}
