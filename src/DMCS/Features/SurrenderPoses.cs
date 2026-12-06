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
        public static SurrenderPose Pick(out AnimationData data)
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
        public static void Begin(Creature creature, SurrenderPose pose)
        {
            var id = creature.GetInstanceID();
            Waking.Cancel(id);
            Watching[id] = new Watched(creature, pose);
        }

        /// <summary>
        /// Not executed, it stands up: the End clip plays (Creature.StopAnimation), the brain's tree wakes when it is over.
        /// False when there is nothing to wait for: the caller wakes the brain at once.
        /// </summary>
        public static bool StandUp(Creature creature, AnimationData data)
        {
            var end = data?.animationClips?.FirstOrDefault(c => c.step == AnimationData.Clip.Step.End)?.animationClip;
            if (creature == null || end == null)
            {
                return false;
            }
            var id = creature.GetInstanceID();
            Waking.Add(id, SurrenderTiming.BrainWakesAt(Time.time, end.length));
            if (Watching.TryGetValue(id, out var watched))
            {
                watched.Phase = "stands up";
            }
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
            Waking.Cancel(id);
            if (Watching.TryGetValue(id, out var watched))
            {
                Watching.Remove(id);
                Dmcs.Log.Debug(Channel, "surrender of " + watched.Name + " (" + SurrenderPoseRule.Name(watched.Pose) + ") over: " + watched.Summary());
            }
        }

        /// <summary>Each frame: the heads of the enemies giving up or standing up, and the brains whose stand-up is over.</summary>
        public static void Update()
        {
            var dt = Time.deltaTime;
            Done.Clear();
            foreach (var pair in Watching)
            {
                // Only a gone or dead one leaves here; one still standing up stays until its wake.
                if (!pair.Value.Step(dt) && !Waking.Contains(pair.Key))
                {
                    Done.Add(pair.Key);
                }
            }
            foreach (var id in Done)
            {
                Watching.Remove(id);
            }
            foreach (var id in Waking.TakeDue(Time.time))
            {
                if (Watching.TryGetValue(id, out var watched))
                {
                    Watching.Remove(id);
                    Wake(watched.Creature);
                    Dmcs.Log.Debug(Channel, watched.Name + " stood up (" + SurrenderPoseRule.Name(watched.Pose) + "): it fights again; " + watched.Summary());
                }
            }
        }

        /// <summary>Feature off, level unload, script stop: every brain wakes now, every watch ends.</summary>
        public static void StopAll()
        {
            foreach (var id in Waking.TakeAll())
            {
                if (Watching.TryGetValue(id, out var watched))
                {
                    Wake(watched.Creature);
                }
            }
            Watching.Clear();
        }

        /// <summary>As BrainModuleFear.OnCycle when the stand-up is over: the tree runs again unless it is unconscious.</summary>
        private static void Wake(Creature creature)
        {
            if (creature == null || creature.isKilled || creature.brain?.instance == null || creature.brain.isUnconscious)
            {
                return;
            }
            creature.brain.instance.updateTree = true;
        }

        private sealed class Watched
        {
            private readonly PoseSnapWatch _watch = new PoseSnapWatch();
            private readonly Transform _head;
            private int _snaps;

            public Watched(Creature creature, SurrenderPose pose)
            {
                Creature = creature;
                Pose = pose;
                Name = creature.name;
                Phase = "gives up";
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
            public string Phase { get; set; }
            private string Source { get; }

            /// <summary>False when the creature is gone or dead. No head to read: nothing is judged, the entry stays for its wake.</summary>
            public bool Step(float dt)
            {
                if (Creature == null || Creature.isKilled)
                {
                    return false;
                }
                if (_head == null)
                {
                    return true;
                }
                if (Creature.ragdoll != null && (Creature.ragdoll.state == Ragdoll.State.Destabilized || Creature.ragdoll.state == Ragdoll.State.Inert))
                {
                    // Pushed over or limp: the pose is the physics' now, not the animation's.
                    _watch.Reset();
                    return true;
                }
                var p = _head.position;
                var jump = _watch.Step(p.x, p.y, p.z, dt);
                if (jump > 0f && _snaps++ == 0)
                {
                    Dmcs.Log.Debug(Channel, "glitch: surrender snap on " + Name + " (" + SurrenderPoseRule.Name(Pose) + ", " + Phase + "): "
                        + Source + " moved " + jump.ToString("0.00", CultureInfo.InvariantCulture) + " m in "
                        + dt.ToString("0.000", CultureInfo.InvariantCulture) + " s");
                }
                return true;
            }

            public string Summary() =>
                Source + " fastest " + _watch.FastestSpeed.ToString("0.00", CultureInfo.InvariantCulture) + " m/s, " + _snaps + " snaps";
        }
    }
}
