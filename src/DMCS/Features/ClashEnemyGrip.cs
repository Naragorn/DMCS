using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DMCS.Core;
using RootMotion.FinalIK;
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
            grip.Apply(grip.Weight);
            if (now >= grip.NextLog)
            {
                grip.NextLog = now + LogInterval;
                Dmcs.Log.Debug(Channel, "both hands | " + grip.Npc.name + " | weight " + F(grip.Weight) + " gap " + F(grip.Gap()) + " m | after IK: "
                    + grip.IkPasses + " passes, bone gap " + F(grip.BoneGap) + " m, main hand drift " + F(grip.MainDrift) + " m, chest turned " + F(grip.ChestTurn) + "° | " + grip.Reach() + " | " + grip.Solvers());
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
                BeginFullBody(main);
                IgnoreWeapon(true);
                off.poser.SetDefaultPose(pose.defaultHandPoseData);
                off.poser.SetTargetPose(pose.targetHandPoseData);
                off.poser.SetTargetWeight(pose.targetWeight);
                // An NPC's empty hand shows the animation's fingers (RagdollHand.RefreshFingerMeshParent); the posed ones
                // close around the handle.
                off.AttachFingerMeshBoneToRagdoll(force: true);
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

            /// <summary>After the last IK pass: the main hand's drift from its animated place, and how far the chest turned (degrees).</summary>
            public float MainDrift { get; private set; } = -1f;

            public float ChestTurn { get; private set; } = -1f;

            private readonly List<(Collider Arm, Collider Weapon)> _ignored = new List<(Collider Arm, Collider Weapon)>();

            /// <summary>
            /// The off hand and forearm pass through the sword while they hold it, as the game's own grab lets them
            /// (Handle.OnGrab ignores the hand's touch collider and, for an NPC, its hand and forearm colliders). The probe of
            /// 2026-12-04 measured the hand's physics part 0.11-0.33 m from where the IK put its bone.
            /// </summary>
            private void IgnoreWeapon(bool ignore)
            {
                if (!ignore)
                {
                    foreach (var pair in _ignored)
                    {
                        if (pair.Arm != null && pair.Weapon != null)
                        {
                            Physics.IgnoreCollision(pair.Arm, pair.Weapon, false);
                        }
                    }
                    _ignored.Clear();
                    return;
                }
                var arm = new List<Collider>();
                foreach (var part in new RagdollPart[] { Off, Off.lowerArmPart })
                {
                    if (part != null && part.colliderGroup != null)
                    {
                        arm.AddRange(part.colliderGroup.colliders.Where(c => c != null));
                    }
                }
                // The main hand and forearm too: the two hands sit side by side on the hilt.
                var others = Weapon.colliderGroups.SelectMany(g => g.colliders).ToList();
                foreach (var part in new RagdollPart[] { Main, Main != null ? Main.lowerArmPart : null })
                {
                    if (part != null && part.colliderGroup != null)
                    {
                        others.AddRange(part.colliderGroup.colliders);
                    }
                }
                {
                    foreach (var weaponCollider in others.Where(c => c != null))
                    {
                        foreach (var armCollider in arm)
                        {
                            if (!Physics.GetIgnoreCollision(armCollider, weaponCollider))
                            {
                                Physics.IgnoreCollision(armCollider, weaponCollider, true);
                                _ignored.Add((armCollider, weaponCollider));
                            }
                        }
                    }
                }
            }

            private IKControllerFIK _fik;
            private bool _wasFullbody;
            private IKMappingLimb _offMapping;
            private IKMappingLimb _mainMapping;
            private float _offMappingBefore;
            private float _mainMappingBefore;
            private Transform _pin;
            private Transform _mainBone;
            private Transform _chest;
            private Quaternion _chestBefore;

            /// <summary>
            /// Full-body IK (probe 2026-12-04): the limb solver alone left the hand 0.06-0.37 m short, the handle being out of
            /// the arm's reach in the one-handed poses. The game's full-body solver also bends the spine and shoulders; its arm
            /// mappings start at 0 (IKControllerFIK.Setup), so the off arm's is raised with the grip. The main hand is pinned to
            /// its animated place (an effector following the animation before each pass), so the sword keeps its swing.
            /// </summary>
            private void BeginFullBody(RagdollHand main)
            {
                _fik = Ik as IKControllerFIK;
                if (_fik == null || _fik.fullBodyBipedIk == null)
                {
                    return;
                }
                var solver = _fik.fullBodyBipedIk.solver;
                _wasFullbody = _fik.fullbody;
                _offMapping = Off.side == Side.Left ? solver.leftArmMapping : solver.rightArmMapping;
                _mainMapping = Off.side == Side.Left ? solver.rightArmMapping : solver.leftArmMapping;
                _offMappingBefore = _offMapping.weight;
                _mainMappingBefore = _mainMapping.weight;
                _chest = Npc.animator != null ? Npc.animator.GetBoneTransform(HumanBodyBones.Chest) : null;
                _mainBone = main.bone != null ? main.bone.animation : null;
                if (_mainBone != null && (main.side == Side.Left ? Ik.handLeftTarget : Ik.handRightTarget) == null)
                {
                    _pin = new GameObject("DMCS main-hand pin").transform;
                    _pin.SetPositionAndRotation(_mainBone.position, _mainBone.rotation);
                    Ik.SetHandAnchor(main.side, _pin);
                    Ik.SetHandWeight(main.side, 0f, 0f);
                }
                Ik.OnPreIKUpdateEvent += BeforeIk;
                _fik.SetFullbody(true);
            }

            /// <summary>The grip's weight on both hands and both arm mappings.</summary>
            public void Apply(float weight)
            {
                Ik.SetHandWeight(Off.side, weight, weight);
                if (_fik == null)
                {
                    return;
                }
                _offMapping.weight = Mathf.Lerp(_offMappingBefore, 1f, weight);
                if (PinOwned())
                {
                    Ik.SetHandWeight(Main.side, weight, weight);
                    _mainMapping.weight = Mathf.Lerp(_mainMappingBefore, 1f, weight);
                }
            }

            private bool PinOwned() => _pin != null && Ik != null && Main != null && (Main.side == Side.Left ? Ik.handLeftTarget : Ik.handRightTarget) == _pin;

            private void BeforeIk()
            {
                if (_pin != null && _mainBone != null)
                {
                    _pin.SetPositionAndRotation(_mainBone.position, _mainBone.rotation);
                }
                if (_chest != null)
                {
                    _chestBefore = _chest.rotation;
                }
            }

            /// <summary>The full-body solver gives the hands and the body back to the game as it found them.</summary>
            private void EndFullBody()
            {
                if (Ik != null)
                {
                    Ik.OnPreIKUpdateEvent -= BeforeIk;
                }
                if (PinOwned())
                {
                    Ik.SetHandAnchor(Main.side, null);
                }
                if (_fik != null)
                {
                    _offMapping.weight = _offMappingBefore;
                    _mainMapping.weight = _mainMappingBefore;
                    if (!_wasFullbody)
                    {
                        _fik.SetFullbody(false);
                    }
                    _fik = null;
                }
                if (_pin != null)
                {
                    Object.Destroy(_pin.gameObject);
                }
            }

            private void SampleAfterIk()
            {
                IkPasses++;
                var bone = Off != null && Off.bone != null ? Off.bone.animation : null;
                BoneGap = bone != null && Anchor != null ? Vector3.Distance(bone.position, Anchor.position) : -1f;
                MainDrift = _pin != null && _mainBone != null ? Vector3.Distance(_mainBone.position, _pin.position) : -1f;
                ChestTurn = _chest != null ? Quaternion.Angle(_chestBefore, _chest.rotation) : -1f;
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
                .Select(b => b.GetType().Name + (b.enabled ? " on" : " off")))
                + (_fik != null ? " | FBBIK weight " + F(_fik.fullBodyBipedIk.solver.IKPositionWeight) + ", off arm mapping " + F(_offMapping.weight) + ", pin " + (PinOwned() ? "ours" : "none") : string.Empty);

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
                EndFullBody();
                IgnoreWeapon(false);
                if (resetPose && Off != null && Off.poser != null)
                {
                    Off.poser.ResetDefaultPose();
                    Off.poser.ResetTargetPose();
                    Off.poser.SetTargetWeight(0f);
                    Off.RefreshFingerMeshParent(force: true);
                }
                if (Point != null)
                {
                    Object.Destroy(Point.gameObject);
                }
            }
        }
    }
}
