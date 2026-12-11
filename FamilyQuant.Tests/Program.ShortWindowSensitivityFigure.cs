using FamilyQuant.Homology;
using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> ShortWindowSensitivityFigureCommands() =>
    [
        new("--short-window-sensitivity-figure", 100, TestCommandPhase.Raw, args => args.Length > 0 && args[0] == "--short-window-sensitivity-figure",
            (args, _) => ShortWindowSensitivityFigureCommand(args)),
        new("--test-short-window-sensitivity-figure", 100, TestCommandPhase.Normalized, args => args is ["--test-short-window-sensitivity-figure"], (_, folder) =>
        {
            ShortWindowSensitivityFigureTests(Path.Combine(folder, "short-window-sensitivity-figure"));
            Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
            return failed == 0 ? 0 : 1;
        }),
    ];

    private static int ShortWindowSensitivityFigureCommand(string[] args)
    {
        if (args.Length != 4) throw new ArgumentException("--short-window-sensitivity-figure <public-sensitivity-directory> <project-sensitivity-directory> <fresh-outdir>");
        string panelFolder = Path.GetFullPath(args[1]), projectFolder = Path.GetFullPath(args[2]), output = Path.GetFullPath(args[3]);
        if (Directory.Exists(output) || File.Exists(output)) throw new IOException("Choose a fresh sensitivity-figure output directory.");
        var inputs = new Dictionary<string, string>
        {
            ["public_sensitivity.json"] = Path.Combine(panelFolder, "calibration.json"), ["public_curve.csv"] = Path.Combine(panelFolder, "curve.csv"),
            ["public_input.json"] = Path.Combine(panelFolder, "input.json"),
            ["project_sensitivity.json"] = Path.Combine(projectFolder, "project_sensitivity.json"), ["project_curve.csv"] = Path.Combine(projectFolder, "project_curve.csv"),
            ["family_mean_sensitivity.csv"] = Path.Combine(projectFolder, "family_mean_sensitivity.csv"), ["family_run_sensitivity.csv"] = Path.Combine(projectFolder, "family_run_sensitivity.csv"),
        };
        var hashes = inputs.ToDictionary(p => p.Key, p => FileFingerprint.Sha256(p.Value), StringComparer.Ordinal);
        var panel = ReadSensitivityPanel(panelFolder);
        var project = JsonSerializer.Deserialize<ShortWindowProjectSensitivityResult>(File.ReadAllText(inputs["project_sensitivity.json"]), ShortWindowCalibration.JsonOptions)
            ?? throw new InvalidDataException("The project sensitivity study is empty.");
        ShortWindowSensitivityFigure.ValidateStudyCsv(panel, project, inputs["public_curve.csv"], inputs["project_curve.csv"], inputs["family_mean_sensitivity.csv"]);
        var guides = ShortWindowSensitivityFigure.FitStudies(panel, project);
        Directory.CreateDirectory(output);
        var files = new List<PublicationFigureFiles>();
        foreach (var (size, label) in new[] { (PublicationSize.SingleColumn, "85mm"), (PublicationSize.DoubleColumn, "175mm") })
        {
            var figure = ShortWindowSensitivityFigure.Build(panel, project, size, guides);
            figure.RegisterStudy("receipts", hashes);
            files.Add(PublicationFigureWriter.Write(figure, Path.Combine(output, "short_window_sensitivity_" + label)));
        }
        foreach (var input in inputs)
        {
            if (FileFingerprint.Sha256(input.Value) != hashes[input.Key]) throw new IOException("A sensitivity figure source changed during rendering.");
            File.Copy(input.Value, Path.Combine(output, input.Key));
        }
        File.WriteAllText(Path.Combine(output, "caption.txt"), ShortWindowSensitivityFigure.Caption(panel, project, PublicationSize.DoubleColumn), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(output, "method.txt"), panel.Method + "\n\n" + project.Method, new UTF8Encoding(false));
        foreach (var table in ShortWindowSensitivityFigure.FitTables(guides))
            File.WriteAllText(Path.Combine(output, table.FileName), table.Csv(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(output, "fit_study.json"), JsonSerializer.Serialize(new { Method = ShortWindowSensitivityFigure.LogisticGuideMethod, Series = guides }, ShortWindowCalibration.JsonOptions));
        File.WriteAllText(Path.Combine(output, "provenance.json"), JsonSerializer.Serialize(new
        {
            Command = "--short-window-sensitivity-figure", PublicStudy = panelFolder, ProjectStudy = projectFolder, Inputs = hashes, SourcesUnchanged = true,
            CoreAssemblySha256 = FileFingerprint.Sha256(typeof(ShortWindowSensitivityFigure).Assembly.Location),
            Selected = HomologyShortWindowEvidenceDefaults.Minimum, Question = .85, Figures = files, FitMethod = ShortWindowSensitivityFigure.LogisticGuideMethod,
        }, ShortWindowCalibration.JsonOptions));
        Console.WriteLine("Sensitivity figures: " + output);
        return 0;
    }

    private static void ShortWindowSensitivityFigureTests(string folder)
    {
        Directory.CreateDirectory(folder);
        var fixture = SensitivityProjectFixture(); var input = SensitivityInput();
        var panel = ShortWindowCalibration.RunSensitivity(input);
        var project = ShortWindowProjectSensitivity.Run(fixture.Project, fixture.Rows, fixture.Manifest,
            WithholdingLadder.Plan(fixture.Project, 1001, fixture.Manifest.TaxonLineages), panel);
        foreach (var size in new[] { PublicationSize.SingleColumn, PublicationSize.DoubleColumn })
        {
            var figure = ShortWindowSensitivityFigure.Build(panel, project, size);
            string svg = figure.BuildSvg(); var xml = XDocument.Parse(svg);
            Check("SB3b main Fig5 has the requested title " + size, xml.Descendants().Any(e => e.Name.LocalName == "title"
                && e.Value == "Choosing the minimum identity for short homology matches"));
            Check("SB3e split C and decision detail fit both print widths " + size, new[] { "A", "B", "C1", "C2", "D", "1% decision detail", "Filled: 0.89 selected. Open: 0.85." }
                .All(text => xml.Descendants().Any(e => e.Name.LocalName == "text" && e.Value == text)) && figure.HeightMm <= (size == PublicationSize.SingleColumn ? 285 : 215));
            Check("SB3b all panels show word-labelled controls after axis breaks " + size,
                xml.Descendants().Count(e => (string?)e.Attribute("data-control") == "exact only" && e.Value == "exact only") == 5
                && xml.Descendants().Count(e => (string?)e.Attribute("data-control") == "off" && e.Value == "off") == 5
                && xml.Descendants().Count(e => e.Name.LocalName == "text" && e.Value == "//") == 5
                && !xml.Descendants().Any(e => e.Name.LocalName == "text" && e.Value == "100" && (string?)e.Attribute("data-control") != null));
            Check("SB3 both requested cuts are semantically marked " + size, xml.Descendants().Any(e => (string?)e.Attribute("data-profile") == "selected" && (string?)e.Attribute("data-cut") == "0.89")
                && xml.Descendants().Any(e => (string?)e.Attribute("data-profile") == "question" && (string?)e.Attribute("data-cut") == "0.85"));
            var geometry = PublicationFigureGeometry.Check(figure);
            Check("SB3 native geometry and text contrast pass " + size, geometry.IsValid && geometry.TextContrasts.All(c => c.Ratio >= 4.5), string.Join("\n", geometry.Lines));
            string source = figure.SourceDataCsv("sensitivity.source_study.json");
            var values = PublicationFigureSourceData.Read(source);
            using var fullSource = JsonDocument.Parse(figure.SourceStudyJson());
            Check("SB3f C2 source requires a log candidate and records the fold gate " + size,
                fullSource.RootElement.GetProperty("studies").GetProperty("logistic_guides").GetProperty("Series").EnumerateArray()
                    .Where(g => g.GetProperty("Panel").GetString() == "2" && g.GetProperty("Group").GetString() == "wrong")
                    .All(g => g.GetProperty("Fit").GetProperty("Scale").GetString() == "log_rate" && g.GetProperty("Fit").GetProperty("Axis").GetString() == "log10"
                        && g.GetProperty("Fit").GetProperty("AllowedFoldError").GetDouble() == 1.5
                        && (g.GetProperty("Fit").GetProperty("Status").GetString() == "converged"
                            ? g.GetProperty("Fit").GetProperty("MaximumFoldError").GetDouble() <= 1.5 : g.GetProperty("Fit").GetProperty("Reason").GetString()!.Length > 0)));
            Check("SB3e public drawing uses only the selection basis and retains all-population source " + size,
                !values.Any(r => r["series_or_family"].Contains(":all", StringComparison.Ordinal))
                && fullSource.RootElement.GetProperty("studies").GetProperty("public").GetProperty("Curve").EnumerateArray().Any(p => p.GetProperty("Population").GetString() == "all"));
            Check("SB3e measured cuts are dots and the what-if has no point marks " + size,
                xml.Descendants().Any(e => e.Name.LocalName == "circle" && (string?)e.Attribute("data-point-kind") == "measured")
                && !xml.Descendants().Any(e => (string?)e.Attribute("data-point-series") == "lowered_gate")
                && panel.Curve.Where(p => p.Series == "stored_gate" && p.Population == "homology_needed" && p.Rule?.Form == HomologyShortWindowEvidenceForm.ShortWindowIdentity && p.AcceptedWrongFraction.HasValue)
                    .All(p => values.Any(r => r["panel"] == "0" && r["series_or_family"] == "stored_gate:homology_needed" && r["x_or_category"] == p.Rule!.Minimum.ToString("R", System.Globalization.CultureInfo.InvariantCulture))));
            var insetRows = values.Where(r => r["panel"] == "A detail").ToArray();
            var insetMarks = insetRows.SelectMany(r => XDocument.Parse("<g>" + r["drawing_svg"] + "</g>").Descendants()).ToArray();
            Check("SB3e inset has measured labels and no fitted or edge artifacts " + size,
                !insetRows.Any(r => r["source_study"] == "logistic_guides")
                && !insetMarks.Any(e => (string?)e.Attribute("data-curve-kind") == "step" && (string?)e.Attribute("data-cut-from") == "0.875" && (string?)e.Attribute("data-cut-to") == "0.875")
                && panel.Curve.Where(p => p.Series == "stored_gate" && p.Population == "homology_needed" && p.Rule?.Minimum is .88 or .89 && p.AcceptedWrongFraction * 100 is >= .8 and <= 1.2)
                    .All(p => xml.Descendants().Any(e => (string?)e.Attribute("data-point-label-cut") == p.Rule!.Minimum.ToString("R", System.Globalization.CultureInfo.InvariantCulture)))
                && insetMarks.Count(e => e.Name.LocalName == "text" && (string?)e.Attribute("data-identity-fraction") != null) == 3);
            Check("SB3e empty exact-only slot explains the model reason and plain legend has no weight jargon " + size,
                figure.Caption.Contains("No accepted credits", StringComparison.Ordinal)
                && !xml.Descendants().Any(e => e.Name.LocalName == "text" && (e.Value == "NA" || e.Value.Contains("thin = all", StringComparison.Ordinal)))
                && xml.Descendants().Any(e => e.Name.LocalName == "text" && e.Value == "Ink: recovery. Red: wrong-family error.")
                && xml.Descendants().Any(e => e.Name.LocalName == "text" && e.Value == "0 at every cut") == project.Points.All(p => p.LargestFamilyChangePoints == 0));
            bool Colour(string[] fields, string expected) => values.Where(r => fields.Any(field => r["source_field"].EndsWith(field, StringComparison.Ordinal)))
                .SelectMany(r => XDocument.Parse("<g>" + r["drawing_svg"] + "</g>").Descendants())
                .Where(e => e.Name.LocalName is "line" or "path" or "circle").All(e =>
                    (string?)e.Attribute("stroke") == expected || (string?)e.Attribute("stroke") is null or "none" && (string?)e.Attribute("fill") == expected);
            Check("SB3b recovery is ink and every error is leak red " + size,
                Colour(new[] { ".RecoveryFraction", ".GenusRecoveryPercent" }, FamilyColours.PublicationInk)
                && Colour(new[] { ".AcceptedWrongFraction", ".GenusWrongPercent" }, FamilyColours.PublicationLeakAccent)
                && !FamilyColours.Palette.Any(colour => svg.Contains(colour, StringComparison.Ordinal)));
            Check("SB3b exact-only accepted error stays unavailable without accepted credits " + size,
                values.Any(r => r["panel"] == "A" && r["x_or_category"] == "exact only" && r["source_study"] == "public" && r["value"] == ""));
            Check("SB3 source data redraws every plotted value exactly " + size, PublicationFigureSourceData.ReplotSvg(source) == svg
                && PublicationFigureSourceData.Read(source).Any(r => r["source_study"] == "public")
                && PublicationFigureSourceData.Read(source).Any(r => r["source_study"] == "project"));
            Check("SB3d fitted guide samples replay and measured marks stay on top " + size,
                values.Any(r => r["source_study"] == "logistic_guides" && r["source_field"].Contains(".Samples[", StringComparison.Ordinal))
                && xml.Descendants().Where(e => (string?)e.Attribute("data-profile") == "selected").All(e =>
                    e.ElementsBeforeSelf().Any(p => p.Name.LocalName == "line"))
                && figure.Caption.Contains("fitted guides", StringComparison.OrdinalIgnoreCase) && figure.Caption.Contains("discrete", StringComparison.OrdinalIgnoreCase)
                && figure.Caption.Contains("loosest measured", StringComparison.OrdinalIgnoreCase));
            var grid = ShortWindowSensitivityFigure.DeriveIdentityGrid(input.MinimumHomologyLength, HomologyShortWindowEvidenceOptions.ShortWindowMaximumLength);
            var stepped = xml.Descendants().Where(e => (string?)e.Attribute("data-curve-kind") == "step").ToArray();
            var logistic = xml.Descendants().Where(e => (string?)e.Attribute("data-curve-kind") == "logistic").ToArray();
            var breaks = xml.Descendants().Where(e => (string?)e.Attribute("data-curve-kind") == "logistic-break").ToArray();
            double Cut(XElement e, string name) => double.Parse(e.Attribute(name)!.Value, System.Globalization.CultureInfo.InvariantCulture);
            Check("SB3d step changes only at derived identities inside the zone " + size, grid.ThresholdIdentities.Count > 1 && stepped.Length > 0
                && stepped.All(e => Cut(e, "data-cut-from") >= grid.ThresholdIdentities[0].Value && Cut(e, "data-cut-to") <= grid.ThresholdIdentities[^1].Value)
                && stepped.Where(e => Cut(e, "data-cut-from") == Cut(e, "data-cut-to")).All(e => grid.Identities.Any(p => p.Value == Cut(e, "data-cut-from"))));
            Check("SB3d logistic gap and breaks use derived zone ends " + size, grid.ThresholdIdentities.Count > 1 && logistic.Length > 0 && breaks.Length > 0
                && logistic.All(e => Cut(e, "data-cut-to") <= grid.ThresholdIdentities[0].Value || Cut(e, "data-cut-from") >= grid.ThresholdIdentities[^1].Value)
                && breaks.All(e => new[] { grid.ThresholdIdentities[0].Value, grid.ThresholdIdentities[^1].Value }.Contains(Cut(e, "data-cut-from")))
                && grid.ThresholdIdentities.All(p => xml.Descendants().Any(e => (string?)e.Attribute("data-identity-fraction") == p.Fraction)));
            Check("SB3d fitted crossing is source only and exact note is visible " + size,
                !xml.Descendants().Any(e => e.Name.LocalName == "text" && e.Value.Contains("Fitted 1%", StringComparison.OrdinalIgnoreCase))
                && string.Join(" ", xml.Descendants().Where(e => (string?)e.Attribute("data-step-note") == "true").Select(e => e.Value))
                    == "Windows of ≤10 residues take only the marked identities; the curve is cut there and the measured steps are shown.");
            var sourceRows = PublicationFigureSourceData.Read(source);
            Check("SB3 the first plotted point has source data " + size, sourceRows.Any(r => r["x_or_category"] == "0.5"));
            Check("SB3 panel D retains available run support " + size,
                sourceRows.Any(r => r["panel"] == "3" && r["source_study"] == "project" && r["n"].Length > 0));
            Check("SB3 caption names the fixed criterion, peptide base and second parameter " + size, figure.Caption.Length <= 1200
                && new[] { "before outcomes", "<=1%", "I/L peptides", "second parameter", "0.85", "0.89" }.All(s => figure.Caption.Contains(s, StringComparison.Ordinal)));
        }
        var logProject = JsonSerializer.Deserialize<ShortWindowProjectSensitivityResult>(JsonSerializer.Serialize(project, ShortWindowCalibration.JsonOptions), ShortWindowCalibration.JsonOptions)!;
        foreach (var point in logProject.Points)
        {
            point.GenusWrongPercent = point.Cut.Minimum switch { .5 => .001, .85 => .01, .89 => .1, 1 => 1, _ => 0 };
            point.GenusRecoveryPercent = point.Cut.Control == "exact_only" ? 40 : 75;
            point.LargestFamilyChangePoints = 0;
        }
        var logFigure = ShortWindowSensitivityFigure.Build(panel, logProject, PublicationSize.DoubleColumn);
        var logXml = XDocument.Parse(logFigure.BuildSvg());
        var logDots = logXml.Descendants().Where(e => e.Name.LocalName == "circle" && (string?)e.Attribute("data-point-panel") == "C2").ToArray();
        double DotY(double cut) => double.Parse(logDots.Single(e => (string?)e.Attribute("data-point-cut") == cut.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Attribute("cy")!.Value, System.Globalization.CultureInfo.InvariantCulture);
        Check("SB3e C2 displays equal log decades at equal distances and sources zero separately", logDots.Length >= 4
            && logXml.Descendants().Where(e => (string?)e.Attribute("data-y-panel") == "C1").All(e => double.Parse(e.Attribute("data-y-value")!.Value, System.Globalization.CultureInfo.InvariantCulture) >= 40)
            && Math.Abs((DotY(.5) - DotY(.85)) - (DotY(.85) - DotY(.89))) < 1e-8
            && Math.Abs((DotY(.85) - DotY(.89)) - (DotY(.89) - DotY(1))) < 1e-8
            && logXml.Descendants().Any(e => (string?)e.Attribute("data-zero-rail") == "true")
            && logXml.Descendants().Any(e => e.Name.LocalName == "text" && e.Value == "0" && (string?)e.Attribute("data-zero-rail") == "true")
            && logXml.Descendants().Any(e => e.Name.LocalName == "text" && e.Value == "0 at every cut")
            && !logFigure.BuildSvg().Contains("NaN", StringComparison.Ordinal)
            && PublicationFigureSourceData.ReplotSvg(logFigure.SourceDataCsv("log.source_study.json")) == logFigure.BuildSvg());
        var detailPanel = JsonSerializer.Deserialize<ShortWindowCalibrationResult>(JsonSerializer.Serialize(panel, ShortWindowCalibration.JsonOptions), ShortWindowCalibration.JsonOptions)!;
        foreach (var point in detailPanel.Curve.Where(p => p.Series == "stored_gate" && p.Population == "homology_needed" && p.Rule?.Minimum is .88 or .89))
        { point.OtherFamily = point.Rule!.Minimum == .88 ? 1.02m : .93m; point.SameFamily = 100 - point.OtherFamily; }
        var detailXml = XDocument.Parse(ShortWindowSensitivityFigure.Build(detailPanel, project, PublicationSize.DoubleColumn).BuildSvg());
        Check("SB3e inset value labels are measured percentages rather than fitted values", detailXml.Descendants().Any(e => (string?)e.Attribute("data-point-label-cut") == "0.88" && e.Value == "1.02%")
            && detailXml.Descendants().Any(e => (string?)e.Attribute("data-point-label-cut") == "0.89" && e.Value == "0.93%"));
        string publicFolder = Path.Combine(folder, "public-" + Guid.NewGuid().ToString("N")); ShortWindowCalibration.Write(input, panel, publicFolder);
        string projectFolder = Path.Combine(folder, "project-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(projectFolder);
        File.WriteAllText(Path.Combine(projectFolder, "project_sensitivity.json"), JsonSerializer.Serialize(project, ShortWindowCalibration.JsonOptions));
        WriteProjectSensitivityTables(project, projectFolder);
        string publicBefore = FileFingerprint.Sha256(Path.Combine(publicFolder, "calibration.json")), projectBefore = FileFingerprint.Sha256(Path.Combine(projectFolder, "project_sensitivity.json"));
        string output = Path.Combine(folder, "native-" + Guid.NewGuid().ToString("N"));
        Check("SB3 native producer exports both print widths, captions, keys and source data", ShortWindowSensitivityFigureCommand(new[]
            { "--short-window-sensitivity-figure", publicFolder, projectFolder, output }) == 0 && new[] { "85mm", "175mm" }.All(width =>
                new[] { ".svg", ".png", ".pdf", ".caption.txt", ".label_key.txt", ".source_data.csv", ".source_study.json", ".geometry.txt" }
                    .All(extension => File.Exists(Path.Combine(output, "short_window_sensitivity_" + width + extension)))));
        Check("SB3 native producer preserves all input studies", publicBefore == FileFingerprint.Sha256(Path.Combine(publicFolder, "calibration.json"))
            && projectBefore == FileFingerprint.Sha256(Path.Combine(projectFolder, "project_sensitivity.json")));
        Check("SB3d producer retains parameters, residuals and every fitted sample", new[] { "fit_parameters.csv", "fit_residuals.csv", "fit_curve_points.csv", "fit_study.json" }
            .All(name => File.Exists(Path.Combine(output, name))));
        var exportedPoints = PublicationFigureSourceData.Read(File.ReadAllText(Path.Combine(output, "fit_curve_points.csv")))
            .Select(r => r["cut"] + "=" + r["fitted_percent"]).ToHashSet(StringComparer.Ordinal);
        Check("SB3d every rendered fitted coordinate appears in fit_curve_points.csv",
            !PublicationFigureSourceData.Read(File.ReadAllText(Path.Combine(output, "short_window_sensitivity_175mm.source_data.csv")))
                .Any(r => r["source_study"] == "logistic_guides" && !exportedPoints.Contains(r["x_or_category"] + "=" + r["value"])));
        Check("SB3 native producer refuses completed output", Throws<IOException>(() => ShortWindowSensitivityFigureCommand(new[]
            { "--short-window-sensitivity-figure", publicFolder, projectFolder, output })));
        var guarded = JsonSerializer.Deserialize<ShortWindowProjectSensitivityResult>(JsonSerializer.Serialize(project), ShortWindowCalibration.JsonOptions)!;
        guarded.Points[0].Families[0] = guarded.Points[0].Families[0] with { Label = "=Synthetic family" };
        string guardedFolder = Path.Combine(folder, "guarded-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(guardedFolder);
        File.WriteAllText(Path.Combine(guardedFolder, "project_sensitivity.json"), JsonSerializer.Serialize(guarded, ShortWindowCalibration.JsonOptions));
        WriteProjectSensitivityTables(guarded, guardedFolder);
        Check("SB3 accepts native spreadsheet-guarded family text", !Throws<InvalidDataException>(() => ShortWindowSensitivityFigure.ValidateStudyCsv(
            panel, guarded, Path.Combine(publicFolder, "curve.csv"), Path.Combine(projectFolder, "project_curve.csv"), Path.Combine(guardedFolder, "family_mean_sensitivity.csv"))));
        void ChangeFirst(string path, string before, string after)
        {
            string text = File.ReadAllText(path); int at = text.IndexOf(before, StringComparison.Ordinal);
            if (at < 0) throw new InvalidDataException("Expected CSV cell not found: " + before);
            File.WriteAllText(path, text.Remove(at, before.Length).Insert(at, after));
        }
        ChangeFirst(Path.Combine(publicFolder, "curve.csv"), ",0.89,", ",0.8901,");
        Check("SB3 refuses a public CSV that disagrees with its study JSON", Throws<InvalidDataException>(() => ShortWindowSensitivityFigureCommand(new[]
            { "--short-window-sensitivity-figure", publicFolder, projectFolder, Path.Combine(folder, "public-csv-mismatch-" + Guid.NewGuid().ToString("N")) })));
        ChangeFirst(Path.Combine(projectFolder, "project_curve.csv"), ",0.89,", ",0.8901,");
        Check("SB3 refuses a project CSV that disagrees with its study JSON", Throws<InvalidDataException>(() => ShortWindowSensitivityFigureCommand(new[]
            { "--short-window-sensitivity-figure", publicFolder, projectFolder, Path.Combine(folder, "project-csv-mismatch-" + Guid.NewGuid().ToString("N")) })));
        var mismatch = JsonSerializer.Deserialize<ShortWindowProjectSensitivityResult>(JsonSerializer.Serialize(project), ShortWindowCalibration.JsonOptions)!;
        mismatch.PublicStudyInputSha256 = "different";
        Check("SB3 refuses studies using different public inputs", Throws<InvalidDataException>(() => ShortWindowSensitivityFigure.Build(panel, mismatch, PublicationSize.DoubleColumn)));
        var partial = JsonSerializer.Deserialize<ShortWindowProjectSensitivityResult>(JsonSerializer.Serialize(project), ShortWindowCalibration.JsonOptions)!;
        foreach (var point in partial.Points) point.GenusRecoveryPercent = null;
        string partialSvg = ShortWindowSensitivityFigure.Build(panel, partial, PublicationSize.SingleColumn).BuildSvg();
        Check("SB3 missing recovery names both gate series beside retained wrong-family values",
            partialSvg.Contains("stored_gate recovery unavailable", StringComparison.OrdinalIgnoreCase)
            && partialSvg.Contains("lowered_gate recovery unavailable", StringComparison.OrdinalIgnoreCase));
        foreach (var point in project.Points) { point.GenusRecoveryPercent = null; point.GenusWrongPercent = null; point.GenusRuns = 0; }
        Check("SB3 unsupported genus values are shown as unavailable", ShortWindowSensitivityFigure.Build(panel, project, PublicationSize.SingleColumn).BuildSvg().Contains(">Unavailable</text>", StringComparison.Ordinal));
        Console.WriteLine("SB3 synthetic figures: " + output);
    }
}
