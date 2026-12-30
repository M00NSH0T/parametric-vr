using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ParametricVR.Core;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Snap steps for dragging dimension grips (owner, 2026-12-14: "When I drag the dimension bars, I should be able select
    /// an option for it to snap. Snap should be intelligent, driven by scale and measurement system. So inches should snap
    /// to increments of 1/8th, 1/4, etc. Metric might snap to tenths and the more reasonable fractions").
    ///
    /// Steps come from a ladder per measurement system: inches halve (1/64 … 1/2, 1, 2, 3, 6, 12 in) like a tape measure;
    /// metric runs 1-2-5 per decade (0.01 … 100 mm). <b>Auto</b> picks, like Revit's and Shapr3D's zoom-driven snapping, the
    /// smallest step that is at least <see cref="HandTravel"/> of real hand travel at the part's current size, so shrinking
    /// yourself gives finer steps and a far ray gives coarser ones; it never exceeds an eighth of the dimension's range, so a
    /// 0-5 mm groove still gets sub-millimetre steps. A fixed step or Off can be chosen instead (kept per system). The
    /// grip's value lands on whole steps (SolidWorks Instant3D rulers), shown as ruler ticks along the grip; clicking the
    /// holding hand's stick drags freely for that drag (Fusion's Shift toggle).
    /// </summary>
    public static class DimensionSnap
    {
        public const string Auto = "auto", Off = "off";
        /// <summary>Real hand travel one auto step needs: VR hands hold still to about a millimetre or two.</summary>
        public const float HandTravel = .003f;
        static readonly double[] MetricMm = { .01, .02, .05, .1, .2, .5, 1, 2, 5, 10, 20, 50, 100 };
        static readonly double[] Inches = { 1d / 64, 1d / 32, 1d / 16, 1d / 8, 1d / 4, 1d / 2, 1, 2, 3, 6, 12 };
        /// <summary>Fixed choices offered on the Snap page.</summary>
        public static readonly double[] MetricChoices = { .1, .5, 1, 2, 5, 10 }, InchChoices = { 1d / 64, 1d / 32, 1d / 16, 1d / 8, 1d / 4, 1d / 2, 1 };
        const string Key = "ParametricVR.DimensionSnap.";
        public static event Action Changed;

        static string System_ => DisplayUnits.Imperial ? "imperial" : "metric";
        /// <summary>"auto", "off", or a fixed step in the system's ladder unit (mm or in), invariant culture.</summary>
        public static string Mode => PlayerPrefs.GetString(Key + System_, Auto);
        public static bool IsAuto => Mode == Auto;
        public static bool IsOff => Mode == Off;
        /// <summary>The unit the ladders are in for a displayed unit: in for inches, mm for every metric unit.</summary>
        public static string LadderUnit(string displayUnit) => displayUnit == "in" ? "in" : "mm";
        static double[] Ladder(string displayUnit) => displayUnit == "in" ? Inches : MetricMm;
        static double Metres(string ladderUnit) => ladderUnit == "in" ? .0254 : .001;

        public static void Set(string mode)
        {
            mode = (mode ?? "").Trim().ToLowerInvariant();
            if (mode != Auto && mode != Off)
            {
                if (!double.TryParse(mode, NumberStyles.Float, CultureInfo.InvariantCulture, out double step) || step <= 0) throw new ArgumentException("Snap is auto, off or a step");
                mode = step.ToString("R", CultureInfo.InvariantCulture);
            }
            PlayerPrefs.SetString(Key + System_, mode); PlayerPrefs.Save();
            AppStatus.Set("Dimension grips: " + Describe() + (DisplayUnits.Imperial ? " (inches)" : " (metric)"));
            Changed?.Invoke();
        }
        public static void Set(double step) => Set(step.ToString("R", CultureInfo.InvariantCulture));
        /// <summary>Voice: an inch step switches the display to inches first, a millimetre step to metric.</summary>
        public static void SetInches(double inches) { if (!DisplayUnits.Imperial) DisplayUnits.Set("in"); Set(inches); }
        public static void SetMm(double mm) { if (DisplayUnits.Imperial) DisplayUnits.Set("mm"); Set(mm); }
        /// <summary>Tile and status text: "snap auto", "snap off", "snap 1/8 in".</summary>
        public static string Describe() => IsAuto ? "snap auto (by size)" : IsOff ? "snap off" : "snap " + Text(Fixed, DisplayUnits.LengthUnit);
        public static string Short() => IsAuto ? "auto" : IsOff ? "off" : Text(Fixed, DisplayUnits.LengthUnit);
        static double Fixed => double.TryParse(Mode, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 0;

        /// <summary>
        /// The step (in <see cref="LadderUnit"/>) for dragging a length parameter: 0 when snapping is off. <paramref
        /// name="metresPerMetre"/> is how many real metres one design metre of the part spans now (its world scale);
        /// <paramref name="travel"/> is the hand travel a step needs (more for a far ray).
        /// </summary>
        public static double StepFor(string displayUnit, double rangeInLadder, float metresPerMetre, float travel)
        {
            if (IsOff) return 0;
            if (!IsAuto) return Fixed;
            var ladder = Ladder(displayUnit); double perUnit = Metres(LadderUnit(displayUnit)) * Mathf.Max(metresPerMetre, 1e-6f);
            double step = ladder.FirstOrDefault(s => s * perUnit >= travel);
            if (step <= 0) step = ladder[ladder.Length - 1];
            if (rangeInLadder > 0) { double cap = rangeInLadder / 8; if (step > cap) step = ladder.LastOrDefault(s => s <= cap); if (step <= 0) step = ladder[0]; }
            return step;
        }
        /// <summary>The holding hand's stick nudge: three rungs finer than the snap (1/8 in → 1/64 in, 5 mm → 0.5 mm).</summary>
        public static double FineFor(string displayUnit, double step)
        {
            var ladder = Ladder(displayUnit);
            if (step <= 0) return displayUnit == "in" ? 1d / 64 : .1;
            int at = Array.FindIndex(ladder, s => s >= step - 1e-12);
            return at < 0 ? step / 10 : ladder[Math.Max(0, at - 3)];
        }
        /// <summary>A step as it reads in the displayed unit: tape-measure fractions for inches, decimals for metric.</summary>
        public static string Text(double step, string displayUnit)
        {
            if (displayUnit == "in")
            {
                if (step >= 1 - 1e-9) return step.ToString("0.##", CultureInfo.InvariantCulture) + " in";
                int denominator = 64; long numerator = (long)Math.Round(step * 64);
                while (numerator % 2 == 0 && denominator > 1) { numerator /= 2; denominator /= 2; }
                return numerator + "/" + denominator + " in";
            }
            double shown = DisplayUnits.Convert(step, "mm", displayUnit);
            return shown.ToString("0.####", CultureInfo.InvariantCulture) + " " + displayUnit;
        }
        /// <summary>A major ruler tick every 5 metric steps (2 when the step starts with 5), every 4 inch steps (2 past 1/2 in).</summary>
        public static int MajorEvery(double step, string displayUnit)
        {
            if (displayUnit == "in") return step >= .5 - 1e-9 ? 2 : 4;
            double mantissa = step / Math.Pow(10, Math.Floor(Math.Log10(step) + 1e-9));
            return Math.Abs(mantissa - 5) < 1e-6 ? 2 : 5;
        }
    }
}
