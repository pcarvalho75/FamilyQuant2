using FamilyQuant.Homology;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace FamilyQuant.Report;

public static partial class ShortWindowSensitivityFigure
{
    private sealed record GridPanel(string Panel, int Row, int Column, double CellX, double CellY, double CellWidth, double CellHeight,
        double Left, double Top, double Width, double Height, double XMin, double XMax, double YMin, double YMax, bool Log,
        bool HasWhatIfLabel, double WhatIfBandHeight, double TitleSubtitleGap);

    private static string[] WrapWords(string text, double width, double font)
    {
        var lines = new List<string>(); string current = "";
        foreach (string word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string next = current.Length == 0 ? word : current + " " + word;
            if (next.Length * font * .55 > width && current.Length > 0) { lines.Add(current); current = word; }
            else current = next;
        }
        if (current.Length > 0) lines.Add(current);
        return lines.ToArray();
    }

    private static PublicationFigure BuildGrid(ShortWindowCalibrationResult panel, ShortWindowProjectSensitivityResult project, PublicationSize size,
        IReadOnlyList<SensitivityGuideSeries>? fittedGuides, string projectLabel)
    {
        if (!panel.IdentitySensitivity || project.FormatVersion != 1 || project.Points.Count == 0 || panel.InputSha256 != project.PublicStudyInputSha256)
            throw new InvalidDataException("Supply matching completed public and project sensitivity studies.");
        if (string.IsNullOrWhiteSpace(projectLabel) || projectLabel.Length > 120 || projectLabel.Any(char.IsControl))
            throw new ArgumentException("Supply a project label of 1-120 printable characters.", nameof(projectLabel));
        projectLabel = projectLabel.Trim();
        foreach (double cut in new[] { .5, .85, .89, .95, 1 })
            if (!panel.Curve.Any(p => p.Series == "stored_gate" && p.Population == "homology_needed" && p.Rule?.Form == HomologyShortWindowEvidenceForm.ShortWindowIdentity && p.Rule.Minimum == cut)
                || !project.Points.Any(p => p.Cut.Series == "stored_gate" && p.Cut.Control == "identity" && p.Cut.Minimum == cut))
                throw new InvalidDataException("The studies omit required sensitivity cuts.");
        int publicMinimum = panel.MinimumHomologyLength ?? throw new InvalidDataException("The public study must retain its recorded minimum homology length.");
        int[] projectMinimums = project.Points.Select(p => p.Options.MinimumHomologyLength ?? project.StoredOptions.MinimumHomologyLength
            ?? throw new InvalidDataException("The project study must retain its applied minimum homology length.")).Distinct().ToArray();
        if (projectMinimums.Length != 1) throw new InvalidDataException("Project sensitivity cuts use different minimum homology lengths.");
        var publicGrid = DeriveIdentityGrid(publicMinimum, HomologyShortWindowEvidenceOptions.ShortWindowMaximumLength);
        var projectGrid = DeriveIdentityGrid(projectMinimums[0], HomologyShortWindowEvidenceOptions.ShortWindowMaximumLength);
        bool narrow = size == PublicationSize.SingleColumn;
        double width = (narrow ? 85 : 175) * 72 / 25.4, font = narrow ? 6 : 7, margin = 8, gap = narrow ? 14 : 24;
        double cell = (width - 2 * margin - gap) / 2, plotHeight = narrow ? 65 : 60;
        string[] titles = { "Wrong-family error among accepted credits (%)", "Same-family recovery (%)",
            "Wrong-family share, genus withheld (%, log)", "Same-family recovery, genus withheld (%)", "1% decision detail",
            "Largest change in any family share, full database (percentage points)" };
        string[] subtitles = { "Public known-answer panel", "Public known-answer panel", projectLabel, projectLabel, "Public known-answer panel", projectLabel };
        var titleLines = titles.Select(t => WrapWords(t, cell - 14, font)).ToArray();
        var subtitleLines = subtitles.Select(t => WrapWords(t, cell - 14, font)).ToArray();
        var (groups, controls) = CollectData(panel, project);
        double titleSubtitleGap = font + 2;
        var subtitleTops = titleLines.Select(lines => 10 + (lines.Length - 1) * (font + 1) + titleSubtitleGap).ToArray();
        var hasWhatIfLabels = Enumerable.Range(0, 6).Select(i => i < 2 && groups[i].Any(p => p.Group == "homology_needed"
            && p.Series == "lowered_gate" && p.Value.HasValue)).ToArray();
        var whatIfBands = hasWhatIfLabels.Select(present => present ? 3 * (font + 3) : 0).ToArray();
        var headers = Enumerable.Range(0, 6).Select(i => subtitleTops[i] + subtitleLines[i].Length * (font + 1) + whatIfBands[i] + 8).ToArray();
        const string stepNote = "Windows of ≤10 residues take only the marked identities; the curve is cut there and the measured steps are shown.";
        var noteLines = WrapWords(stepNote, cell - (narrow ? 21 : 29), font);
        // Reserve each content band only in its own panel; align paired plots and size each row to its actual content.
        var footers = Enumerable.Range(0, 6).Select(i => i == 4 ? 43 + (noteLines.Length - 1) * (font + 1) + 12 : 26 + (font + 1) + 12).ToArray();
        var rowPlotOffsets = Enumerable.Range(0, 3).Select(row => Math.Max(headers[2 * row], headers[2 * row + 1])).ToArray();
        var rowHeights = Enumerable.Range(0, 3).Select(row => rowPlotOffsets[row] + plotHeight + Math.Max(footers[2 * row], footers[2 * row + 1])).ToArray();
        var rowTops = Enumerable.Range(0, 3).Select(row => margin + rowHeights.Take(row).Sum()).ToArray();
        double bottom = margin + rowHeights.Sum();
        var figure = new PublicationFigure(size, (bottom + 68) * 25.4 / 72, FigureTitle);
        figure.RegisterStudy("public", panel); figure.RegisterStudy("project", project);
        figure.RegisterStudy("identity_grid", new { Public = publicGrid, Project = projectGrid,
            Method = "All k/n from recorded minimum through rule maximum; the highest nonexact ratios bound the near-threshold step zone. Equality passes. Unsampled intervals remain gaps." });
        fittedGuides ??= FitGroups(groups);
        figure.RegisterStudy("logistic_guides", new { Method = LogisticGuideMethod, Series = fittedGuides });
        var layouts = new List<GridPanel>();
        for (int display = 0; display < 6; display++)
        {
            string name = ((char)('A' + display)).ToString(); int row = display / 2, column = display % 2;
            bool detail = display == 4, log = display == 2;
            int index = display is 0 or 4 ? 0 : display == 1 ? 1 : display is 2 or 3 ? 2 : 3;
            string? metric = display == 2 ? "wrong" : display == 3 ? "recovery" : null;
            var values = groups[index].Where(p => (index >= 2 ? p.Series == "stored_gate" : p.Group == "homology_needed")
                && (metric == null || p.Group == metric) && (!detail || p.Series == "stored_gate")).ToList();
            var shownControls = detail ? Array.Empty<Control>() : controls[index].Where(c => metric == null || c.Group == metric).ToArray();
            if (!detail && !new[] { "exact only", "off" }.All(n => shownControls.Any(c => c.Name == n)))
                throw new InvalidDataException("Each full-range panel needs completed exact-only and OFF conditions.");
            var guides = detail ? Array.Empty<SensitivityGuideSeries>() : fittedGuides.Where(g => g.Panel == N(index) && g.Series == "stored_gate"
                && (index >= 2 || g.Group == "homology_needed") && (metric == null || g.Group == metric)).ToArray();
            double left = margin + column * (cell + gap), top = rowTops[row], cellHeight = rowHeights[row];
            double plotLeft = left + (narrow ? 18 : 24), totalWidth = cell - (narrow ? 21 : 29), controlWidth = narrow ? 34 : 60, axisBreak = narrow ? 8 : 10;
            double plotWidth = detail ? totalWidth : totalWidth - controlWidth - axisBreak, plotTop = top + rowPlotOffsets[row];
            double xmin = detail ? .875 : .5, last = detail ? values.Where(p => p.X >= xmin && p.X <= .91).Select(p => p.X).DefaultIfEmpty(.91).Max() : 1;
            double xmax = detail ? last + (last - xmin) * 4 / Math.Max(8, plotWidth - 4) : 1;
            var axis = detail ? (Min: .8, Max: 1.2, Step: .2) : SensitivityAxis(values.Select(p => p.Value).Concat(shownControls.Select(c => c.Value)), display == 3, log, display == 0 ? 6 : 4);
            layouts.Add(new(name, row, column, left, top, cell, cellHeight, plotLeft, plotTop, plotWidth, plotHeight, xmin, xmax, axis.Min, axis.Max, log,
                hasWhatIfLabels[display], whatIfBands[display], titleSubtitleGap));
            figure.Text(left, top + 10, name, 9, bold: true);
            figure.TagLastAttribute("data-panel-letter", name); figure.TagLastAttribute("data-grid-row", N(row)); figure.TagLastAttribute("data-grid-column", N(column));
            figure.TagLastAttribute("data-cell-width", N(cell)); figure.TagLastAttribute("data-cell-height", N(cellHeight));
            figure.TagLastAttribute("data-x-min", N(xmin)); figure.TagLastAttribute("data-x-max", N(xmax));
            for (int i = 0; i < titleLines[display].Length; i++)
            { figure.Text(left + 13, top + 10 + i * (font + 1), titleLines[display][i], font, bold: true); figure.TagLastAttribute("data-panel-title", name); }
            for (int i = 0; i < subtitleLines[display].Length; i++)
            { figure.Text(left + 13, top + subtitleTops[display] + i * (font + 1), subtitleLines[display][i], font); figure.TagLastAttribute("data-panel-subtitle", name); }
            DrawPlot(figure, values, name, plotLeft, plotTop, plotWidth, plotHeight, xmin, xmax, axis.Min, axis.Max, axis.Step,
                font, display is 0 or 4, guides, index < 2 ? publicGrid : projectGrid, display is 0 or 2 or 3 or 4, log, detail,
                narrow && !detail ? totalWidth : plotWidth);
            if (!detail) DrawControls(figure, shownControls, name, plotLeft + plotWidth, plotTop, controlWidth, axisBreak, plotHeight, axis.Min, axis.Max, axis.Step, font, log);
            figure.Text(plotLeft + plotWidth / 2, plotTop + plotHeight + 26, "Rule B identity cut", font, "middle");
            if (display is 0 or 1) DrawWhatIfLabel(figure, values, name, plotLeft, plotTop, plotHeight, axis.Min, axis.Max, font);
            if (detail)
                for (int i = 0; i < noteLines.Length; i++)
                { figure.Text(plotLeft, plotTop + plotHeight + 43 + i * (font + 1), noteLines[i], font); figure.TagLastAttribute("data-step-note", "true"); }
            if (display == 5 && values.Count > 0 && values.All(p => p.Value == 0) && shownControls.All(p => p.Value == 0))
            {
                using var source = figure.Source(new("F", "all cuts", "zero change", 0, "percentage points", "project", "Points[Cut.Series=stored_gate].LargestFamilyChangePoints"));
                figure.Text(plotLeft + totalWidth / 2, AxisY(axis.Max, plotTop, plotHeight, axis.Min, axis.Max, false) - font, "0 at every cut", font, "middle");
            }
        }
        string gate = panel.StoredGeneralIdentityGate.ToString("0.00", CultureInfo.InvariantCulture);
        figure.Text(margin, bottom + 12, "Points and steps: measured. Thin line: fitted guide.", font);
        figure.Text(margin, bottom + 25, "Dashed: " + gate + " gate lowered with the cut (public panel only).", font);
        figure.Text(margin, bottom + 38, "Filled: 0.89 selected. Open: 0.85.", font);
        figure.Text(margin, bottom + 51, "Ink: recovery. Red: wrong-family error.", font);
        figure.RegisterStudy("presentation", new { ProjectLabel = projectLabel, VisibleTitle = false, Panels = layouts });
        figure.Caption = Caption(panel, project, size);
        return figure;
    }

    private static void DrawWhatIfLabel(PublicationFigure figure, IReadOnlyList<Point> points, string panel, double left, double top, double height, double min, double max, double font)
    {
        var first = points.Where(p => p.Series == "lowered_gate" && p.Value.HasValue).OrderBy(p => p.X).FirstOrDefault();
        if (first == null) return;
        using var source = figure.Source(new(panel, "lowered gate label", N(first.X), first.Value, "%", first.Study, first.Field, N: first.N));
        double labelBottom = top - font - 10;
        figure.Text(left, labelBottom - font - 2, "gate lowered", font, fill: first.Colour); figure.TagLastAttribute("data-whatif-label-panel", panel);
        figure.Text(left, labelBottom, "with the cut", font, fill: first.Colour); figure.TagLastAttribute("data-whatif-label-panel", panel);
        figure.Line(left + 1.5, labelBottom + 3, left + 1.5, AxisY(first.Value!.Value, top, height, min, max, false) - 2, first.Colour, .3);
    }
}
