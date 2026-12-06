using System.Globalization;

namespace ParametricVR.Core
{
    public static class UnitsUtil
    {
        public const double InchToMm = 25.4;

        /// <summary>Convert a parameter value in its native unit to meters (Unity world units).</summary>
        public static float ToMeters(double value, string unit)
        {
            switch (unit)
            {
                case "mm": return (float)(value / 1000.0);
                case "cm": return (float)(value / 100.0);
                case "m": return (float)value;
                case "in": return (float)(value * InchToMm / 1000.0);
                default: return (float)value; // unitless / counts / degrees pass through
            }
        }

        public static string Format(double value, string unit)
        {
            if(DisplayUnits.IsLength(unit)){string display=DisplayUnits.For(unit);value=DisplayUnits.Convert(value,unit,display);unit=display;}
            switch (unit)
            {
                case "in": return FormatInches(value);
                case "mm": return value.ToString("0.##", CultureInfo.InvariantCulture) + " mm";
                case "deg": return value.ToString("0.#", CultureInfo.InvariantCulture) + "\u00B0";
                case "count": return value.ToString("0.###",CultureInfo.InvariantCulture);
                default: return value.ToString("0.###", CultureInfo.InvariantCulture) + (string.IsNullOrEmpty(unit) ? "" : " " + unit);
            }
        }

        static string FormatInches(double inches)
        {
            if (inches < 0) return "-" + FormatInches(-inches);
            // Show nearest 1/32 fraction when close, else decimal.
            double whole = System.Math.Floor(inches);
            double frac = inches - whole;
            int n = (int)System.Math.Round(frac * 32);
            if (System.Math.Abs(frac * 32 - n) < 0.02)
            {
                if (n == 32) { whole += 1; n = 0; }
                int d = 32;
                while (n > 0 && n % 2 == 0) { n /= 2; d /= 2; }
                if (n == 0) return whole.ToString("0", CultureInfo.InvariantCulture) + "\"";
                string fracStr = n + "/" + d;
                return whole > 0
                    ? whole.ToString("0", CultureInfo.InvariantCulture) + " " + fracStr + "\""
                    : fracStr + "\"";
            }
            return inches.ToString("0.###", CultureInfo.InvariantCulture) + "\"";
        }
    }
}
