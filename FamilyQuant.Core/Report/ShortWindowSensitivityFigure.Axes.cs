using System;
using System.Collections.Generic;
using System.Linq;

namespace FamilyQuant.Report;

public static partial class ShortWindowSensitivityFigure
{
    private static (double Min, double Max, double Step) SensitivityAxis(IEnumerable<double?> source, bool fitRange, bool log, int divisions = 4)
    {
        var data = source.Where(v => v.HasValue && double.IsFinite(v.Value)).Select(v => v!.Value).ToArray();
        if (log)
        {
            var positive = data.Where(v => v > 0).ToArray();
            if (positive.Length == 0) return (.001, 1, 1); // Only the separate zero rail carries observations.
            double lo = Math.Floor(Math.Log10(positive.Min())), hi = Math.Ceiling(Math.Log10(positive.Max()));
            if (lo == hi) { lo--; hi++; }
            return (Math.Pow(10, lo), Math.Pow(10, hi), 1);
        }
        double minimum = fitRange ? data.DefaultIfEmpty(0).Min() : 0, maximum = data.DefaultIfEmpty(0).Max();
        if (fitRange && maximum == minimum) { minimum = Math.Max(0, minimum - 1); maximum = Math.Min(100, maximum + 1); }
        double step = Nice(Math.Max(maximum - minimum, 1) / divisions);
        return (Math.Max(0, Math.Floor(minimum / step) * step), Math.Min(100, Math.Ceiling(Math.Max(maximum, 1) / step) * step), step);
    }

    private static IEnumerable<double> AxisTicks(double min, double max, double step, bool log)
    {
        if (log)
        {
            for (int exponent = (int)Math.Round(Math.Log10(min)); exponent <= (int)Math.Round(Math.Log10(max)); exponent++) yield return Math.Pow(10, exponent);
        }
        else for (double value = min; value <= max + step * .01; value += step) yield return value;
    }

    private static double AxisY(double value, double top, double height, double min, double max, bool log)
        => log ? value == 0 ? top + height + 3 : top + height - (Math.Log10(value) - Math.Log10(min)) / (Math.Log10(max) - Math.Log10(min)) * height
            : top + height - (value - min) / (max - min) * height;
}
