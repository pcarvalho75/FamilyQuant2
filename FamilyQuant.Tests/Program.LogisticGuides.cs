using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Linq;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> LogisticGuideCommands() =>
    [new("--test-logistic-guides", 100, TestCommandPhase.Normalized, args => args is ["--test-logistic-guides"], (_, _) =>
    {
        LogisticGuideTests(); Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped ====="); return failed == 0 ? 0 : 1;
    })];

    private static void LogisticGuideTests()
    {
        var grid = ShortWindowSensitivityFigure.DeriveIdentityGrid(5, 7);
        var expectedIdentities = Enumerable.Range(5, 3).SelectMany(n => Enumerable.Range(0, n + 1).Select(k => k / (double)n)).Distinct().Order().ToArray();
        Check("SB3d achievable guides derive from synthetic minimum and limit", grid.Identities.Select(p => p.Value).SequenceEqual(expectedIdentities)
            && grid.ThresholdIdentities.Select(p => p.Value).SequenceEqual(Enumerable.Range(5, 3).Select(n => (n - 1d) / n)));
        double Curve(double x, double a, double d, double b, double c) => d + (a - d) / (1 + Math.Exp(b * (x - c)));
        var known = Enumerable.Range(0, 41).Select(i => .5 + .5 * i / 40).Select(x => new LogisticMeasurement(x, Curve(x, 80, 5, 18, .83))).ToArray();
        var fit = LogisticGuideFit.Fit(known, false);
        Check("SB3d logistic least squares recovers known four parameters", fit.Status == "converged"
            && Math.Abs(fit.A.GetValueOrDefault() - 80) < .001 && Math.Abs(fit.D.GetValueOrDefault() - 5) < .001
            && Math.Abs(fit.B.GetValueOrDefault() - 18) < .001 && Math.Abs(fit.C.GetValueOrDefault() - .83) < .00001
            && fit.RSquared > .999999 && fit.N == known.Length);
        var sparse = LogisticGuideFit.Fit(known.Take(4), true);
        Check("SB3d fewer than five cuts draw no fitted guide with reason", sparse.Status != "converged" && sparse.Samples.Count == 0
            && sparse.Reason.Contains("5", StringComparison.Ordinal));
        var flat = LogisticGuideFit.Fit(known.Select(p => p with { Value = 4 }), true);
        Check("SB3d constant data do not invent identifiable parameters", flat.Status != "converged" && flat.Samples.Count == 0
            && flat.Reason.Contains("identifiable", StringComparison.OrdinalIgnoreCase));
        var exponential = known.Select(p => p with { Value = Math.Exp(Curve(p.Cut, Math.Log(30), Math.Log(.3), 18, .79)) }).ToArray();
        var log = LogisticGuideFit.Fit(exponential, true);
        Check("SB3d log-rate choice uses original-rate SSE and records scale", log.Status == "converged" && log.Scale == "log_rate"
            && log.LogCandidateSumSquares < log.RateCandidateSumSquares && log.RSquared > .999999);
        double Fold(LogisticResidual p) => Math.Max(p.Fitted / p.Measured, p.Measured / p.Fitted);
        var plateau = known.Select(p => p with { Value = p.Cut < .85 ? .344 : p.Cut < .875 ? .112 : p.Cut < .89 ? .0072 : .0022 }).ToArray();
        var ratePlateau = LogisticGuideFit.Fit(plateau, false);
        var logPlateau = LogisticGuideFit.FitForLogAxis(plateau);
        Check("SB3f plateau missed by rate fit uses a log candidate or suppresses its guide", ratePlateau.Status == "converged"
            && ratePlateau.Residuals.Max(Fold) > 1.5 && logPlateau.Scale == "log_rate" && logPlateau.Axis == "log10"
            && (logPlateau.Status == "converged" ? logPlateau.Residuals.All(p => Fold(p) <= 1.5) : logPlateau.Samples.Count == 0 && logPlateau.Reason.Length > 0),
            "rate max fold=" + (ratePlateau.Residuals.Count > 0 ? ratePlateau.Residuals.Max(Fold) : 0).ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        var goodLogAxis = LogisticGuideFit.FitForLogAxis(exponential);
        Check("SB3f exact log-rate logistic remains a guide on a log axis", goodLogAxis.Status == "converged" && goodLogAxis.Scale == "log_rate"
            && goodLogAxis.Axis == "log10" && goodLogAxis.MaximumFoldError <= 1.00001 && goodLogAxis.AllowedFoldError == 1.5 && goodLogAxis.Samples.Count >= 201);
        var noisyLogAxis = LogisticGuideFit.FitForLogAxis(known.Select((p, i) => p with { Value = i % 2 == 0 ? 1 : .001 }));
        Check("SB3f log-axis guide rejects multiplicative misfit and retains its reason", noisyLogAxis.Status != "converged" && noisyLogAxis.Samples.Count == 0
            && noisyLogAxis.Reason.Contains("Log-axis", StringComparison.Ordinal) && (noisyLogAxis.MaximumFoldError > 1.5 || noisyLogAxis.Reason.Contains("converge", StringComparison.Ordinal)));
        var zeroLogAxis = LogisticGuideFit.FitForLogAxis(exponential.Select((p, i) => i == 0 ? p with { Value = 0 } : p));
        Check("SB3f log-axis zero rates do not fall back to a rate guide or pseudocount", zeroLogAxis.Status != "converged" && zeroLogAxis.Samples.Count == 0
            && zeroLogAxis.N == exponential.Length && zeroLogAxis.Reason.Contains("zero", StringComparison.OrdinalIgnoreCase));
        var crossingPoints = known.Select(p => p with { Value = Curve(p.Cut, 10, .1, 24, .8) }).ToArray();
        var crossing = LogisticGuideFit.Fit(crossingPoints, false);
        double expected = .8 + Math.Log(10) / 24;
        Check("SB3d one-percent crossing is explicitly fitted and analytically correct", crossing.FittedOnePercentCut.HasValue
            && Math.Abs(crossing.FittedOnePercentCut.Value - expected) < .00001 && crossing.CrossingReason.Contains("Fitted", StringComparison.Ordinal)
            && fit.FittedOnePercentCut == null && fit.CrossingReason.Contains("No fitted 1% crossing", StringComparison.Ordinal));
        var figure = new PublicationFigure(PublicationSize.SingleColumn, 60, "Logistic source replay"); figure.RegisterStudy("fit", fit);
        figure.Text(8, 12, "Measured-rate logistic guide", 7);
        for (int i = 1; i < fit.Samples.Count; i++)
        {
            var point = fit.Samples[i]; var before = fit.Samples[i - 1];
            using var source = figure.Source(new("A", "fit", point.Cut.ToString("R", System.Globalization.CultureInfo.InvariantCulture), point.Value,
                "%", "fit", "Samples[" + i + "].Value"));
            figure.Line(15 + (before.Cut - .5) * 400, 145 - before.Value, 15 + (point.Cut - .5) * 400, 145 - point.Value, FamilyColours.PublicationInk, .4);
        }
        string csv = figure.SourceDataCsv("fit.source_study.json");
        Check("SB3d every drawn guide sample is sourced and CSV replays exactly", fit.Samples.Count >= 201
            && PublicationFigureSourceData.Read(csv).Count(r => r["source_study"] == "fit") == fit.Samples.Count - 1
            && PublicationFigureSourceData.ReplotSvg(csv) == figure.BuildSvg()
            && fit.Residuals.Count == known.Length && fit.Residuals.All(p => Math.Abs(p.Residual - (p.Measured - p.Fitted)) < 1e-12));
    }
}
