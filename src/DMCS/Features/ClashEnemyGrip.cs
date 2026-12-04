using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DMCS.Core;
using ThunderRoad;
using UnityEngine;

namespace DMCS
{
    /// <summary>
    /// Clash Enemy Both Hands (rules: DMCS.Core.ClashTwoHands). While an enemy's swing flashes and while its blades are
    /// locked with the player's, its free hand is steered onto its sword's handle by the game's own hand IK, the way the
    /// game holds an item in both hands for an NPC (Handle.OnGrab, GripInfo.Type.IKOnly). Nothing is grabbed, so the
    /// enemy's held items and stance stay as they are.
    /// </summary>
    internal static class ClashEnemyGrip
    {
        private const string Channel = "Clash";

        /// <summary>Seconds between the "both hands" lines of the Debug Logging (the gap the IK leaves).</summary>
        private const float LogInterval = 0.25f;

        private const string TakenOver = "the game steers the hand now";

        private static readonly Dictionary<int, Grip> Grips = new Dictionary<int, Grip>();

        /// <summary>Reused every frame: no allocation while nothing flashes.</summary>
        private static readonly HashSet<int> Keep = new HashSet<int>();

        private static readonly List<int> Ids = new List<int>();

        /// <summary>Something to do: a hand on a handle or a refusal to forget.</summary>
        internal static bool Active => Grips.Count > 0 || Refused.Count > 0;

        /// <summary>Enemies refused once per swing: the refusal is logged once, not every frame.</summary>
        private static readonly HashSet<int> Refused = new HashSet<int>();

        /// <summary>
        /// Called every frame with the enemies whose swing flashes or whose blades are locked: those take the sword in
        /// both hands, every other one lets go.
        /// </summary>
        internal static void Sync(IEnumerable<(int Id, Creature Npc, Item Weapon, RagdollHand Hand)> wanted, bool enabled, float spacing, float blend)
        {
            var now = Time.time;
            var keep = Keep;
            keep.Clear();
            foreach (var w in wanted)
            {
                keep.Add(w.Id);
                if (!Grips.ContainsKey(w.Id) && !Refused.Contains(w.Id))
                {
                    TryBegin(w.Id, w.Npc, w.Weapon, w.Hand, enabled, spacing);
                }
            }
            Refused.IntersectWith(keep);
            Ids.Clear();
            Ids.AddRange(Grips.Keys);
            foreach (var id in Ids)
            {
                Step(id, Grips[id], enabled && keep.Contains(id), now, blend);
            }
        }

        /// <summary>Everything lets go at once (the feature turned off, the level unloads).</summary>
        internal static void ReleaseAll()
        {
            foreach (var pair in Grips.ToList())
            {
                Finish(pair.Key, pair.Value, "released");
            }
            Refused.Clear();
        }

        private static void TryBegin(int id, Creature npc, Item weapon, RagdollHand main, bool enabled, float spacing)
        {
            var off = main != null ? main.otherHand : null;
            var ik = npc != null && npc.ragdoll != null ? npc.ragdoll.ik : null;
            var handle = main != null ? main.grabbedHandle : null;
            if (off == null || ik == null || handle == null || weapon == null)
            {
                return;
            }
            var pose = OffHandPose(handle, main.gripInfo != null ? main.gripInfo.orientation : null, off.side);
            var scale = Mathf.Max(0.0001f, handle.transform.lossyScale.y);
            var mainAxis = main.gripInfo != null ? main.gripInfo.axisPosition : 0f;
            var axis = ClashTwoHands.OffHandAxis(mainAxis * scale, handle.axisLength * scale, spacing, PommelSign(weapon, handle));
            var steered = (off.side == Side.Left ? ik.handLeftTarget : ik.handRightTarget) != null;
            var verdict = ClashTwoHands.Judge(enabled, off.grabbedHandle != null, steered, pose != null);
            var where = npc.name + "'s " + weapon.data?.id + " (handle " + F(handle.axisLength * scale) + " m, main hand at " + F(mainAxis * scale) + " m)";
            if (verdict != TwoHandsVerdict.Go)
            {
                Refused.Add(id);
                if (verdict != TwoHandsVerdict.Off)
                {
                    Dmcs.Log.Debug(Channel, "one hand stays on " + where + ": " + verdict);
                }
                return;
            }
            var grip = new Grip(npc, weapon, main, off, ik, handle, pose, axis.Axis / scale);
            Grips[id] = grip;
            Dmcs.Log.Debug(Channel, npc.name + " takes " + weapon.data?.id + " in both hands: " + off.side + " hand at " + F(axis.Axis) + " m" + (axis.OnPommel ? " (on the pommel)" : string.Empty) + " on " + where);
        }

        private static void Step(int id, Grip grip, bool holding, float now, float blend)
        {
            var mainHolds = grip.Weapon != null && grip.Main != null && grip.Main.grabbedHandle == grip.Handle;
            var alive = grip.Npc != null && !grip.Npc.isKilled;
            if (ClashTwoHands.LetGoAtOnce(mainHolds, alive))
            {
                Finish(id, grip, mainHolds ? "killed" : "the sword left its hand");
                return;
            }
            if (!grip.Owns())
            {
                // Something else took the off hand's IK (a grab, the game's own two-handed grip): it is theirs now.
                Forget(id, grip, TakenOver);
                return;
            }
            grip.Weight = ClashTwoHands.Weight(grip.Weight, holding, now - grip.LastStep, blend);
            grip.LastStep = now;
            if (!holding && grip.Weight <= 0f)
            {
                Finish(id, grip, "the swing is over");
                return;
            }
            grip.Ik.SetHandWeight(grip.Off.side, grip.Weight, grip.Weight);
            if (now >= grip.NextLog)
            {
                grip.NextLog = now + LogInterval;
                Dmcs.Log.Debug(Channel, "both hands | " + grip.Npc.name + " | weight " + F(grip.Weight) + " gap " + F(grip.Gap()) + " m | after IK: "
                    + grip.IkPasses + " passes, bone gap " + F(grip.BoneGap) + " m | " + grip.Reach() + " | " + grip.Solvers());
                grip.IkPasses = 0;
            }
        }

        private static void Finish(int id, Grip grip, string why)
        {
            if (grip.Owns())
            {
                grip.Ik.SetHandAnchor(grip.Off.side, null);
            }
            Forget(id, grip, why);
        }

        private static void Forget(int id, Grip grip, string why)
        {
            // The game's own pose stays when the game took the hand over.
            grip.Destroy(resetPose: grip.Owns() || why != TakenOver);
            Grips.Remove(id);
            Dmcs.Log.Debug(Channel, (grip.Npc != null ? grip.Npc.name : "the enemy") + " lets go with its " + grip.Off.side + " hand (" + why + ")");
        }

        /// <summary>The off side's grip pose that turns the hand the way the main hand's pose does (both thumbs towards the blade).</summary>
        private static HandlePose OffHandPose(Handle handle, HandlePose mainPose, Side side)
        {
            HandlePose best = null;
            var bestScore = float.NegativeInfinity;
            foreach (var pose in handle.orientations)
            {
                if (pose == null || pose.side != side)
                {
                    continue;
                }
                var score = mainPose != null ? Vector3.Dot(pose.transform.forward, mainPose.transform.forward) + Vector3.Dot(pose.transform.up, mainPose.transform.up) : 0f;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = pose;
                }
            }
            return best;
        }

        /// <summary>+1 when the handle's axis points away from the blade, −1 when it points along it.</summary>
        private static float PommelSign(Item weapon, Handle handle)
        {
            weapon.GetFurthestDamagerCollider(out _, out var tip);
            if (tip == null)
            {
                return 1f;
            }
            return Vector3.Dot(handle.transform.up, tip.bounds.center - handle.transform.position) > 0f ? -1f : 1f;
        }

        private static string F(float v) => v.ToString("0.000", CultureInfo.InvariantCulture);

        private sealed class Grip
        {
            public Grip(Creature npc, Item weapon, RagdollHand main, RagdollHand off, IkController ik, Handle handle, HandlePose pose, float localAxis)
            {
                Npc = npc;
                Weapon = weapon;
                Main = main;
                Off = off;
                Ik = ik;
                Handle = handle;
                LastStep = Time.time;
                // The grip point and the IK anchor as the game makes them (Handle.CreateGripPoint, Handle.OnGrab).
                Point = new GameObject("DMCS enemy off-hand grip").transform;
                Point.SetParent(handle.transform, false);
                Point.position = pose.transform.position + (handle.transform.up * (localAxis * handle.transform.lossyScale.y));
                Point.rotation = pose.transform.rotation;
                Anchor = new GameObject("Anchor").transform;
                Anchor.SetParent(Point, false);
                var handInGrip = Quaternion.Inverse(off.grip.rotation) * (off.transform.position - off.grip.position);
                var offset = new Vector3(off.side == Side.Right ? handle.ikAnchorOffset.x : -handle.ikAnchorOffset.x, handle.ikAnchorOffset.y, handle.ikAnchorOffset.z);
                Anchor.position = Point.position + (Point.rotation * (handInGrip + offset));
                Anchor.localRotation = Quaternion.Inverse(off.grip.rotation) * off.transform.rotation;
                ik.OnPostIKUpdateEvent += SampleAfterIk;
                ik.SetHandAnchor(off.side, Anchor);
                ik.SetHandWeight(off.side, 0f, 0f);
                off.poser.SetDefaultPose(pose.defaultHandPoseData);
                off.poser.SetTargetPose(pose.targetHandPoseData);
                off.poser.SetTargetWeight(pose.targetWeight);
            }

            public Creature Npc { get; }
            public Item Weapon { get; }
            public RagdollHand Main { get; }
            public RagdollHand Off { get; }
            public IkController Ik { get; }
            public Handle Handle { get; }
            public Transform Point { get; }
            public Transform Anchor { get; }
            public float Weight { get; set; }
            public float LastStep { get; set; }
            public float NextLog { get; set; }

            /// <summary>Solver passes since the last log line, and the animated hand bone's distance to the anchor after the last one.</summary>
            public int IkPasses { get; set; }

            public float BoneGap { get; private set; } = -1f;

            private void SampleAfterIk()
            {
                IkPasses++;
                var bone = Off != null && Off.bone != null ? Off.bone.animation : null;
                BoneGap = bone != null && Anchor != null ? Vector3.Distance(bone.position, Anchor.position) : -1f;
            }

            /// <summary>The off arm's length and its shoulder's distance to the anchor (metres): can the hand reach it at all?</summary>
            public string Reach()
            {
                var animator = Npc != null ? Npc.animator : null;
                if (animator == null || Anchor == null)
                {
                    return "-";
                }
                var left = Off.side == Side.Left;
                var upper = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                var lower = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                if (upper == null || lower == null || hand == null)
                {
                    return "-";
                }
                var arm = Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, hand.position);
                return "arm " + F(arm) + " m, shoulder to anchor " + F(Vector3.Distance(upper.position, Anchor.position)) + " m, anchor to main hand " + F(Vector3.Distance(Main.transform.position, Anchor.position)) + " m";
            }

            /// <summary>The IK components on the enemy and whether they run (which solver the game picked).</summary>
            public string Solvers() => Ik == null ? "-" : string.Join(", ", Ik.GetComponents<Behaviour>()
                .Where(b => b != null && b.GetType().Name.Contains("IK"))
                .Select(b => b.GetType().Name + (b.enabled ? " on" : " off")));

            /// <summary>The off hand's IK still follows this anchor.</summary>
            public bool Owns() => Ik != null && Off != null && Anchor != null && (Off.side == Side.Left ? Ik.handLeftTarget : Ik.handRightTarget) == Anchor;

            /// <summary>How far the off hand is from where the IK puts it (metres).</summary>
            public float Gap() => Off != null && Anchor != null ? Vector3.Distance(Off.transform.position, Anchor.position) : -1f;

            public void Destroy(bool resetPose)
            {
                if (Ik != null)
                {
                    Ik.OnPostIKUpdateEvent -= SampleAfterIk;
                }
                if (resetPose && Off != null && Off.poser != null)
                {
                    Off.poser.ResetDefaultPose();
                    Off.poser.ResetTargetPose();
                    Off.poser.SetTargetWeight(0f);
                }
                if (Point != null)
                {
                    Object.Destroy(Point.gameObject);
                }
            }
        }
    }
}
