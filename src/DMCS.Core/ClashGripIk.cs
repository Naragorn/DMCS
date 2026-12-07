using System;
using System.Collections.Generic;
using System.Globalization;

namespace DMCS.Core
{
    /// <summary>
    /// How the game's full-body IK (FinalIK FullBodyBipedIK) may bend the enemy's body while its free hand takes the sword
    /// in a blade lock (Clash Enemy Both Hands). Headset 2026-12-07 (Nadi: "die gegner haben auch geflackert während des
    /// clashes"): at three quarters of the 0.35 s reach the chest jumped 27-34° in one frame in all 13 locks and stayed
    /// turned 36-69°; the harness's step5e showed the same jump smaller (14°). Unset values keep the solver's own.
    /// </summary>
    public sealed class ClashGripIk
    {
        /// <summary>The off arm chain's pull on the body (FBIKChain.pull; FinalIK's default 1).</summary>
        public float? OffPull { get; set; }

        /// <summary>How much the spine twists to follow the shoulders (IKMappingSpine.twistWeight; default 1).</summary>
        public float? SpineTwist { get; set; }

        /// <summary>How stiff the spine is (IKSolverFullBodyBiped.spineStiffness; default 0.5).</summary>
        public float? SpineStiffness { get; set; }

        /// <summary>How much the hands pull the body up or down (IKSolverFullBodyBiped.pullBodyVertical; default 0.5).</summary>
        public float? PullBodyVertical { get; set; }

        /// <summary>Weight of a fixed elbow direction for the off arm (FBIKChain.bendConstraint), so the elbow cannot flip sides.</summary>
        public float? Bend { get; set; }

        /// <summary>The game's limb IK only (no full-body solver): the body does not move for the hand at all.</summary>
        public bool LimbOnly { get; set; }

        public bool Any => OffPull.HasValue || SpineTwist.HasValue || SpineStiffness.HasValue || PullBodyVertical.HasValue || Bend.HasValue || LimbOnly;

        /// <summary>
        /// The solver as the game sets it (full body), as built on 2026-12-04. Windows harness probes 2026-12-07 (step5e, one
        /// run each unless noted): it jumped 14.1, 22.5 and 22.7° in a frame (IK turn up to 66°); its knobs did not hold it
        /// (spine twist off 18.8°, arm pull 0 51.2°, stiff spine 5.6 then 19.7 and 14.5°, a fixed elbow direction 7.9-12.5° in
        /// 3 runs). The limb IK only moved the chest at most 2.1-3.9° a frame (the frozen pose's own settling) but held the
        /// hand 20-29 cm from the handle in 3 runs (full body: 8-12 cm). So Clash Enemy Two Hands is off by default until
        /// the full-body flip is understood (Nadi: "1 jetzt und dann 3").
        /// </summary>
        public static ClashGripIk Default => new ClashGripIk();

        /// <summary>The probe override (DMCS_GRIP_IK) when it sets anything, else <see cref="Default"/>.</summary>
        public static ClashGripIk Choose(string probe)
        {
            var parsed = Parse(probe);
            return parsed.Any ? parsed : Default;
        }

        /// <summary>
        /// "pull=0.3;twist=0;stiff=1;vertical=0" (Debug: the DMCS_GRIP_IK environment variable, for harness probes). Unknown
        /// keys and values that are no numbers are left out.
        /// </summary>
        public static ClashGripIk Parse(string text)
        {
            var tuning = new ClashGripIk();
            if (string.IsNullOrWhiteSpace(text))
            {
                return tuning;
            }
            foreach (var part in text.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var pair = part.Split('=');
                if (pair.Length != 2 || !float.TryParse(pair[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                {
                    continue;
                }
                switch (pair[0].Trim().ToLowerInvariant())
                {
                    case "pull":
                        tuning.OffPull = Clamp(value, 0f, 1f);
                        break;
                    case "twist":
                        tuning.SpineTwist = Clamp(value, 0f, 1f);
                        break;
                    case "stiff":
                        tuning.SpineStiffness = Clamp(value, 0f, 1f);
                        break;
                    case "vertical":
                        tuning.PullBodyVertical = Clamp(value, -1f, 1f);
                        break;
                    case "bend":
                        tuning.Bend = Clamp(value, 0f, 1f);
                        break;
                    case "limb":
                        tuning.LimbOnly = value > 0f;
                        break;
                }
            }
            return tuning;
        }

        public override string ToString()
        {
            var parts = new List<string>();
            Add(parts, "pull", OffPull);
            Add(parts, "twist", SpineTwist);
            Add(parts, "stiff", SpineStiffness);
            Add(parts, "vertical", PullBodyVertical);
            Add(parts, "bend", Bend);
            if (LimbOnly)
            {
                parts.Add("limb=1");
            }
            return parts.Count == 0 ? "the solver's own" : string.Join(";", parts);
        }

        private static void Add(List<string> parts, string key, float? value)
        {
            if (value.HasValue)
            {
                parts.Add(key + "=" + value.Value.ToString("0.##", CultureInfo.InvariantCulture));
            }
        }

        private static float Clamp(float v, float min, float max) => v < min ? min : (v > max ? max : v);
    }
}
