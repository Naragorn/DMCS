using System;
using System.Collections.Generic;

namespace DMCS.Core
{
    /// <summary>
    /// Settings of the bind in a blade lock (Nadi 2026-12-02; replaces the push rounds; reworked 2026-12-03 after the
    /// headset run, docs/IMPLEMENTATION.md "Clash bind: reachable wins").
    /// </summary>
    public static class ClashBindSettings
    {
        /// <summary>Was "Clash Wind Angle" (270° around the blade, out of reach); a new name so saved 270s do not carry over.</summary>
        public const string WindArcName = "Clash Wind Arc";
        public const string CircleAngleName = "Clash Circle Angle";
        public const string LeverAngleName = "Clash Lever Angle";
        public const string PushThroughName = "Clash Push Distance";
        public const string MinDurationName = "Clash Min Duration";
        public const string WindToTheEndName = "Clash Wind Out To The End";
        public const string EnemyWindSpeedName = "Clash Enemy Wind Speed";
        public const string EnemyWindForceName = "Clash Enemy Wind Force";
        public const string ContactDistanceName = "Clash Contact Distance";
        public const string ContactGraceName = "Clash Contact Grace";

        /// <summary>
        /// Degrees the player's blade must sweep around the enemy's blade, either way (the big arc over it). A blade in
        /// contact can sweep about 180° before the player's hands would have to pass his blade; the headset run of
        /// 2026-12-03 reached 120–183° again and again, never 270°. 150° is inside what was reached every time it was tried
        /// in earnest (lock 4: 160°, lock 5: 159–183°) and still needs a deliberate sweep (lock 3, small moves only: 31° at most).
        /// </summary>
        public static readonly SliderSpec WindArc = new SliderSpec(WindArcName, 90f, 270f, 15f, 150f);

        /// <summary>Degrees the tip must circle around the player's own blade (small circles, hands still): one circle.</summary>
        public static readonly SliderSpec CircleAngle = new SliderSpec(CircleAngleName, 180f, 1080f, 30f, 360f);

        /// <summary>
        /// Metres the player's blade must stay behind his blade, towards his body, to push through (ClashPushThrough); 0: off.
        /// Replaces "Clash Forearm Angle" (press his blade to 25° of his forearm: never reached, closest 29°, headset
        /// 2026-12-07). Beyond any sweep (150° ends 4-9 cm behind his blade) and short of the 27 cm the player pushed in lock 1
        /// of that day. Was "Clash Push Through" at 0.15 m for one test round (8 of 11 locks won by it, 3 of them 0.15-0.2 s after it armed, without a
        /// push): a new name so the saved 0.15 does not carry over. A guess for the headset.
        /// </summary>
        public static readonly SliderSpec PushThrough = new SliderSpec(PushThroughName, 0f, 0.4f, 0.05f, 0.2f);

        /// <summary>
        /// Seconds a lock lasts at least before the player can win it (Nadi 2026-12-07: "viel zu kurz und zu schnell gewonnen
        /// ... die letzten 2-3 waren ok aber ei auch zu kurz": those took 1.3-2.75 s). The enemy can still win any time (it
        /// winds 270° in 4.5 s at difficulty 50 if the player does nothing). Headset, same day: 4 s was bad, 2 s ok ("habe den
        /// wert von 4 auf 2 ab da wars ok dafor war schlecht", "mach 2 standard"); with 2 s the locks took 2.0-4.8 s, one 8.4 s.
        /// </summary>
        public static readonly SliderSpec MinDuration = new SliderSpec(MinDurationName, 0f, 8f, 0.5f, 2f);

        /// <summary>His sword stays in his hand until the player's sweep ends (ClashWindOut); off: it goes at the target, as before.</summary>
        public const bool DefaultWindToTheEnd = true;

        /// <summary>Degrees the enemy's blade must be forced open, away from its forearm, from its angle at the lock (Nadi: 90).</summary>
        public static readonly SliderSpec LeverAngle = new SliderSpec(LeverAngleName, 30f, 180f, 5f, 90f);

        /// <summary>Degrees per second the enemy winds at difficulty 50: it reaches <see cref="EnemyWindTarget"/> in 4.5 s if the player does nothing.</summary>
        public static readonly SliderSpec EnemyWindSpeed = new SliderSpec(EnemyWindSpeedName, 0f, 360f, 10f, 60f);

        /// <summary>The enemy has wound the player's blade out at this many degrees (fixed: Enemy Wind Speed sets the time).</summary>
        public const float EnemyWindTarget = 270f;

        /// <summary>Torque (N·m) on the enemy's weapon while it winds, at difficulty 50: what the player feels and sees of it.</summary>
        public static readonly SliderSpec EnemyWindForce = new SliderSpec(EnemyWindForceName, 0f, 100f, 5f, 20f);

        /// <summary>The blades count as touching up to this distance (m) between them.</summary>
        public static readonly SliderSpec ContactDistance = new SliderSpec(ContactDistanceName, 0.02f, 0.3f, 0.01f, 0.1f);

        /// <summary>Seconds the blades may part without the winding starting over.</summary>
        public static readonly SliderSpec ContactGrace = new SliderSpec(ContactGraceName, 0f, 1f, 0.05f, 0.3f);

        /// <summary>
        /// Small circles of the tip carry the blade off the enemy's blade for half of each circle (his frozen blade does not
        /// follow): they count while the blades are within Contact Distance plus this (m). A 10° circle with the contact
        /// 0.5 m up the blade moves the blade there about 0.09 m to each side.
        /// </summary>
        public const float CircleSlack = 0.2f;

        public static IEnumerable<SliderSpec> Sliders => new[] { WindArc, CircleAngle, PushThrough, MinDuration, LeverAngle, EnemyWindSpeed, EnemyWindForce, ContactDistance, ContactGrace };
    }

    /// <summary>Geometry of the bind, in plain vectors.</summary>
    public static class ClashWind
    {
        /// <summary>
        /// Where the player's blade points around the enemy's blade (degrees, −180..180): its direction projected onto the
        /// plane square to the enemy blade's axis, measured from <paramref name="reference"/> (also projected).
        /// </summary>
        public static float Azimuth(Vec3 direction, Vec3 axis, Vec3 reference) => TryAzimuth(direction, axis, reference) ?? 0f;

        /// <summary>As <see cref="Azimuth"/>; null when the blade lies along the enemy's blade (no direction around it).</summary>
        public static float? TryAzimuth(Vec3 direction, Vec3 axis, Vec3 reference)
        {
            var a = axis.Normalized();
            var p = direction - (a * Vec3.Dot(direction, a));
            var r = reference - (a * Vec3.Dot(reference, a));
            if (p.Length < 1e-4f || r.Length < 1e-4f)
            {
                return null;
            }
            r = r.Normalized();
            var b = Vec3.Cross(a, r);
            return (float)(Math.Atan2(Vec3.Dot(p, b), Vec3.Dot(p, r)) * 180.0 / Math.PI);
        }

        /// <summary>The step from one azimuth to the next, the short way round (−180..180).</summary>
        public static float Delta(float from, float to)
        {
            var d = (to - from) % 360f;
            if (d > 180f)
            {
                d -= 360f;
            }
            else if (d <= -180f)
            {
                d += 360f;
            }
            return d;
        }

        /// <summary>
        /// How square <paramref name="direction"/> stands to <paramref name="axis"/>: the sine of the angle between them
        /// (1: square, 0: along it or no direction). Near 0 the azimuth around the axis is noise.
        /// </summary>
        public static float SquareShare(Vec3 direction, Vec3 axis)
        {
            var l = direction.Length;
            if (l < 1e-6f)
            {
                return 0f;
            }
            var a = axis.Normalized();
            var p = direction - (a * Vec3.Dot(direction, a));
            return p.Length / l;
        }

        /// <summary>Shortest distance between two segments (the two blades).</summary>
        public static float SegmentDistance(Vec3 a0, Vec3 a1, Vec3 b0, Vec3 b1)
        {
            var d1 = a1 - a0;
            var d2 = b1 - b0;
            var r = a0 - b0;
            var a = Vec3.Dot(d1, d1);
            var e = Vec3.Dot(d2, d2);
            var f = Vec3.Dot(d2, r);
            float s;
            float t;
            if (a <= 1e-8f && e <= 1e-8f)
            {
                return r.Length;
            }
            if (a <= 1e-8f)
            {
                s = 0f;
                t = Clamp01(f / e);
            }
            else
            {
                var c = Vec3.Dot(d1, r);
                if (e <= 1e-8f)
                {
                    t = 0f;
                    s = Clamp01(-c / a);
                }
                else
                {
                    var b = Vec3.Dot(d1, d2);
                    var denom = (a * e) - (b * b);
                    s = denom > 1e-8f ? Clamp01(((b * f) - (c * e)) / denom) : 0f;
                    t = ((b * s) + f) / e;
                    if (t < 0f)
                    {
                        t = 0f;
                        s = Clamp01(-c / a);
                    }
                    else if (t > 1f)
                    {
                        t = 1f;
                        s = Clamp01((b - c) / a);
                    }
                }
            }
            return ((a0 + (d1 * s)) - (b0 + (d2 * t))).Length;
        }

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }


    public enum ClashBindStep
    {
        None,

        /// <summary>The player wound the enemy's blade out of its hand (the arc over it or the tip's circles).</summary>
        WoundOut,

        /// <summary>The player forced the enemy's blade open past the lever angle.</summary>
        Levered,

        /// <summary>The player pressed the enemy's blade against its own forearm (no option sets it since 2026-12-07: ClashPushThrough).</summary>
        Pressed,

        /// <summary>The player pushed through: past his blade towards his body, or onto his hand or body (ClashPushThrough).</summary>
        PushedThrough,

        /// <summary>The enemy wound the player's blade out.</summary>
        EnemyWound,
    }

    /// <summary>The targets of one bind.</summary>
    public readonly struct ClashBindTargets
    {
        // minSeconds: no player win before the lock has lasted this long (Clash Min Duration); the enemy's may come any time.
        public ClashBindTargets(float arc, float circle, float lever, float press, float enemyRate, float contactGrace, float minSeconds = 0f)
        {
            Arc = Math.Max(1f, arc);
            Circle = Math.Max(1f, circle);
            Lever = Math.Max(1f, lever);
            Press = Math.Max(0f, press);
            EnemyRate = Math.Max(0f, enemyRate);
            ContactGrace = Math.Max(0f, contactGrace);
            MinSeconds = Math.Max(0f, minSeconds);
        }

        public float MinSeconds { get; }

        public float Arc { get; }
        public float Circle { get; }
        public float Lever { get; }
        public float Press { get; }
        public float EnemyRate { get; }
        public float ContactGrace { get; }
    }

    /// <summary>What one frame of the lock measured.</summary>
    public readonly struct ClashBindFrame
    {
        /// <param name="dt">Real seconds of this frame.</param>
        /// <param name="arcStep">Degrees the player's blade swept around the enemy's blade (ClashArc, signed).</param>
        /// <param name="circleStep">Degrees the tip circled around the player's own blade (ClashCircle, signed).</param>
        /// <param name="touching">The blades touch (Clash Contact Distance).</param>
        /// <param name="near">The blades are near enough for the tip's circles (Contact Distance + Circle Slack).</param>
        /// <param name="forearm">The enemy blade's angle to its forearm now (degrees; NaN: unknown).</param>
        /// <param name="overpowering">The player's blade is pushed through his (ClashPushThrough): the enemy does not wind meanwhile.</param>
        public ClashBindFrame(float dt, float arcStep, float circleStep, bool touching, bool near, float forearm, bool overpowering = false)
        {
            Dt = dt;
            ArcStep = arcStep;
            CircleStep = circleStep;
            Touching = touching;
            Near = near;
            Forearm = forearm;
            Overpowering = overpowering;
        }

        public bool Overpowering { get; }

        public float Dt { get; }
        public float ArcStep { get; }
        public float CircleStep { get; }
        public bool Touching { get; }
        public bool Near { get; }
        public float Forearm { get; }
    }

    /// <summary>
    /// The bind of one blade lock (Nadi 2026-12-02; reworked 2026-12-03). The player winds the enemy's blade out with a big
    /// arc over it (net degrees either way while the blades touch) or with small circles of the tip (while they stay
    /// near); the two do not add up, the one nearer its target counts. A parting longer than the contact grace starts
    /// that sum over. Or the player presses the enemy's blade against its forearm, or forces it open past the lever angle,
    /// both judged only while the blades touch. The enemy winds at its rate and wins at 270°; every degree the player
    /// winds holds it back by a degree. No time limit.
    /// </summary>
    public sealed class ClashBind
    {
        private readonly ClashBindTargets _targets;
        private readonly float _forearmAtLock;
        private float _arcApart;
        private float _circleApart;
        private float _forearm = float.NaN;

        public ClashBind(ClashBindTargets targets, float forearmAtLock)
        {
            _targets = targets;
            _forearmAtLock = forearmAtLock;
        }

        /// <summary>Net degrees of the arc over the enemy's blade (sign = direction).</summary>
        public float SignedArc { get; private set; }

        /// <summary>Net degrees the tip circled (sign = direction).</summary>
        public float SignedCircle { get; private set; }

        public float EnemyWind { get; private set; }

        /// <summary>The enemy blade's angle to its forearm at the last frame the blades touched (NaN: none yet).</summary>
        public float Forearm => _forearm;

        public bool Over { get; private set; }

        /// <summary>Seconds of the lock so far (the frames' real time).</summary>
        public float Elapsed { get; private set; }

        /// <summary>The lock has lasted its minimum: a player win can be decided (Clash Min Duration).</summary>
        public bool Decidable => Elapsed >= _targets.MinSeconds - 1e-4f;

        /// <summary>0..1: how near the player is to any of the wins.</summary>
        public float Progress =>
            Math.Min(1f, Math.Max(
                Math.Max(Math.Abs(SignedArc) / _targets.Arc, Math.Abs(SignedCircle) / _targets.Circle),
                Math.Max(ClashForearmRule.PressProgress(_forearmAtLock, _forearm, _targets.Press), ClashForearmRule.OpenProgress(_forearmAtLock, _forearm, _targets.Lever))));

        /// <summary>−1 (the enemy is about to wind you out) to 1 (you are about to win): who is closer to winning.</summary>
        public float Advantage => Math.Max(-1f, Math.Min(1f, Progress - (EnemyWind / ClashBindSettings.EnemyWindTarget)));

        public ClashBindStep Tick(ClashBindFrame f)
        {
            if (Over || f.Dt < 0f)
            {
                return ClashBindStep.None;
            }
            Elapsed += f.Dt;
            var active = f.Overpowering ? _targets.EnemyRate * f.Dt : 0f;
            if (f.Touching)
            {
                _arcApart = 0f;
                SignedArc += f.ArcStep;
                active = Math.Max(active, Math.Abs(f.ArcStep));
                _forearm = f.Forearm;
            }
            else if ((_arcApart += f.Dt) > _targets.ContactGrace)
            {
                SignedArc = 0f;
            }
            if (f.Near)
            {
                _circleApart = 0f;
                SignedCircle += f.CircleStep;
                active = Math.Max(active, Math.Abs(f.CircleStep));
            }
            else if ((_circleApart += f.Dt) > _targets.ContactGrace)
            {
                SignedCircle = 0f;
            }
            EnemyWind = Math.Max(0f, EnemyWind + (_targets.EnemyRate * f.Dt) - active);
            var step = Decide(f.Touching);
            Over = step != ClashBindStep.None;
            return step;
        }

        private ClashBindStep Decide(bool touching)
        {
            if (Decidable)
            {
                if (Math.Abs(SignedArc) >= _targets.Arc || Math.Abs(SignedCircle) >= _targets.Circle)
                {
                    return ClashBindStep.WoundOut;
                }
                switch (ClashForearmRule.Judge(_forearmAtLock, _forearm, touching, _targets.Press, _targets.Lever))
                {
                    case ClashForearm.Pressed:
                        return ClashBindStep.Pressed;
                    case ClashForearm.Opened:
                        return ClashBindStep.Levered;
                }
            }
            return _targets.EnemyRate > 0f && EnemyWind >= ClashBindSettings.EnemyWindTarget ? ClashBindStep.EnemyWound : ClashBindStep.None;
        }
    }
}
