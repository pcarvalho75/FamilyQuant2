using FamilyQuant.DeNovo;
using FamilyQuant.Evidence;
using FamilyQuant.Panels;
using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    private static void CompositionLocalization(FamilyClusterFile project, QuantManifest manifest, List<QuantRow> rows)
    {
        string Fold(string sequence) => DeNovoReconciler.NormalizeSequence(sequence).Replace('I', 'L');
        var segments = new List<LocalizedPeptideSegment>();
        foreach (var group in rows.GroupBy(row => (row.Side, Sequence: Fold(row.Sequence))))
        {
            var matches = project.MyExtendedFastaItems.Where(p => !SequenceLabels.IsDecoy(p.SequenceIdentifier) && Fold(p.Sequence).Contains(group.Key.Sequence, StringComparison.Ordinal)).ToArray();
            foreach (var protein in matches)
            {
                int start = Fold(protein.Sequence).IndexOf(group.Key.Sequence, StringComparison.Ordinal) + 1;
                segments.Add(new() { FamilyUserId = protein.UserID, ProteinIdentifier = protein.SequenceIdentifier,
                    Side = group.Key.Side, NormalizedSequence = group.Key.Sequence, MatchKind = PeptideLocalizationMatchKind.ExactContainment,
                    FamilyMembershipCount = matches.Select(p => p.UserID).Distinct().Count(), Signal = group.Sum(row => row.EnvelopeSum) / matches.Length,
                    Intervals = new() { new() { Start = start, End = start + group.Key.Sequence.Length - 1 } } });
            }
        }
        manifest.FamilyPeptideLocalization = new() { MembershipSha256 = FamilyStudyMembership.Fingerprint(project), Segments = segments };
    }

    private static void CompositionPublicationExportTests(string folder, string decoySummary)
    {
        var fixture = CompositionPublicationFixture();
        string source = Path.Combine(folder, "source"); Directory.CreateDirectory(source);
        string projectPath = Path.Combine(source, "computed.fqproj"), pu1 = Path.Combine(source, "pu1"); Directory.CreateDirectory(pu1);
        string moves = Path.Combine(source, "moves.csv"), decoys = Path.Combine(source, "decoys.txt");
        File.WriteAllText(moves, "Protein,Accession,Description,FromUserID,FromListRow,ToUserID,ToFamily,NewFamily,Rule,Reason\n"
            + "synthetic-1,synthetic-1,Alpha,99,old,1,Alpha,no,synthetic,Known move\n", new UTF8Encoding(false));
        File.WriteAllText(decoys, decoySummary, new UTF8Encoding(false));
        CompositionLocalization(fixture.Project, fixture.Manifest, fixture.Rows);
        fixture.Manifest.FamilySubclassParts = new() { MembershipSha256 = FamilyStudyMembership.Fingerprint(fixture.Project), Families = new()
        {
            new() { FamilyUserId = 4, FamilySignal = 100, Parts = new()
            {
                new() { PartKey = "snaclec", Label = "Snaclec", Signal = 50, ShareOfFamily = .5 },
                new() { PartKey = "true-lectin", Label = "True lectin", Signal = 30, ShareOfFamily = .3 },
                new() { IsUnresolved = true, Label = "Not resolved", Signal = 20, ShareOfFamily = .2 },
            } },
        } };
        ProjectStore.WriteFqproj(projectPath, fixture.Project, fixture.Rows, fixture.Manifest);
        string before = FileFingerprint.Sha256(projectPath);
        PeptideSharingStudy.Store(fixture.Manifest, fixture.Rows, fixture.Project, fixture.Mapping);
        var sharing = fixture.Manifest.PeptideSharing!;
        File.WriteAllText(Path.Combine(pu1, PeptideSharingReport.CsvFile), PeptideSharingReport.Csv(sharing, PeptideSharingReport.Labels(sharing, fixture.Project)), new UTF8Encoding(false));
        ProjectStore.WriteFqproj(Path.Combine(pu1, "peptide_sharing.fqproj"), fixture.Project, fixture.Rows, fixture.Manifest);
        fixture.Manifest.PeptideSharing = null;
        var inputs = CompositionFigureInputs.Read(fixture.Project, fixture.Rows, fixture.Manifest, pu1, moves, decoys,
            new CompositionInputReceipt("Project", projectPath, before, "Read"));
        var data = CompositionFigureData.Build(fixture.Project, fixture.Manifest, 2, inputs);
        var nativeColours = new FamilyColours(); nativeColours.Ensure(FamilyColours.Headline(fixture.Project, fixture.Manifest));
        Check("COMP1 family colours use the complete native headline ranking", data.AllFamilies.Where(row => row.Kind == "Family").All(row => row.Colour == nativeColours.Get(row.Key)));
        Check("COMP1 imported PU1 mean and sample SD are the stored series exactly", data.Closure.Take(5).All(row =>
        {
            var stored = sharing.Series.Single(s => s.Basis == "PSM and de novo" && s.Population == "Ion current" && !s.FamilyUserId.HasValue && s.Metric == row.Key);
            return row.Mean == stored.Mean && row.SampleSd == stored.SampleSd && row.Runs.All(run => stored.Runs.Single(s => s.Run == run.Run).Fraction == run.Fraction);
        }));
        Check("COMP1 consumes and hashes every used input including PU1 ownership copy", inputs.Receipts.Count == 5
            && inputs.Receipts.All(receipt => receipt.Sha256 == FileFingerprint.Sha256(receipt.File)));
        var moved = data.Closure.Single(row => row.Key == "CF1 moved (exactly owned subset)");
        Check("COMP1 exact moved ownership retains the whole protein1 signal on measured base", moved.Mean is double movedMean && Math.Abs(movedMean - .2) < 1e-12
            && moved.Runs.Select((row, i) => Math.Abs(row.Fraction!.Value - new[] { .25, .2, .15 }[i]) < 1e-12).All(value => value)
            && data.ExcludedOwnership.All(row => row.UnresolvedRepresentatives == 0));
        var decoy = data.Closure.Single(row => row.Unit == "PSMs");
        Check("COMP1 decoy line keeps global3PSMs and per-run current/mean/SD NA", decoy.Mean == null && decoy.SampleSd == null
            && decoy.Runs.Single(row => row.Run == "Across runs").Numerator == 3 && decoy.Runs.Where(row => row.Run != "Across runs").All(row => row.Numerator == null && row.Fraction == null));
        Check("COMP1 optional C keeps the explicit pooled50/30/20partition", data.Subclasses?.Parts.Select(part => part.Fraction).SequenceEqual(new[] { .5, .3, .2 }) == true);
        var wide = CompositionPublication.Build(data, PublicationSize.DoubleColumn);
        var narrow = CompositionPublication.Build(data, PublicationSize.SingleColumn);
        var orange = data.Rows.First(row => row.Kind == "Family" && row.Colour == FamilyColours.Palette[1]);
        var orangeGeometry = PublicationFigureGeometry.Check(wide);
        string orangeLabel = PublicationFigure.AbbreviationOf(orange.Label);
        Check("PF3-FIG3 a fitting orange family label stays inside its strip with readable ink", orangeGeometry.TextContrasts.Any(text =>
            text.Text.Contains(orangeLabel, StringComparison.Ordinal) && text.Background == orange.Colour && text.Ratio >= 4.5));
        Check("COMP1 both publication widths preserve the required de novo definition", wide.WidthMm == 175 && narrow.WidthMm == 85
            && wide.Caption.Contains(PeptideSharingStudy.DeNovoDefinition, StringComparison.Ordinal));
        Check("COMP1 shared85mm label rule gives abbreviation and full key", narrow.BuildSvg().Contains(">ALP</text>", StringComparison.Ordinal)
            && narrow.LabelKeyText().Contains("Alpha enzyme (ALP)", StringComparison.Ordinal)
            && wide.BuildSvg().Contains("Alpha enzyme (ALP)", StringComparison.Ordinal));
        foreach (var figure in new[] { narrow, wide })
        {
            string csv = figure.SourceDataCsv("synthetic.source_study.json");
            var drawn = PublicationFigureSourceData.Read(csv);
            Check("PF3-FIG3 shared measured-base segment uses the common neutral slate width" + figure.WidthMm,
                FamilyColours.PublicationSharedResidual == "#6B7A8F"
                && drawn.Any(row => row["panel"] == "B" && row["series_or_family"] == "Shared between families"
                    && row["element_types"] == "path" && row["drawing_svg"].Contains("fill=\"" + FamilyColours.PublicationSharedResidual + "\"", StringComparison.Ordinal)));
            Check("COMP1 source CSV exactly redraws width" + figure.WidthMm, PublicationFigureSourceData.ReplotSvg(csv) == figure.BuildSvg());
            Check("COMP1 every per-run dot is semantically sourced width" + figure.WidthMm,
                drawn.Where(row => row["element_types"] == "circle").All(row => row["source_study"] == "composition" && row["source_field"].Contains(".Runs[", StringComparison.Ordinal))
                && drawn.Count(row => row["element_types"] == "circle") == data.Rows.Where(row => row.Kind != "Contaminants").Sum(row => row.Runs.Count(run => run.Fraction.HasValue)));
            Check("COMP1 sample SD and CV are registered in percentage units width" + figure.WidthMm,
                drawn.Any(row => row["error_kind"] == "sample SD" && double.TryParse(row["error"], NumberStyles.Float, CultureInfo.InvariantCulture, out double error) && Math.Abs(error - 10) < 1e-10)
                && drawn.Any(row => row["x_or_category"] == "CV" && double.TryParse(row["value"], NumberStyles.Float, CultureInfo.InvariantCulture, out double cv) && Math.Abs(cv - 25) < 1e-10));
        }
        CompositionPf2Tests(data, wide, narrow);
        string output = Path.Combine(folder, "full-export");
        CompositionFigureExport(new[] { "--composition-figure", projectPath, output, "--pu1", pu1, "--cf1-moves", moves, "--decoys", decoys, "--top", "2",
            "--title", "Venom composition by protein family" });
        Check("PF2-FIG3 the command's --title reaches panel A at both widths", new[] { "85", "175" }.All(width =>
            File.ReadAllText(Path.Combine(output, "composition_" + width + "mm.svg")).Contains(">Venom composition by protein family</text>", StringComparison.Ordinal)));
        Check("COMP1 exact producer leaves project and optional inputs byte-identical", FileFingerprint.Sha256(projectPath) == before
            && inputs.Receipts.All(receipt => receipt.Sha256 == FileFingerprint.Sha256(receipt.File)));
        Check("COMP1 exact producer writes both widths with shared source artifacts", new[] { "85", "175" }.All(width =>
            new[] { ".svg", ".png", ".pdf", ".geometry.txt", ".source_data.csv", ".source_study.json", ".caption.txt", ".label_key.txt" }
                .All(extension => File.Exists(Path.Combine(output, "composition_" + width + "mm" + extension)))));
        var closure = ReportCsvTable.Build("check", "", File.ReadAllText(Path.Combine(output, "closure.csv")), "", "bucket", "statistic", "run", "value", "value_fraction", "sample_sd_fraction");
        var labels = data.Closure.Take(5).Select(row => row.Label).ToHashSet(StringComparer.Ordinal);
        Check("COMP1 printed closure equals native PU1 to the final6digits", data.Closure.Take(5).All(row =>
            closure.Rows.Single(cells => cells[0] == row.Label && cells[1] == "Run mean")[3] == row.DisplayMean)
            && closure.Rows.Where(row => labels.Contains(row[0])).GroupBy(row => (row[1], row[2]))
                .All(group => group.Sum(row => decimal.Parse(row[3], CultureInfo.InvariantCulture)) == 100));
        Check("COMP1 CV.csv retains all five native families", ReportCsvTable.Build("cv-check", "", File.ReadAllText(Path.Combine(output, "cv.csv")), "").Rows.Count == 5);
        Check("COMP1 workbook closure cells retain the CSV's exact native fractions", CompositionWorkbookClosure(Path.Combine(output, "composition_tables.xlsx"), data));
        bool refused = false;
        try { CompositionFigureExport(new[] { "--composition-figure", projectPath, output }); } catch (IOException) { refused = true; }
        Check("COMP1 refuses a nonfresh output directory", refused);
        var mismatched = JsonSerializer.Deserialize<QuantManifest>(JsonSerializer.Serialize(fixture.Manifest))!;
        var plus = mismatched.FamilyRunShares!.Families.Single(row => row.FamilyUserId == 1).Runs[0];
        var minus = mismatched.FamilyRunShares.Families.Single(row => row.FamilyUserId == 2).Runs[0];
        plus.Signal += 1; plus.ShareOfAssignedSignal += .01; minus.Signal -= 1; minus.ShareOfAssignedSignal -= .01;
        Check("COMP1 same global totals cannot hide a different per-family PU1 study", Throws<InvalidDataException>(() =>
            CompositionFigureData.Build(fixture.Project, mismatched, 2, inputs)));
        string missing = Path.Combine(folder, "missing-export");
        CompositionFigureExport(new[] { "--composition-figure", projectPath, missing, "--top", "2" });
        var absent = ReportCsvTable.Build("missing", "", File.ReadAllText(Path.Combine(missing, "closure.csv")), "", "value", "reason");
        Check("COMP1 absent optional files export NA with reasons rather than zero", absent.Rows.All(row => row[0] == "NA" && row[1].Length > 0));
        Check("COMP1 absent ownership renders NA rather than zero representatives", File.ReadAllText(Path.Combine(missing, "composition_85mm.svg")).Contains("Excluded ownership: NA representatives", StringComparison.Ordinal));
        CompositionAmbiguousOwnershipTest(Path.Combine(folder, "ambiguous"), decoySummary);
        CompositionConflictTest(Path.Combine(folder, "conflict"));
        fixture.Manifest.FamilyRunShares!.Families.Single(row => row.FamilyUserId == 1).Runs[1].IdentifiedSignal = null;
        var legacy = CompositionFigureData.Build(fixture.Project, fixture.Manifest, 2);
        Check("COMP1 legacy missing side signal preserves total and makes split unavailable", legacy.Rows.Single(row => row.FamilyIds.SequenceEqual(new[] { 1 })).Mean == data.Rows[0].Mean
            && legacy.Rows.Single(row => row.FamilyIds.SequenceEqual(new[] { 1 })).IdentifiedMean == null);
        fixture.Manifest.FamilySubclassParts!.Families[0].FamilySignal *= 2;
        foreach (var part in fixture.Manifest.FamilySubclassParts.Families[0].Parts) part.Signal *= 2;
        Check("COMP1 subclass partition must match its native pooled parent signal", CompositionFigureData.Build(fixture.Project, fixture.Manifest, 2).Subclasses == null);
        fixture.Manifest.FamilySubclassParts.Families[0].FamilySignal /= 2;
        foreach (var part in fixture.Manifest.FamilySubclassParts.Families[0].Parts) part.Signal /= 2;
        fixture.Manifest.FamilySubclassParts!.Families[0].Parts.RemoveAt(2);
        var unresolvedC = CompositionFigureData.Build(fixture.Project, fixture.Manifest, 2);
        Check("COMP1 unclean subclass partition is omitted; the figure never draws panel C and the method notes keep the reason", unresolvedC.Subclasses == null
            && !CompositionPublication.Caption(unresolvedC).Contains("Panel C", StringComparison.Ordinal)
            && !CompositionPublication.Build(unresolvedC, PublicationSize.DoubleColumn).BuildSvg().Contains("subclass", StringComparison.OrdinalIgnoreCase)
            && CompositionPublication.MethodNotes(unresolvedC).Contains("Panel C omitted:", StringComparison.Ordinal));
        bool invalidTop = false;
        try { CompositionFigureExport(new[] { "--composition-figure", projectPath, Path.Combine(folder, "bad-top"), "--top", "0" }); } catch (ArgumentException) { invalidTop = true; }
        Check("COMP1 command refuses invalid top N before producing output", invalidTop);
        var stale = CompositionPublicationFixture(); stale.Project.MyExtendedFastaItems[0].UserID = 90;
        Check("COMP1 refuses stale membership", Throws<InvalidOperationException>(() => CompositionFigureData.Build(stale.Project, stale.Manifest)));
        string unknownTotal = Path.Combine(source, "unknown-total.txt");
        File.WriteAllText(unknownTotal, decoySummary.Replace("TotalSpectra 100", "TotalSpectra ?"), new UTF8Encoding(false));
        Check("COMP1 native optional TotalSpectra stays unavailable rather than zero", CompositionFigureInputs.ReadDecoys(unknownTotal).TotalSpectra == null);
        CompositionOnePercentTest();
    }

    private static void CompositionAmbiguousOwnershipTest(string folder, string decoySummary)
    {
        Directory.CreateDirectory(folder); var fixture = CompositionPublicationFixture();
        fixture.Project.MyExtendedFastaItems.Add(new FastaItemExtended { UserID = 1, SequenceIdentifier = "synthetic-1b", Sequence = "ACDEFGHIK", Description = "Alpha enzyme (ALP)" });
        var mapping = FamilyEnvelopeQuant.BuildAttributionFromCuration(fixture.Rows, fixture.Project, new Homology.HomologyOptions { MinIdentity = 1, BestScoreOnly = true });
        fixture.Manifest.FamilyRunShares = FamilyCompositionStudy.BuildRunShares(FamilyEnvelopeQuant.AttributePeptides(FamilyEnvelopeQuant.PreparePeptides(fixture.Rows), mapping));
        CompositionLocalization(fixture.Project, fixture.Manifest, fixture.Rows);
        PeptideSharingStudy.Store(fixture.Manifest, fixture.Rows, fixture.Project, mapping);
        File.WriteAllText(Path.Combine(folder, PeptideSharingReport.CsvFile), PeptideSharingReport.Csv(fixture.Manifest.PeptideSharing!, PeptideSharingReport.Labels(fixture.Manifest.PeptideSharing!, fixture.Project)), new UTF8Encoding(false));
        string moves = Path.Combine(folder, "moves.csv"), decoys = Path.Combine(folder, "decoys.txt");
        File.WriteAllText(moves, "Protein,Accession,Description,FromUserID,FromListRow,ToUserID,ToFamily,NewFamily,Rule,Reason\nsynthetic-1,synthetic-1,Alpha,99,old,1,Alpha,no,synthetic,Known move\n", new UTF8Encoding(false));
        File.WriteAllText(decoys, decoySummary, new UTF8Encoding(false));
        var inputs = CompositionFigureInputs.Read(fixture.Project, fixture.Rows, fixture.Manifest, folder, moves, decoys);
        var data = CompositionFigureData.Build(fixture.Project, fixture.Manifest, 2, inputs);
        var moved = data.Closure.Single(row => row.Key == "CF1 moved (exactly owned subset)");
        Check("COMP1 ambiguous protein ownership is excluded without dividing signal", moved.Mean is double mean && Math.Abs(mean - (.1 + .1 + .09) / 3) < 1e-12);
        Check("COMP1 reports three ambiguous moved candidates as representative counts", data.ExcludedOwnership.Sum(row => row.UnresolvedRepresentatives) == 3
            && data.ExcludedOwnership.Sum(row => row.AmbiguousMovedCandidates) == 3);
        Check("COMP1 moved subset stays within family current in every run", moved.Runs.All(row => row.Numerator <= data.Closure[0].Runs.Single(r => r.Run == row.Run).Numerator));
        string original = File.ReadAllText(Path.Combine(folder, PeptideSharingReport.CsvFile));
        string mismatch = Path.Combine(folder, "mismatched"); Directory.CreateDirectory(mismatch);
        File.WriteAllText(Path.Combine(mismatch, PeptideSharingReport.CsvFile), original.Replace("\"200\"", "\"201\""), new UTF8Encoding(false));
        Check("COMP1 refuses a PU1 partition on a different measured base", Throws<InvalidDataException>(() =>
            CompositionFigureData.Build(fixture.Project, fixture.Manifest, 2, CompositionFigureInputs.Read(fixture.Project, fixture.Rows, fixture.Manifest, mismatch))));
    }

    private static void CompositionConflictTest(string folder)
    {
        Directory.CreateDirectory(folder);
        var project = new FamilyClusterFile { FamilyPanel = new() { Families = new()
        {
            new() { Key = "alpha", DisplayName = "Alpha (ALP)" }, new() { Key = "beta", DisplayName = "Beta (BET)" },
        } }, MyExtendedFastaItems = new()
        {
            new() { SequenceIdentifier = "conflict-a", UserID = 1, Sequence = "AAAAAAAKDDDDDDDK" },
            new() { SequenceIdentifier = "conflict-b", UserID = 1, Sequence = "CCCCCCCK" },
            new() { SequenceIdentifier = "normal-d", UserID = 2, Sequence = "DDDDDDDK" },
            new() { SequenceIdentifier = "normal-e", UserID = 2, Sequence = "EEEEEEEK" },
        } };
        project.PanelProteinAssignments = project.MyExtendedFastaItems.Select((p, i) => new PanelProteinAssignment
        { ProteinIndex = i, Identifier = p.SequenceIdentifier, FamilyUserId = p.UserID, IsApplied = true, PanelFamilyKey = i == 1 ? "beta" : "alpha" }).ToList();
        MakePanelAssignmentsCurrent(project, new EvidenceClassificationOptions());
        var rows = new[] { Qr("identified", "r1", 1, 2, "AAAAAAAK", 20, 20), Qr("identified", "r1", 2, 2, "CCCCCCCK", 10, 10),
            Qr("identified", "r1", 3, 2, "DDDDDDDK", 50, 50), Qr("identified", "r1", 4, 2, "EEEEEEEK", 20, 20) }.ToList();
        var mapping = FamilyEnvelopeQuant.BuildAttributionFromCuration(rows, project);
        var manifest = new QuantManifest { FamilyRunShares = FamilyCompositionStudy.BuildRunShares(FamilyEnvelopeQuant.AttributePeptides(FamilyEnvelopeQuant.PreparePeptides(rows), mapping)) };
        var study = PeptideSharingStudy.Build(rows, manifest, project, mapping);
        File.WriteAllText(Path.Combine(folder, PeptideSharingReport.CsvFile), PeptideSharingReport.Csv(study, PeptideSharingReport.Labels(study, project)), new UTF8Encoding(false));
        var data = CompositionFigureData.Build(project, manifest, 2, CompositionFigureInputs.Read(project, rows, manifest, folder));
        Check("COMP1 nonzero assignment conflict has its own native60percent row", data.Rows.Single(row => row.Kind == "Assignment conflicts").Mean == .6
            && data.Rows.Where(row => row.Kind is "Family" or "Others").SelectMany(row => row.FamilyIds).All(id => id != 1));
        Check("COMP1 measured conflict remains30percent on the PU1 base", data.Closure.Single(row => row.Key == PeptideSharingStudy.AssignmentConflicts).Mean == .3);
        var figure = CompositionPublication.Build(data, PublicationSize.SingleColumn);
        Check("COMP1 nonzero conflicts surface in the85mm source data", PublicationFigureSourceData.Read(figure.SourceDataCsv("conflicts.json"))
            .Any(row => row["panel"] == "B" && row["series_or_family"] == PeptideSharingStudy.AssignmentConflicts && row["value"] == "30"));
        var geometry = PublicationFigureGeometry.Check(figure);
        Check("COMP1 conflict fixture passes85mm geometry and contrast", geometry.IsValid, string.Join(";", geometry.Issues.Select(issue => issue.Kind + ":" + issue.Element)));
    }

    private static void CompositionOnePercentTest()
    {
        var fixture = CompositionPublicationFixture();
        for (int run = 0; run < 3; run++)
        {
            string name = "run" + (run + 1); double assigned = (run + 1) * 100, idPart = .6 - run * .1;
            double donor = new[] { .1, .15, .2 }[run] - .01;
            foreach (var pair in new[] { ("KLMNPQRST", assigned * .01 * idPart), ("VWYACDEFG", assigned * .01 * (1 - idPart)),
                ("ACDEFGHIK", assigned * (new[] { .5, .4, .3 }[run] + donor) * idPart),
                ("LMNPQRSTV", assigned * (new[] { .5, .4, .3 }[run] + donor) * (1 - idPart)) })
            {
                var row = fixture.Rows.Single(r => r.Run == name && r.Sequence == pair.Item1);
                row.EnvelopeSum = pair.Item2; row.IsotopeAreas[0] = pair.Item2;
            }
        }
        fixture.Manifest.FamilyRunShares = FamilyCompositionStudy.BuildRunShares(FamilyEnvelopeQuant.AttributePeptides(FamilyEnvelopeQuant.PreparePeptides(fixture.Rows), fixture.Mapping));
        var data = CompositionFigureData.Build(fixture.Project, fixture.Manifest, 100);
        Check("COMP1 exactly1percent belongs to Others under above1percent rule", data.Rows.Where(row => row.Kind == "Family").All(row => !row.FamilyIds.Contains(4))
            && data.Rows.Single(row => row.Kind == "Others").FamilyIds.Contains(4));
    }

    private static bool CompositionWorkbookClosure(string path, CompositionFigureData data)
    {
        using var zip = ZipFile.OpenRead(path); XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var entry = zip.GetEntry("xl/sharedStrings.xml");
        string[] strings = entry == null ? Array.Empty<string>() : XDocument.Load(entry.Open()).Descendants(ns + "si").Select(si => string.Concat(si.Descendants(ns + "t").Select(t => t.Value))).ToArray();
        foreach (var sheet in zip.Entries.Where(e => e.FullName.StartsWith("xl/worksheets/sheet", StringComparison.Ordinal) && e.FullName.EndsWith(".xml", StringComparison.Ordinal)))
        {
            var cells = XDocument.Load(sheet.Open()).Descendants(ns + "c").ToDictionary(c => c.Attribute("r")!.Value, c =>
                c.Attribute("t")?.Value == "s" ? strings[int.Parse(c.Element(ns + "v")!.Value, CultureInfo.InvariantCulture)]
                    : c.Attribute("t")?.Value == "inlineStr" ? string.Concat(c.Descendants(ns + "t").Select(t => t.Value)) : c.Element(ns + "v")?.Value ?? "");
            if (cells.GetValueOrDefault("G1") != "value_fraction") continue;
            return data.Closure.Take(5).All(row =>
            {
                var label = cells.Single(cell => cell.Key.StartsWith('A') && cell.Value == row.Label
                    && cells.GetValueOrDefault("B" + cell.Key[1..]) == "Run mean");
                return double.TryParse(cells.GetValueOrDefault("G" + label.Key[1..]), NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                    && row.Mean.HasValue && Math.Abs(value - row.Mean.Value) < 1e-12;
            });
        }
        return false;
    }
}
