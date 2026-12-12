using System;
using System.Collections.Generic;
using System.Linq;

namespace FamilyQuant.Report;

public sealed record AchievableWindowIdentity(int Identical, int Length, double Value, string Fraction);
public sealed record ShortWindowIdentityGrid(int MinimumLength, int MaximumLength,
    IReadOnlyList<AchievableWindowIdentity> Identities, IReadOnlyList<AchievableWindowIdentity> ThresholdIdentities);

public static partial class ShortWindowSensitivityFigure
{
    public static ShortWindowIdentityGrid DeriveIdentityGrid(int minimumLength, int maximumLength)
    {
        if (minimumLength < 1 || maximumLength < 1) throw new ArgumentOutOfRangeException(nameof(minimumLength));
        var lengths = Enumerable.Range(minimumLength, Math.Max(0, maximumLength - minimumLength + 1));
        AchievableWindowIdentity Identity(int k, int n) => new(k, n, k / (double)n, k + "/" + n);
        return new(minimumLength, maximumLength,
            lengths.SelectMany(n => Enumerable.Range(0, n + 1).Select(k => Identity(k, n))).GroupBy(p => p.Value)
                .Select(g => g.First()).OrderBy(p => p.Value).ToArray(),
            lengths.Select(n => Identity(n - 1, n)).OrderBy(p => p.Value).ToArray());
    }

    private static void CurveTag(PublicationFigure figure, string kind, double from, double to)
    {
        figure.TagLastAttribute("data-curve-kind", kind);
        figure.TagLastAttribute("data-cut-from", N(from)); figure.TagLastAttribute("data-cut-to", N(to));
    }

    private static void DrawIdentityGuides(PublicationFigure figure, ShortWindowIdentityGrid grid, string panel,
        double left, double top, double width, double height, double xmin, double xmax, double font, bool labels, bool fanLabels = true, double? labelWidth = null)
    {
        double X(double x) => left + (x - xmin) / (xmax - xmin) * width;
        string field = panel is "A" or "B" or "E" ? "Public" : "Project";
        for (int i = 0; i < grid.Identities.Count; i++)
        {
            var identity = grid.Identities[i]; if (identity.Value < xmin || identity.Value > xmax) continue;
            using var source = figure.Source(new(panel, "achievable identities", identity.Fraction, identity.Value,
                "identity fraction", "identity_grid", field + ".Identities[" + i + "].Value"));
            figure.Line(X(identity.Value), top, X(identity.Value), top + height, FamilyColours.PublicationGrid, .25);
            figure.TagLastAttribute("data-identity-guide", N(identity.Value));
        }
        if (!labels) return;
        var fractions = grid.ThresholdIdentities.Select((p, i) => (Point: p, Index: i)).Where(p => p.Point.Value >= xmin && p.Point.Value <= xmax).ToArray();
        for (int i = 0; i < fractions.Length; i++)
        {
            var (point, index) = fractions[i];
            double labelX = fanLabels ? left + (labelWidth ?? width) - 7 - (fractions.Length - 1 - i) * (font * 3) : X(point.Value);
            using var source = figure.Source(new(panel, "near-threshold identities", point.Fraction, point.Value,
                "identity fraction", "identity_grid", field + ".ThresholdIdentities[" + index + "].Value"));
            if (fanLabels) figure.Line(labelX, top - 3, X(point.Value), top, FamilyColours.PublicationGrid, .25);
            bool atLeft = !fanLabels && point.Value == xmin;
            figure.Text(labelX + (atLeft ? 2 : 0), top - 5, point.Fraction, font, atLeft ? "start" : "middle");
            figure.TagLastAttribute("data-identity-fraction", point.Fraction);
        }
    }

    private static void DrawWhatIfSegments(PublicationFigure figure, IReadOnlyList<Point> points, ShortWindowIdentityGrid grid, string panel,
        double left, double top, double width, double height, double xmin, double xmax, double ymin, double ymax, bool log)
    {
        if (grid.ThresholdIdentities.Count < 2) return;
        double X(double x) => left + (x - xmin) / (xmax - xmin) * width;
        double Y(double y) => AxisY(y, top, height, ymin, ymax, log);
        foreach (var group in points.Where(p => p.Series == "lowered_gate" && p.Value.HasValue).GroupBy(p => p.Group))
        {
            var measured = group.OrderBy(p => p.X).ToArray();
            for (int i = 1; i < measured.Length; i++)
                foreach (var (lo, hi) in new[] { (xmin, Math.Min(xmax, grid.ThresholdIdentities[0].Value)), (Math.Max(xmin, grid.ThresholdIdentities[^1].Value), xmax) })
                {
                    if (hi <= lo) continue;
                    var before = measured[i - 1]; var point = measured[i];
                    double x1 = before.X, x2 = point.X, y1 = before.Value!.Value, y2 = point.Value!.Value;
                    if (!Clip(ref x1, ref y1, ref x2, ref y2, lo, hi, ymin, ymax)) continue;
                    double distance = Math.Sqrt(Math.Pow(X(x2) - X(x1), 2) + Math.Pow(Y(y2) - Y(y1), 2));
                    int count = Math.Max(1, (int)Math.Ceiling(distance / 3));
                    for (int segment = 0; segment < count; segment++)
                    {
                        double from = segment / (double)count, to = (segment + .65) / count;
                        double a = x1 + (x2 - x1) * from, b = x1 + (x2 - x1) * to, value = y1 + (y2 - y1) * to;
                        using var source = figure.Source(new(panel, point.Series + ":" + point.Group + ":measured line", N(b), value, "%", point.Study,
                            before.Field + ";" + point.Field, N: point.N, Values: new Dictionary<string, double?> { ["cut"] = b }));
                        figure.Line(X(a), Y(y1 + (y2 - y1) * from), X(b), Y(value), point.Colour, .4);
                        CurveTag(figure, "what-if", a, b);
                        figure.TagLastAttribute("data-value-to", N(value));
                    }
                }
        }
    }

    private static void DrawMeasuredSteps(PublicationFigure figure, IReadOnlyList<Point> points, ShortWindowIdentityGrid grid, string panel,
        double left, double top, double width, double height, double xmin, double xmax, double ymin, double ymax, bool logScale, bool cleanInset)
    {
        if (grid.ThresholdIdentities.Count < 2) return;
        double start = grid.ThresholdIdentities[0].Value, end = grid.ThresholdIdentities[^1].Value;
        double X(double x) => left + (x - xmin) / (xmax - xmin) * width;
        double Y(double y) => AxisY(y, top, height, ymin, ymax, logScale);
        var boundaries = grid.Identities.Select(p => p.Value).Where(x => x >= start && x <= end).ToArray();
        foreach (var group in points.Where(p => p.Value.HasValue).GroupBy(p => (p.Series, p.Group)))
        {
            var measured = group.OrderBy(p => p.X).ToArray();
            for (int i = 0; i < boundaries.Length; i++)
            {
                double boundary = boundaries[i], next = i + 1 < boundaries.Length ? boundaries[i + 1] : 1;
                // Equality passes the rule. A measurement strictly above the identity supplies the right-hand plateau.
                var after = measured.FirstOrDefault(p => p.X > boundary && p.X <= next);
                var at = measured.LastOrDefault(p => p.X <= boundary && p.X >= (i > 0 ? boundaries[i - 1] : boundary));
                if (after == null) continue; // No interpolation across an unsampled interval.
                if (at != null && at.Value != after.Value && (!cleanInset || boundary > xmin))
                    Draw(boundary, at.Value!.Value, boundary, after.Value!.Value, after, logScale && (at.Value == 0 || after.Value == 0));
                if (i + 1 < boundaries.Length) Draw(boundary, after.Value!.Value, next, after.Value.Value, after, logScale && after.Value == 0);
            }

            void Draw(double x1, double y1, double x2, double y2, Point measuredPoint, bool zeroRail = false)
            {
                if (!Clip(ref x1, ref y1, ref x2, ref y2, Math.Max(xmin, start), Math.Min(xmax, end), zeroRail ? 0 : ymin, ymax)) return;
                using var source = figure.Source(new(panel, group.Key.Series + ":" + group.Key.Group + ":measured step", N(measuredPoint.X), measuredPoint.Value,
                    "%", measuredPoint.Study, measuredPoint.Field, N: measuredPoint.N,
                    Values: new Dictionary<string, double?> { ["step_from"] = x1, ["step_to"] = x2, ["from_percent"] = y1, ["to_percent"] = y2 }));
                double distance = Math.Sqrt(Math.Pow(X(x2) - X(x1), 2) + Math.Pow(Y(y2) - Y(y1), 2));
                int segments = group.Key.Series == "lowered_gate" ? Math.Max(1, (int)Math.Ceiling(distance / 3)) : 1;
                for (int segment = 0; segment < segments; segment++)
                {
                    double from = segment / (double)segments, to = (segment + (group.Key.Series == "lowered_gate" ? .65 : 1)) / segments;
                    double a = x1 + (x2 - x1) * from, b = x1 + (x2 - x1) * to;
                    figure.Line(X(a), Y(y1 + (y2 - y1) * from), X(b), Y(y1 + (y2 - y1) * to), measuredPoint.Colour, group.Key.Series == "lowered_gate" ? .4 : .7);
                    CurveTag(figure, "step", a, b);
                    if (zeroRail) figure.TagLastAttribute("data-zero-rail", "true");
                }
            }
        }
    }
}
