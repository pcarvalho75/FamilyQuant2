using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FamilyQuant.Report;

public sealed record LogisticMeasurement(double Cut, double Value);
public sealed record LogisticResidual(double Cut, double Measured, double Fitted, double Residual);
public sealed record LogisticSample(double Cut, double Value);

public sealed class LogisticGuideResult
{
    public string Status { get; set; } = "not fitted";
    public string Reason { get; set; } = "";
    public string Scale { get; set; } = "rate";
    public string Axis { get; set; } = "linear";
    public double? MaximumFoldError { get; set; }
    public double? AllowedFoldError { get; set; }
    public int N { get; set; }
    public double? A { get; set; }
    public double? D { get; set; }
    public double? B { get; set; }
    public double? C { get; set; }
    public double? RSquared { get; set; }
    public double? ResidualSumSquares { get; set; }
    public double? RateCandidateSumSquares { get; set; }
    public double? LogCandidateSumSquares { get; set; }
    public int Iterations { get; set; }
    public double? FittedOnePercentCut { get; set; }
    public string CrossingReason { get; set; } = "";
    public List<LogisticResidual> Residuals { get; set; } = new();
    public List<LogisticSample> Samples { get; set; } = new();
}

/// <summary>Descriptive four-parameter logistic guides; never a threshold-selection rule.
/// f(x)=D+(A-D)/(1+exp(B*(x-C))). Log-rate candidates fit ln(rate percent) and
/// are back-transformed before comparing residual sums of squares on the same measured-rate scale.</summary>
public static class LogisticGuideFit
{
    public const double LogAxisMaximumFoldError = 1.5;
    public static LogisticGuideResult FitForLogAxis(IEnumerable<LogisticMeasurement> source) => FitCore(source, true, true);
    private sealed record Candidate(double[] P, bool Log, int Iterations, double Score);

    public static LogisticGuideResult Fit(IEnumerable<LogisticMeasurement> source, bool considerLogRate)
        => FitCore(source, considerLogRate, false);

    private static LogisticGuideResult FitCore(IEnumerable<LogisticMeasurement> source, bool considerLogRate, bool logAxis)
    {
        var points = source.OrderBy(p => p.Cut).ToArray();
        var result = new LogisticGuideResult { N = points.Length, Axis = logAxis ? "log10" : "linear", Scale = logAxis ? "log_rate" : "rate",
            AllowedFoldError = logAxis ? LogAxisMaximumFoldError : null };
        if (points.Length < 5 || points.Select(p => p.Cut).Distinct().Count() < 5)
        { result.Reason = "Fewer than 5 distinct measured cuts."; return result; }
        if (points.Any(p => !double.IsFinite(p.Cut) || !double.IsFinite(p.Value) || p.Value < 0 || p.Value > 100))
        { result.Reason = "Rates must be finite percentages between 0 and 100."; return result; }
        double min = points.Min(p => p.Value), max = points.Max(p => p.Value);
        if (logAxis && min <= 0)
        { result.Reason = "Log-axis guide unavailable for zero rates; no pseudocount added and no measurements dropped."; return result; }
        if (logAxis ? Math.Log(max) - Math.Log(min) <= 1e-12 : max - min <= 1e-12 * Math.Max(1, max))
        { result.Reason = "Constant series: four parameters are not identifiable."; return result; }
        double xmin = points[0].Cut, xmax = points[^1].Cut;
        var rate = Solve(points, false);
        var log = considerLogRate && min > 0 ? Solve(points, true) : null;
        result.RateCandidateSumSquares = rate?.Score; result.LogCandidateSumSquares = log?.Score;
        Candidate? best = logAxis ? log : rate == null ? log : log != null && log.Score < rate.Score - 1e-10 * Math.Max(1, rate.Score) ? log : rate;
        if (best == null)
        { result.Reason = logAxis ? "Log-axis guide unavailable: no log-rate least-squares start converged."
            : "No least-squares start converged." + (considerLogRate && min <= 0 ? " Log-rate fit unavailable for zero rates; no pseudocount added." : ""); return result; }
        result.Status = "converged"; result.Scale = best.Log ? "log_rate" : "rate";
        result.Reason = logAxis ? "Log-rate candidate required for log-axis drawing." : best.Log ? rate == null ? "Rate candidate did not converge; log-rate candidate converged." : "Log-rate logistic has lower original-rate residual SSE."
            : "Rate logistic retained by original-rate residual SSE." + (considerLogRate && min <= 0 ? " Log-rate fit unavailable for zero rates; no pseudocount added." : "");
        result.A = best.P[0]; result.D = best.P[1]; result.B = best.P[2]; result.C = best.P[3]; result.Iterations = best.Iterations;
        foreach (var point in points)
        {
            double fitted = Evaluate(best.P, point.Cut, best.Log);
            result.Residuals.Add(new(point.Cut, point.Value, fitted, point.Value - fitted));
        }
        result.ResidualSumSquares = result.Residuals.Sum(p => p.Residual * p.Residual);
        double mean = points.Average(p => p.Value), total = points.Sum(p => (p.Value - mean) * (p.Value - mean));
        result.RSquared = 1 - result.ResidualSumSquares / total;
        if (logAxis)
        {
            var worst = result.Residuals.Select(p => (Point: p, Fold: Math.Max(p.Fitted / p.Measured, p.Measured / p.Fitted))).MaxBy(p => p.Fold);
            result.MaximumFoldError = double.IsFinite(worst.Fold) ? worst.Fold : null;
            if (!double.IsFinite(worst.Fold) || worst.Fold > LogAxisMaximumFoldError)
            {
                result.Status = "rejected";
                result.Reason = "Log-axis guide rejected: maximum measured discrepancy " + worst.Fold.ToString("R", CultureInfo.InvariantCulture)
                    + "-fold at cut " + worst.Point.Cut.ToString("R", CultureInfo.InvariantCulture) + " exceeds " + LogAxisMaximumFoldError.ToString("R", CultureInfo.InvariantCulture) + "-fold limit.";
                return result;
            }
        }
        var cuts = new SortedSet<double>(Enumerable.Range(0, 201).Select(i => xmin + (xmax - xmin) * i / 200));
        // Resolve the fitted transition densely, including sharp discrete-data steps.
        for (int i = -80; i <= 80; i++)
        {
            double cut = best.P[3] + i * .1 / best.P[2];
            if (cut >= xmin && cut <= xmax) cuts.Add(cut);
        }
        result.Samples = cuts.Select(cut => new LogisticSample(cut, Evaluate(best.P, cut, best.Log))).ToList();
        double target = best.Log ? 0 : 1, ratio = (target - best.P[1]) / (best.P[0] - best.P[1]);
        double crossing = ratio is > 0 and < 1 ? best.P[3] + Math.Log(1 / ratio - 1) / best.P[2] : double.NaN;
        if (double.IsFinite(crossing) && crossing >= xmin && crossing <= xmax)
        { result.FittedOnePercentCut = crossing; result.CrossingReason = "Fitted value, not a measured selection cut."; }
        else result.CrossingReason = "No fitted 1% crossing inside the measured cut range.";
        return result;
    }

    public static double Evaluate(LogisticGuideResult fit, double cut) => fit.Status == "converged"
        ? Evaluate(new[] { fit.A!.Value, fit.D!.Value, fit.B!.Value, fit.C!.Value }, cut, fit.Scale == "log_rate") : double.NaN;

    private static double Evaluate(double[] p, double x, bool log)
    {
        double value = p[1] + (p[0] - p[1]) * Sigmoid(-p[2] * (x - p[3]));
        return log ? Math.Exp(value) : value;
    }
    private static double Sigmoid(double x) => x >= 0 ? 1 / (1 + Math.Exp(-Math.Min(x, 700)))
        : Math.Exp(Math.Max(x, -700)) / (1 + Math.Exp(Math.Max(x, -700)));

    private static Candidate? Solve(LogisticMeasurement[] points, bool log)
    {
        double xmid = (points[0].Cut + points[^1].Cut) / 2, xspan = points[^1].Cut - points[0].Cut;
        var x = points.Select(p => (p.Cut - xmid) / xspan).ToArray();
        var y = points.Select(p => log ? Math.Log(p.Value) : p.Value).ToArray();
        double scale = Math.Max(1e-12, y.Max() - y.Min()), lo = log ? y.Min() - 20 : 0, hi = log ? Math.Log(100) : 100;
        Candidate? best = null; double bestObjective = double.PositiveInfinity;
        foreach (double centre in new[] { -.4, -.2, 0, .2, .4 })
            foreach (double slope in new[] { 4d, 16, 64, 256 })
            {
                double[] p = { y.Take(3).Average(), y.TakeLast(3).Average(), Math.Log(slope), centre };
                double lambda = .001, sse = Score(p), last = sse; bool converged = false; int iterations = 0;
                for (; iterations < 400; iterations++)
                {
                    var normal = new double[4, 4]; var gradient = new double[4]; var j = new double[4];
                    double b = Math.Exp(p[2]);
                    for (int n = 0; n < x.Length; n++)
                    {
                        double s = Sigmoid(-b * (x[n] - p[3])), model = p[1] + (p[0] - p[1]) * s, q = (p[0] - p[1]) * s * (1 - s);
                        j[0] = s / scale; j[1] = (1 - s) / scale; j[2] = -q * b * (x[n] - p[3]) / scale; j[3] = q * b / scale;
                        double residual = (y[n] - model) / scale;
                        for (int a = 0; a < 4; a++) { gradient[a] += j[a] * residual; for (int c = 0; c < 4; c++) normal[a, c] += j[a] * j[c]; }
                    }
                    if (gradient.Max(v => Math.Abs(v)) < 1e-10 || sse < 1e-22) { converged = true; break; }
                    for (int n = 0; n < 4; n++) normal[n, n] += lambda * (normal[n, n] + 1e-8);
                    var step = LinearSolve(normal, gradient); if (step == null) break;
                    double[] trial = p.Select((v, n) => v + step[n]).ToArray();
                    trial[0] = Math.Clamp(trial[0], lo, hi); trial[1] = Math.Clamp(trial[1], lo, hi);
                    trial[2] = Math.Clamp(trial[2], Math.Log(.01), Math.Log(100000)); trial[3] = Math.Clamp(trial[3], -1.5, 1.5);
                    double next = Score(trial);
                    if (next < sse)
                    {
                        last = sse; p = trial; sse = next; lambda = Math.Max(1e-12, lambda * .3);
                        if (last - sse < 1e-12 * Math.Max(1, last) && step.Max(v => Math.Abs(v)) < 1e-6) { converged = true; break; }
                    }
                    else { lambda *= 10; if (lambda > 1e18) break; }
                }
                if (!converged) continue;
                double[] parameters = { p[0], p[1], Math.Exp(p[2]) / xspan, xmid + p[3] * xspan };
                double original = points.Sum(point => Math.Pow(point.Value - Evaluate(parameters, point.Cut, log), 2));
                // Select starts by the least-squares objective on the scale being fitted.
                // Only the final rate-versus-log comparison uses back-transformed rate SSE.
                if (double.IsFinite(original) && sse < bestObjective)
                { bestObjective = sse; best = new(parameters, log, iterations + 1, original); }

                double Score(double[] parameters)
                {
                    double total = 0, b = Math.Exp(parameters[2]);
                    for (int i = 0; i < x.Length; i++)
                    {
                        double fitted = parameters[1] + (parameters[0] - parameters[1]) * Sigmoid(-b * (x[i] - parameters[3]));
                        double residual = (y[i] - fitted) / scale; total += residual * residual;
                    }
                    return total;
                }
            }
        return best;
    }

    private static double[]? LinearSolve(double[,] a, double[] rhs)
    {
        var b = (double[])rhs.Clone(); a = (double[,])a.Clone();
        for (int column = 0; column < 4; column++)
        {
            int pivot = column;
            for (int row = column + 1; row < 4; row++) if (Math.Abs(a[row, column]) > Math.Abs(a[pivot, column])) pivot = row;
            if (!double.IsFinite(a[pivot, column]) || Math.Abs(a[pivot, column]) < 1e-24) return null;
            if (pivot != column)
            {
                for (int j = column; j < 4; j++) (a[column, j], a[pivot, j]) = (a[pivot, j], a[column, j]);
                (b[column], b[pivot]) = (b[pivot], b[column]);
            }
            double divisor = a[column, column];
            for (int j = column; j < 4; j++) a[column, j] /= divisor; b[column] /= divisor;
            for (int row = 0; row < 4; row++)
            {
                if (row == column) continue; double factor = a[row, column];
                for (int j = column; j < 4; j++) a[row, j] -= factor * a[column, j]; b[row] -= factor * b[column];
            }
        }
        return b.All(double.IsFinite) ? b : null;
    }
}
