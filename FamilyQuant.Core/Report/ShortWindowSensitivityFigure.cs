using FamilyQuant.Homology;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace FamilyQuant.Report;

public static partial class ShortWindowSensitivityFigure
{
    public const string FigureTitle = "Choosing the minimum identity for short homology matches";
    private sealed record Control(string Name, double? Value, string Group, string Colour, string Study, string Field, int? N, string Reason = "");
    private sealed record Point(double X, double? Value, string Series, string Group, string Colour, string Study, string Field, int? N);
    private static string N(double value) => value.ToString("R", CultureInfo.InvariantCulture);
    private static string Tick(double value) => value.ToString(value > 0 && value < .001 ? "0.###E+0" : "0.###", CultureInfo.InvariantCulture);

    public static PublicationFigure Build(ShortWindowCalibrationResult panel, ShortWindowProjectSensitivityResult project, PublicationSize size, IReadOnlyList<SensitivityGuideSeries>? fittedGuides = null)
    {
        if (!panel.IdentitySensitivity || project.FormatVersion != 1 || project.Points.Count == 0
            || panel.InputSha256 != project.PublicStudyInputSha256)
            throw new InvalidDataException("Supply matching completed public and project sensitivity studies.");
        foreach (double cut in new[] { .5, .85, .89, .95, 1 })
            if (!panel.Curve.Any(p => p.Series == "stored_gate" && p.Population == "homology_needed" && p.Rule?.Form == HomologyShortWindowEvidenceForm.ShortWindowIdentity && p.Rule.Minimum == cut)
                || !project.Points.Any(p => p.Cut.Series == "stored_gate" && p.Cut.Control == "identity" && p.Cut.Minimum == cut))
                throw new InvalidDataException("The studies omit required sensitivity cuts.");
        bool narrow = size == PublicationSize.SingleColumn;
        double width = (narrow ? 85 : 175) * 72 / 25.4, font = narrow ? 6 : 7, margin = 8, gap = 24;
        double cell = narrow ? width - 2 * margin : (width - 2 * margin - gap) / 2;
        double header = narrow ? 32 : 24, baseHeight = narrow ? 120 : 132, firstHeight = baseHeight + 98;
        double contentBottom = header + firstHeight + (narrow ? 4 : 2) * baseHeight;
        var figure = new PublicationFigure(size, (contentBottom + 70) * 25.4 / 72, FigureTitle);
        figure.RegisterStudy("public", panel); figure.RegisterStudy("project", project);
        int publicMinimum = panel.MinimumHomologyLength ?? throw new InvalidDataException("The public study must retain its recorded minimum homology length.");
        int[] projectMinimums = project.Points.Select(p => p.Options.MinimumHomologyLength ?? project.StoredOptions.MinimumHomologyLength
            ?? throw new InvalidDataException("The project study must retain its applied minimum homology length.")).Distinct().ToArray();
        if (projectMinimums.Length != 1) throw new InvalidDataException("Project sensitivity cuts use different minimum homology lengths.");
        var publicGrid = DeriveIdentityGrid(publicMinimum, HomologyShortWindowEvidenceOptions.ShortWindowMaximumLength);
        var projectGrid = DeriveIdentityGrid(projectMinimums[0], HomologyShortWindowEvidenceOptions.ShortWindowMaximumLength);
        figure.RegisterStudy("identity_grid", new { Public = publicGrid, Project = projectGrid,
            Method = "All k/n for recorded minimum length through rule maximum; near-threshold zone spans (n-1)/n over those lengths. Steps are left-continuous because identity >= cut passes equality. Unsampled intervals remain gaps." });
        if (narrow)
        {
            figure.Text(margin, 10, "Choosing the minimum identity", 8, bold: true);
            figure.Text(margin, 22, "for short homology matches", 8, bold: true);
        }
        else figure.Text(margin, 12, FigureTitle, 10, bold: true);
        var (groups, controls) = CollectData(panel, project);
        fittedGuides ??= FitGroups(groups);
        figure.RegisterStudy("logistic_guides", new { Method = LogisticGuideMethod, Series = fittedGuides });
        string[] labels = { "A", "B", "C1", "C2", "D" };
        string[] titles = { "Accepted error (%)", "Recovery (%)", "Genus recovery (%)", "Wrong-family rate (%)", "Max family change (pp)" };
        for (int display = 0; display < 5; display++)
        {
            int index = display < 2 ? display : display < 4 ? 2 : 3;
            string? metric = display == 2 ? "recovery" : display == 3 ? "wrong" : null;
            bool logScale = display == 3;
            string panelId = display < 2 ? N(index) : display < 4 ? labels[display] : "3";
            var values = groups[index].Where(p => (index >= 2 || p.Group == "homology_needed") && (metric == null || p.Group == metric)).ToList();
            var shownControls = controls[index].Where(p => metric == null || p.Group == metric).ToArray();
            var guides = fittedGuides.Where(g => g.Panel == N(index) && (index >= 2 || g.Group == "homology_needed") && (metric == null || g.Group == metric)).ToArray();
            if (!new[] { "exact only", "off" }.All(name => shownControls.Any(c => c.Name == name)))
                throw new InvalidDataException("Each panel needs its completed exact-only and OFF conditions.");
            double left = margin + (narrow || display is 0 or 2 or 3 ? 0 : cell + gap);
            double top = header + (narrow ? display == 0 ? 0 : firstHeight + (display - 1) * baseHeight : display < 2 ? 0 : firstHeight + (display == 3 ? baseHeight : 0));
            double plotLeft = left + 24, totalWidth = cell - 29, controlWidth = narrow ? 54 : 60, breakWidth = 10;
            double plotWidth = totalWidth - controlWidth - breakWidth, plotHeight = narrow ? 50 : 60;
            figure.Text(left, top + 10, labels[display], 9, bold: true);
            figure.Text(left + (index == 2 ? 22 : 14), top + 10, titles[display], font, bold: true);
            figure.Text(left + 14, top + 23, index < 2 ? "Public panel" : logScale ? "Project study (log)" : "Project study", font);
            var axis = SensitivityAxis(values.Select(p => p.Value).Concat(shownControls.Select(c => c.Value)), display == 2, logScale);
            DrawPlot(figure, values, panelId, plotLeft, top + 35, plotWidth, plotHeight,
                .5, 1, axis.Min, axis.Max, axis.Step, font, index == 0, guides,
                index < 2 ? publicGrid : projectGrid, display is 0 or 2 or 3, logScale);
            DrawControls(figure, shownControls, labels[display], plotLeft + plotWidth,
                top + 35, controlWidth, breakWidth, plotHeight, axis.Min, axis.Max, axis.Step, font, logScale);
            double bottom = top + 35 + plotHeight;
            figure.Text(plotLeft + plotWidth / 2, bottom + 25, "Rule B identity cut", font, "middle");
            if (index == 0)
            {
                figure.Text(plotLeft, bottom + 40, "1% decision detail", font);
                DrawPlot(figure, values.Where(p => p.Group == "homology_needed" && p.Series == "stored_gate").ToList(), "A detail",
                    plotLeft, bottom + 60, totalWidth, 26, .875, .91, .8, 1.2, .2, font, true,
                    Array.Empty<SensitivityGuideSeries>(), publicGrid, true, false, true);
                string[] note = { "Windows of ≤10 residues take only the marked", "identities; the curve is cut there and the measured", "steps are shown." };
                for (int line = 0; line < note.Length; line++)
                {
                    figure.Text(plotLeft, bottom + 114 + line * (font + 1), note[line], font);
                    figure.TagLastAttribute("data-step-note", "true");
                }
            }
            if (index == 3 && values.Count > 0 && values.All(p => p.Value == 0) && shownControls.All(p => p.Value == 0))
            {
                using var source = figure.Source(new("3", "all cuts", "zero change", 0, "percentage points", "project", "Points[*].LargestFamilyChangePoints"));
                figure.Text(plotLeft + plotWidth / 2, top + 35 + plotHeight / 2, "0 at every cut", font, "middle");
            }
        }
        double legend = contentBottom + 8;
        figure.Line(8, legend, 20, legend, FamilyColours.PublicationInk, 1);
        string gate = panel.StoredGeneralIdentityGate.ToString("0.00", CultureInfo.InvariantCulture);
        figure.Text(25, legend + 2, "Solid: the program as used (stored " + gate + " gate).", font);
        for (double x = 8; x < 20; x += 4) figure.Line(x, legend + 14, x + 2, legend + 14, FamilyColours.PublicationInk, 1);
        figure.Text(25, legend + 16, "Dashed: what-if, " + gate + " gate lowered with the cut "
            + (project.Points.Any(p => p.Cut.Series == "lowered_gate") ? "(public/project)." : "(public panel)."), font);
        figure.Circle(11, legend + 28, 1.8, FamilyColours.PublicationInk);
        figure.Circle(19, legend + 28, 1.8, FamilyColours.PublicationPaper, FamilyColours.PublicationInk, .8);
        figure.Text(25, legend + 30, "Filled: 0.89 selected. Open: 0.85.", font);
        figure.Text(8, legend + 44, "Ink: recovery. Red: wrong-family error.", font);
        figure.Caption = Caption(panel, project, size);
        return figure;
    }

    private static (List<Point>[] Groups, List<Control>[] Controls) CollectData(ShortWindowCalibrationResult panel, ShortWindowProjectSensitivityResult project)
    {
        var groups = Enumerable.Range(0, 4).Select(_ => new List<Point>()).ToArray();
        var controls = Enumerable.Range(0, 4).Select(_ => new List<Control>()).ToArray();
        for (int i = 0; i < panel.Curve.Count; i++)
        {
            var p = panel.Curve[i]; string field = "Curve[" + i + "]";
            if (p.Rule?.Form == HomologyShortWindowEvidenceForm.ShortWindowIdentity)
            {
                groups[0].Add(new(p.Rule.Minimum, 100 * p.AcceptedWrongFraction, p.Series, p.Population,
                    FamilyColours.PublicationLeakAccent, "public", field + ".AcceptedWrongFraction", p.Peptides));
                groups[1].Add(new(p.Rule.Minimum, 100 * p.RecoveryFraction, p.Series, p.Population,
                    FamilyColours.PublicationInk, "public", field + ".RecoveryFraction", p.Peptides));
            }
            else if (p.Series == "stored_gate" && p.Population == "homology_needed"
                && (p.Rule == null || p.Rule.Form == HomologyShortWindowEvidenceForm.Pam30MsPerResidue && p.Rule.Minimum == 100))
            {
                string name = p.Rule == null ? "off" : "exact only";
                controls[0].Add(new(name, 100 * p.AcceptedWrongFraction, "homology_needed", FamilyColours.PublicationLeakAccent, "public", field + ".AcceptedWrongFraction", p.Peptides, p.AcceptedWrongUnavailableReason));
                controls[1].Add(new(name, 100 * p.RecoveryFraction, "homology_needed", FamilyColours.PublicationInk, "public", field + ".RecoveryFraction", p.Peptides));
            }
        }
        for (int i = 0; i < project.Points.Count; i++)
        {
            var p = project.Points[i]; string field = "Points[" + i + "]";
            int largest = p.Families.FindIndex(f => f.Key == p.LargestFamilyKey);
            int? support = largest < 0 ? null : p.Families[largest].AvailableRuns;
            string changeField = field + ".LargestFamilyChangePoints" + (largest < 0 ? "" : ";Families[" + largest + "].AvailableRuns");
            if (p.Cut.Control == "identity")
            {
                groups[2].Add(new(p.Cut.Minimum!.Value, p.GenusRecoveryPercent, p.Cut.Series, "recovery", FamilyColours.PublicationInk, "project", field + ".GenusRecoveryPercent", p.GenusRuns));
                groups[2].Add(new(p.Cut.Minimum.Value, p.GenusWrongPercent, p.Cut.Series, "wrong", FamilyColours.PublicationLeakAccent, "project", field + ".GenusWrongPercent", p.GenusRuns));
                groups[3].Add(new(p.Cut.Minimum.Value, p.LargestFamilyChangePoints, p.Cut.Series, "max change", FamilyColours.PublicationInk, "project", changeField, support));
            }
            else if (p.Cut.Series == "stored_gate" && p.Cut.Control is "off" or "exact_only")
            {
                string name = p.Cut.Control == "off" ? "off" : "exact only";
                controls[2].Add(new(name, p.GenusRecoveryPercent, "recovery", FamilyColours.PublicationInk, "project", field + ".GenusRecoveryPercent", p.GenusRuns));
                controls[2].Add(new(name, p.GenusWrongPercent, "wrong", FamilyColours.PublicationLeakAccent, "project", field + ".GenusWrongPercent", p.GenusRuns));
                controls[3].Add(new(name, p.LargestFamilyChangePoints, "max change", FamilyColours.PublicationInk, "project", changeField, support));
            }
        }
        return (groups, controls);
    }

    private static void DrawControls(PublicationFigure figure, IReadOnlyList<Control> controls, string panel, double numericEnd,
        double top, double width, double gap, double height, double ymin, double ceiling, double step, double font, bool logScale)
    {
        double left = numericEnd + gap, bottom = top + height;
        double Y(double value) => AxisY(value, top, height, ymin, ceiling, logScale);
        foreach (double value in AxisTicks(ymin, ceiling, step, logScale))
            figure.Line(left, Y(value), left + width, Y(value), FamilyColours.PublicationGrid, .35);
        figure.Text(numericEnd + gap / 2, bottom + 2, "//", font, "middle");
        foreach (string name in new[] { "exact only", "off" })
        {
            double x = left + (name == "exact only" ? width * .28 : width * .83);
            figure.Text(x, bottom + 12, name, font, "middle");
            figure.TagLastAttribute("data-control", name); figure.TagLastAttribute("data-panel", panel);
            var points = controls.Where(c => c.Name == name).ToArray();
            if (points.All(c => !c.Value.HasValue))
            {
                var point = points[0];
                using var source = figure.Source(new(panel, "control:" + point.Group, name, null,
                    panel == "D" ? "percentage points" : "%", point.Study, point.Field, N: point.N));
                figure.Text(x, top + height / 2, panel == "A" ? "" : "NA", font, "middle", FamilyColours.PublicationMuted);
                figure.TagLastAttribute("data-unavailable-reason", point.Reason);
                continue;
            }
            for (int i = 0; i < points.Length; i++)
            {
                var point = points[i]; double px = x + (i - (points.Length - 1) / 2d) * 6;
                using var source = figure.Source(new(panel, "control:" + point.Group, name, point.Value,
                    panel == "D" ? "percentage points" : "%", point.Study, point.Field, N: point.N));
                if (point.Value is double value)
                {
                    double py = Y(value), r = 1.5;
                    figure.Path("M " + N(px - r) + " " + N(py - r) + " h " + N(2 * r) + " v " + N(2 * r) + " h " + N(-2 * r) + " Z", point.Colour);
                    figure.TagLast("sensitivity-control", point.Group, N(value), "control");
                    if (logScale && value == 0) figure.TagLastAttribute("data-zero-rail", "true");
                }
                else figure.Text(px, top + height / 2, "NA", font, "middle", FamilyColours.PublicationMuted);
            }
        }
        if (logScale && controls.FirstOrDefault(c => c.Value == 0) is { } zero)
        {
            using var source = figure.Source(new(panel, "zero rail", "zero", 0, "%", zero.Study, zero.Field, N: zero.N));
            figure.Text(left + width * .6, bottom + 5, "0", font, "middle", FamilyColours.PublicationMuted);
            figure.TagLastAttribute("data-zero-rail", "true");
        }
    }

    private static double Nice(double value)
    {
        double power = Math.Pow(10, Math.Floor(Math.Log10(value))), ratio = value / power;
        return power * (ratio <= 1 ? 1 : ratio <= 2 ? 2 : ratio <= 2.5 ? 2.5 : ratio <= 5 ? 5 : 10);
    }

    private static void DrawPlot(PublicationFigure figure, IReadOnlyList<Point> points, string panel, double left, double top, double width, double height,
        double xmin, double xmax, double ymin, double ymax, double ystep, double font, bool target, IReadOnlyList<SensitivityGuideSeries> fittedGuides,
        ShortWindowIdentityGrid identityGrid, bool fractionLabels, bool logScale = false, bool cleanInset = false)
    {
        double X(double value) => left + (value - xmin) / (xmax - xmin) * width;
        double Y(double value) => AxisY(value, top, height, ymin, ymax, logScale);
        foreach (double value in AxisTicks(ymin, ymax, ystep, logScale))
        {
            figure.Line(left, Y(value), left + width, Y(value), FamilyColours.PublicationGrid, .35);
            figure.Text(left - 4, Y(value) + 2, Tick(value), font, "end", FamilyColours.PublicationMuted);
            figure.TagLastAttribute("data-y-panel", panel); figure.TagLastAttribute("data-y-value", N(value));
            figure.TagLastAttribute("data-y-scale", logScale ? "log10" : "linear");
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
            if (!cleanInset) figure.Text(left + width - 1, Y(1) - 2, "1%", font, "end", FamilyColours.PublicationMuted);
        }
        foreach (double cut in new[] { .85, .89 }.Where(x => x >= xmin && x <= xmax))
            for (double y = top; y < top + height; y += 5) figure.Line(X(cut), y, X(cut), Math.Min(y + 2, top + height), FamilyColours.PublicationMuted, .35);
        if (panel != "3")
        {
            DrawIdentityGuides(figure, identityGrid, panel, left, top, width, height, xmin, xmax, font, fractionLabels, !cleanInset);
            if (!cleanInset) DrawGuides(figure, fittedGuides, panel, left, top, width, height, xmin, xmax, ymin, ymax, identityGrid, logScale);
            DrawMeasuredSteps(figure, points, identityGrid, panel, left, top, width, height, xmin, xmax, ymin, ymax, logScale, cleanInset);
        }
        var displayedDots = new List<(double X, double Y, double Radius)>();
        foreach (var group in points.GroupBy(p => (p.Series, p.Group)).OrderByDescending(g => g.Key.Series, StringComparer.Ordinal))
        {
            foreach (var point in group.OrderBy(p => p.X == .89 ? 0 : p.X == .85 ? 1 : 2).ThenBy(p => p.X))
            {
                if (point.Value is not double value || point.Series == "lowered_gate") continue;
                PublicationDatum Datum() => new(panel, point.Series + ":" + point.Group, N(point.X), value,
                    panel.StartsWith("3", StringComparison.Ordinal) ? "percentage points" : "%", point.Study, point.Field, N: point.N,
                    Values: new Dictionary<string, double?> { ["cut"] = point.X });
                // These marks denote the frozen-policy selection/question, not a separate
                // selection on every alternative series. Context and wrong-rate curves retain guides.
                bool special = point.Series == "stored_gate" && (point.X == .85 || point.X == .89);
                if (point.X >= xmin && point.X <= xmax && (value >= ymin && value <= ymax || logScale && value == 0))
                {
                    using var source = figure.Source(Datum());
                    double radius = special ? point.X == .89 ? 1.8 : 2.1 : .65;
                    double occupied = radius + (special ? .35 : 0) + .5;
                    // Combine visually inseparable dots at print scale; all cuts/values remain sourced.
                    if (displayedDots.Any(p => Math.Abs(p.X - X(point.X)) < p.Radius + occupied && Math.Abs(p.Y - Y(value)) < p.Radius + occupied))
                    {
                        figure.Text(X(point.X), Y(value), "", font);
                        figure.TagLastAttribute("data-undrawn-reason", "Overlaps displayed measured marker; original cut/value retained.");
                        continue;
                    }
                    displayedDots.Add((X(point.X), Y(value), occupied));
                    if (special)
                    {
                        figure.Circle(X(point.X), Y(value), point.X == .89 ? 1.8 : 2.1,
                            point.X == .89 ? point.Colour : FamilyColours.PublicationPaper, point.Colour, .7);
                        figure.TagLast("sensitivity", point.Group, N(value), point.X == .89 ? "selected" : "question");
                        figure.TagLastAttribute("data-cut", N(point.X));
                    }
                    else figure.Circle(X(point.X), Y(value), .65, point.Colour);
                    figure.TagLastAttribute("data-point-kind", special ? "selected/question" : "measured");
                    figure.TagLastAttribute("data-point-series", point.Series); figure.TagLastAttribute("data-point-panel", panel);
                    figure.TagLastAttribute("data-point-cut", N(point.X)); figure.TagLastAttribute("data-point-value", N(value));
                    if (logScale && value == 0) figure.TagLastAttribute("data-zero-rail", "true");
                    if (cleanInset && point.X is .88 or .89)
                    {
                        figure.Text(X(point.X) + 3, Y(value) + (point.X == .88 ? -6 : 7), value.ToString("0.00", CultureInfo.InvariantCulture) + "%", font, fill: point.Colour);
                        figure.TagLastAttribute("data-point-label-cut", N(point.X));
                    }
                }
            }
        }
        bool unavailable = points.All(p => !p.Value.HasValue);
        string[] missing = points.GroupBy(p => (p.Series, p.Group)).Where(g => g.All(p => !p.Value.HasValue))
            .Select(g => g.Key.Series + " " + g.Key.Group + " unavailable").ToArray();
        if (unavailable) figure.Text(left + width / 2, top + height / 2 - font - 3, "Unavailable", font, "middle");
        for (int i = 0; i < missing.Length; i++)
            figure.Text(left + width / 2, top + height / 2 + i * (font + 2), missing[i], font, "middle", FamilyColours.PublicationMuted);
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
            ? below == 0 ? "Fixed-gate outcomes are flat below the gate: no qualifying sub-gate PAM windows reach Rule B. "
                : "Fixed-gate outcomes are flat below the gate: sub-gate PAM candidates do not change outcomes. "
            : "Fixed-gate outcomes are not exactly flat below the gate: best-identity and PAM-selected windows differ. ";
        return FigureTitle + " (" + (size == PublicationSize.SingleColumn ? "85" : "175") + " mm). Public: "
            + panel.DistinctPeptides + " I/L peptides; " + panel.HomologyNeededDistinctPeptides + " need homology (shown); all-population is in source. Genus-withheld source-genus means. "
            + "A: wrong/(same+wrong) accepted error; B: same/all recovery. Shared/unattributed unaccepted. Solid/dashed: stored/lowered general gate, a second parameter min(gate, cut); public "
            + Tick(panel.StoredGeneralIdentityGate) + "/project " + Tick(project.StoredOptions.MinIdentity) + ". " + audit
            + (project.Points.Any(p => p.Cut.Series == "lowered_gate") ? "" : "The lowered-gate series appears in public panels A and B only. ")
            + "C1/C2: source-UserID genus recovery/wrong signal pooled per run over full family-unique signal then averaged; C2 log, zeros below axis. D: max family assigned-share mean change (pp), excluding contaminants/conflicts. "
            + "B scope: " + HomologyShortWindowEvidenceScopes.Label(project.AppliedScope) + ". 4PL fitted guides are visual only; measured steps replace them in the discrete k/n zone for windows <=10. "
            + "Rule fixed before outcomes: filled 0.89 is the loosest measured cut with accepted error <=1%; open 0.85 is the question. "
            + "A exact only: " + (panel.Curve.FirstOrDefault(p => p.Series == "stored_gate" && p.Population == "homology_needed"
                && p.Rule?.Form == HomologyShortWindowEvidenceForm.Pam30MsPerResidue && p.Rule.Minimum == 100)?.AcceptedWrongUnavailableReason ?? "")
            + " Overlapping dots combined. Controls after // outside fits; exact only covers active B scope at all lengths; cut 1 is short-window-only.\n";
    }
}
