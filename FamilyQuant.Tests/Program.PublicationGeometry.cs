using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> PublicationGeometryCommands() =>
    [
        new("--test-publication-geometry", 100, TestCommandPhase.Normalized, args => args is ["--test-publication-geometry"], (_, workDir) =>
        {
            PublicationGeometryTests(Path.Combine(workDir, "publication-geometry"));
            Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
            return failed == 0 ? 0 : 1;
        }),
    ];

    private static string PublicationContrastSummary(string figureId, PublicationGeometryResult geometry)
    {
        if (geometry.TextContrasts.Count == 0) return figureId + " has no rendered text to audit";
        var lowest = geometry.TextContrasts.OrderBy(pair => pair.Ratio).ThenBy(pair => pair.Element, StringComparer.Ordinal).First();
        string summary = figureId + " " + geometry.WidthMm.ToString("F0", CultureInfo.InvariantCulture) + " mm lowest text contrast: "
            + lowest.Foreground + " on " + lowest.Background + " = " + lowest.Ratio.ToString("F3", CultureInfo.InvariantCulture)
            + ":1 | " + lowest.Element;
        Console.WriteLine(summary);
        return summary;
    }

    private static void PublicationGeometryTests(string folder)
    {
        Section("M17 every publication export runs the shared geometry gate");
        double[] shares = { .70, 29.80, 25, 20, 10, 8, 6.5 };
        var headline = shares.Select((value, i) => new ReferenceFamilyValue("user:" + (i + 1), i == 0 ? "Minor" : "F" + (i + 1), value)).ToArray();
        ReferenceComposition Reference(string id, string name, double minor) => new()
        {
            Id = id, Name = name, FigureTitle = name, FigureSubtitle = "Published shares", NormalizeTo = "CreditedFamilies",
            Rows = shares.Select((value, i) => new ReferenceCompositionRow { Label = i == 0 ? "Minor" : "F" + (i + 1),
                FamilyKey = "user:" + (i + 1), Percent = i == 0 ? minor : i == 1 ? 30.5 - minor : value }).ToList(),
        };
        var comparisons = new[] { ReferenceComparisonStudy.Compare(Reference("near-a", "RefA", .71), headline),
            ReferenceComparisonStudy.Compare(Reference("near-b", "RefB", .72), headline) };
        var colours = new FamilyColours(); colours.Ensure(headline.Select(value => new FamilyColourRank(value.Key, value.HeadlinePercent)));
        var nearWide = ReferenceComparisonFigure.Build(comparisons, colours);
        var nearNarrow = ReferenceComparisonFigure.Build(comparisons, colours, PublicationSize.SingleColumn);
        var wide = PublicationFigureGeometry.Check(nearWide.Scene);
        var narrow = PublicationFigureGeometry.Check(nearNarrow.Scene);
        Check("near-equal minor shares clear the full gate at 175 mm", wide.IsValid, string.Join("\n", wide.Lines));
        Check("near-equal minor shares clear the full gate at 85 mm", narrow.IsValid, string.Join("\n", narrow.Lines));
        string rejected = Path.Combine(folder, "blocked-export");
        var blocked = new PublicationFigure(PublicationSize.SingleColumn, 30, "Blocked export");
        blocked.Path("M 15 10 H 200 V 28 H 15 Z", FamilyColours.PublicationRowBand);
        blocked.TagLastAttribute("data-row-family", "user:1");
        blocked.Text(20, 40, "Outside family band", 7);
        blocked.TagLastAttribute("data-band-family", "user:1");
        foreach (string extension in new[] { ".geometry.txt", ".svg", ".png", ".pdf" })
            if (File.Exists(rejected + extension)) File.Delete(rejected + extension);
        PublicationGeometryResult? rejection = null;
        try { PublicationFigureWriter.Write(blocked, rejected); }
        catch (PublicationGeometryException error) { rejection = error.Result; }
        string[] rejectedLog = File.Exists(rejected + ".geometry.txt") ? File.ReadAllLines(rejected + ".geometry.txt") : Array.Empty<string>();
        Check("a label outside its band publishes no figure", rejection != null
            && rejection.Issues.Any(issue => issue.Kind == "label-outside-family-band" && issue.Family == "user:1")
            && rejectedLog.Any(line => line.Contains("geometry: collision") && line.Contains("width=85 mm")
                && line.Contains("family=user:1") && line.Contains("element="))
            && !new[] { ".svg", ".png", ".pdf" }.Any(extension => File.Exists(rejected + extension)));

        var hiddenMarkers = new PublicationFigure(PublicationSize.SingleColumn, 30, "Coincident marker guard");
        hiddenMarkers.Circle(30, 25, 3.4, FamilyColours.Palette[0]); hiddenMarkers.TagLast("user:1", "Close values", "22.100", "0");
        hiddenMarkers.Circle(30.01, 25, 3.4, FamilyColours.Palette[1]); hiddenMarkers.TagLast("user:1", "Close values", "22.101", "1");
        Check("shared gate rejects one marker hidden by another", PublicationFigureGeometry.Check(hiddenMarkers).Issues
            .Any(issue => issue.Kind == "marker-marker" && issue.Family == "user:1"));
        var crowdedText = new PublicationFigure(PublicationSize.SingleColumn, 30, "Text overlap guard");
        crowdedText.Text(20, 20, "First label", 7); crowdedText.Text(20, 20, "Second label", 7);
        Check("shared gate rejects overlapping text", PublicationFigureGeometry.Check(crowdedText).Issues.Any(issue => issue.Kind == "text-text"));
        var lowContrast = new PublicationFigure(PublicationSize.SingleColumn, 30, "Text contrast guard");
        lowContrast.Path("M 10 10 h 30 v 10 h -30 Z", "#22C38E");
        lowContrast.Text(25, 18, "Green label", 7, "middle", fill: "#22C38E");
        var lowContrastResult = PublicationFigureGeometry.Check(lowContrast);
        Check("shared gate reports text contrast on its actual fill", lowContrastResult.Issues
            .Any(issue => issue.Kind == "text-contrast" && issue.OtherElement == "#22C38E"), string.Join("\n", lowContrastResult.Lines));
        Check("shared gate exposes every measured text/background ratio", lowContrastResult.TextContrasts.Single() is
            { Ratio: 1, Foreground: "#22C38E", Background: "#22C38E", Text: "Green label" });
        var paperText = new PublicationFigure(PublicationSize.SingleColumn, 30, "Paper contrast guard");
        paperText.Text(25, 18, "Green label", 7, "middle", fill: "#22C38E");
        Check("shared gate reports text contrast on paper", PublicationFigureGeometry.Check(paperText).Issues
            .Any(issue => issue.Kind == "text-contrast" && issue.OtherElement == FamilyColours.PublicationPaper));
        var knockoutText = new PublicationFigure(PublicationSize.SingleColumn, 30, "Paper knockout contrast guard");
        knockoutText.Path("M 10 10 h 30 v 10 h -30 Z", "#22C38E");
        knockoutText.Path("M 15 12 h 20 v 6 h -20 Z", FamilyColours.PublicationPaper);
        knockoutText.Text(25, 18, "Green label", 7, "middle", fill: "#22C38E");
        Check("shared gate uses the latest paper knockout behind text", PublicationFigureGeometry.Check(knockoutText).Issues
            .Any(issue => issue.Kind == "text-contrast" && issue.OtherElement == FamilyColours.PublicationPaper));
        var hiddenKey = new PublicationFigure(PublicationSize.SingleColumn, 30, "Legend marker guard");
        hiddenKey.Path("M 30 17 L 33 20 L 30 23 L 27 20 Z", FamilyColours.PublicationPaper, FamilyColours.PublicationInk);
        hiddenKey.TagLastAttribute("data-legend-profile", "1"); hiddenKey.Text(28, 22, "Key label", 7);
        Check("shared gate also checks path-shaped legend markers", PublicationFigureGeometry.Check(hiddenKey).Issues
            .Any(issue => issue.Kind == "marker-label"));
        var outsideLabel = new PublicationFigure(PublicationSize.SingleColumn, 30, "Band containment guard");
        outsideLabel.Path("M 15 15 H 220 V 24 H 15 Z", FamilyColours.PublicationRowBand);
        outsideLabel.TagLastAttribute("data-row-family", "user:1");
        outsideLabel.Text(70, 37, "Outside family band", 7); outsideLabel.TagLastAttribute("data-band-family", "user:1");
        Check("shared gate rejects a label outside its family's band", PublicationFigureGeometry.Check(outsideLabel).Issues
            .Any(issue => issue.Kind == "label-outside-family-band" && issue.Family == "user:1"));

        double[] collisionShares = { .09, 30.41, 25, 20, 10, 8, 6.5 };
        var source = new FamilyClusterFile { MyExtendedFastaItems = collisionShares.Select((_, i) => new FastaItemExtended
            { SequenceIdentifier = "geometry_target_" + (i + 1), Sequence = "ACDEFGHIK", Description = i == 0 ? "Minor" : "F" + (i + 1),
                UserID = i + 1, USearchID = i + 1 }).ToList() };
        source.ReferenceCompositions = new() { Reference("older-a", "OlderA", .10), Reference("older-b", "OlderB", .11) };
        var study = new FamilyRunSharesResult { MembershipSha256 = FamilyStudyMembership.Fingerprint(source), Policy = SharedPeptidePolicy.FamilyUnique,
            Runs = new() { new() { Run = "geometry_run", AssignedSignal = 100, MeasuredSignal = 100, IdentifiedSignal = 100, TotalIonCurrent = 1000 } },
            Families = collisionShares.Select((value, i) => new FamilyRunShareSummary { FamilyUserId = i + 1, MeanShare = value / 100,
                MeanShareOfMeasuredSignal = value / 100, PooledShare = value / 100, PooledSignal = value, AvailableRunCount = 1,
                Runs = new() { new() { Run = "geometry_run", Signal = value, IdentifiedSignal = value,
                    ShareOfAssignedSignal = value / 100, ShareOfMeasuredSignal = value / 100, ShareOfTic = value / 1000 } } }).ToList() };
        string project = Path.Combine(folder, "collision-input.fqproj"), referencePath = Path.Combine(folder, "collision-reference.csv"), output = Path.Combine(folder, "collision-command");
        ProjectStore.WriteFqproj(project, source, new[] { Qr("identified", "geometry_run", 1, 2, "ACDEFGHIK", 100, 150) },
            new QuantManifest { FamilyRunShares = study, PerRunTic = new() { ["geometry_run"] = 1000 } });
        var collisionReference = Reference("collision", "Collision", .10);
        collisionReference.Rows[1].Percent = 30.4;
        File.WriteAllText(referencePath, ReferenceCompositionText.Write(collisionReference));
        byte[] before = SHA256.HashData(File.ReadAllBytes(project));
        if (Directory.Exists(output)) Directory.Delete(output, true);
        int result = ReferenceComparisonCommand(new[] { "--reference-comparison", project, referencePath, output });
        string[] log = File.Exists(Path.Combine(output, "geometry.txt")) ? File.ReadAllLines(Path.Combine(output, "geometry.txt")) : Array.Empty<string>();
        Check("comparison command records geometry ok at both widths for every pair", result == 0
            && log.Length > 0 && log.All(line => line.StartsWith("geometry: ok", StringComparison.Ordinal))
            && new[] { "OlderA / OlderB", "OlderA / Collision", "OlderB / Collision" }.All(pair =>
                log.Any(line => line.Contains("width=175 mm", StringComparison.Ordinal) && line.Contains("figure=Published composition comparison: " + pair, StringComparison.Ordinal))
                && log.Any(line => line.Contains("width=85 mm", StringComparison.Ordinal) && line.Contains("figure=Published composition comparison: " + pair, StringComparison.Ordinal)))
            && new[] { 1, 2, 3 }.All(i => File.Exists(Path.Combine(output, "figures", "reference_comparison_" + i.ToString(CultureInfo.InvariantCulture) + "_175mm.svg"))
                && File.Exists(Path.Combine(output, "figures", "reference_comparison_" + i.ToString(CultureInfo.InvariantCulture) + "_85mm.svg")))
            && File.Exists(Path.Combine(output, "comparison.docx")) && File.Exists(Path.Combine(output, "reference_copy.fqproj"))
            && before.SequenceEqual(SHA256.HashData(File.ReadAllBytes(project))));
        Console.WriteLine("85 mm collision export geometry: " + rejected + ".geometry.txt");
        Console.WriteLine("Rejected command geometry: " + Path.Combine(output, "geometry.txt"));
    }
}
