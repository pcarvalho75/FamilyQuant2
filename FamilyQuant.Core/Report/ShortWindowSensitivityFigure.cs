using FamilyQuant.Homology;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace FamilyQuant.Report;

public static class ShortWindowSensitivityFigure
{
    private sealed record Point(double X, double? Value, string Series, string Group, string Colour, string Study, string Field, int? N);
    private static string N(double value) => value.ToString("R", CultureInfo.InvariantCulture);
    private static string Tick(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    public static PublicationFigure Build(ShortWindowCalibrationResult panel, ShortWindowProjectSensitivityResult project, PublicationSize size)
    {
        if (!panel.IdentitySensitivity || project.FormatVersion != 1 || project.Points.Count == 0
            || panel.InputSha256 != project.PublicStudyInputSha256)
            throw new InvalidDataException("Supply matching completed public and project sensitivity studies.");
        foreach (double cut in new[] { .5, .85, .89, .95, 1 })
            if (!panel.Curve.Any(p => p.Series == "stored_gate" && p.Population == "homology_needed" && p.Rule?.Form == HomologyShortWindowEvidenceForm.ShortWindowIdentity && p.Rule.Minimum == cut)
                || !project.Points.Any(p => p.Cut.Series == "stored_gate" && p.Cut.Control == "identity" && p.Cut.Minimum == cut))
                throw new InvalidDataException("The studies omit required sensitivity cuts.");
        bool narrow = size == PublicationSize.SingleColumn;
        double width = (narrow ? 85 : 175) * 72 / 25.4, font = narrow ? 6 : 7, margin = 4, gap = 24;
        double cell = (width - 2 * margin - gap) / 2, cellHeight = 210;
        var figure = new PublicationFigure(size, (2 * cellHeight + 70) * 25.4 / 72, "Rule B identity sensitivity");
        figure.RegisterStudy("public", panel); figure.RegisterStudy("project", project);
        var groups = Enumerable.Range(0, 4).Select(_ => new List<Point>()).ToArray();
        for (int i = 0; i < panel.Curve.Count; i++)
        {
            var p = panel.Curve[i];
            if (p.Rule?.Form != HomologyShortWindowEvidenceForm.ShortWindowIdentity) continue;
            string colour = p.Population == "all" ? FamilyColours.PublicationSharedResidual : FamilyColours.PublicationLeakAccent;
            groups[0].Add(new(p.Rule.Minimum, 100 * p.AcceptedWrongFraction, p.Series, p.Population, colour, "public", "Curve[" + i + "].AcceptedWrongFraction", p.Peptides));
            groups[1].Add(new(p.Rule.Minimum, 100 * p.RecoveryFraction, p.Series, p.Population,
                p.Population == "all" ? FamilyColours.PublicationSharedResidual : FamilyColours.PublicationInk, "public", "Curve[" + i + "].RecoveryFraction", p.Peptides));
        }
        for (int i = 0; i < project.Points.Count; i++)
        {
            var p = project.Points[i]; if (p.Cut.Control != "identity") continue;
            string field = "Points[" + i + "]";
            groups[2].Add(new(p.Cut.Minimum!.Value, p.GenusRecoveryPercent, p.Cut.Series, "recovery", FamilyColours.PublicationInk, "project", field + ".GenusRecoveryPercent", p.GenusRuns));
            groups[2].Add(new(p.Cut.Minimum.Value, p.GenusWrongPercent, p.Cut.Series, "wrong", FamilyColours.PublicationLeakAccent, "project", field + ".GenusWrongPercent", p.GenusRuns));
            int largest = p.Families.FindIndex(f => f.Key == p.LargestFamilyKey);
            groups[3].Add(new(p.Cut.Minimum.Value, p.LargestFamilyChangePoints, p.Cut.Series, "max change", FamilyColours.PublicationInk, "project",
                field + ".LargestFamilyChangePoints" + (largest < 0 ? "" : ";Families[" + largest + "].AvailableRuns"),
                largest < 0 ? null : p.Families[largest].AvailableRuns));
        }
        string[] titles = { "Accepted error (%)", "Recovery (%)", "Genus withheld (%)", "Max family change (pp)" };
        for (int index = 0; index < 4; index++)
        {
            double left = margin + index % 2 * (cell + gap), top = index / 2 * cellHeight, plotLeft = left + 24, plotWidth = cell - 29;
            figure.Text(left, top + 10, ((char)('A' + index)).ToString(), 9, bold: true);
            figure.Text(left + 14, top + 10, titles[index], font, bold: true);
            figure.Text(left + 14, top + 23, index < 2 ? "Public panel" : "Project study", font);
            var values = groups[index];
            double maximum = values.Select(p => p.Value ?? 0).DefaultIfEmpty().Max();
            if (index == 0) maximum = Math.Max(maximum, 1);
            double step = Nice(Math.Max(maximum, 1) / 4), ceiling = Math.Min(100, Math.Ceiling(Math.Max(maximum, 1) / step) * step);
            DrawPlot(figure, values, index.ToString(CultureInfo.InvariantCulture), plotLeft, top + 35, plotWidth, 70,
                .5, 1, 0, ceiling, step, font, index == 0);
            figure.Text(plotLeft + plotWidth / 2, top + 130, "Rule B identity cut", font, "middle");
            if (index < 2)
            {
                var off = panel.Curve.Select((p, i) => (p, i)).Single(v => v.p.Population == "homology_needed" && v.p.Series == "stored_gate" && v.p.Rule == null);
                double? value = index == 0 ? 100 * off.p.AcceptedWrongFraction : 100 * off.p.RecoveryFraction;
                if (value is double baseline)
                {
                    double y = top + 105 - baseline / ceiling * 70;
                    using (figure.Source(new(((char)('A' + index)).ToString(), "OFF baseline", "homology_needed", baseline, "%", "public",
                        "Curve[" + off.i + "]." + (index == 0 ? "AcceptedWrongFraction" : "RecoveryFraction"), N: off.p.Peptides)))
                        figure.Line(plotLeft, y, plotLeft + plotWidth, y, FamilyColours.PublicationMuted, .4);
                    figure.Text(plotLeft + plotWidth - 1, y - 2, "OFF", font, "end", FamilyColours.PublicationMuted);
                }
            }
            if (index == 0)
            {
                double insetTop = top + 153;
                figure.Text(plotLeft, insetTop - 8, "1% decision detail", font);
                DrawPlot(figure, values.Where(p => p.Group == "homology_needed" && p.Series == "stored_gate").ToList(), "A detail",
                    plotLeft, insetTop, plotWidth, 28, .875, .91, .8, 1.2, .2, font, true);
            }
            else if (index == 1)
            {
                figure.Text(plotLeft, top + 153, "Distinct I/L peptides", font);
                figure.Text(plotLeft, top + 164, "Genus means per peptide", font);
            }
            else if (index == 2)
            {
                figure.Text(plotLeft, top + 153, "Pooled within each run", font);
                figure.Text(plotLeft, top + 164, "Full family-unique base", font);
            }
            else
            {
                figure.Text(plotLeft, top + 153, "Versus stored composition", font);
                figure.Text(plotLeft, top + 164, "Assigned-share run means", font);
            }
        }
        double legend = 2 * cellHeight + 8;
        figure.Line(8, legend, 20, legend, FamilyColours.PublicationInk, 1);
        figure.Text(25, legend + 2, "Stored general gate", font);
        double other = width / 2 + 5;
        for (double x = other; x < other + 12; x += 4) figure.Line(x, legend, x + 2, legend, FamilyColours.PublicationInk, 1);
        figure.Text(other + 17, legend + 2, "Lowered general gate", font);
        figure.Circle(12, legend + 14, 2, FamilyColours.PublicationInk);
        figure.Text(21, legend + 16, "0.89 selected", font);
        figure.Circle(other + 4, legend + 14, 2, FamilyColours.PublicationPaper, FamilyColours.PublicationInk, .8);
        figure.Text(other + 13, legend + 16, "0.85 question", font);
        figure.Text(8, legend + 31, "A/B: slate = all; red/ink = homology needed", font);
        figure.Text(8, legend + 44, "C: ink = recovery; red = wrong. D: max family change.", font);
        figure.Caption = Caption(panel, project, size);
        return figure;
    }

    private static double Nice(double value)
    {
        double power = Math.Pow(10, Math.Floor(Math.Log10(value))), ratio = value / power;
        return power * (ratio <= 1 ? 1 : ratio <= 2 ? 2 : ratio <= 2.5 ? 2.5 : ratio <= 5 ? 5 : 10);
    }

    private static void DrawPlot(PublicationFigure figure, IReadOnlyList<Point> points, string panel, double left, double top, double width, double height,
        double xmin, double xmax, double ymin, double ymax, double ystep, double font, bool target)
    {
        double X(double value) => left + (value - xmin) / (xmax - xmin) * width;
        double Y(double value) => top + height - (value - ymin) / (ymax - ymin) * height;
        for (double value = ymin; value <= ymax + ystep * .01; value += ystep)
        {
            figure.Line(left, Y(value), left + width, Y(value), FamilyColours.PublicationGrid, .35);
            figure.Text(left - 4, Y(value) + 2, Tick(value), font, "end", FamilyColours.PublicationMuted);
        }
        var ticks = xmin == .5 ? new[] { .5, .6, .7, .8, .9, 1 } : new[] { .88, .89, .90 };
        foreach (double tick in ticks)
        {
            figure.Line(X(tick), top + height, X(tick), top + height + 2, FamilyColours.PublicationInk, .4);
            figure.Text(X(tick), top + height + 12, Tick(tick), font, "middle");
        }
        if (target && ymin <= 1 && ymax >= 1)
        {
            for (double x = left; x < left + width; x += 5) figure.Line(x, Y(1), Math.Min(x + 2.5, left + width), Y(1), FamilyColours.PublicationMuted, .5);
            figure.Text(left + width - 1, Y(1) - 2, "1%", font, "end", FamilyColours.PublicationMuted);
        }
        foreach (double cut in new[] { .85, .89 }.Where(x => x >= xmin && x <= xmax))
            for (double y = top; y < top + height; y += 5) figure.Line(X(cut), y, X(cut), Math.Min(y + 2, top + height), FamilyColours.PublicationMuted, .35);
        foreach (var group in points.GroupBy(p => (p.Series, p.Group)).OrderByDescending(g => g.Key.Series, StringComparer.Ordinal))
        {
            Point? previous = null;
            foreach (var point in group.OrderBy(p => p.X))
            {
                if (point.Value is not double value) { previous = null; continue; }
                PublicationDatum Datum() => new(panel, point.Series + ":" + point.Group, N(point.X), value,
                    panel.StartsWith("3", StringComparison.Ordinal) ? "percentage points" : "%", point.Study, point.Field, N: point.N,
                    Values: new Dictionary<string, double?> { ["cut"] = point.X });
                if (previous?.Value is double before)
                {
                    double x1 = previous.X, y1 = before, x2 = point.X, y2 = value;
                    if (Clip(ref x1, ref y1, ref x2, ref y2, xmin, xmax, ymin, ymax))
                    {
                        double a = X(x1), b = Y(y1), c = X(x2), d = Y(y2);
                        using var source = figure.Source(Datum());
                        if (point.Series == "lowered_gate")
                        {
                            double length = Math.Sqrt((c - a) * (c - a) + (d - b) * (d - b));
                            for (double at = 0; at < length; at += 4)
                            {
                                double end = Math.Min(at + 2.2, length);
                                figure.Line(a + (c - a) * at / length, b + (d - b) * at / length,
                                    a + (c - a) * end / length, b + (d - b) * end / length, point.Colour, .9);
                            }
                        }
                        else figure.Line(a, b, c, d, point.Colour, point.Group == "all" ? .65 : 1);
                    }
                }
                // These marks denote the frozen-policy selection/question, not a separate
                // selection on every alternative series. Context and wrong-rate curves retain guides.
                bool special = point.Series == "stored_gate" && point.Group is not ("all" or "wrong") && (point.X == .85 || point.X == .89);
                if (point.X >= xmin && point.X <= xmax && value >= ymin && value <= ymax)
                {
                    using var source = figure.Source(Datum());
                    if (special)
                    {
                        figure.Circle(X(point.X), Y(value), point.X == .89 ? 1.8 : 2.1,
                            point.X == .89 ? point.Colour : FamilyColours.PublicationPaper, point.Colour, .7);
                        figure.TagLast("sensitivity", point.Group, N(value), point.X == .89 ? "selected" : "question");
                        figure.TagLastAttribute("data-cut", N(point.X));
                    }
                    else figure.Line(X(point.X) - .3, Y(value), X(point.X) + .3, Y(value), point.Colour, .3);
                }
                previous = point;
            }
        }
        if (points.All(p => !p.Value.HasValue)) figure.Text(left + width / 2, top + height / 2, "Unavailable", font, "middle");
        else
        {
            string[] missing = points.GroupBy(p => (p.Series, p.Group)).Where(g => g.All(p => !p.Value.HasValue))
                .Select(g => g.Key.Series + " " + g.Key.Group + " unavailable").ToArray();
            for (int i = 0; i < missing.Length; i++)
                figure.Text(left + width / 2, top + height / 2 + i * (font + 2), missing[i], font, "middle", FamilyColours.PublicationMuted);
        }
    }

    public static void ValidateStudyCsv(ShortWindowCalibrationResult panel, ShortWindowProjectSensitivityResult project,
        string publicCurvePath, string projectCurvePath, string familyMeanPath)
    {
        string N(double? value) => value?.ToString("R", CultureInfo.InvariantCulture) ?? "";
        string NA(double? value) => value is null ? "NA" : value < 0 ? "'" + value.Value.ToString("R", CultureInfo.InvariantCulture) : value.Value.ToString("R", CultureInfo.InvariantCulture);
        string D(decimal value) => value.ToString("G29", CultureInfo.InvariantCulture);
        string I(int value) => value.ToString(CultureInfo.InvariantCulture);
        string G(string? value)
        {
            string text = value ?? "";
            return text.Length > 0 && "=+-@".IndexOf(text[0]) >= 0 ? "'" + text : text;
        }
        static IReadOnlyList<IReadOnlyDictionary<string, string>> Read(string path) => PublicationFigureSourceData.Read(File.ReadAllText(path));
        static void Equal(IReadOnlyDictionary<string, string> row, string field, string expected, string path, int index)
        {
            if (row[field] != expected) throw new InvalidDataException("Study CSV disagrees with its JSON: " + path + ", row "
                + (index + 2).ToString(CultureInfo.InvariantCulture) + ", field " + field + ".");
        }
        var publicRows = Read(publicCurvePath);
        if (publicRows.Count != panel.Curve.Count) throw new InvalidDataException("Public curve CSV row count disagrees with its study JSON.");
        for (int i = 0; i < panel.Curve.Count; i++)
        {
            var p = panel.Curve[i]; var row = publicRows[i];
            Equal(row, "population", p.Population, publicCurvePath, i);
            Equal(row, "form", p.Rule?.Form.ToString() ?? "Off", publicCurvePath, i);
            Equal(row, "minimum", N(p.Rule?.Minimum), publicCurvePath, i);
            Equal(row, "leak_percent", N(p.LeakFraction * 100), publicCurvePath, i);
            Equal(row, "recovery_percent", N(p.RecoveryFraction * 100), publicCurvePath, i);
            Equal(row, "accepted_wrong_percent", N(p.AcceptedWrongFraction * 100), publicCurvePath, i);
            Equal(row, "peptides", I(p.Peptides), publicCurvePath, i);
            Equal(row, "genus_pairs", I(p.GenusPairs), publicCurvePath, i);
            Equal(row, "same_family_weight", D(p.SameFamily), publicCurvePath, i);
            Equal(row, "other_family_weight", D(p.OtherFamily), publicCurvePath, i);
            Equal(row, "shared_weight", D(p.Shared), publicCurvePath, i);
            Equal(row, "unattributed_weight", D(p.Unattributed), publicCurvePath, i);
            Equal(row, "series", p.Series, publicCurvePath, i);
            Equal(row, "general_identity_gate", N(p.GeneralIdentityGate), publicCurvePath, i);
        }
        string[] Cut(ShortWindowSensitivityCut cut) => new[] { cut.Series, cut.Control, N(cut.Minimum), NA(cut.GeneralIdentityGate) };
        void CheckProjectRow(IReadOnlyDictionary<string, string> row, ShortWindowSensitivityCut cut, string path, int index)
        {
            string[] names = { "series", "control", "cut", "general_identity_gate" }; string[] values = Cut(cut);
            for (int field = 0; field < names.Length; field++) Equal(row, names[field], values[field], path, index);
        }
        var projectRows = Read(projectCurvePath);
        if (projectRows.Count != project.Points.Count) throw new InvalidDataException("Project curve CSV row count disagrees with its study JSON.");
        for (int i = 0; i < project.Points.Count; i++)
        {
            var p = project.Points[i]; var row = projectRows[i]; CheckProjectRow(row, p.Cut, projectCurvePath, i);
            Equal(row, "genus_recovery_percent", NA(p.GenusRecoveryPercent), projectCurvePath, i);
            Equal(row, "genus_wrong_family_percent", NA(p.GenusWrongPercent), projectCurvePath, i);
            Equal(row, "genus_runs", I(p.GenusRuns), projectCurvePath, i);
            Equal(row, "largest_family_change_pp", NA(p.LargestFamilyChangePoints), projectCurvePath, i);
            Equal(row, "largest_family_key", G(p.LargestFamilyKey), projectCurvePath, i);
            Equal(row, "largest_measured_family_change_pp", NA(p.LargestMeasuredFamilyChangePoints), projectCurvePath, i);
            Equal(row, "genus_status", G(p.GenusStatus), projectCurvePath, i);
        }
        int familyCount = project.Points.Sum(p => p.Families.Count);
        var familyRows = Read(familyMeanPath);
        if (familyRows.Count != familyCount) throw new InvalidDataException("Family mean CSV row count disagrees with its study JSON.");
        int index = 0;
        foreach (var point in project.Points)
            foreach (var family in point.Families)
            {
                var row = familyRows[index]; CheckProjectRow(row, point.Cut, familyMeanPath, index);
                Equal(row, "family_key", G(family.Key), familyMeanPath, index);
                Equal(row, "label", G(family.Label), familyMeanPath, index);
                Equal(row, "study_family_id", I(family.FamilyId), familyMeanPath, index);
                Equal(row, "source_user_ids", G(string.Join(";", family.SourceUserIds)), familyMeanPath, index);
                Equal(row, "kind", G(family.Kind), familyMeanPath, index);
                Equal(row, "stored_assigned_mean_percent", NA(100 * family.StoredMean), familyMeanPath, index);
                Equal(row, "assigned_mean_percent", NA(100 * family.Mean), familyMeanPath, index);
                Equal(row, "assigned_sample_sd_percent", NA(100 * family.SampleSd), familyMeanPath, index);
                Equal(row, "change_pp", NA(family.ChangePoints), familyMeanPath, index);
                Equal(row, "stored_measured_mean_percent", NA(100 * family.StoredMeasuredMean), familyMeanPath, index);
                Equal(row, "measured_mean_percent", NA(100 * family.MeasuredMean), familyMeanPath, index);
                Equal(row, "measured_change_pp", NA(family.MeasuredChangePoints), familyMeanPath, index);
                Equal(row, "available_runs", I(family.AvailableRuns), familyMeanPath, index);
                index++;
            }
    }

    private static bool Clip(ref double x1, ref double y1, ref double x2, ref double y2, double xmin, double xmax, double ymin, double ymax)
    {
        if (x2 < xmin || x1 > xmax) return false;
        if (x1 < xmin) { y1 += (y2 - y1) * (xmin - x1) / (x2 - x1); x1 = xmin; }
        if (x2 > xmax) { y2 = y1 + (y2 - y1) * (xmax - x1) / (x2 - x1); x2 = xmax; }
        if (y1 < ymin && y2 < ymin || y1 > ymax && y2 > ymax) return false;
        if (y1 < ymin) { x1 += (x2 - x1) * (ymin - y1) / (y2 - y1); y1 = ymin; }
        else if (y1 > ymax) { x1 += (x2 - x1) * (ymax - y1) / (y2 - y1); y1 = ymax; }
        if (y2 < ymin) { x2 = x1 + (x2 - x1) * (ymin - y1) / (y2 - y1); y2 = ymin; }
        else if (y2 > ymax) { x2 = x1 + (x2 - x1) * (ymax - y1) / (y2 - y1); y2 = ymax; }
        return true;
    }

    public static string Caption(ShortWindowCalibrationResult panel, ShortWindowProjectSensitivityResult project, PublicationSize size)
    {
        int below = panel.ObservedWindows.Where(p => p.Identity < panel.StoredGeneralIdentityGate).Sum(p => p.StoredGateCandidateWindows);
        string audit = ShortWindowCalibration.SensitivityStoredGateIsFlatBelowGate(panel)
            ? below == 0 ? "The fixed-gate curve is flat below its gate: no qualifying sub-gate PAM windows reach Rule B. "
                : "The fixed-gate curve is flat below its gate: sub-gate PAM candidates do not change outcomes. "
            : "The fixed-gate curve is not exactly flat below its gate: best-identity and PAM-selected windows can differ. ";
        return "Rule B identity sensitivity (" + (size == PublicationSize.SingleColumn ? "85" : "175") + " mm). Public base: "
            + panel.DistinctPeptides + " distinct I/L peptides; " + panel.HomologyNeededDistinctPeptides + " need homology. Outcomes average source genera per peptide after whole-genus withholding. "
            + "A: wrong/(same+wrong); B: same/all. Shared/unattributed are not accepted. Solid keeps saved gates (public "
            + Tick(panel.StoredGeneralIdentityGate) + ", project " + Tick(project.StoredOptions.MinIdentity) + "); dashed uses min(gate, cut), a second parameter. " + audit
            + "C: project recovery/wrong pooled across source UserID families per run, then averaged; denominator: each cut's full family-unique signal. "
            + "D: max absolute family run-mean change from stored assigned shares (pp); native keys, contaminants/conflicts excluded. Project Rule B scope: "
            + HomologyShortWindowEvidenceScopes.Label(project.AppliedScope) + ". Rule fixed before outcomes: choose the loosest tested cut with <=1% accepted error on homology-needed credits. "
            + "Filled 0.89 is selected; open 0.85 is the question. A detail zooms near 1%; lines join tested cuts. OFF/exact-only controls stay in source data; identity 1 leaves windows over ten residues unaffected. No defaults or source projects changed.\n";
    }
}
