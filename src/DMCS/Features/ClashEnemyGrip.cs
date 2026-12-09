using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DMCS.Core;
using ThunderRoad;
using UnityEngine;

namespace DMCS
{
    /// <summary>
    /// Clash Enemy Two Hands (rules: DMCS.Core.ClashTwoHands, DMCS.Core.ClashBodyTurn). While its blades are locked with the
    /// player's, the enemy's free hand is steered onto its sword's handle by the game's limb IK, the way the game holds an
    /// item in both hands for an NPC (Handle.OnGrab, GripInfo.Type.IKOnly), and its upper body turns towards the sword by
    /// itself, smoothly and no faster than a set rate, as far as that hand's shoulder needs to reach. The main hand is
    /// pinned where the swing has it, so the sword stays. Nothing is grabbed, so the enemy's held items and stance stay as
    /// they are. Only in the lock (Nadi 2026-12-04). Until 2026-12-07 the game's full-body IK bent the body; its solution
    /// flipped between two answers from one frame to the next (docs/IMPLEMENTATION.md).
    /// </summary>
    internal static class ClashEnemyGrip
    {
        private const string Channel = "Clash";

        /// <summary>Seconds between the "both hands" lines of the Debug Logging (the gap the IK leaves).</summary>
        private const float LogInterval = 0.25f;

        private const string TakenOver = "the game steers the hand now";

        private static readonly Dictionary<int, Grip> Grips = new Dictionary<int, Grip>();

        /// <summary>The body turn's limits (ClashBodyTurnSettings); DMCS_GRIP_TURN overrides them for harness probes.</summary>
        private static ClashBodyTurnSettings _turn;

        private static ClashBodyTurnSettings TurnSettings => _turn ??= ClashBodyTurnSettings.Parse(System.Environment.GetEnvironmentVariable("DMCS_GRIP_TURN"));

        /// <summary>Reused every frame: no allocation while nothing flashes.</summary>
        private static readonly HashSet<int> Keep = new HashSet<int>();

        private static readonly List<int> Ids = new List<int>();

        /// <summary>Something to do: a hand on a handle or a refusal to forget.</summary>
        internal static bool Active => Grips.Count > 0 || Refused.Count > 0;

        /// <summary>Enemies refused once per swing: the refusal is logged once, not every frame.</summary>
        private static readonly HashSet<int> Refused = new HashSet<int>();

        /// <summary>
        /// Called every frame (Update, before the animator) with the enemies whose blades are locked: those take the sword
        /// in both hands, every other one lets go.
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
            var grip = new Grip(npc, weapon, main, off, ik, handle, pose, axis.Axis / scale, TurnSettings);
            Grips[id] = grip;
            Dmcs.Log.Debug(Channel, npc.name + " takes " + weapon.data?.id + " in both hands: " + off.side + " hand at " + F(axis.Axis) + " m" + (axis.OnPommel ? " (on the pommel)" : string.Empty) + " on " + where
                + "; " + grip.Describe());
        }

        private static void Step(int id, Grip grip, bool locked, float now, float blend)
        {
            if (ClashTwoHands.LetGoAtOnce(grip.Npc != null && !grip.Npc.isKilled))
            {
                Finish(id, grip, "killed");
                return;
            }
            grip.Observe();
            var mainHolds = grip.Weapon != null && grip.Main != null && grip.Main.grabbedHandle == grip.Handle;
            if (!grip.OffTaken && !grip.Owns())
            {
                // Something else took the off hand's IK (a grab, the game's own two-handed grip): it is theirs now, and the
                // body turns back at its own pace.
                grip.OffTaken = true;
            }
            var holding = ClashTwoHands.Holds(locked, mainHolds, !grip.OffTaken);
            grip.Weight = ClashTwoHands.Weight(grip.Weight, holding, now - grip.LastStep, blend);
            grip.LastStep = now;
            if (!holding && grip.Weight <= 0f)
            {
                Finish(id, grip, grip.OffTaken ? TakenOver : (mainHolds ? "the lock is over" : "the sword left its hand"));
                return;
            }
            grip.Apply(grip.Weight);
            grip.LogShown();
            if (now >= grip.NextLog)
            {
                grip.NextLog = now + LogInterval;
                Dmcs.Log.Debug(Channel, "both hands | " + grip.Npc.name + " | weight " + F(grip.Weight) + ", hand " + F(grip.Gap()) + " m from the handle, main hand "
                    + F(grip.MainDrift) + " m off its swing, chest turned " + F(grip.ChestTurn) + "°, body turned " + F(grip.Turn) + "° of " + F(grip.Needed) + "° needed, leaning " + F(grip.Lean) + "°");
            }
        }

        private static void Finish(int id, Grip grip, string why)
        {
            grip.Destroy();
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

        private static Vec3 V(Vector3 v) => new Vec3(v.x, v.y, v.z);

        private sealed class Grip
        {
            public Grip(Creature npc, Item weapon, RagdollHand main, RagdollHand off, IkController ik, Handle handle, HandlePose pose, float localAxis, ClashBodyTurnSettings turn)
            {
                Npc = npc;
                Weapon = weapon;
                Main = main;
                Off = off;
                Ik = ik;
                Handle = handle;
                LastStep = Time.time;
                _settings = turn;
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
                _mainBone = main.bone != null ? main.bone.animation : null;
                // The grip point rides on the main hand's animated bone, not on the sword: the sword moves only in physics
                // steps (an NPC's held weapon follows its hand by a joint), so a target on it moved every other frame
                // between physics steps and the body jittered 3-6° a frame (Windows harness 2026-12-04). It is placed from
                // that bone's animated pose before each IK pass (BeforeIk), so the body turn does not carry it along.
                if (_mainBone != null)
                {
                    _pointPosition = _mainBone.InverseTransformPoint(Point.position);
                    _pointRotation = Quaternion.Inverse(_mainBone.rotation) * Point.rotation;
                    Point.SetParent(npc.transform, true);
                }
                ik.SetHandAnchor(off.side, Anchor);
                ik.SetHandWeight(off.side, 0f, 0f);
                PinMainHand(main);
                BeginBodyTurn();
                ik.OnPreIKUpdateEvent += BeforeIk;
                ik.OnPostIKUpdateEvent += AfterIk;
                IgnoreWeapon(true);
                off.poser.SetDefaultPose(pose.defaultHandPoseData);
                off.poser.SetTargetPose(pose.targetHandPoseData);
                off.poser.SetTargetWeight(pose.targetWeight);
                // The posed fingers are the ragdoll's; an NPC's empty hand shows the animation's (RagdollHand.
                // RefreshFingerMeshParent). The visible fingers blend from the one to the other with the grip (PoseFingers),
                // instead of switching in one frame.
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

            /// <summary>Something else took the off hand's IK: it is left alone, and the grip blends out.</summary>
            public bool OffTaken { get; set; }

            /// <summary>The weight as applied (eased): the body turn and the fingers follow it.</summary>
            public float Eased { get; private set; }

            private float _loggedEased = -1f;
            public float LastStep { get; set; }
            public float NextLog { get; set; }

            /// <summary>After the last IK pass: the main hand's drift from its animated place, and how far the chest turned (degrees).</summary>
            public float MainDrift { get; private set; } = -1f;

            public float ChestTurn { get; private set; } = -1f;

            /// <summary>The body turn shown (degrees, Unity's sign about the body's up) and the turn the reach needs.</summary>
            public float Turn { get; private set; }

            public float Needed { get; private set; }

            /// <summary>The lean towards the handle shown and needed (degrees), where the turn falls short.</summary>
            public float Lean { get; private set; }

            public float NeededLean { get; private set; }

            private readonly ClashBodyTurnSettings _settings;
            private Transform _mainBone;
            private Vector3 _pointPosition;
            private Quaternion _pointRotation;
            private Transform _pin;
            private Transform _chest;
            private Quaternion _chestBefore;
            private Transform[] _spine;
            private float[] _shares;
            private Quaternion[] _spineAnimated;
            private bool _turned;
            private Transform _offShoulder;
            private Transform _offHandBone;

            /// <summary>The sword hand's shoulder and how far its arm reaches: the turn never takes the hand's place out of that reach.</summary>
            private Transform _mainShoulder;
            private float _mainReach;
            private System.Func<float, bool> _mainReaches;
            private float _goalYaw;
            private float _goalLean;
            private Vector3 _goalUp;
            private Vector3 _goalAxis;
            private Vector3 _mainPlace;

            /// <summary>The share of the needed turn and lean the sword hand's reach allowed (1: all of it).</summary>
            private float _share = 1f;

            /// <summary>After the last IK pass: the off hand's animated bone from its place (metres): what the IK reached.</summary>
            private float _ikGap = -1f;
            private float _reach;
            private int _ikFrame = -1;

            /// <summary>After the last IK pass: the off shoulder's distance to the hand's place (metres).</summary>
            private float _shoulderGap = -1f;

            /// <summary>The chest as drawn, relative to the body, and how far it moved since the frame before (Debug Logging).</summary>
            private Quaternion _chestLast;
            private bool _hasChestLast;
            private float _chestStep;

            /// <summary>
            /// The main hand is pinned to its animated place (an effector following the animation before each pass), so the
            /// sword keeps its swing while the body turns under it; at turn 0 the pin changes nothing.
            /// </summary>
            private void PinMainHand(RagdollHand main)
            {
                if (_mainBone == null || (main.side == Side.Left ? Ik.handLeftTarget : Ik.handRightTarget) != null)
                {
                    return;
                }
                _pin = new GameObject("DMCS main-hand pin").transform;
                _pin.SetParent(Npc.transform, false);
                _pin.SetPositionAndRotation(_mainBone.position, _mainBone.rotation);
                Ik.SetHandAnchor(main.side, _pin);
                Ik.SetHandWeight(main.side, 0f, 0f);
            }

            /// <summary>The spine bones that share the turn, and the off arm's length (animated bones, as the limb IK moves them).</summary>
            private void BeginBodyTurn()
            {
                var animator = Npc.animator;
                if (animator == null)
                {
                    return;
                }
                _chest = animator.GetBoneTransform(HumanBodyBones.Chest);
                var spine = new List<Transform>();
                foreach (var bone in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest })
                {
                    var t = animator.GetBoneTransform(bone);
                    if (t != null)
                    {
                        spine.Add(t);
                    }
                }
                _spine = spine.ToArray();
                _shares = ClashBodyTurn.Shares(_spine.Length);
                _spineAnimated = new Quaternion[_spine.Length];
                var left = Off.side == Side.Left;
                var upper = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                var lower = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                if (upper != null && lower != null && hand != null)
                {
                    _offShoulder = upper;
                    _offHandBone = hand;
                    _reach = Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, hand.position);
                }
                var mainUpper = animator.GetBoneTransform(left ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm);
                var mainLower = animator.GetBoneTransform(left ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
                var mainHand = animator.GetBoneTransform(left ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
                if (mainUpper != null && mainLower != null && mainHand != null)
                {
                    _mainShoulder = mainUpper;
                    _mainReach = Vector3.Distance(mainUpper.position, mainLower.position) + Vector3.Distance(mainLower.position, mainHand.position);
                    _mainReaches = MainReachesAt;
                }
            }

            /// <summary>One line for the log: the turn's limits and what it works with.</summary>
            public string Describe()
            {
                var fik = Ik as IKControllerFIK;
                var lookAt = fik != null && fik.bipedIk != null ? fik.bipedIk.solvers.lookAt : null;
                return "body turn " + _settings + ", " + (_spine != null ? _spine.Length : 0) + " spine bones, arm " + F(_reach) + " m"
                    + (lookAt != null ? ", look-at weight " + F(lookAt.IKPositionWeight) + " (body " + F(lookAt.bodyWeight) + ")" : string.Empty);
            }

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

            /// <summary>The grip's weight, eased (ClashTwoHands.Ease), on the off hand, the main hand's pin and the fingers.</summary>
            public void Apply(float linear)
            {
                var weight = ClashTwoHands.Ease(linear);
                Eased = weight;
                if (!OffTaken)
                {
                    Ik.SetHandWeight(Off.side, weight, weight);
                }
                if (PinOwned())
                {
                    // The pin is the main hand's animated place, so by itself it changes nothing; it only keeps the hand (and
                    // the sword) where the swing put it while the body turns. Blended with the grip it let the sword move up
                    // to 9 cm mid-reach (Windows harness 2026-12-04, frame log). While the grip is on at all, it is fully on;
                    // the turn is 0 when the grip is (ClashBodyTurn.Follow).
                    var pin = weight > 0f ? 1f : 0f;
                    Ik.SetHandWeight(Main.side, pin, pin);
                }
            }

            private bool PinOwned() => _pin != null && Ik != null && Main != null && (Main.side == Side.Left ? Ik.handLeftTarget : Ik.handRightTarget) == _pin;

            /// <summary>
            /// Before the IK (LateUpdate, after the animator): the off hand's place and the main hand's pin from the main
            /// hand's animated pose, then the body turn on top of the animated spine.
            /// </summary>
            private void BeforeIk()
            {
                if (Time.frameCount == _ikFrame)
                {
                    // Once a frame: a second pass would turn the turned body again.
                    return;
                }
                _ikFrame = Time.frameCount;
                if (_mainBone != null)
                {
                    Point.SetPositionAndRotation(_mainBone.TransformPoint(_pointPosition), _mainBone.rotation * _pointRotation);
                    if (_pin != null)
                    {
                        _pin.SetPositionAndRotation(_mainBone.position, _mainBone.rotation);
                    }
                }
                if (_chest != null)
                {
                    _chestBefore = _chest.rotation;
                }
                TurnBody();
            }

            /// <summary>
            /// The upper body turns about the body's up through the spine and, where that falls short, leans towards the handle
            /// (ClashBodyTurn): what the reach needs, worked out from the animated pose, followed no faster than the rate and
            /// spread over the spine bones.
            /// </summary>
            private void TurnBody()
            {
                if (_spine == null || _spine.Length == 0 || _offShoulder == null || Anchor == null)
                {
                    return;
                }
                var up = Npc.transform.up;
                var goal = ClashBodyTurn.NeededTurnAndLean(V(_spine[0].position), V(up), V(_offShoulder.position), V(Anchor.position), _reach * _settings.ReachShare,
                    _settings.MaxDegrees, _settings.MaxLeanDegrees);
                var leanAxis = new Vector3(goal.LeanAxis.X, goal.LeanAxis.Y, goal.LeanAxis.Z);
                var leans = leanAxis.sqrMagnitude >= 0.5f;
                for (var i = 0; i < _spine.Length; i++)
                {
                    _spineAnimated[i] = _spine[i].localRotation;
                }
                _goalYaw = goal.Yaw;
                _goalLean = leans ? goal.Lean : 0f;
                _goalUp = up;
                _goalAxis = leans ? leanAxis : up;
                // The sword hand stays where the swing has it: only as much of the turn as leaves its place within its arm's
                // reach (tried on the bones themselves, then set back).
                _share = 1f;
                if (_mainShoulder != null && _mainBone != null && _mainReaches != null && (_goalYaw != 0f || _goalLean != 0f))
                {
                    _mainPlace = _mainBone.position;
                    _share = ClashBodyTurn.LargestShare(_mainReaches);
                }
                Needed = _goalYaw * _share;
                NeededLean = _goalLean * _share;
                Turn = ClashBodyTurn.Follow(Turn, Needed, Eased, _settings.DegreesPerSecond, Time.deltaTime, _settings.MaxDegrees);
                Lean = leans ? ClashBodyTurn.Follow(Lean, NeededLean, Eased, _settings.DegreesPerSecond, Time.deltaTime, _settings.MaxLeanDegrees) : 0f;
                ApplyTurn(Turn, Lean, up, _goalAxis);
                _turned = Turn != 0f || Lean != 0f;
            }

            /// <summary>The spine from the animation's pose (kept in _spineAnimated) with the turn and the lean spread over its bones.</summary>
            private void ApplyTurn(float yaw, float lean, Vector3 up, Vector3 leanAxis)
            {
                for (var i = 0; i < _spine.Length; i++)
                {
                    _spine[i].localRotation = _spineAnimated[i];
                }
                if (yaw == 0f && lean == 0f)
                {
                    return;
                }
                for (var i = 0; i < _spine.Length; i++)
                {
                    _spine[i].rotation = Quaternion.AngleAxis(lean * _shares[i], leanAxis) * Quaternion.AngleAxis(yaw * _shares[i], up) * _spine[i].rotation;
                }
            }

            /// <summary>With this share of the needed turn and lean, is the sword hand's place still within its arm's reach (or no further than the animation has it)?</summary>
            private bool MainReachesAt(float share)
            {
                ApplyTurn(0f, 0f, _goalUp, _goalAxis);
                var animated = Vector3.Distance(_mainShoulder.position, _mainPlace);
                ApplyTurn(_goalYaw * share, _goalLean * share, _goalUp, _goalAxis);
                var turned = Vector3.Distance(_mainShoulder.position, _mainPlace);
                return turned <= Mathf.Max(_mainReach * 0.98f, animated);
            }

            /// <summary>
            /// The spine as the animation had it before the turn. In Update, before the animator: when the animator writes the
            /// pose this changes nothing; when it does not (culled), the turn is not added to last frame's turn.
            /// </summary>
            private void RestoreSpine()
            {
                if (!_turned)
                {
                    return;
                }
                for (var i = 0; i < _spine.Length; i++)
                {
                    _spine[i].localRotation = _spineAnimated[i];
                }
                _turned = false;
            }

            private void AfterIk()
            {
                if (!OffTaken)
                {
                    PoseFingers(Eased);
                }
                // Only after a pass that placed the pin: on the grip's first frame the pin can still be where the hand was
                // drawn the frame before (and its weight is 0 then).
                MainDrift = _pin != null && _mainBone != null && _ikFrame == Time.frameCount ? Vector3.Distance(_mainBone.position, _pin.position) : -1f;
                if (Dmcs.Log.DebugEnabled)
                {
                    SamplePhysics();
                }
                ChestTurn = _chest != null ? Quaternion.Angle(_chestBefore, _chest.rotation) : -1f;
                if (Dmcs.Log.DebugEnabled)
                {
                    SampleIkStep();
                }
                _shoulderGap = _offShoulder != null && Anchor != null ? Vector3.Distance(_offShoulder.position, Anchor.position) : -1f;
                _ikGap = _offHandBone != null && Anchor != null ? Vector3.Distance(_offHandBone.position, Anchor.position) : -1f;
            }

            // What the grip itself does to the chest: the rotation the turn and the IK added to the animated chest this pass,
            // in the body's space, against the pass before. The full-body IK flipped it 27-34° in one frame (headset
            // 2026-12-07); the turn changes it by its rate at most. More than ClashBodyTurn.JoltDegrees is logged as a jolt,
            // and the harness expects none. The chest's own move (the animation's, a reaction to losing the sword) is not
            // counted here: it is the grip frame line's "chest moved".
            private Quaternion _ikAddedLast;
            private int _ikAddedFrame = -1;

            private void SampleIkStep()
            {
                if (_chest == null || Npc == null || _ikFrame != Time.frameCount)
                {
                    return;
                }
                var body = Npc.transform.rotation;
                var added = Quaternion.Inverse(body) * _chest.rotation * Quaternion.Inverse(_chestBefore) * body;
                if (_ikAddedFrame == Time.frameCount - 1)
                {
                    var step = Quaternion.Angle(_ikAddedLast, added);
                    if (ClashBodyTurn.IsJolt(step))
                    {
                        Dmcs.Log.Debug(Channel, "grip jolt | " + Npc.name + " | f=" + Time.frameCount + " the grip turned the chest " + step.ToString("0.0", CultureInfo.InvariantCulture)
                            + "° more or less than a frame before (eased " + F(Eased) + ", body turned " + F(Turn) + "°, leaning " + F(Lean) + "°)");
                    }
                }
                _ikAddedLast = added;
                _ikAddedFrame = Time.frameCount;
            }

            // Diagnostic (2026-12-07): the drawn hand is the ragdoll's physics part (Ragdoll.SetMeshBone parents the mesh bone
            // to the part), which follows the animated, IK-placed bones by physics. How far it is from the IK hand, how far the
            // physics torso is turned from the animated one, and whether the parts are kinematic.
            private float _drawnFromIk = -1f;
            private float _torsoOff = -1f;
            private string _physics = "-";

            private void SamplePhysics()
            {
                _drawnFromIk = _offHandBone != null ? Vector3.Distance(Off.transform.position, _offHandBone.position) : -1f;
                var torso = Npc.ragdoll != null ? Npc.ragdoll.GetPart(RagdollPart.Type.Torso) : null;
                _torsoOff = torso != null && torso.bone != null && torso.bone.animation != null ? Quaternion.Angle(torso.transform.rotation, torso.bone.animation.rotation) : -1f;
                _physics = (Npc.ragdoll != null && Npc.ragdoll.IsPhysicsEnabled() ? "physics on" : "physics off") + ", hand "
                    + (Off.physicBody != null && Off.physicBody.isKinematic ? "kinematic" : "dynamic") + ", torso "
                    + (torso != null && torso.physicBody != null && torso.physicBody.isKinematic ? "kinematic" : "dynamic");
            }

            /// <summary>
            /// In Update, before the animator: the bones still hold the drawn frame. Debug Logging measures how far the chest
            /// moved against the body since the frame before (the grip frame line's "chest moved"); then the spine goes back to
            /// the animation's (RestoreSpine).
            /// </summary>
            public void Observe()
            {
                if (Dmcs.Log.DebugEnabled && _chest != null && Npc != null)
                {
                    var chestLocal = Quaternion.Inverse(Npc.transform.rotation) * _chest.rotation;
                    _chestStep = _hasChestLast ? Quaternion.Angle(_chestLast, chestLocal) : 0f;
                    _chestLast = chestLocal;
                    _hasChestLast = true;
                }
                RestoreSpine();
            }

            /// <summary>
            /// The visible fingers between the animation's (0) and the ragdoll's posed grip (1), bone by bone down each finger,
            /// built on the animated hand: at 0 exactly where the game puts an empty NPC hand's fingers, so neither end jumps.
            /// </summary>
            private void PoseFingers(float weight)
            {
                if (Off == null)
                {
                    return;
                }
                foreach (var finger in Off.fingers)
                {
                    var parent = finger.proximal.animation != null ? finger.proximal.animation.parent : null;
                    if (parent == null)
                    {
                        continue;
                    }
                    var position = parent.position;
                    var rotation = parent.rotation;
                    var scale = parent.lossyScale.x;
                    if (PoseBone(finger.proximal, weight, scale, ref position, ref rotation))
                    {
                        if (PoseBone(finger.intermediate, weight, scale, ref position, ref rotation))
                        {
                            PoseBone(finger.distal, weight, scale, ref position, ref rotation);
                        }
                    }
                }
            }

            private static bool PoseBone(RagdollHand.Finger.Bone bone, float weight, float scale, ref Vector3 position, ref Quaternion rotation)
            {
                if (bone.mesh == null || bone.animation == null || bone.collider == null)
                {
                    return false;
                }
                var posed = bone.collider.transform;
                position += rotation * (Vector3.Lerp(bone.animation.localPosition, posed.localPosition, weight) * scale);
                rotation *= Quaternion.Slerp(bone.animation.localRotation, posed.localRotation, weight);
                bone.mesh.SetPositionAndRotation(position, rotation);
                return true;
            }

            /// <summary>
            /// Debug Logging: every frame while the hand reaches the handle or lets go (the eased weight changes), what the
            /// last frame showed: how far the hand is from the handle, how far the fingers have closed, how far the chest moved
            /// against the body since the frame before, the body turn and what the reach needs.
            /// </summary>
            public void LogShown()
            {
                if (!Dmcs.Log.DebugEnabled || Mathf.Approximately(Eased, _loggedEased))
                {
                    return;
                }
                _loggedEased = Eased;
                var closed = 0f;
                var counted = 0;
                foreach (var finger in Off.fingers)
                {
                    if (finger.proximal.mesh != null && finger.proximal.animation != null)
                    {
                        closed += Quaternion.Angle(finger.proximal.mesh.rotation, finger.proximal.animation.rotation);
                        counted++;
                    }
                }
                var ci = CultureInfo.InvariantCulture;
                Dmcs.Log.Debug(Channel, "grip frame | " + Npc.name + " | f=" + Time.frameCount + " t=" + Time.time.ToString("0.000", ci)
                    + " eased " + F(Eased) + ", hand " + F(Gap()) + " m from the handle, fingers closed " + (counted > 0 ? closed / counted : -1f).ToString("0.0", ci)
                    + "°, chest moved " + _chestStep.ToString("0.0", ci) + "° (IK turn " + ChestTurn.ToString("0.0", ci) + "°), main hand " + F(MainDrift)
                    + " m off its swing, body turned " + Turn.ToString("0.0", ci) + "° of " + Needed.ToString("0.0", ci) + "° needed, leaning " + Lean.ToString("0.0", ci) + "° of " + NeededLean.ToString("0.0", ci) + "° (the sword hand's reach allows " + (_share * 100f).ToString("0", ci) + " %), IK hand " + F(_ikGap) + " m from its place, shoulder " + F(_shoulderGap)
                    + " m from the hand's place (reach " + F(_reach * _settings.ReachShare) + " m), drawn hand " + F(_drawnFromIk) + " m from the IK hand, physics torso "
                    + _torsoOff.ToString("0.0", ci) + "° from the animated, " + _physics);
            }

            /// <summary>The off hand's IK still follows this anchor.</summary>
            public bool Owns() => Ik != null && Off != null && Anchor != null && (Off.side == Side.Left ? Ik.handLeftTarget : Ik.handRightTarget) == Anchor;

            /// <summary>How far the off hand is from where the IK puts it (metres).</summary>
            public float Gap() => Off != null && Anchor != null ? Vector3.Distance(Off.transform.position, Anchor.position) : -1f;

            /// <summary>The hands, the spine and the fingers go back to the game; the game's own pose stays when it took the off hand over.</summary>
            public void Destroy()
            {
                if (Ik != null)
                {
                    Ik.OnPreIKUpdateEvent -= BeforeIk;
                    Ik.OnPostIKUpdateEvent -= AfterIk;
                }
                var ownedOff = !OffTaken && Owns();
                if (ownedOff)
                {
                    Ik.SetHandAnchor(Off.side, null);
                }
                if (PinOwned())
                {
                    Ik.SetHandAnchor(Main.side, null);
                }
                RestoreSpine();
                IgnoreWeapon(false);
                if (ownedOff && Off.poser != null)
                {
                    Off.poser.ResetDefaultPose();
                    Off.poser.ResetTargetPose();
                    Off.poser.SetTargetWeight(0f);
                    Off.RefreshFingerMeshParent(force: true);
                }
                if (_pin != null)
                {
                    Object.Destroy(_pin.gameObject);
                }
                if (Point != null)
                {
                    Object.Destroy(Point.gameObject);
                }
            }
        }
    }
}
