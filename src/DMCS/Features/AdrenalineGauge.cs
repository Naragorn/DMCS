using System;
using System.Collections.Generic;
using System.Linq;
using DMCS.Core;
using ThunderRoad;
using UnityEngine;

namespace DMCS
{
    /// <summary>
    /// Shows the adrenaline meter while it fills (rules: <see cref="GaugeRule"/>):
    /// - a ring around the wrist that fills like a clock and pulses when full;
    /// - a glow on the hands that grows with the meter;
    /// - a glow along the held weapon's edge (a weapon without an edge glows at its head);
    /// - the heartbeat from half full on, louder and faster (played by <see cref="AdrenalineSignals"/>).
    /// Own additive lines and quads on the game's particle shader, parented to the hand or the weapon: per frame only
    /// colours, the two quads' facing and, when the meter moved, the arc's points. Nothing is allocated per frame.
    /// Sizes and positions are first guesses (not tuned in the headset).
    /// </summary>
    internal static class AdrenalineGauge
    {
        private const string Channel = "Adrenaline";
        private const string ShaderName = "Universal Render Pipeline/Particles/Unlit";
        private const int RingSegments = 48;

        private const float TrackAlpha = 0.18f;
        private const float HandGlowSize = 0.22f;
        private const float BladeGlowWidth = 0.07f;
        private const float HeadGlowSize = 0.28f;

        [ModOption(name = GaugeSettings.RingName, tooltip = "A ring around your wrist shows the meter: it fills like a clock and pulses when full. Weapon Hand: the hand that holds something.", valueSourceName = nameof(RingValues), category = DmcsCategories.Adrenaline, categoryOrder = DmcsCategories.AdrenalineOrder, order = 55)]
        public static string Ring { get; set; } = GaugeSettings.DefaultRing;

        [ModOption(name = GaugeSettings.WeaponGlowName, tooltip = "Your weapon glows more and more as the meter fills.", category = DmcsCategories.Adrenaline, categoryOrder = DmcsCategories.AdrenalineOrder, order = 56)]
        public static bool WeaponGlowBuildsUp { get; set; } = GaugeSettings.DefaultWeaponGlow;

        [ModOption(name = GaugeSettings.HandGlowName, tooltip = "Your hands glow more and more as the meter fills.", category = DmcsCategories.Adrenaline, categoryOrder = DmcsCategories.AdrenalineOrder, order = 57)]
        public static bool HandGlowBuildsUp { get; set; } = GaugeSettings.DefaultHandGlow;

        [ModOption(name = GaugeSettings.HeartbeatBuildUpName, tooltip = "From half full on you hear your heartbeat, louder and faster as the meter fills. Needs Adrenaline Heartbeat.", category = DmcsCategories.Adrenaline, categoryOrder = DmcsCategories.AdrenalineOrder, order = 58)]
        public static bool HeartbeatBuildsUp { get; set; } = GaugeSettings.DefaultHeartbeatBuildUp;

        [ModOption(name = GaugeSettings.BrightnessName, tooltip = "How bright the ring and the glows are.", valueSourceName = nameof(BrightnessValues), category = DmcsCategories.Adrenaline, categoryOrder = DmcsCategories.AdrenalineOrder, order = 59)]
        [ModOptionSlider]
        public static float Brightness { get; set; } = GaugeSettings.Brightness.Default;

        [ModOption(name = GaugeSettings.RingDistanceName, tooltip = "Where the ring sits along your arm: higher = further up the forearm, lower or negative = towards the fingers.", valueSourceName = nameof(RingDistanceValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = (DmcsCategories.AdrenalineOrder * 100) + 60)]
        [ModOptionSlider]
        public static float RingDistance { get; set; } = GaugeSettings.RingDistance.Default;

        [ModOption(name = GaugeSettings.RingRadiusName, tooltip = "How wide the ring is.", valueSourceName = nameof(RingRadiusValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = (DmcsCategories.AdrenalineOrder * 100) + 61)]
        [ModOptionSlider]
        public static float RingRadius { get; set; } = GaugeSettings.RingRadius.Default;

        [ModOption(name = GaugeSettings.RingWidthName, tooltip = "How thick the ring's line is.", valueSourceName = nameof(RingWidthValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = (DmcsCategories.AdrenalineOrder * 100) + 62)]
        [ModOptionSlider]
        public static float RingWidth { get; set; } = GaugeSettings.RingWidth.Default;

        [ModOption(name = GaugeSettings.RingPalmOffsetName, tooltip = "Moves the ring towards your palm (+) or the back of your hand (-).", valueSourceName = nameof(RingPalmOffsetValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = (DmcsCategories.AdrenalineOrder * 100) + 63)]
        [ModOptionSlider]
        public static float RingPalmOffset { get; set; } = GaugeSettings.RingPalmOffset.Default;

        [ModOption(name = GaugeSettings.RingThumbOffsetName, tooltip = "Moves the ring towards your thumb (+) or your little finger (-).", valueSourceName = nameof(RingThumbOffsetValues), category = DmcsCategories.Advanced, categoryOrder = DmcsCategories.AdvancedOrder, order = (DmcsCategories.AdrenalineOrder * 100) + 64)]
        [ModOptionSlider]
        public static float RingThumbOffset { get; set; } = GaugeSettings.RingThumbOffset.Default;

        public static ModOptionFloat[] RingDistanceValues() => Centimetres(GaugeSettings.RingDistance);

        public static ModOptionFloat[] RingRadiusValues() => Centimetres(GaugeSettings.RingRadius);

        public static ModOptionFloat[] RingWidthValues() => Centimetres(GaugeSettings.RingWidth);

        public static ModOptionFloat[] RingPalmOffsetValues() => Centimetres(GaugeSettings.RingPalmOffset);

        public static ModOptionFloat[] RingThumbOffsetValues() => Centimetres(GaugeSettings.RingThumbOffset);

        private static ModOptionFloat[] Centimetres(SliderSpec spec) =>
            spec.Values().Select(v => new ModOptionFloat((v * 100f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " cm", v)).ToArray();

        public static ModOptionString[] RingValues() => GaugeSettings.RingChoices.Select(n => new ModOptionString(n, null, n)).ToArray();

        public static ModOptionFloat[] BrightnessValues() =>
            GaugeSettings.Brightness.Values().Select(v => new ModOptionFloat(v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), v)).ToArray();

        /// <summary>
        /// One thing the display draws (the ring on a hand, a hand glow, a weapon glow), with its own fade: it fades in when
        /// it comes and out where it is when it goes (a weapon taken or dropped, the ring moving to the other hand, the body
        /// gone). Before 2026-11-30 each one appeared and vanished in one frame.
        /// </summary>
        private sealed class Element
        {
            public Element(GameObject go, string name)
            {
                Go = go;
                Name = name;
            }

            public GameObject Go { get; }

            /// <summary>For the frame watch and the log.</summary>
            public string Name { get; }

            public SignalFader Fade { get; } = new SignalFader(GaugeRule.ElementFadeIn, GaugeRule.ElementFadeOut);

            /// <summary>Its lines and their colours before the fades: set every frame while it is wanted, kept while it leaves.</summary>
            public List<LineRenderer> Lines { get; } = new List<LineRenderer>(2);

            public List<Color> LineColours { get; } = new List<Color>(2);

            public Renderer Quad { get; set; }

            public Color QuadColour { get; set; }

            public bool Alive => Go != null;
        }

        private sealed class HandSide
        {
            public HandSide(string side)
            {
                RingName = "ring " + side;
                HandGlowName = "hand glow " + side;
                WeaponGlowName = "weapon glow " + side;
            }

            public string RingName { get; }
            public string HandGlowName { get; }
            public string WeaponGlowName { get; }

            public Element Ring;
            public Transform RingHand;
            public LineRenderer Track;
            public LineRenderer Fill;
            public float FillFraction = -1f;
            public GaugeRingShape Shape;
            public Element HandGlow;
            public Transform GlowHand;
            public Element WeaponGlow;
            public Item Weapon;
        }

        private static readonly HandSide Left = new HandSide("left");
        private static readonly HandSide Right = new HandSide("right");
        private static readonly GaugeDisplay Display = new GaugeDisplay();

        /// <summary>Elements on their way out, fading where they are.</summary>
        private static readonly List<Element> Leaving = new List<Element>();

        private static Material _lineMaterial;
        private static Material _spriteMaterial;
        private static MaterialPropertyBlock _block;
        private static MaterialPropertyBlock _probe;
        private static bool _shaderMissingLogged;
        private static bool _shown;

        public static void Update(bool enabled, float fraction, bool ready)
        {
            try
            {
                var dt = Time.unscaledDeltaTime;
                var player = enabled ? CurrentPlayer.Body : null;
                var anything = Ring != GaugeSettings.RingOff || WeaponGlowBuildsUp || HandGlowBuildsUp;
                // Shown while the meter holds something; it fades out with its last look when the meter empties.
                Display.Update(player != null && fraction > 0f && anything && EnsureMaterials(), fraction, ready, dt);
                if (!Display.Visible)
                {
                    Hide();
                    return;
                }
                if (!_shown)
                {
                    _shown = true;
                    Dmcs.Log.Debug(Channel, "display on: ring " + Ring + ", weapon glow " + (WeaponGlowBuildsUp ? "on" : "off") + ", hand glow " + (HandGlowBuildsUp ? "on" : "off"));
                }
                var look = Display.Fraction;
                var colour = GaugeRule.Colour(look);
                var pulse = GaugeRule.Pulse(Display.Ready, Display.ReadySeconds) * Brightness;
                var line = new Color(colour.R, colour.G, colour.B, pulse);
                var glow = new Color(colour.R, colour.G, colour.B, pulse * GaugeRule.GlowLevel(look));
                var camera = Player.local != null && Player.local.head != null ? Player.local.head.cam : null;
                if (player == null)
                {
                    // The body is gone (the player died): ring and glows fade out where they are.
                    Retire(Right);
                    Retire(Left);
                }
                else
                {
                    var left = player.handLeft;
                    var right = player.handRight;
                    var leftItem = left != null && left.grabbedHandle != null ? left.grabbedHandle.item : null;
                    var rightItem = right != null && right.grabbedHandle != null ? right.grabbedHandle.item : null;
                    var hands = GaugeRule.RingHands(Ring, left != null && left.grabbedHandle != null, right != null && right.grabbedHandle != null);
                    UpdateSide(Right, right, hands.Right, rightItem, look, line, glow, dt);
                    // One weapon in both hands glows once.
                    UpdateSide(Left, left, hands.Left, leftItem == rightItem ? null : leftItem, look, line, glow, dt);
                    LogWhatGlowsWhenFull(leftItem, rightItem);
                }
                FadeLeaving(dt);
                Paint(Right, camera);
                Paint(Left, camera);
                foreach (var e in Leaving)
                {
                    Paint(e, camera);
                }
            }
            catch (Exception ex)
            {
                Dmcs.Log.Info("Adrenaline display error: " + ex);
                StopAll();
            }
        }

        /// <summary>Frame watch: ring and glows as they are in the scene right before the frame is drawn.</summary>
        internal static void Observe(GlitchWatch watch)
        {
            Observe(watch, Right);
            Observe(watch, Left);
            foreach (var e in Leaving)
            {
                Observe(watch, e);
            }
        }

        private static void Observe(GlitchWatch watch, HandSide s)
        {
            Observe(watch, s.Ring);
            Observe(watch, s.HandGlow);
            Observe(watch, s.WeaponGlow);
        }

        private static void Observe(GlitchWatch watch, Element e)
        {
            if (e == null || !e.Alive)
            {
                return;
            }
            var a = 0f;
            if (e.Go.activeInHierarchy)
            {
                foreach (var line in e.Lines)
                {
                    a = Mathf.Max(a, Alpha(line));
                }
                a = Mathf.Max(a, Alpha(e.Quad));
            }
            watch.See(e.Go.GetInstanceID(), e.Name, a, WatchedFades.GaugeRise, WatchedFades.GaugeFall);
        }

        private static float Alpha(LineRenderer line) =>
            line != null && line.enabled && line.positionCount > 0 ? Mathf.Max(line.startColor.a, line.endColor.a) : 0f;

        private static float Alpha(Renderer renderer)
        {
            if (renderer == null || !renderer.enabled)
            {
                return 0f;
            }
            _probe ??= new MaterialPropertyBlock();
            renderer.GetPropertyBlock(_probe);
            return _probe.isEmpty ? renderer.sharedMaterial.GetColor("_BaseColor").a : _probe.GetColor("_BaseColor").a;
        }

        /// <summary>Feature off, level unload: everything is removed at once.</summary>
        public static void StopAll()
        {
            Display.Reset();
            RemoveAll();
            _shown = false;
        }

        /// <summary>The display has faded out: what is left (all at alpha 0 now) goes.</summary>
        private static void Hide()
        {
            RemoveAll();
            if (!_shown)
            {
                return;
            }
            _shown = false;
            Dmcs.Log.Debug(Channel, "display off");
        }

        private static void RemoveAll()
        {
            Remove(Left);
            Remove(Right);
            foreach (var e in Leaving)
            {
                Destroy(e);
            }
            Leaving.Clear();
        }

        private static void Remove(HandSide s)
        {
            Destroy(s.Ring);
            Destroy(s.HandGlow);
            Destroy(s.WeaponGlow);
            Clear(s);
        }

        private static void Clear(HandSide s)
        {
            s.Ring = null;
            s.RingHand = null;
            s.Track = null;
            s.Fill = null;
            s.FillFraction = -1f;
            s.Shape = default;
            s.HandGlow = null;
            s.GlowHand = null;
            s.WeaponGlow = null;
            s.Weapon = null;
        }

        private static void Destroy(Element e)
        {
            if (e != null && e.Alive)
            {
                UnityEngine.Object.Destroy(e.Go);
            }
        }

        /// <summary>All of a hand's elements start to fade out where they are.</summary>
        private static void Retire(HandSide s)
        {
            Retire(s.Ring);
            Retire(s.HandGlow);
            Retire(s.WeaponGlow);
            Clear(s);
        }

        private static void Retire(Element e)
        {
            if (e != null && e.Alive)
            {
                Leaving.Add(e);
            }
        }

        private static void FadeLeaving(float dt)
        {
            for (var i = Leaving.Count - 1; i >= 0; i--)
            {
                var e = Leaving[i];
                e.Fade.Update(false, dt);
                if (!e.Alive || e.Fade.Level <= 0f)
                {
                    Destroy(e);
                    Leaving.RemoveAt(i);
                }
            }
        }

        /// <summary>Colours as set for this frame, times the display's fade and the element's own.</summary>
        private static void Paint(HandSide s, Camera camera)
        {
            Paint(s.Ring, camera);
            Paint(s.HandGlow, camera);
            Paint(s.WeaponGlow, camera);
        }

        private static void Paint(Element e, Camera camera)
        {
            if (e == null || !e.Alive)
            {
                return;
            }
            var factor = Display.Level * e.Fade.Level;
            for (var i = 0; i < e.Lines.Count; i++)
            {
                if (e.Lines[i] != null)
                {
                    SetColour(e.Lines[i], Faded(e.LineColours[i], factor));
                }
            }
            if (e.Quad != null)
            {
                Face(e.Quad.transform, camera);
                SetColour(e.Quad, Faded(e.QuadColour, factor));
            }
        }

        private static Color Faded(Color c, float factor) => new Color(c.r, c.g, c.b, c.a * factor);

        private static string _fullState;

        /// <summary>
        /// While the meter is full: one line each time what glows changes (Nadi 2026-12-01: "volles adrenaline aber das
        /// schwert leuchtet nicht", a few times; the log of that run could not show which weapon glowed when).
        /// </summary>
        private static void LogWhatGlowsWhenFull(Item leftItem, Item rightItem)
        {
            if (!Display.Ready)
            {
                _fullState = null;
                return;
            }
            var state = "right hand " + Held(rightItem) + " (glow " + Glows(Right) + "), left hand " + Held(leftItem) + " (glow " + Glows(Left) + ")";
            if (state == _fullState)
            {
                return;
            }
            _fullState = state;
            Dmcs.Log.Debug(Channel, "display at full: " + state);
        }

        private static string Held(Item item) => item == null ? "empty" : (item.data != null ? item.data.id : item.name);

        private static string Glows(HandSide s) =>
            !WeaponGlowBuildsUp ? "off in the menu"
            : s.WeaponGlow == null || !s.WeaponGlow.Alive ? "none"
            : s.WeaponGlow.Lines.Count > 0 ? "edge line" : s.WeaponGlow.Quad != null ? "head light" : "nothing to draw";

        private static void UpdateSide(HandSide s, RagdollHand hand, bool ring, Item weapon, float look, Color line, Color glow, float dt)
        {
            if (hand == null)
            {
                Retire(s);
                return;
            }
            UpdateRing(s, hand, ring, look, line, dt);
            UpdateHandGlow(s, hand, glow, dt);
            UpdateWeaponGlow(s, WeaponGlowBuildsUp ? weapon : null, glow, dt);
        }

        private static void UpdateRing(HandSide s, RagdollHand hand, bool wanted, float look, Color line, float dt)
        {
            if (s.Ring != null && (!wanted || !s.Ring.Alive || s.RingHand != hand.transform))
            {
                Retire(s.Ring);
                s.Ring = null;
                s.RingHand = null;
                s.Track = null;
                s.Fill = null;
                s.FillFraction = -1f;
                s.Shape = default;
            }
            if (!wanted)
            {
                return;
            }
            if (s.Ring == null)
            {
                var root = new GameObject("DMCS Adrenaline Ring");
                root.transform.SetParent(hand.transform, false);
                s.Ring = new Element(root, s.RingName);
                s.RingHand = hand.transform;
                s.Fill = NewLine(root.transform, "Fill", 0f, false);
                s.Track = NewLine(root.transform, "Track", 0f, true);
                s.Ring.Lines.Add(s.Fill);
                s.Ring.LineColours.Add(Color.clear);
                s.Ring.Lines.Add(s.Track);
                s.Ring.LineColours.Add(Color.clear);
            }
            // A slider moved in the menu: the ring takes its new place and size in place, so the change shows at once.
            var shape = new GaugeRingShape(RingDistance, RingRadius, RingWidth, RingPalmOffset, RingThumbOffset);
            if (!s.Shape.Equals(shape))
            {
                PlaceRing(s, hand, shape);
            }
            if (Mathf.Abs(look - s.FillFraction) > 0.002f)
            {
                s.FillFraction = look;
                var points = GaugeRule.RingPoints(look, RingSegments);
                s.Fill.positionCount = points;
                for (var i = 0; i < points; i++)
                {
                    s.Fill.SetPosition(i, RingPoint(GaugeRule.RingAngle(i, look, RingSegments), shape.Radius));
                }
            }
            s.Ring.LineColours[0] = line;
            s.Ring.LineColours[1] = new Color(line.r, line.g, line.b, line.a * TrackAlpha);
            s.Ring.Fade.Update(true, dt);
        }

        /// <summary>The hand bone's -X points along the fingers (RagdollHand.PointDir), so the wrist is at +X; the ring lies in its YZ plane.</summary>
        private static void PlaceRing(HandSide s, RagdollHand hand, GaugeRingShape shape)
        {
            var root = s.Ring.Go.transform;
            var scale = hand.transform.lossyScale.x;
            var unscale = Mathf.Abs(scale) > 1e-4f ? 1f / scale : 1f;
            root.localScale = Vector3.one * unscale;
            var centre = GaugeRule.RingCentre(shape.Distance, shape.PalmOffset, shape.ThumbOffset, hand.side == Side.Right);
            root.localPosition = new Vector3(centre.X, centre.Y, centre.Z) * unscale;
            s.Track.widthMultiplier = shape.Width;
            s.Track.positionCount = RingSegments;
            for (var i = 0; i < RingSegments; i++)
            {
                s.Track.SetPosition(i, RingPoint(i * 360f / RingSegments, shape.Radius));
            }
            s.Fill.widthMultiplier = shape.Width * 1.6f;
            s.Shape = shape;
            // The arc follows the new radius.
            s.FillFraction = -1f;
            Dmcs.Log.Debug(Channel, "display: ring on the " + hand.side + " hand: distance " + Cm(shape.Distance) + ", radius " + Cm(shape.Radius) + ", line " + Cm(shape.Width)
                + ", palm offset " + Cm(shape.PalmOffset) + ", thumb offset " + Cm(shape.ThumbOffset));
        }

        private static Vector3 RingPoint(float degrees, float radius)
        {
            var a = degrees * Mathf.Deg2Rad;
            return new Vector3(0f, Mathf.Cos(a) * radius, Mathf.Sin(a) * radius);
        }

        private static string Cm(float metres) => (metres * 100f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " cm";

        private static void UpdateHandGlow(HandSide s, RagdollHand hand, Color glow, float dt)
        {
            if (s.HandGlow != null && (!HandGlowBuildsUp || !s.HandGlow.Alive || s.GlowHand != hand.transform))
            {
                Retire(s.HandGlow);
                s.HandGlow = null;
                s.GlowHand = null;
            }
            if (!HandGlowBuildsUp)
            {
                return;
            }
            if (s.HandGlow == null)
            {
                var go = NewSprite(hand.transform, hand.transform.position, HandGlowSize, out var renderer);
                s.HandGlow = new Element(go, s.HandGlowName) { Quad = renderer };
                s.GlowHand = hand.transform;
            }
            s.HandGlow.QuadColour = glow;
            s.HandGlow.Fade.Update(true, dt);
        }

        private static void UpdateWeaponGlow(HandSide s, Item weapon, Color glow, float dt)
        {
            if (s.WeaponGlow != null && (weapon == null || s.Weapon != weapon || !s.WeaponGlow.Alive))
            {
                Retire(s.WeaponGlow);
                s.WeaponGlow = null;
                s.Weapon = null;
            }
            if (weapon == null)
            {
                return;
            }
            if (s.WeaponGlow == null)
            {
                s.WeaponGlow = NewWeaponGlow(s.WeaponGlowName, weapon);
                s.Weapon = weapon;
            }
            for (var i = 0; i < s.WeaponGlow.LineColours.Count; i++)
            {
                s.WeaponGlow.LineColours[i] = glow;
            }
            s.WeaponGlow.QuadColour = glow;
            s.WeaponGlow.Fade.Update(true, dt);
        }

        /// <summary>
        /// A line over the weapon's edge, or for a weapon without an edge a soft light at its furthest damager (a mace's
        /// head). Built once per held weapon, in the weapon's own space only: the box around the corners of its slash
        /// damagers' colliders, and the line along that box's longest side through its middle
        /// (<see cref="GaugeRule.LongestAxis"/>). Nothing of the hand, the grip or the world goes in, so the line is the
        /// same however the weapon is held. (Run 2026-11-28 21:26: aimed from the handle at Collider.bounds of the
        /// furthest damager, which is empty while that collider is off, the line pointed off the blade: one katana gave
        /// 0.12 to 0.74 m.)
        /// </summary>
        private static Element NewWeaponGlow(string name, Item weapon)
        {
            var root = new GameObject("DMCS Adrenaline Weapon Glow");
            root.transform.SetParent(weapon.transform, false);
            var element = new Element(root, name);
            var edge = ClashOfMight.BladeColliders(weapon);
            var what = "nothing (no damager)";
            var axis = -1;
            var min = Vector3.zero;
            var max = Vector3.zero;
            if (edge.Count > 0 && OwnBox(weapon.transform, edge, out min, out max))
            {
                var size = max - min;
                axis = GaugeRule.LongestAxis(size.x, size.y, size.z);
            }
            if (axis >= 0)
            {
                var from = (min + max) * 0.5f;
                var to = from;
                from[axis] = min[axis];
                to[axis] = max[axis];
                var blade = NewLine(root.transform, "Edge", BladeGlowWidth, false);
                blade.positionCount = 2;
                blade.SetPosition(0, from);
                blade.SetPosition(1, to);
                element.Lines.Add(blade);
                element.LineColours.Add(Color.clear);
                what = "edge " + (max[axis] - min[axis]).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " m along its " + "xyz"[axis];
            }
            else
            {
                weapon.GetFurthestDamagerCollider(out _, out var tipCollider);
                if (tipCollider != null)
                {
                    var centre = Vector3.zero;
                    var n = 0;
                    foreach (var corner in OwnCorners(tipCollider))
                    {
                        centre += corner;
                        n++;
                    }
                    NewSprite(root.transform, centre / n, HeadGlowSize, out var head);
                    element.Quad = head;
                    what = "head (no edge)";
                }
            }
            Dmcs.Log.Debug(Channel, "display: weapon glow on " + (weapon.data != null ? weapon.data.id : weapon.name) + ": " + what);
            return element;
        }

        /// <summary>The box around the colliders' own corners, in <paramref name="space"/>'s local coordinates.</summary>
        private static bool OwnBox(Transform space, System.Collections.Generic.List<Collider> colliders, out Vector3 min, out Vector3 max)
        {
            min = Vector3.one * float.PositiveInfinity;
            max = Vector3.one * float.NegativeInfinity;
            var any = false;
            foreach (var collider in colliders)
            {
                if (collider == null)
                {
                    continue;
                }
                foreach (var corner in OwnCorners(collider))
                {
                    var local = space.InverseTransformPoint(corner);
                    min = Vector3.Min(min, local);
                    max = Vector3.Max(max, local);
                    any = true;
                }
            }
            return any;
        }

        /// <summary>
        /// The eight corners of a collider's own box in the world: its local shape turned with it. Collider.bounds is
        /// aligned to the world's axes and grows when the weapon is tilted; only an unknown collider type falls back to it.
        /// </summary>
        private static System.Collections.Generic.IEnumerable<Vector3> OwnCorners(Collider c)
        {
            Vector3 centre;
            Vector3 half;
            if (c is BoxCollider box)
            {
                centre = box.center;
                half = box.size * 0.5f;
            }
            else if (c is CapsuleCollider capsule)
            {
                centre = capsule.center;
                half = Vector3.one * capsule.radius;
                half[capsule.direction] = Mathf.Max(capsule.height * 0.5f, capsule.radius);
            }
            else if (c is SphereCollider sphere)
            {
                centre = sphere.center;
                half = Vector3.one * sphere.radius;
            }
            else if (c is MeshCollider mesh && mesh.sharedMesh != null)
            {
                centre = mesh.sharedMesh.bounds.center;
                half = mesh.sharedMesh.bounds.extents;
            }
            else
            {
                foreach (var p in ClashOfMight.Corners(c))
                {
                    yield return p;
                }
                yield break;
            }
            for (var i = 0; i < 8; i++)
            {
                var corner = centre + Vector3.Scale(half, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                yield return c.transform.TransformPoint(corner);
            }
        }

        private static LineRenderer NewLine(Transform parent, string name, float width, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = _lineMaterial;
            line.useWorldSpace = false;
            line.loop = loop;
            line.widthMultiplier = width;
            line.alignment = LineAlignment.View;
            line.textureMode = LineTextureMode.Stretch;
            line.numCapVertices = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = 0;
            return line;
        }

        private static GameObject NewSprite(Transform parent, Vector3 worldPosition, float size, out Renderer renderer)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "DMCS Adrenaline Glow";
            var collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                UnityEngine.Object.Destroy(collider);
            }
            go.transform.SetParent(parent, false);
            go.transform.position = worldPosition;
            var scale = parent.lossyScale.x;
            go.transform.localScale = Vector3.one * (Mathf.Abs(scale) > 1e-4f ? size / scale : size);
            renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = _spriteMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go;
        }

        private static void Face(Transform quad, Camera camera)
        {
            if (camera != null)
            {
                quad.rotation = camera.transform.rotation;
            }
        }

        private static void SetColour(LineRenderer line, Color colour)
        {
            line.startColor = colour;
            line.endColor = colour;
        }

        private static void SetColour(Renderer renderer, Color colour)
        {
            _block.SetColor("_BaseColor", colour);
            renderer.SetPropertyBlock(_block);
        }

        private static bool EnsureMaterials()
        {
            if (_lineMaterial != null && _spriteMaterial != null)
            {
                return true;
            }
            var shader = Shader.Find(ShaderName);
            if (shader == null)
            {
                if (!_shaderMissingLogged)
                {
                    Dmcs.Log.Info("Adrenaline display: shader '" + ShaderName + "' not found; ring and glows off.");
                    _shaderMissingLogged = true;
                }
                return false;
            }
            _block = new MaterialPropertyBlock();
            _lineMaterial = AdrenalineSignals.NewAdditive(shader);
            _lineMaterial.name = "DMCS Adrenaline Line";
            _lineMaterial.SetTexture("_BaseMap", SoftLine());
            _spriteMaterial = AdrenalineSignals.NewAdditive(shader);
            _spriteMaterial.name = "DMCS Adrenaline Glow";
            _spriteMaterial.SetTexture("_BaseMap", SoftDisc());
            return true;
        }

        /// <summary>Soft across the line's width (v), even along it.</summary>
        private static Texture2D SoftLine()
        {
            const int h = 32;
            var t = new Texture2D(2, h, TextureFormat.RGBA32, false) { name = "DMCS Soft Line", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (var y = 0; y < h; y++)
            {
                var s = Mathf.Sin(Mathf.PI * (y + 0.5f) / h);
                var c = new Color(1f, 1f, 1f, s * s);
                t.SetPixel(0, y, c);
                t.SetPixel(1, y, c);
            }
            t.Apply(false, true);
            return t;
        }

        private static Texture2D SoftDisc()
        {
            const int n = 64;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "DMCS Soft Disc", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (var y = 0; y < n; y++)
            {
                for (var x = 0; x < n; x++)
                {
                    var dx = ((x + 0.5f) / n * 2f) - 1f;
                    var dy = ((y + 0.5f) / n * 2f) - 1f;
                    var a = Mathf.Clamp01(1f - Mathf.Sqrt((dx * dx) + (dy * dy)));
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            }
            t.Apply(false, true);
            return t;
        }
    }
}
