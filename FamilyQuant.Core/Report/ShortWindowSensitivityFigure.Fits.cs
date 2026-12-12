using FamilyQuant.Homology;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FamilyQuant.Report;

public sealed record SensitivityGuideSeries(int Index, string Panel, string Series, string Group, string Metric, LogisticGuideResult Fit)
{
    public List<LogisticSample> DrawnPoints { get; } = new();
}

public static partial class ShortWindowSensitivityFigure
{
    public const string LogisticGuideMethod = "Four-parameter logistic f(x)=D+(A-D)/(1+exp(B*(x-C))); equal-weight least squares over defined measured identity cuts only. "
        + "OFF and exact-only conditions are excluded. Error series also try ln(rate percent) when all rates are positive; no pseudocounts. "
        + "Linear-axis candidates are compared by residual SSE after back-transformation to the same original percent-rate scale; R squared is on that scale too. "
        + "Log-axis series require the log-rate candidate; unavailable/nonconvergent fits or any measured discrepancy exceeding 1.5-fold produce no guide, with reason and fold statistics retained. Zero measurements are never dropped or given pseudocounts. "
        + "Within each scale, the best converged start minimizes that scale's own least-squares objective. "
        + "A/D are in the recorded fit scale; B is per identity fraction; C is an identity fraction. Multiple deterministic starts and damped Gauss-Newton steps are used. "
        + "Rate asymptotes are bounded to 0-100 percent; log asymptotes to ln(minimum observed rate)-20 through ln(100). Positive steepness and extended midpoint bounds use normalized cut coordinates. "
        + "Fewer than five distinct cuts, constant/nonidentifiable data, or nonconvergence produce no guide with a reason. "
        + "Fitted guides and fitted 1% crossings never select the frozen minimum; measured discrete outcomes remain authoritative. "
        + "The primary light solid logistic is cut across the derived highest-nonexact-identity zone, replaced by measured left-continuous steps. "
        + "The public what-if is a dashed measurement trace with open squares; all candidate fits remain in source. Fitted crossings are source-only. Panel F retains measured points only.";

    public static IReadOnlyList<SensitivityGuideSeries> FitStudies(ShortWindowCalibrationResult panel, ShortWindowProjectSensitivityResult project)
        => FitGroups(CollectData(panel, project).Groups);

    private static IReadOnlyList<SensitivityGuideSeries> FitGroups(IReadOnlyList<Point>[] groups)
    {
        var result = new List<SensitivityGuideSeries>();
        for (int index = 0; index < 3; index++)
            foreach (var group in groups[index].GroupBy(p => (p.Series, p.Group)))
            {
                string metric = index == 0 ? "accepted wrong-family error" : index == 1 || group.Key.Group == "recovery" ? "recovery" : "wrong-family rate";
                var measured = group.Where(p => p.Value.HasValue).Select(p => new LogisticMeasurement(p.X, p.Value!.Value));
                var fit = index == 2 && group.Key.Group == "wrong" ? LogisticGuideFit.FitForLogAxis(measured) : LogisticGuideFit.Fit(measured, index == 0);
                result.Add(new(result.Count, index.ToString(CultureInfo.InvariantCulture), group.Key.Series, group.Key.Group, metric, fit));
            }
        return result;
    }

    private static void DrawGuides(PublicationFigure figure, IReadOnlyList<SensitivityGuideSeries> guides, string panel,
        double left, double top, double width, double height, double xmin, double xmax, double ymin, double ymax, ShortWindowIdentityGrid grid, bool logScale)
    {
        double X(double x) => left + (x - xmin) / (xmax - xmin) * width;
        double Y(double y) => AxisY(y, top, height, ymin, ymax, logScale);
        foreach (var guide in guides.Where(g => g.Fit.Status == "converged"))
        {
            string colour = guide.Metric == "recovery" ? FamilyColours.PublicationInk : FamilyColours.PublicationLeakAccent;
            double stroke = guide.Series == "lowered_gate" ? .3 : .45;
            double start = grid.ThresholdIdentities.Count < 2 ? xmax : grid.ThresholdIdentities[0].Value;
            double end = grid.ThresholdIdentities.Count < 2 ? xmax : grid.ThresholdIdentities[^1].Value;
            for (int i = 1; i < guide.Fit.Samples.Count; i++)
            {
                var point = guide.Fit.Samples[i]; var before = guide.Fit.Samples[i - 1];
                foreach (var (low, high) in new[] { (xmin, Math.Min(xmax, start)), (Math.Max(xmin, end), xmax) })
                {
                    if (high <= low) continue;
                    double x1 = before.Cut, y1 = before.Value, x2 = point.Cut, y2 = point.Value;
                    if (!Clip(ref x1, ref y1, ref x2, ref y2, low, high, ymin, ymax)) continue;
                    guide.DrawnPoints.Add(new(x1, y1)); guide.DrawnPoints.Add(new(x2, y2));
                    using var source = figure.Source(new(panel, guide.Series + ":" + guide.Group + ":fitted", N(x2), y2,
                        "%", "logistic_guides", "Series[" + guide.Index + "].Fit.Samples[" + i + "].Value", N: guide.Fit.N,
                        Values: new Dictionary<string, double?> { ["cut"] = x2, ["r_squared"] = guide.Fit.RSquared }));
                    figure.Line(X(x1), Y(y1), X(x2), Y(y2), colour, stroke, .4);
                    CurveTag(figure, "logistic", x1, x2); figure.TagLastAttribute("data-line-style", "solid");
                }
            }
            foreach (double cut in new[] { start, end }.Distinct().Where(x => x >= xmin && x <= xmax && grid.ThresholdIdentities.Count > 1))
            {
                double value = LogisticGuideFit.Evaluate(guide.Fit, cut); if (value < ymin || value > ymax) continue;
                guide.DrawnPoints.Add(new(cut, value));
                using var source = figure.Source(new(panel, guide.Series + ":" + guide.Group + ":guide break", N(cut), value,
                    "%", "logistic_guides", "Series[" + guide.Index + "].Fit", Values: new Dictionary<string, double?> { ["cut"] = cut }));
                figure.Line(X(cut) - 1, Y(value) + 1, X(cut) + 1, Y(value) - 1, colour, stroke, .55);
                CurveTag(figure, "logistic-break", cut, cut);
            }
        }
    }

    public static IReadOnlyList<WithholdingLadder.ExportTable> FitTables(IReadOnlyList<SensitivityGuideSeries> guides)
    {
        string V(double? value) => value?.ToString("R", CultureInfo.InvariantCulture) ?? "NA";
        string[] Key(SensitivityGuideSeries g) => new[] { g.Panel == "2" ? g.Group == "wrong" ? "C" : "D" : ((char)('A' + int.Parse(g.Panel, CultureInfo.InvariantCulture))).ToString(), g.Series, g.Group, g.Metric };
        var fits = guides.Select(g => (IReadOnlyList<string>)Key(g).Concat(new[] { g.Fit.Status, g.Fit.Reason, g.Fit.Scale, g.Fit.Axis, V(g.Fit.MaximumFoldError), V(g.Fit.AllowedFoldError), g.Fit.N.ToString(CultureInfo.InvariantCulture),
            V(g.Fit.A), V(g.Fit.D), V(g.Fit.B), V(g.Fit.C), V(g.Fit.RSquared), V(g.Fit.ResidualSumSquares), V(g.Fit.RateCandidateSumSquares), V(g.Fit.LogCandidateSumSquares),
            g.Fit.Iterations.ToString(CultureInfo.InvariantCulture), V(g.Fit.FittedOnePercentCut), "fitted value", g.Fit.CrossingReason }).ToArray()).ToArray();
        var residuals = guides.SelectMany(g => g.Fit.Residuals.Select(p => (IReadOnlyList<string>)Key(g).Concat(new[] { V(p.Cut), V(p.Measured), V(p.Fitted), V(p.Residual) }).ToArray())).ToArray();
        var samples = guides.SelectMany(g => (g.DrawnPoints.Count > 0 ? g.DrawnPoints : g.Fit.Samples)
            .Select(p => (IReadOnlyList<string>)Key(g).Concat(new[] { V(p.Cut), V(p.Value) }).ToArray())).ToArray();
        var crossings = guides.Where(g => g.Panel == "0").Select(g => (IReadOnlyList<string>)Key(g).Concat(new[]
            { V(g.Fit.FittedOnePercentCut), "fitted value", g.Fit.Status, g.Fit.CrossingReason.Length == 0 ? g.Fit.Reason : g.Fit.CrossingReason }).ToArray()).ToArray();
        return new[]
        {
            new WithholdingLadder.ExportTable("fit_parameters.csv", "Logistic fitted guides", new[] { "panel", "series", "group", "metric", "status", "reason", "scale", "axis", "maximum_fold_error", "allowed_fold_error", "n", "a", "d", "b", "c", "r_squared", "original_rate_sse", "rate_candidate_sse", "log_candidate_sse", "iterations", "one_percent_cut", "crossing_kind", "crossing_reason" }, fits),
            new WithholdingLadder.ExportTable("fit_residuals.csv", "Measured-rate residuals", new[] { "panel", "series", "group", "metric", "cut", "measured_percent", "fitted_percent", "residual_percent" }, residuals),
            new WithholdingLadder.ExportTable("fit_curve_points.csv", "Fitted guide samples", new[] { "panel", "series", "group", "metric", "cut", "fitted_percent" }, samples),
            new WithholdingLadder.ExportTable("public_fitted_crossings.csv", "Fitted public 1% crossings", new[] { "panel", "series", "group", "metric", "cut", "kind", "status", "reason" }, crossings),
        };
    }
}
