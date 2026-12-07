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
    /// Clash Enemy Both Hands (rules: DMCS.Core.ClashTwoHands). While its blades are locked with the player's, the enemy's
    /// free hand is steered onto its sword's handle by the game's own IK (the full-body solver, so spine and shoulder bend
    /// towards the handle), the way the game holds an item in both hands for an NPC (Handle.OnGrab, GripInfo.Type.IKOnly).
    /// Nothing is grabbed, so the enemy's held items and stance stay as they are. Only in the lock (Nadi 2026-12-04, after
    /// the probe: in a lock the hand reached 1-4 cm from the handle; in a swing its physics trailed by 13-42 cm).
    /// </summary>
    internal static class ClashEnemyGrip
    {
        private const string Channel = "Clash";

        /// <summary>Seconds between the "both hands" lines of the Debug Logging (the gap the IK leaves).</summary>
        private const float LogInterval = 0.25f;

        private const string TakenOver = "the game steers the hand now";

        private static readonly Dictionary<int, Grip> Grips = new Dictionary<int, Grip>();

        /// <summary>The body's IK during the grip (ClashGripIk.Default: as the game sets it); DMCS_GRIP_IK overrides it for harness probes.</summary>
        private static ClashGripIk _tuning;

        private static ClashGripIk Tuning => _tuning ??= ClashGripIk.Choose(System.Environment.GetEnvironmentVariable("DMCS_GRIP_IK"));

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
                Finish(id, grip, "the lock is over");
                return;
            }
            grip.Apply(grip.Weight);
            grip.LogShown();
            if (now >= grip.NextLog)
            {
                grip.NextLog = now + LogInterval;
                Dmcs.Log.Debug(Channel, "both hands | " + grip.Npc.name + " | weight " + F(grip.Weight) + ", hand " + F(grip.Gap()) + " m from the handle, main hand "
                    + F(grip.MainDrift) + " m off its swing, chest turned " + F(grip.ChestTurn) + "°");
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
                // The grip point rides on the main hand's animated bone, not on the sword: the sword moves only in physics
                // steps (an NPC's held weapon follows its hand by a joint), so a target on it moved every other frame
                // between physics steps and the body jittered 3-6° a frame (once 18°) while the enemy moved again at the
                // end of the lock (Windows harness 2026-12-04). The main hand is pinned to that bone, the sword to the hand.
                if (_mainBone != null)
                {
                    Point.SetParent(_mainBone, true);
                }
                IgnoreWeapon(true);
                off.poser.SetDefaultPose(pose.defaultHandPoseData);
                off.poser.SetTargetPose(pose.targetHandPoseData);
                off.poser.SetTargetWeight(pose.targetWeight);
                if (Dmcs.Log.DebugEnabled)
                {
                    var f0 = off.fingers.Count > 0 ? off.fingers[0] : null;
                    Dmcs.Log.Debug("Clash", "grip fingers | " + off.fingers.Count + " fingers"
                        + (f0 == null ? "" : ", first: mesh " + (f0.proximal.mesh != null) + " animation " + (f0.proximal.animation != null) + " collider " + (f0.proximal.collider != null))
                        + ", index in list " + off.fingers.Contains(off.fingerIndex));
                }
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

            /// <summary>The weight as applied (eased): the fingers follow it after each IK pass.</summary>
            public float Eased { get; private set; }

            private float _loggedEased = -1f;
            public float LastStep { get; set; }
            public float NextLog { get; set; }

            /// <summary>After the last IK pass: the main hand's drift from its animated place, and how far the chest turned (degrees).</summary>
            public float MainDrift { get; private set; } = -1f;

            public float ChestTurn { get; private set; } = -1f;

            /// <summary>How far the chest turned (relative to the body) since the last frame, as seen: a jolt shows here.</summary>
            private Quaternion _chestLast;
            private bool _hasChestLast;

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
                _chest = Npc.animator != null ? Npc.animator.GetBoneTransform(HumanBodyBones.Chest) : null;
                if (Tuning.LimbOnly)
                {
                    // The game's limb IK only (a probe, DMCS_GRIP_IK=limb=1): the off arm reaches, nothing else of the body moves for
                    // it. The grip point still rides on the main hand's animated bone (see the constructor).
                    _mainBone = main.bone != null ? main.bone.animation : null;
                    Dmcs.Log.Debug(Channel, "grip IK for " + Npc.name + ": " + Tuning + " (no full-body solver)");
                    return;
                }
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
                TuneBody(solver);
                _fik.SetFullbody(true);
            }

            private FBIKChain _offChain;
            private float _offPullBefore;
            private float _twistBefore;
            private float _stiffBefore;
            private float _verticalBefore;
            private Transform _bendGoalBefore;
            private float _bendWeightBefore;
            private Transform _bendGoal;
            private bool _tuned;

            /// <summary>How the solver may bend the body for the off hand during the grip (ClashGripIk); given back at the end.</summary>
            private void TuneBody(IKSolverFullBodyBiped solver)
            {
                var tuning = Tuning;
                if (!tuning.Any)
                {
                    return;
                }
                _offChain = Off.side == Side.Left ? solver.leftArmChain : solver.rightArmChain;
                _offPullBefore = _offChain.pull;
                _twistBefore = solver.spineMapping.twistWeight;
                _stiffBefore = solver.spineStiffness;
                _verticalBefore = solver.pullBodyVertical;
                _offChain.pull = tuning.OffPull ?? _offPullBefore;
                solver.spineMapping.twistWeight = tuning.SpineTwist ?? _twistBefore;
                solver.spineStiffness = tuning.SpineStiffness ?? _stiffBefore;
                solver.pullBodyVertical = tuning.PullBodyVertical ?? _verticalBefore;
                _bendGoalBefore = _offChain.bendConstraint.bendGoal;
                _bendWeightBefore = _offChain.bendConstraint.weight;
                if (tuning.Bend.HasValue && Off.lowerArmPart != null && Off.lowerArmPart.bone != null && Off.lowerArmPart.bone.animation != null && _chest != null)
                {
                    // The elbow points down and out from where the animation has it, fixed to the chest: it cannot flip sides.
                    var elbow = Off.lowerArmPart.bone.animation.position;
                    var outward = elbow - _chest.position;
                    outward.y = 0f;
                    _bendGoal = new GameObject("DMCS off-elbow bend goal").transform;
                    _bendGoal.SetParent(_chest, false);
                    _bendGoal.position = elbow + (outward.sqrMagnitude > 1e-6f ? outward.normalized * 0.3f : Vector3.zero) + (Vector3.down * 0.2f);
                    _offChain.bendConstraint.bendGoal = _bendGoal;
                    _offChain.bendConstraint.weight = tuning.Bend.Value;
                }
                _tuned = true;
                Dmcs.Log.Debug(Channel, "grip IK for " + Npc.name + ": " + tuning + " (was pull " + _offPullBefore.ToString("0.##", CultureInfo.InvariantCulture)
                    + ", twist " + _twistBefore.ToString("0.##", CultureInfo.InvariantCulture) + ", stiff " + _stiffBefore.ToString("0.##", CultureInfo.InvariantCulture)
                    + ", vertical " + _verticalBefore.ToString("0.##", CultureInfo.InvariantCulture) + ")");
            }

            private void UntuneBody()
            {
                if (!_tuned || _fik == null || _fik.fullBodyBipedIk == null)
                {
                    return;
                }
                var solver = _fik.fullBodyBipedIk.solver;
                _offChain.pull = _offPullBefore;
                solver.spineMapping.twistWeight = _twistBefore;
                solver.spineStiffness = _stiffBefore;
                solver.pullBodyVertical = _verticalBefore;
                _offChain.bendConstraint.bendGoal = _bendGoalBefore;
                _offChain.bendConstraint.weight = _bendWeightBefore;
                if (_bendGoal != null)
                {
                    Object.Destroy(_bendGoal.gameObject);
                    _bendGoal = null;
                }
                _tuned = false;
            }

            /// <summary>The grip's weight, eased (ClashTwoHands.Ease), on both hands, both arm mappings and the fingers.</summary>
            public void Apply(float linear)
            {
                var weight = ClashTwoHands.Ease(linear);
                Eased = weight;
                Ik.SetHandWeight(Off.side, weight, weight);
                if (_fik == null)
                {
                    return;
                }
                _offMapping.weight = Mathf.Lerp(_offMappingBefore, 1f, weight);
                if (PinOwned())
                {
                    // The pin is the main hand's animated place, so at full weight it changes nothing by itself; it only
                    // keeps the hand (and the sword) where the swing put it while the body bends. Blended with the grip it
                    // let the sword move up to 9 cm mid-reach (Windows harness 2026-12-04, frame log). While the grip is
                    // on at all, it is fully on.
                    var pin = weight > 0f ? 1f : 0f;
                    Ik.SetHandWeight(Main.side, pin, pin);
                    _mainMapping.weight = weight > 0f ? 1f : _mainMappingBefore;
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
                UntuneBody();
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
                PoseFingers(Eased);
                MainDrift = _pin != null && _mainBone != null ? Vector3.Distance(_mainBone.position, _pin.position) : -1f;
                ChestTurn = _chest != null && _fik != null ? Quaternion.Angle(_chestBefore, _chest.rotation) : -1f;
                if (Dmcs.Log.DebugEnabled)
                {
                    // Debug Logging only: they allocate and read the skeleton every IK pass.
                    ShoulderAngle = ShouldersFromRoot();
                    SampleJumps();
                }
            }

            // Diagnostic of the chest jump (2026-12-07): how far the off arm's shoulder and elbow and each spine bone moved or
            // turned since the last IK pass, in the body's own space, to see which part of the solver jumps first.
            private Vector3 _lastShoulder;
            private Vector3 _lastElbow;
            private Quaternion[] _lastSpine;
            private bool _hasLastJump;

            public string Jumps { get; private set; } = "-";

            private void SampleJumps()
            {
                var refs = _fik != null && _fik.fullBodyBipedIk != null ? _fik.fullBodyBipedIk.references : null;
                if (refs == null || Npc == null || refs.spine == null)
                {
                    return;
                }
                var body = Npc.transform;
                var shoulderBone = Off.side == Side.Left ? refs.leftUpperArm : refs.rightUpperArm;
                var elbowBone = Off.side == Side.Left ? refs.leftForearm : refs.rightForearm;
                if (shoulderBone == null || elbowBone == null)
                {
                    return;
                }
                var shoulder = body.InverseTransformPoint(shoulderBone.position);
                var elbow = body.InverseTransformPoint(elbowBone.position);
                var spine = new Quaternion[refs.spine.Length];
                for (var i = 0; i < spine.Length; i++)
                {
                    spine[i] = refs.spine[i] != null ? Quaternion.Inverse(body.rotation) * refs.spine[i].rotation : Quaternion.identity;
                }
                if (_hasLastJump && _lastSpine != null && _lastSpine.Length == spine.Length)
                {
                    var ci = CultureInfo.InvariantCulture;
                    var turns = new string[spine.Length];
                    for (var i = 0; i < spine.Length; i++)
                    {
                        turns[i] = Quaternion.Angle(_lastSpine[i], spine[i]).ToString("0.0", ci);
                    }
                    Jumps = "shoulder " + (shoulder - _lastShoulder).magnitude.ToString("0.000", ci) + " m, elbow " + (elbow - _lastElbow).magnitude.ToString("0.000", ci)
                        + " m, spine " + string.Join("/", turns) + "°";
                }
                _lastShoulder = shoulder;
                _lastElbow = elbow;
                _lastSpine = spine;
                _hasLastJump = true;
            }

            /// <summary>
            /// After the IK: the angle (degrees) between the full-body solver's spine root and each upper arm. FinalIK turns the
            /// last spine bone by LookRotation(left upper arm − root, right upper arm − root) (IKMappingSpine.SetPlane,
            /// IKMapping.BoneMapSpine.GetTargetRotation); near 0° that rotation is undefined and flips. Diagnostic for the chest
            /// jump of 2026-12-07; −1 without the full-body solver.
            /// </summary>
            public float ShoulderAngle { get; private set; } = -1f;

            private float ShouldersFromRoot()
            {
                var refs = _fik != null && _fik.fullBodyBipedIk != null ? _fik.fullBodyBipedIk.references : null;
                var root = _fik != null && _fik.fullBodyBipedIk != null ? _fik.fullBodyBipedIk.solver.rootNode : null;
                if (refs == null || root == null || refs.leftUpperArm == null || refs.rightUpperArm == null)
                {
                    return -1f;
                }
                return Vector3.Angle(refs.leftUpperArm.position - root.position, refs.rightUpperArm.position - root.position);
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
            /// Debug Logging: every frame while the hand reaches the handle or lets go, what the last frame showed (read in
            /// Update, before the animator: the bones still hold the drawn pose; the IK callbacks fire several times a frame
            /// at different stages). How far the hand is from the handle, how far the fingers have closed, how far the chest
            /// turned against the body since the frame before: a jump between two frames shows here.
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
                var chestLocal = _chest != null && Npc != null ? Quaternion.Inverse(Npc.transform.rotation) * _chest.rotation : Quaternion.identity;
                var chestStep = _chest != null && _hasChestLast ? Quaternion.Angle(_chestLast, chestLocal) : 0f;
                _chestLast = chestLocal;
                _hasChestLast = _chest != null;
                var ci = CultureInfo.InvariantCulture;
                Dmcs.Log.Debug("Clash", "grip frame | " + Npc.name + " | f=" + Time.frameCount + " t=" + Time.time.ToString("0.000", ci)
                    + " eased " + F(Eased) + ", hand " + F(Gap()) + " m from the handle, fingers closed " + (counted > 0 ? closed / counted : -1f).ToString("0.0", ci)
                    + "°, chest moved " + chestStep.ToString("0.0", ci) + "° (IK turn " + ChestTurn.ToString("0.0", ci) + "°), main hand " + F(MainDrift) + " m off its swing, shoulders " + ShoulderAngle.ToString("0.0", ci) + "° apart from the spine root, last IK step: " + Jumps);
            }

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
