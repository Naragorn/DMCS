using System;
using System.Collections.Generic;

namespace DMCS.Core
{
    /// <summary>Settings of the bind in a blade lock (Nadi 2026-12-02; replaces the push rounds). Values are first guesses.</summary>
    public static class ClashBindSettings
    {
        public const string WindAngleName = "Clash Wind Angle";
        public const string LeverAngleName = "Clash Lever Angle";
        public const string EnemyWindSpeedName = "Clash Enemy Wind Speed";
        public const string EnemyWindForceName = "Clash Enemy Wind Force";
        public const string ContactDistanceName = "Clash Contact Distance";
        public const string ContactGraceName = "Clash Contact Grace";

        /// <summary>Degrees the player's blade must circle around the enemy's blade, either way (Nadi: three quarters is enough).</summary>
        public static readonly SliderSpec WindAngle = new SliderSpec(WindAngleName, 90f, 720f, 15f, 270f);

        /// <summary>Degrees the enemy's blade must be forced away from its angle to the forearm at the lock (Nadi: 90).</summary>
        public static readonly SliderSpec LeverAngle = new SliderSpec(LeverAngleName, 30f, 180f, 5f, 90f);

        /// <summary>Degrees per second the enemy winds at difficulty 50 (a guess: 270° in 4.5 s if the player does nothing).</summary>
        public static readonly SliderSpec EnemyWindSpeed = new SliderSpec(EnemyWindSpeedName, 0f, 360f, 10f, 60f);

        /// <summary>Torque (N·m) on the enemy's weapon while it winds, at difficulty 50: what the player feels and sees of it.</summary>
        public static readonly SliderSpec EnemyWindForce = new SliderSpec(EnemyWindForceName, 0f, 100f, 5f, 20f);

        /// <summary>The blades count as touching up to this distance (m) between them.</summary>
        public static readonly SliderSpec ContactDistance = new SliderSpec(ContactDistanceName, 0.02f, 0.3f, 0.01f, 0.1f);

        /// <summary>Seconds the blades may part without the winding starting over.</summary>
        public static readonly SliderSpec ContactGrace = new SliderSpec(ContactGraceName, 0f, 1f, 0.05f, 0.3f);

        public static IEnumerable<SliderSpec> Sliders => new[] { WindAngle, LeverAngle, EnemyWindSpeed, EnemyWindForce, ContactDistance, ContactGrace };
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

        /// <summary>Change of the enemy blade's angle against its forearm since the lock (degrees).</summary>
        public static float Leverage(float angleAtLock, float angleNow) => Math.Abs(angleNow - angleAtLock);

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

        /// <summary>The player wound the enemy's blade out of its hand.</summary>
        WoundOut,

        /// <summary>The player forced the enemy's blade past its arm's hold.</summary>
        Levered,

        /// <summary>The enemy wound the player's blade out.</summary>
        EnemyWound,
    }

    /// <summary>
    /// The bind of one blade lock (Nadi 2026-12-02, replaces the push rounds). The player wins by circling around the enemy's
    /// blade (net degrees either way, while the blades touch; a short parting is forgiven, a longer one starts the
    /// winding over) or by forcing its blade past the lever angle against the enemy's forearm. The enemy winds at its rate;
    /// every degree the player winds holds it back by a degree. No time limit.
    /// </summary>
    public sealed class ClashBind
    {
        private readonly float _windTarget;
        private readonly float _leverTarget;
        private readonly float _enemyRate;
        private readonly float _contactGrace;
        private float _apart;

        public ClashBind(float windTarget, float leverTarget, float enemyRate, float contactGrace)
        {
            _windTarget = Math.Max(1f, windTarget);
            _leverTarget = Math.Max(1f, leverTarget);
            _enemyRate = Math.Max(0f, enemyRate);
            _contactGrace = Math.Max(0f, contactGrace);
        }

        /// <summary>Net degrees the player wound (sign = direction).</summary>
        public float SignedWind { get; private set; }

        public float EnemyWind { get; private set; }

        public float Leverage { get; private set; }

        public bool Over { get; private set; }

        /// <summary>−1 (the enemy is about to wind you out) to 1 (you are about to win): who is closer to winning.</summary>
        public float Advantage
        {
            get
            {
                var player = Math.Max(Math.Abs(SignedWind) / _windTarget, Leverage / _leverTarget);
                var enemy = EnemyWind / _windTarget;
                return Math.Max(-1f, Math.Min(1f, player - enemy));
            }
        }

        /// <param name="dt">Real seconds of this step.</param>
        /// <param name="windDelta">Degrees the player's blade turned around the enemy's blade in this step (signed).</param>
        /// <param name="contact">The blades touch.</param>
        /// <param name="leverage">The enemy blade's change against its forearm since the lock (degrees).</param>
        public ClashBindStep Tick(float dt, float windDelta, bool contact, float leverage)
        {
            if (Over || dt < 0f)
            {
                return ClashBindStep.None;
            }
            var active = 0f;
            if (contact)
            {
                _apart = 0f;
                SignedWind += windDelta;
                active = Math.Abs(windDelta);
            }
            else
            {
                _apart += dt;
                if (_apart > _contactGrace)
                {
                    SignedWind = 0f;
                }
            }
            EnemyWind = Math.Max(0f, EnemyWind + (_enemyRate * dt) - active);
            Leverage = Math.Max(0f, leverage);
            if (Math.Abs(SignedWind) >= _windTarget)
            {
                Over = true;
                return ClashBindStep.WoundOut;
            }
            if (Leverage >= _leverTarget)
            {
                Over = true;
                return ClashBindStep.Levered;
            }
            if (_enemyRate > 0f && EnemyWind >= _windTarget)
            {
                Over = true;
                return ClashBindStep.EnemyWound;
            }
            return ClashBindStep.None;
        }
    }
}
