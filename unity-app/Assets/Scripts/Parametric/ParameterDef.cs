using System;
using System.Collections.Generic;

namespace ParametricVR.Parametric
{
    /// <summary>
    /// One named dimension of a parametric model, e.g. "stem_diameter" = 8 mm.
    /// This is the unit that AI generation, panel sliders, dimension handles and
    /// (in Phase 2) caliper readings all bind to.
    /// </summary>
    [Serializable]
    public class ParameterDef
    {
        public string name;
        public string label;
        public double value;
        public string unit = "mm";   // mm | cm | m | in | deg | count
        public double min;
        public double max;
        public double step;          // increment for +/- buttons; 0 = auto

        public ParameterDef() { }

        public ParameterDef(string name, string label, double value, string unit, double min, double max, double step = 0)
        {
            this.name = name;
            this.label = label;
            this.value = value;
            this.unit = unit;
            this.min = min;
            this.max = max;
            this.step = step;
        }

        public double Clamp(double v) => Math.Max(min, Math.Min(max, v));

        public double EffectiveStep
        {
            get
            {
                if (step > 0) return step;
                if (unit == "count") return 1;
                if (unit == "in") return 0.0625; // 1/16"
                if (unit == "deg") return 5;
                return Math.Max(0.1, Math.Round((max - min) / 100.0, 2));
            }
        }
    }

    [Serializable]
    public class ParameterSet
    {
        public List<ParameterDef> parameters = new List<ParameterDef>();

        public ParameterDef Get(string name) =>
            parameters.Find(p => p.name == name);

        public double Value(string name)
        {
            var p = Get(name);
            return p?.value ?? 0;
        }

        /// <summary>Value converted to meters (Unity world units).</summary>
        public float Meters(string name)
        {
            var p = Get(name);
            return p == null ? 0f : Core.UnitsUtil.ToMeters(p.value, p.unit);
        }

        public Dictionary<string, double> ToDictionary()
        {
            var d = new Dictionary<string, double>();
            foreach (var p in parameters) d[p.name] = p.value;
            return d;
        }
    }
}
