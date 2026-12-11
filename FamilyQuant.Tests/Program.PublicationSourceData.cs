using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> PublicationSourceCommands() =>
    [new("--replot-publication-figure", 10, TestCommandPhase.Raw,
        args => args.Length > 0 && args[0] == "--replot-publication-figure", (args, _) => ReplotPublicationFigure(args)),
     new("--test-publication-source-data", 10, TestCommandPhase.Raw,
        args => args.Length > 0 && args[0] == "--test-publication-source-data", (_, _) =>
        {
            PublicationSourceDataTests();
            Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
            return failed == 0 ? 0 : 1;
        })];

    private static int ReplotPublicationFigure(string[] args)
    {
        if (args.Length is not (3 or 4)) throw new ArgumentException("Use --replot-publication-figure <source_data.csv> <fresh-basename> [dpi].");
        int dpi = args.Length == 4 ? int.Parse(args[3], CultureInfo.InvariantCulture) : 300;
        var figure = PublicationFigure.FromSourceData(File.ReadAllText(args[1]));
        var files = PublicationFigureWriter.Write(figure, args[2], dpi);
        Console.WriteLine("Replotted from source CSV without a project or recomputation: " + files.Svg);
        return 0;
    }

    private static void PublicationSourceDataTests()
    {
        EnsureApplication(); Section("FIGD source CSVs redraw native publication figures");
        string output = Path.Combine(Path.GetTempPath(), "FamilyQuant.FIGD.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(output);
        double Value(IReadOnlyDictionary<string, string> row) => double.Parse(row["value"], CultureInfo.InvariantCulture);
        IReadOnlyList<IReadOnlyDictionary<string, string>> Export(string name, PublicationFigure figure)
        {
            var files = PublicationFigureWriter.Write(figure, Path.Combine(output, name));
            string csv = File.ReadAllText(files.SourceData);
            var rows = PublicationFigureSourceData.Read(csv);
            Check(name + " export writes source data, study snapshot and label key", rows.Count > 0
                && File.Exists(files.SourceStudy) && File.Exists(files.LabelKey)
                && rows.All(row => row["source_study_file"] == Path.GetFileName(files.SourceStudy) && row["source_field"].Length > 0));
            var original = XElement.Parse(File.ReadAllText(files.Svg));
            var replot = XElement.Parse(PublicationFigureSourceData.ReplotSvg(csv));
            Check(name + " CSV alone redraws every original mark, label and coordinate", XNode.DeepEquals(original, replot));
            return rows;
        }

        var styled = new PublicationFigure(PublicationSize.SingleColumn, 18, "Synthetic run styles");
        styled.TextRuns(4, 14, new[] { new PublicationTextRun("Genus: "), new PublicationTextRun("Syntheticus", true), new PublicationTextRun(" label") }, 7);
        var styledXml = XElement.Parse(styled.BuildSvg());
        var styleRuns = styledXml.Descendants().Where(e => e.Name.LocalName == "tspan").ToArray();
        Check("PF3 shared text runs retain upright prefix and italic content without name inference", styleRuns.Length == 1
            && styleRuns[0].Attribute("font-style")?.Value == "italic" && styleRuns[0].Value == "Syntheticus"
            && styledXml.Elements().Single(e => e.Name.LocalName == "text").Attribute("font-style")?.Value == "normal"
            && styledXml.Value.Contains("Genus: Syntheticus label", StringComparison.Ordinal));
        _ = Export("styled-runs-85", styled);
        var reference = ReferenceFixture();
        var comparison = ReferenceComparisonStudy.Compare(reference.Reference, reference.Headline);
        var colours = new FamilyColours(); colours.Ensure(reference.Headline.Select(family => new FamilyColourRank(family.Key, family.HeadlinePercent)));
        var rc = Export("reference-175", ReferenceComparisonFigure.Build(new[] { comparison }, colours).Scene);
        Check("RC1 CSV holds native family values and pairwise overlap with n", rc.Any(row => row["series_or_family"] == "FamilyQuant"
            && row["x_or_category"] == "user:1" && Value(row) == 30)
            && rc.Any(row => row["x_or_category"] == "profile overlap" && Value(row) == 87 && row["n"] == "7"));

        var sharing = SharingFixture();
        PeptideSharingStudy.Store(sharing.Manifest, sharing.Rows, sharing.Project);
        var pu = Export("sharing-175", PeptideSharingPublication.Build(sharing.Manifest.PeptideSharing!, sharing.Project, PublicationSize.DoubleColumn));
        Check("PU1 CSV preserves hand-checked 10 versus 30 values and 100/3 ratio", pu.Any(row => row["panel"] == "A"
            && row["series_or_family"] == "Protein-unique" && row["x_or_category"] == "total" && Value(row) == 10)
            && pu.Any(row => row["panel"] == "A" && row["series_or_family"] == "Family-unique"
                && row["x_or_category"] == "total" && Value(row) == 30)
            && pu.Any(row => row["source_field"].EndsWith("RetainedPercent", StringComparison.Ordinal) && Math.Abs(Value(row) - 100d / 3) < 1e-12));

        WithholdingLadderResult Ladder(double first, double second, string rule)
        {
            var result = new WithholdingLadderResult { Method = rule, RuleKey = rule, Runs = new() { "r1", "r2" },
                Families = new() { new() { FamilyUserId = 1, Label = "Family Alpha (FA)", FullSignal = 200 } },
                Plan = new() { Steps = new() { new() { Index = 0, Label = "Full database", RemainingTargets = 4 },
                    new() { Index = 1, Label = "Species", WithheldTargets = 2, RemainingTargets = 2 } } } };
            foreach (var pair in new[] { ("r1", first), ("r2", second) })
            {
                result.Leak.Add(new() { Step = 0, Run = pair.Item1, FromFamily = 1, ToFamily = 1,
                    To = WithholdingDestination.Family(1), BaseSignal = 100, IdentifiedContained = 100 });
                result.Leak.Add(new() { Step = 1, Run = pair.Item1, FromFamily = 1, ToFamily = 1,
                    To = WithholdingDestination.Family(1), BaseSignal = 100, IdentifiedHomology = pair.Item2 });
                result.Leak.Add(new() { Step = 1, Run = pair.Item1, FromFamily = 1, To = WithholdingDestination.Unattributed,
                    BaseSignal = 100, IdentifiedHomology = 100 - pair.Item2 });
            }
            return result;
        }
        var units = new WithholdingFigureUnits(new[] { new WithholdingFigureUnit("user:1", "FA", "Family Alpha (FA)", FamilyColours.Palette[0], new HashSet<int> { 1 }) },
            new HashSet<int>(), "synthetic known answers");
        var before = Ladder(60, 80, "before"); var after = Ladder(20, 40, "after");
        var ko = Export("recovery-before-175", WithholdingLadderFigures.Recovery(before, units, PublicationSize.DoubleColumn));
        var koAfter = Export("recovery-after-175", WithholdingLadderFigures.Recovery(after, units, PublicationSize.DoubleColumn));
        Check("KO1 before/after CSVs keep 70 versus 30 with sample SD and n", ko.Any(row => row["source_study"] == "recovery"
            && row["x_or_category"] == "Species" && Value(row) == 70 && row["n"] == "2"
            && Math.Abs(double.Parse(row["error"], CultureInfo.InvariantCulture) - Math.Sqrt(200)) < 1e-12)
            && koAfter.Any(row => row["source_study"] == "recovery" && row["x_or_category"] == "Species" && Math.Abs(Value(row) - 30) < 1e-12));
        Check("KO1 every drawn route uses its actual fraction", ko.Any(row => row["panel"] == "C" && Value(row) == 70 && row["n"] == "2"));
        var map = Export("leak-before-175", WithholdingLadderFigures.LeakSteps(before, units, PublicationSize.DoubleColumn, _ => "FA"));
        var cells = map.Where(row => row["source_study"] == "leak_cells").ToArray();
        Check("map family abbreviation is drawn whole and matches its key", map.Any(row => row["drawn_label"] == "FA"));
        Check("KO1 maps export one row per cell, with exact 70,0,30 values", cells.Length == 3
            && cells.Select(Value).Zip(new[] { 70d, 0d, 30d }).All(pair => Math.Abs(pair.First - pair.Second) < 1e-12)
            && cells.All(row => row["element_ids"].Split(';').Length == 2 && row["n"] == "2"));
        var ruleGrid = Export("rule-grid-175", WithholdingLadderFigures.RuleComparison(before, after, units, 1, PublicationSize.DoubleColumn));
        var ruleCells = ruleGrid.Where(row => row["source_study"] == "rule_grid").ToArray();
        Check("before/after rule grid registers all ten displayed cells with n", ruleCells.Length == 10
            && ruleCells.All(row => row["n"] == "2" && row["element_ids"].Split(';').Length == 2)
            && ruleCells.Where(row => row["panel"] == "before").Select(Value).Zip(new[] { 70d, 0, 0, 30, 0 }).All(pair => Math.Abs(pair.First - pair.Second) < 1e-12)
            && ruleCells.Where(row => row["panel"] == "after").Select(Value).Zip(new[] { 30d, 0, 0, 70, 0 }).All(pair => Math.Abs(pair.First - pair.Second) < 1e-12));
        bool allCases = true;
        for (int index = 0; index < 10; index++)
        {
            var current = Ladder(index * 5, index * 5 + 10, "case-" + index);
            var grid = WithholdingLadderFigures.RuleComparison(before, current, units, 1, PublicationSize.DoubleColumn);
            var data = PublicationFigureSourceData.Read(grid.SourceDataCsv("rule-case.json"));
            allCases &= data.Any(row => row["panel"] == "after" && row["source_study"] == "rule_grid"
                && row["x_or_category"].EndsWith(" / Same", StringComparison.Ordinal) && Math.Abs(Value(row) - (index * 5 + 5)) < 1e-12);
        }
        Check("rule-grid source scopes retain each of ten different rule-case values", allCases);
        var pooledStudy = Ladder(60, 80, "pooled");
        pooledStudy.Families.Add(new() { FamilyUserId = 2, Label = "Family Beta (FB)", FullSignal = 200 });
        foreach (string run in pooledStudy.Runs)
        {
            pooledStudy.Leak.Add(new() { Step = 0, Run = run, FromFamily = 2, ToFamily = 2, To = WithholdingDestination.Family(2), BaseSignal = 100, IdentifiedContained = 100 });
            pooledStudy.Leak.Add(new() { Step = 1, Run = run, FromFamily = 2, ToFamily = 2, To = WithholdingDestination.Family(2), BaseSignal = 100, IdentifiedContained = 50 });
            pooledStudy.Leak.Add(new() { Step = 1, Run = run, FromFamily = 2, To = WithholdingDestination.Unattributed, BaseSignal = 100, IdentifiedHomology = 50 });
        }
        var pooledUnits = units with { Others = new HashSet<int> { 2 } };
        var pooledRows = PublicationFigureSourceData.Read(WithholdingLadderFigures.Recovery(pooledStudy, pooledUnits, PublicationSize.DoubleColumn).SourceDataCsv("pooled.json"));
        Check("pooled end-label provenance points to the pooled study with its n", pooledRows.Any(row => row["drawn_label"].StartsWith("other ", StringComparison.Ordinal)
            && row["source_study"] == "pooled_recovery" && Value(row) == 50 && row["n"] == "2"));

        var workflow = new PublicationFigure(PublicationSize.DoubleColumn, 40, "Synthetic workflow");
        workflow.RegisterStudy("settings", new { MinimumPoints = 5, IsotopeCount = 4 });
        workflow.Image(200, 20, 8, 8, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a0xsAAAAASUVORK5CYII="), "Synthetic screen icon");
        using (workflow.Source(new("1", "Quantify", "Minimum points", 5, "points per peak", "settings", "MinimumPoints")))
            workflow.Text(20, 30, "Minimum points per peak: 5", 8);
        using (workflow.Source(new("1", "Quantify", "Isotope ceiling", 4, "isotopes", "settings", "IsotopeCount")))
            workflow.Text(20, 50, "Isotope ceiling: 4", 8);
        var flow = Export("workflow-175", workflow);
        var settings = flow.Where(row => row["source_study"] == "settings").ToArray();
        Check("workflow numbers keep their source settings and units", settings.Select(Value).SequenceEqual(new[] { 5d, 4d })
            && settings[0]["unit"] == "points per peak" && settings[1]["source_field"] == "IsotopeCount");
        string workflowCsv = Path.Combine(output, "workflow-175.source_data.csv"), replay = Path.Combine(output, "workflow-replot");
        byte[] workflowBefore = File.ReadAllBytes(workflowCsv);
        Check("CSV-only command reexports the same SVG and fresh source sidecars", ReplotPublicationFigure(new[]
            { "--replot-publication-figure", workflowCsv, replay }) == 0
            && XNode.DeepEquals(XElement.Parse(File.ReadAllText(replay + ".svg")), XElement.Parse(workflow.BuildSvg()))
            && File.Exists(replay + ".source_data.csv") && workflowBefore.SequenceEqual(File.ReadAllBytes(workflowCsv)));

        var label = new PublicationFigure(PublicationSize.SingleColumn, 20, "Abbreviation key");
        Check("all 85 mm family labels use their approved abbreviation and full-name key", label.FamilyLabel("Family Alpha (FA)", "FA", 200, 7) == "FA"
            && label.LabelKeyText().Contains("FA = Family Alpha (FA)", StringComparison.Ordinal));
        label.Text(20, 25, label.FamilyLabel("Family Alpha (FA)", "FA", 200, 7), 7);
        var labelFiles = PublicationFigureWriter.Write(label, Path.Combine(output, "label-85"));
        Check("abbreviated print labels export their full English key in the caption and CSV", File.ReadAllText(labelFiles.Caption).Contains("FA = Family Alpha (FA)", StringComparison.Ordinal)
            && PublicationFigureSourceData.Read(File.ReadAllText(labelFiles.SourceData))[0]["label_key_json"].Contains("Family Alpha (FA)", StringComparison.Ordinal));
        var wideLabel = new PublicationFigure(PublicationSize.DoubleColumn, 20, "Width rule");
        Check("shared label-width rule keeps a full label only when it fits", wideLabel.FamilyLabel("Family Alpha (FA)", "FA", 200, 7) == "Family Alpha (FA)"
            && wideLabel.FamilyLabel("Family Alpha (FA)", "FA", 10, 7) == "FA");
        var uncertainty = new PublicationFigure(PublicationSize.DoubleColumn, 20, "IQR source contract");
        uncertainty.RegisterStudy("band", new { Median = 15, Lower = 12, Upper = 18, Count = 5 });
        using (uncertainty.Source(new("A", "band", "category", 15, "%", "band", "Median", N: 5, ErrorKind: "IQR", ErrorLow: 12, ErrorHigh: 18)))
            uncertainty.Line(20, 20, 40, 20, FamilyColours.PublicationInk);
        var interval = PublicationFigureSourceData.Read(uncertainty.SourceDataCsv("band.source_study.json")).Single();
        Check("shared source schema retains IQR bounds and n without inventing SD", interval["value"] == "15" && interval["error"] == ""
            && interval["error_kind"] == "IQR" && interval["error_low"] == "12" && interval["error_high"] == "18" && interval["n"] == "5");
        bool activeRefused = false;
        try { PublicationFigureSourceData.ReplotSvg(workflow.SourceDataCsv("settings.json").Replace("<text ", "<script ").Replace("</text>", "</script>")); }
        catch (InvalidDataException) { activeRefused = true; }
        Check("CSV replay refuses active SVG content", activeRefused);
        Console.WriteLine("FIGD synthetic source-data fixture: " + output);
    }
}
