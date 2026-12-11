using FamilyQuant.Evidence;
using FamilyQuant.Panels;
using FamilyQuant.Report;
using DocumentFormat.OpenXml.Packaging;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> ReferenceComparisonCommandTable() =>
    [
        new("--test-reference-comparison", 10, TestCommandPhase.Raw,
            args => args.Length > 0 && args[0] == "--test-reference-comparison", (args, _) =>
            {
                if (args.Contains("--pf3-only", StringComparer.Ordinal)) ReferenceComparisonPf3Tests();
                else ReferenceComparisonTests();
                Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
                return failed == 0 ? 0 : 1;
            }),
    ];

    private static (ReferenceComposition Reference, ReferenceFamilyValue[] Headline) ReferenceFixture()
    {
        double[] a = { 30, 25, 15, 10, 8, 7, 5 }, b = { 25, 30, 10, 15, 5, 8, 7 };
        var reference = new ReferenceComposition { Id = "known-seven", Name = "Classical venomics", FigureTitle = "Classical venomics",
            FigureSubtitle = "RP-HPLC and SDS-PAGE", Citation = "Synthetic Author et al. 2016",
            BasisNote = "Synthetic percentage basis", NormalizeTo = "CreditedFamilies",
            Rows = b.Select((v, i) => new ReferenceCompositionRow { Label = "Published " + (i + 1), Percent = v, FamilyKey = "user:" + (i + 1) }).ToList() };
        reference.Rows[0].Percent = 10;
        reference.Rows.Add(new() { Label = "Folded into first", Percent = 15, FamilyKey = "user:1" });
        reference.Rows.Add(new() { Label = "Unmapped", Percent = 1 });
        reference.Rows.Add(new() { Label = "Absent in FamilyQuant", Percent = 2, FamilyKey = "user:8" });
        reference.Rows.Add(new() { Label = "Trace row", Percent = null, FamilyKey = "user:9" });
        var headline = a.Select((v, i) => new ReferenceFamilyValue("user:" + (i + 1), "Family " + (i + 1), v))
            .Concat(new[] { new ReferenceFamilyValue("user:8", "Family 8", 0), new("user:9", "Family 9", 0), new("user:10", "Family 10", 4) }).ToArray();
        return (reference, headline);
    }

    private static void ReferenceComparisonTests()
    {
        ReferenceComparisonCaptionSemanticsTests();
        ReferenceComparisonPf3Tests();
        Section("RC1 published composition - hand checked seven-family profiles");
        var fixture = ReferenceFixture();
        var result = ReferenceComparisonStudy.Compare(fixture.Reference, fixture.Headline);
        Check("seven-family overlap is 87 percent", result.N == 7 && Math.Abs(result.Overlap!.Value - 87) < 1e-12);
        // Untied rank differences are [1,-1,1,-1,2,-1,-1], squared sum 10:
        // rho = 1 - 6*10/(7*(49-1)) = 23/28.
        Check("seven-family rho is hand-checked 23/28", Math.Abs(result.Rho!.Value - 23d / 28) < 1e-12);
        Check("both rescaled sums are 100", Math.Abs(result.Families.Sum(f => f.FamilyQuantPercent) - 100) < 1e-12
            && Math.Abs(result.Families.Sum(f => f.ReferencePercent) - 100) < 1e-12);
        Check("two rows visibly sum into one family", result.Families.Single(f => f.Key == "user:1").PublishedPercent == 25
            && fixture.Reference.Rows.Count(r => r.FamilyKey == "user:1") == 2);
        Check("difference and ratio use rescaled values", result.Families.Single(f => f.Key == "user:1") is { Difference: 5, Ratio: 1.2 });
        Check("input sum 103 stays as entered", result.InputSum == 103);
        Check("unmapped, absent and traces rows have explicit reasons", result.Excluded.Any(r => r.Label == "Unmapped" && r.Reason.Contains("Unmapped"))
            && result.Excluded.Any(r => r.Label == "Absent in FamilyQuant" && r.Reason.Contains("zero"))
            && result.Excluded.Any(r => r.Label == "Trace row" && r.Reason == "traces, not compared"));
        Check("FamilyQuant-only family is listed outside the comparison", result.Excluded.Any(r => r.FamilyKey == "user:10" && r.Reason.Contains("No numeric reference")));
        var swapped = new ReferenceComposition { Name = "Swapped", Rows = result.Families.Select(f => new ReferenceCompositionRow
            { Label = f.Label, FamilyKey = f.Key, Percent = f.HeadlinePercent }).ToList() };
        var reverse = ReferenceComparisonStudy.Compare(swapped, result.Families.Select(f => new ReferenceFamilyValue(f.Key, f.Label, f.PublishedPercent)).ToArray());
        Check("swapping profiles preserves overlap and rho", Math.Abs(result.Overlap!.Value - reverse.Overlap!.Value) < 1e-12
            && Math.Abs(result.Rho!.Value - reverse.Rho!.Value) < 1e-12);
        ReferenceComparisonResult Three(double[] x, double[] y) => ReferenceComparisonStudy.Compare(new ReferenceComposition { Name = "Tie fixture",
            Rows = y.Select((v, i) => new ReferenceCompositionRow { Label = "R" + i, FamilyKey = "user:" + i, Percent = v }).ToList() },
            x.Select((v, i) => new ReferenceFamilyValue("user:" + i, "F" + i, v)).ToArray());
        Check("average tie ranks give sqrt(3)/2", Math.Abs(Three(new[] { 1d, 1, 2 }, new[] { 1d, 2, 3 }).Rho!.Value - Math.Sqrt(3) / 2) < 1e-12);
        Check("constant rank vector has no rho", Three(new[] { 1d, 1, 1 }, new[] { 1d, 2, 3 }).RhoStatus == "not computed (constant ranks)");
        var small = Three(new[] { 1d, 2 }, new[] { 2d, 1 });
        Check("below three families rho is not computed", small.N == 2 && small.Rho == null && small.RhoStatus == "not computed (n < 3)");
        Check("zero intersection is explicit and finite", Three(new[] { 0d, 0 }, new[] { 2d, 1 }) is { N: 0, Overlap: null, Rho: null });
        var unchanged = JsonSerializer.Serialize(fixture.Reference);
        fixture.Reference.Variants.Add(new() { Id = "variant-one", Name = "Alternative mapping", Reason = "Synthetic reason",
            Mappings = new() { ["Published 1"] = null, ["Folded into first"] = null } });
        var expanded = ReferenceComparisonStudy.Expand(fixture.Reference);
        var variantResult = ReferenceComparisonStudy.Compare(expanded[1], fixture.Headline);
        Check("named variant retains raw values and prints its reason", expanded.Count == 2 && expanded[1].Rows.Select(r => r.Percent).SequenceEqual(fixture.Reference.Rows.Select(r => r.Percent))
            && expanded[1].BasisNote.Contains("Synthetic reason") && variantResult.N == 6 && variantResult.Excluded.Any(r => r.Label == "Published 1"));
        Check("comparison does not normalize the raw table in place", result.Reference.Rows.Single(r => r.Label == "Published 1").Percent == 10);
        bool Refuses(Action action) { try { action(); return false; } catch (InvalidDataException) { return true; } }
        var duplicate = JsonSerializer.Deserialize<ReferenceComposition>(unchanged)!;
        duplicate.Rows.Add(new() { Label = "published 1", Percent = 0 });
        Check("duplicate labels are refused ignoring case", Refuses(() => ReferenceComparisonStudy.Validate(duplicate)));
        duplicate = JsonSerializer.Deserialize<ReferenceComposition>(unchanged)!; duplicate.Rows[0].Percent = -1;
        Check("negative percent refused", Refuses(() => ReferenceComparisonStudy.Validate(duplicate)));
        duplicate.Rows[0].Percent = double.NaN;
        Check("nonfinite percent refused", Refuses(() => ReferenceComparisonStudy.Validate(duplicate)));
        duplicate = JsonSerializer.Deserialize<ReferenceComposition>(unchanged)!;
        foreach (var row in duplicate.Rows) row.FamilyKey = "user:1";
        Check("at least two distinct mapped families required", Refuses(() => ReferenceComparisonStudy.Validate(duplicate)));
        duplicate = JsonSerializer.Deserialize<ReferenceComposition>(unchanged)!; duplicate.FigureTitle = "Three word heading";
        Check("figure title is restricted to one or two short words", Refuses(() => ReferenceComparisonStudy.Validate(duplicate)));
        duplicate.FigureTitle = "Compact"; duplicate.FigureSubtitle = "First line\nSecond line";
        Check("figure method subtitle stays on one line", Refuses(() => ReferenceComparisonStudy.Validate(duplicate)));
        var file = new FamilyClusterFile { ReferenceCompositions = new() { fixture.Reference }, MyExtendedFastaItems = Enumerable.Range(1, 10)
            .Select(i => new FastaItemExtended { SequenceIdentifier = "reference_target_" + i, Sequence = "ACDEFGHIK", Description = "Synthetic family " + i, UserID = i, USearchID = i }).ToList() };
        var options = ReferenceComparisonStudy.Options(file);
        string csv = ReferenceCompositionText.Write(fixture.Reference);
        var read = ReferenceCompositionText.Read(csv, options);
        Check("raw CSV round trip keeps values, traces, citation, figure text and mapping", read.Rows.Select(r => r.Percent).SequenceEqual(fixture.Reference.Rows.Select(r => r.Percent))
            && read.Rows.Select(r => r.FamilyKey).SequenceEqual(fixture.Reference.Rows.Select(r => r.FamilyKey)) && read.Citation == fixture.Reference.Citation
            && read.FigureTitle == fixture.Reference.FigureTitle && read.FigureSubtitle == fixture.Reference.FigureSubtitle);
        string tsv = "#name\tTSV fixture\n#citation\tA citation\n#basis\tA basis\ncategory\tpercent\tfamily\na\t50\t1\nb\t53\t2\nc\ttraces\t\n";
        var tsvRead = ReferenceCompositionText.Read(tsv, options);
        Check("TSV permits raw sum 103 and traces", tsvRead.Rows[2].Percent == null && tsvRead.Rows.Sum(r => r.Percent ?? 0) == 103);
        Check("unknown or ambiguous mapping refuses instead of guessing", Refuses(() => ReferenceComparisonStudy.Resolve("unknown", options)));
        var table = ReportReferenceComparison.Table(result);
        var csvTable = ReportCsvTable.Build(table.Id, table.Title, ReportReferenceComparison.Csv(table), table.Caption);
        Check("shared table equals CSV row for row", table.Rows.Zip(csvTable.Rows).All(p => p.First.SequenceEqual(p.Second)) && table.Rows.Count == csvTable.Rows.Count);
        Check("all outputs retain input total warning and selected base", table.Rows.Any(r => r[0] == "Warning") && table.Caption.Contains(result.BaseName)
            && table.Rows.Any(r => r[1] == "Input numeric sum (%)" && r[3] == "103"));
        string folder = Path.Combine(Path.GetTempPath(), "FamilyQuant.Reference.Tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
        string project = Path.Combine(folder, "reference.fqproj");
        ProjectStore.WriteFqproj(project, file, Array.Empty<QuantRow>(), new QuantManifest());
        var reopen = ProjectStore.ReadFqproj(project).fcf;
        Check("fqproj round trip retains reference and named variant", JsonSerializer.Serialize(reopen.ReferenceCompositions) == JsonSerializer.Serialize(file.ReferenceCompositions));
        string saveAs = Path.Combine(folder, "save-as.fqproj"); ProjectStore.WriteFqproj(saveAs, reopen, Array.Empty<QuantRow>(), new QuantManifest());
        Check("Save as retains references", ProjectStore.ReadFqproj(saveAs).fcf.ReferenceCompositions!.Count == 1);
        string fcf = Path.Combine(folder, "families.fcf"); file.Save(fcf, familiesOnly: true);
        Check("families-only fcf excludes references", FamilyClusterFile.Load(fcf).ReferenceCompositions == null);
        var document = new ReportDocument { Sections = new[] { new ReportSection(ReportSectionIds.Results, "Results", new ReportBlock[] { table }) } };
        var sheets = ReportTableSupplements.Complete(document, Array.Empty<ReportSupplementSheet>());
        Check("reference has one exact workbook sheet", sheets.Count == 1 && sheets[0].Table.Rows.Zip(table.Rows).All(p => p.First.SequenceEqual(p.Second)));
        var workbook = ReadSupplement(ReportSupplementWorkbook.BuildBytes(document, sheets));
        Check("workbook preserves the shared comparison cells", table.Rows.All(row => workbook.Values.Any(grid => grid.Any(cells => cells.SequenceEqual(row)))));
        using var stream = new MemoryStream(WordReportWriter.BuildBytes(document)); using var word = WordprocessingDocument.Open(stream, false);
        var wordRows = word.MainDocumentPart!.Document!.Body!.Descendants<DocumentFormat.OpenXml.Wordprocessing.TableRow>().Skip(1)
            .Select(r => r.Elements<DocumentFormat.OpenXml.Wordprocessing.TableCell>().Select(c => c.InnerText).ToArray()).ToArray();
        Check("Word preserves shared per-family rows and numbers", table.Rows.Where(r => r[0] == "Compared").All(row => wordRows.Any(cells => cells.SequenceEqual(row))));
        var colourMap = new FamilyColours(); colourMap.Ensure(fixture.Headline.Select(f => new FamilyColourRank(f.Key, f.HeadlinePercent)));
        var extraGreen = new FamilyColours { ByFamily = new(StringComparer.Ordinal) };
        for (int i = 0; i < 7; i++) extraGreen.ByFamily["user:" + (i + 1).ToString(CultureInfo.InvariantCulture)] = FamilyColours.Palette[i];
        extraGreen.ByFamily["user:8"] = "#38B250";
        string[] extraKeys = Enumerable.Range(1, 8).Select(i => "user:" + i.ToString(CultureInfo.InvariantCulture)).ToArray();
        var extraShown = ReferenceComparisonFigure.DisplayColours(extraKeys, extraGreen);
        string extraRedrawn = FamilyColours.SeparatedColour("#38B250", FamilyColours.Palette.Take(7).ToArray());
        Check("an extra green inside the palette spacing is redrawn and stored palette entries stay",
            extraRedrawn != "#38B250"
            && FamilyColours.Separation(extraRedrawn, FamilyColours.Palette.Take(7).ToArray()) > FamilyColours.Separation("#38B250", FamilyColours.Palette.Take(7).ToArray())
            && FamilyColours.Cie76(extraRedrawn, "#22C38E") > FamilyColours.Cie76("#38B250", "#22C38E")
            && Enumerable.Range(0, 7).All(i => extraShown["user:" + (i + 1).ToString(CultureInfo.InvariantCulture)] == FamilyColours.Palette[i])
            && extraShown["user:8"] == extraRedrawn && extraGreen.Get("user:8") == "#38B250");
        var second = new ReferenceComposition { Id = "second-seven", Name = "Shotgun, spectral counts", FigureTitle = "Shotgun",
            FigureSubtitle = "Unique-peptide spectral counts", Citation = "Synthetic Author et al. 2017", BasisNote = "Synthetic count basis", NormalizeTo = fixture.Reference.NormalizeTo,
            Rows = fixture.Headline.Take(7).Select(f => new ReferenceCompositionRow { Label = f.Label, Percent = f.HeadlinePercent, FamilyKey = f.Key }).ToList() };
        var secondResult = ReferenceComparisonStudy.Compare(second, fixture.Headline);
        var drawing = ReferenceComparisonFigure.Build(new[] { result, secondResult }, colourMap, variants: new[] { variantResult }, allVariants: true);
        Check("three-profile figure independently closes every common profile to 100", drawing.Profiles.Count == 3
            && drawing.Profiles.All(p => Math.Abs(p.Values.Sum(v => v.Percent) - 100) < 1e-12));
        var firstSvg = System.Xml.Linq.XElement.Parse(drawing.Scene.BuildSvg());
        var plotMarks = firstSvg.Elements().Where(e => e.Attribute("data-plot-role") is { Value: not "value-column" }
            && e.Attribute("data-family")?.Value == "user:1").ToArray();
        Check("figure draws a filled FamilyQuant circle last", plotMarks.Select(e => e.Attribute("data-plot-role")?.Value)
            .SequenceEqual(new[] { "range", "reference-1", "reference-2", "familyquant" })
            && plotMarks[^1].Name.LocalName == "circle" && plotMarks[^1].Attribute("fill")?.Value == colourMap.Get("user:1"));
        Check("hollow reference markers mask the bar and coincident profiles separate", plotMarks.Length == 4
            && plotMarks[1].Attribute("fill")?.Value == "#FFFFFF" && plotMarks[2].Attribute("fill")?.Value == "#FFFFFF"
            && plotMarks[2].Attribute("data-plot-y")?.Value != plotMarks[3].Attribute("data-plot-y")?.Value);
        Check("only markers closer than one symbol width receive vertical offsets", plotMarks[1].Attribute("data-plot-y")?.Value == plotMarks[0].Attribute("data-plot-y")?.Value
            && plotMarks[2].Attribute("data-plot-y")?.Value != plotMarks[0].Attribute("data-plot-y")?.Value
            && plotMarks[3].Attribute("data-plot-y")?.Value != plotMarks[0].Attribute("data-plot-y")?.Value);
        Check("publication figure uses one-line stored titles, aligned method subtitles and citations", firstSvg.Elements().Any(e => e.Attribute("data-reference-name")?.Value == fixture.Reference.FigureTitle)
            && firstSvg.Elements().Any(e => e.Attribute("data-reference-name")?.Value == second.FigureTitle)
            && firstSvg.Elements().Any(e => e.Attribute("data-method-subtitle")?.Value == fixture.Reference.FigureSubtitle)
            && firstSvg.Elements().Any(e => e.Attribute("data-method-subtitle")?.Value == second.FigureSubtitle)
            && firstSvg.Elements().Any(e => e.Attribute("data-citation")?.Value == fixture.Reference.Citation && e.Attribute("fill")?.Value == "#666666"
                && e.Value.Contains("et al.", StringComparison.Ordinal)));
        Check("figure key sits above the rows and rounded metrics sit in donut centres", firstSvg.Elements().Count(e => e.Attribute("data-legend-profile") != null) == 3
            && firstSvg.Elements().Any(e => e.Attribute("data-label")?.Value == "centre-overlap" && e.Value == "87%")
            && firstSvg.Elements().Any(e => e.Attribute("data-label")?.Value == "centre-rho" && e.Value == "ρ = 0.82, n = 7")
            && !firstSvg.Value.Contains("Common families; each displayed profile", StringComparison.Ordinal));
        var directLabels = firstSvg.Elements().Where(e => e.Attribute("data-callout")?.Value == "1").ToArray();
        var directGroups = directLabels.GroupBy(e => (Profile: e.Attribute("data-profile")?.Value, Side: e.Attribute("data-callout-side")?.Value));
        var sharedCallouts = drawing.Profiles.SelectMany(p => p.Values).Where(v => v.Percent >= 5).Select(v => v.Key).ToHashSet(StringComparer.Ordinal);
        Check("every five-percent slice has a direct name/value and a leader", directLabels.Length == drawing.Profiles.Sum(p => p.Values.Count(v => sharedCallouts.Contains(v.Key)))
            && drawing.Profiles.Select((profile, index) => (profile, index)).All(item => item.profile.Values.Where(v => v.Percent >= 5).All(v =>
                directLabels.Any(e => e.Attribute("data-family")?.Value == v.Key && e.Attribute("data-profile")?.Value == item.index.ToString(CultureInfo.InvariantCulture))))
            && firstSvg.Elements().Count(e => e.Attribute("data-leader")?.Value == "1") == directLabels.Length
            && directLabels.All(e => firstSvg.Elements().Any(other => other.Attribute("data-family")?.Value == e.Attribute("data-family")?.Value
                && other.Attribute("data-profile")?.Value == e.Attribute("data-profile")?.Value && other.Value.EndsWith('%'))));
        Check("direct labels on each donut side do not overlap vertically", directGroups.All(group => group.OrderBy(e =>
            double.Parse(e.Attribute("data-callout-top")!.Value, CultureInfo.InvariantCulture)).Zip(group.OrderBy(e =>
                double.Parse(e.Attribute("data-callout-top")!.Value, CultureInfo.InvariantCulture)).Skip(1))
            .All(pair => double.Parse(pair.First.Attribute("data-callout-bottom")!.Value, CultureInfo.InvariantCulture)
                <= double.Parse(pair.Second.Attribute("data-callout-top")!.Value, CultureInfo.InvariantCulture))));
        Check("legend retains complete titles and value columns use compact metadata headings", new[] { "FamilyQuant", fixture.Reference.FigureTitle, second.FigureTitle }.All(name =>
            firstSvg.Elements().Any(e => e.Attribute("data-key-name")?.Value == name))
            && firstSvg.Elements().Count(e => e.Attribute("data-value-header") != null) == 3
            && !firstSvg.Elements().Where(e => e.Attribute("data-key-name") != null).Any(e => e.Value.Contains('…')));
        Check("changed mapping is daggered and surviving variant values use smaller pale symbols",
            firstSvg.Elements().Any(e => e.Name.LocalName == "text" && e.Value == "Family 1†")
            && firstSvg.Elements().Any(e => e.Attribute("data-plot-role")?.Value == "variant-0"
                && e.Attribute("stroke")?.Value != colourMap.Get(e.Attribute("data-family")!.Value))
            && drawing.ThreeProfileTable.Caption.Contains("Synthetic reason", StringComparison.Ordinal));
        Check("a daggered removed family visibly says excluded in variant", firstSvg.Elements().Any(e =>
            e.Attribute("data-variant-excluded")?.Value == variantResult.Reference.Id && e.Value == "excluded in variant"));
        Check("methods table names removed variant rows and explains the shifted survivors",
            drawing.ThreeProfileTable.Caption.Contains("without Published 1, Folded into first; every row moves because the variant's own three-profile common families are rescaled to 100", StringComparison.Ordinal)
            && drawing.ThreeProfileTable.Caption.Contains("the dagger marks rows whose mapping differs", StringComparison.Ordinal));
        var axisTicks = firstSvg.Elements().Where(e => e.Attribute("data-axis-value") != null)
            .Select(e => double.Parse(e.Attribute("data-axis-value")!.Value, CultureInfo.InvariantCulture)).ToArray();
        Check("dot plot ends on the round tick covering every variant value", axisTicks.SequenceEqual(new[] { 0d, 10d, 20d, 30d, 40d }));
        var rowBands = firstSvg.Elements().Where(e => e.Attribute("data-row-family") != null).ToArray();
        Check("compact alternating family bands contain their main and variant markers", rowBands.Length == drawing.Profiles[0].Values.Count
            && rowBands.Select(e => e.Attribute("fill")!.Value).Distinct().Count() == 2
            && rowBands.All(band =>
            {
                double top = double.Parse(band.Attribute("data-row-top")!.Value, CultureInfo.InvariantCulture);
                double bottom = double.Parse(band.Attribute("data-row-bottom")!.Value, CultureInfo.InvariantCulture);
                return bottom - top < 44 && firstSvg.Elements().Where(mark => mark.Attribute("data-marker-y") != null
                    && mark.Attribute("data-family")?.Value == band.Attribute("data-row-family")!.Value).All(mark =>
                {
                    double y = double.Parse(mark.Attribute("data-marker-y")!.Value, CultureInfo.InvariantCulture);
                    double extent = double.Parse(mark.Attribute("data-marker-extent")!.Value, CultureInfo.InvariantCulture);
                    return y - extent >= top && y + extent <= bottom;
                });
            }));
        var valueHeaders = firstSvg.Elements().Where(e => e.Attribute("data-value-header") != null).ToArray();
        double headerBaseline = valueHeaders.Max(e => double.Parse(e.Attribute("y")!.Value, CultureInfo.InvariantCulture));
        Check("value-column short names stay whole on a single line", valueHeaders.Length == drawing.Profiles.Count
            && valueHeaders.All(e => e.Value == e.Attribute("data-value-header")!.Value));
        Check("value-column headers share one baseline over their columns", valueHeaders.GroupBy(e => e.Attribute("data-value-header")!.Value)
            .All(group => group.Any(e => Math.Abs(double.Parse(e.Attribute("y")!.Value, CultureInfo.InvariantCulture) - headerBaseline) < .01))
            && valueHeaders.Select(e => e.Attribute("x")!.Value).Distinct().Count() == drawing.Profiles.Count);
        Check("overlap is named on the figure and pale variants have a legend entry",
            firstSvg.Elements().Any(e => e.Attribute("data-overlap-definition")?.Value == "sum of pairwise minima" && e.Value == "overlap")
            && firstSvg.Elements().Any(e => e.Value == "sum of minima")
            && firstSvg.Elements().Any(e => e.Attribute("data-legend-variant")?.Value == "1")
            && firstSvg.Elements().Any(e => e.Value == "Pale markers: mapping variants (shape as above)"));
        Check("figure legend stays short and the methods table keeps the headline base",
            drawing.Caption.Length <= 1200 && drawing.Scene.Caption == drawing.Caption && drawing.Inputs.Caption == drawing.Caption
            && !drawing.Caption.Contains("..", StringComparison.Ordinal) && drawing.Caption.Contains("Family 1†", StringComparison.Ordinal)
            && drawing.Caption.Contains("Overlap sums the smaller family percentages", StringComparison.Ordinal)
            && drawing.ThreeProfileTable.Caption.Contains("on the selected " + drawing.Comparisons[0].BaseName + " base", StringComparison.Ordinal)
            && !drawing.ThreeProfileTable.Caption.Contains("..", StringComparison.Ordinal));
        Check("exclusion labels are centred grey italics within the family variant band", firstSvg.Elements()
            .Where(e => e.Attribute("data-variant-excluded") != null).All(e => e.Attribute("font-style")?.Value == "italic"
                && e.Attribute("fill")?.Value == FamilyColours.PublicationMuted && e.Attribute("text-anchor")?.Value == "middle"
                && rowBands.Any(band => band.Attribute("data-row-family")?.Value == e.Attribute("data-variant-row")?.Value
                    && double.Parse(e.Attribute("y")!.Value, CultureInfo.InvariantCulture) > double.Parse(band.Attribute("data-row-top")!.Value, CultureInfo.InvariantCulture)
                    && double.Parse(e.Attribute("y")!.Value, CultureInfo.InvariantCulture) < double.Parse(band.Attribute("data-row-bottom")!.Value, CultureInfo.InvariantCulture))));
        var panelB = firstSvg.Elements().Single(e => e.Attribute("data-panel")?.Value == "B");
        Check("panel B clears the donut callouts", double.Parse(panelB.Attribute("y")!.Value, CultureInfo.InvariantCulture)
            - double.Parse(panelB.Attribute("data-panel-a-bottom")!.Value, CultureInfo.InvariantCulture) is > 10 and <= 24);
        Check("dot plot uses the left side of the publication width", firstSvg.Elements().Any(e =>
            e.Attribute("data-axis-value")?.Value == "0" && double.Parse(e.Attribute("x")!.Value, CultureInfo.InvariantCulture) <= 100));
        Check("all publication numbers use tabular figures and no text falls below 7 pt", firstSvg.Elements().Where(e => e.Name.LocalName == "text")
            .All(e => e.Attribute("font-variant-numeric")?.Value == "tabular-nums"
                && double.Parse(e.Attribute("font-size")!.Value, CultureInfo.InvariantCulture) >= 7
                && e.Attribute("font-weight")?.Value is "400" or "500"));
        var figurePaths = ReferenceComparisonFigure.Write(drawing, Path.Combine(folder, "comparison-first"));
        Console.WriteLine("First comparison SVG: " + figurePaths.Svg); Console.WriteLine("First comparison PNG: " + figurePaths.Png);
        string writtenCaption = File.ReadAllText(Path.Combine(folder, "caption.txt"));
        Check("caption file is the short legend and the methods table keeps provenance", writtenCaption.Contains("Overlap sums the smaller family percentages")
            && writtenCaption.Length <= 1200 && !writtenCaption.Contains("..", StringComparison.Ordinal)
            && drawing.ThreeProfileTable.Caption.Contains(fixture.Reference.Citation)
            && drawing.ThreeProfileTable.Caption.Contains("Points: mean of per-run shares"));
        var picture = System.Windows.Media.Imaging.BitmapDecoder.Create(new Uri(figurePaths.Png),
            System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0];
        var pixels = new System.Windows.Media.Imaging.FormatConvertedBitmap(picture, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        byte[] imageBytes = new byte[pixels.PixelWidth * pixels.PixelHeight * 4]; pixels.CopyPixels(imageBytes, pixels.PixelWidth * 4, 0);
        double scale = pixels.PixelWidth / drawing.Scene.Width, angle = -Math.PI / 2;
        var renderedColours = new List<string>();
        foreach (var family in drawing.Profiles[0].Values)
        {
            double sweep = family.Percent / 100 * 2 * Math.PI, mid = angle + sweep / 2; angle += sweep;
            int x = (int)Math.Round((drawing.Scene.Width / 6 + 43 * Math.Cos(mid)) * scale);
            int y = (int)Math.Round((126 + 43 * Math.Sin(mid)) * scale);
            int offset = (y * pixels.PixelWidth + x) * 4;
            renderedColours.Add($"#{imageBytes[offset + 2]:X2}{imageBytes[offset + 1]:X2}{imageBytes[offset]:X2}");
        }
        Check("final PNG paints all seven assigned family colours", renderedColours.SequenceEqual(drawing.Profiles[0].Values.Select(f => colourMap.Get(f.Key))),
            string.Join(" ", renderedColours));
        double renderedProtan = MinimumSimulated(renderedColours, protanopia: true), renderedDeutan = MinimumSimulated(renderedColours, protanopia: false);
        Check("final PNG first-seven colour separation survives both simulations", renderedProtan >= 25 && renderedDeutan >= 25);
        Console.WriteLine("Final PNG CIE76 minimum (21 pairs): simulated protanopia " + renderedProtan.ToString("F2", CultureInfo.InvariantCulture)
            + "; simulated deuteranopia " + renderedDeutan.ToString("F2", CultureInfo.InvariantCulture));
        var single = ReferenceComparisonFigure.Build(new[] { result, secondResult }, colourMap, PublicationSize.SingleColumn);
        var singlePaths = ReferenceComparisonFigure.Write(single, Path.Combine(folder, "comparison-single-column"), 150);
        Check("single-column scene exports all three formats at 85 mm", single.Scene.WidthMm == 85 && File.Exists(singlePaths.Pdf)
            && File.ReadAllText(singlePaths.Svg).Contains("width=\"85mm\""));
        Check("single-column typography stays at least 6 pt", System.Xml.Linq.XElement.Parse(single.Scene.BuildSvg()).Elements()
            .Where(e => e.Name.LocalName == "text").All(e => double.Parse(e.Attribute("font-size")!.Value, CultureInfo.InvariantCulture) >= 6));
        EnsureApplication();
        var nativeView = new ReferencePublicationView(drawing);
        nativeView.Measure(new System.Windows.Size(900, double.PositiveInfinity));
        nativeView.Arrange(new System.Windows.Rect(new System.Windows.Point(), nativeView.DesiredSize));
        var nativeBitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(900, (int)Math.Ceiling(nativeView.DesiredSize.Height), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        nativeBitmap.Render(nativeView);
        nativeView.Highlight("user:1"); nativeBitmap.Render(nativeView);
        Check("program preview paints the shared vector scene and exposes exact linked readings", nativeBitmap.PixelWidth == 900 && nativeView.HighlightedFamily == "user:1"
            && nativeView.ToolTip.ToString()!.Contains("30.0%", StringComparison.Ordinal));
        var figureDoc = document with { Sections = new[] { new ReportSection(ReportSectionIds.Results, "Results",
            new ReportBlock[] { table, ReportReferenceComparison.Table(secondResult), drawing.ThreeProfileTable, drawing.Inputs }) } };
        var threeCsv = ReportCsvTable.Build(drawing.ThreeProfileTable.Id, drawing.ThreeProfileTable.Title,
            ReportReferenceComparison.Csv(drawing.ThreeProfileTable), drawing.ThreeProfileTable.Caption);
        Check("named three-profile table and CSV retain exact plotted values and one-decimal lexemes",
            drawing.ThreeProfileTable.Rows.Zip(threeCsv.Rows).All(pair => pair.First.SequenceEqual(pair.Second))
            && drawing.ThreeProfileTable.Rows.Any(row => row[0] == "Default" && row[1] == "FamilyQuant"
                && row[2] == "user:1" && row[5] == "30.0"));
        Check("every printed plot value is the named three-profile table cell", firstSvg.Elements()
            .Where(e => e.Attribute("data-plot-role")?.Value == "value-column").All(mark =>
            {
                int profile = int.Parse(mark.Attribute("data-profile")!.Value, CultureInfo.InvariantCulture);
                string key = mark.Attribute("data-family")!.Value;
                return drawing.ThreeProfileTable.Rows.Single(row => row[0] == "Default"
                    && row[1] == drawing.Profiles[profile].Name && row[2] == key)[5] == mark.Value;
            }));
        Check("coincident common sets match pairwise comparisons", result.Families.All(f => drawing.ThreeProfileTable.Rows
            .Any(row => row[0] == "Default" && row[1] == fixture.Reference.Name && row[2] == f.Key
                && double.Parse(row[4], CultureInfo.InvariantCulture) == f.ReferencePercent))
            && result.Families.All(f => drawing.ThreeProfileTable.Rows.Any(row => row[0] == "Default" && row[1] == "FamilyQuant"
                && row[2] == f.Key && double.Parse(row[4], CultureInfo.InvariantCulture) == f.FamilyQuantPercent))
            && secondResult.Families.All(f => drawing.ThreeProfileTable.Rows.Any(row => row[0] == "Default" && row[1] == second.Name
                && row[2] == f.Key && double.Parse(row[4], CultureInfo.InvariantCulture) == f.ReferencePercent)));
        var figureLayout = ReportSupplementLayout.Apply(figureDoc, new Dictionary<string, string>());
        var figureSheets = ReportTableSupplements.Complete(figureLayout.Document, figureLayout.Sheets);
        var threeSheet = figureSheets.Single(sheet => sheet.Id == drawing.ThreeProfileTable.Id);
        Check("three-profile workbook sheet retains every printed and exact table cell", threeSheet.Table.Rows.Count == drawing.ThreeProfileTable.Rows.Count
            && threeSheet.Table.Rows.Zip(drawing.ThreeProfileTable.Rows).All(pair => pair.First.SequenceEqual(pair.Second)));
        using (var threeWordBytes = new MemoryStream(WordReportWriter.BuildBytes(figureLayout.Document)))
        using (var threeWord = WordprocessingDocument.Open(threeWordBytes, false))
        {
            var wordTables = threeWord.MainDocumentPart!.Document!.Body!.Descendants<DocumentFormat.OpenXml.Wordprocessing.Table>().ToArray();
            var wordThree = wordTables.Single(t => t.Elements<DocumentFormat.OpenXml.Wordprocessing.TableRow>().First().InnerText.Contains("Exact share (%)"));
            var rows = wordThree.Elements<DocumentFormat.OpenXml.Wordprocessing.TableRow>().Skip(1)
                .Select(r => (IReadOnlyList<string>)r.Elements<DocumentFormat.OpenXml.Wordprocessing.TableCell>().Select(c => c.InnerText).ToArray()).ToArray();
            Check("Word three-profile table repeats the CSV rows and one-decimal values", rows.Length == threeCsv.Rows.Count
                && rows.Zip(threeCsv.Rows).All(pair => pair.First.SequenceEqual(pair.Second)));
        }
        var payload = HtmlReportPayloadBuilder.Build(figureLayout.Document, figureSheets, context: new HtmlReportContext { ReferenceDrawings = new[] { drawing } });
        Check("native HTML carries pairwise and three-profile tables with an interactive SVG", payload.ReferenceComparisons.Count == 3 && payload.ReferenceDrawings.Count == 1
            && payload.ReferenceDrawings[0].Svg.Contains("data-family") && payload.ReferenceDrawings[0].Svg.Contains("data-field"));
        var htmlThree = payload.ReferenceComparisons.Single(t => t.Id == drawing.ThreeProfileTable.Id);
        Check("HTML three-profile table repeats the CSV rows and one-decimal values", htmlThree.Rows.Count == threeCsv.Rows.Count
            && htmlThree.Rows.Zip(threeCsv.Rows).All(pair => pair.First.Select(id => payload.Fields[id].Text).SequenceEqual(pair.Second)));
        var svgMarks = System.Xml.Linq.XElement.Parse(payload.ReferenceDrawings[0].Svg).Elements().Where(e => e.Attribute("data-field") != null).ToArray();
        Check("every native scientific chart mark binds to a workbook source", svgMarks.Length > 0 && svgMarks.All(e =>
            payload.Fields[e.Attribute("data-field")!.Value].Source.Kind == "workbook-cell" && payload.Fields[e.Attribute("data-field")!.Value].Value.HasValue));
        Check("each plotted value also binds to the named three-profile table", svgMarks.Where(e => e.Attribute("data-marker-x") != null).All(e =>
            payload.Fields[e.Attribute("data-three-profile-field")!.Value].Source.Kind == "word-cell"
            && payload.Fields[e.Attribute("data-display-field")!.Value].Text == double.Parse(
                payload.Fields[e.Attribute("data-three-profile-field")!.Value].Text, CultureInfo.InvariantCulture).ToString("F1", CultureInfo.InvariantCulture)));
        var centres = System.Xml.Linq.XElement.Parse(payload.ReferenceDrawings[0].Svg).Elements()
            .Where(e => e.Attribute("data-label")?.Value is "centre-overlap" or "centre-rho").ToArray();
        Check("native donut metrics bind to exact Word cells", centres.Length == 4 && centres.All(e => new[] { "data-overlap-field", "data-rho-field", "data-n-field" }
                .All(a => payload.Fields[e.Attribute(a)!.Value].Source.Kind == "word-cell")));
        const string browserCheck = "const host=d.getElementById('reference-native-figures'), svg=host.querySelector('svg');"
            + "const mark=svg.querySelector('[data-family][data-field][data-profile=\"1\"]');const original=svg.querySelector('[data-label=centre-overlap]').textContent;mark.dispatchEvent(new w.Event('pointerenter'));"
            + "const linked=Array.from(svg.querySelectorAll('[data-family]')).filter(e=>e.dataset.family&&e.dataset.family!==mark.dataset.family).every(e=>e.style.opacity==='0.16');"
            + "const centre=svg.querySelector('[data-label=centre-overlap]').textContent;mark.dispatchEvent(new w.Event('pointerleave'));"
            + "return {nativeSvg:!!svg, tables:d.querySelectorAll('#reference-native-tables table').length===3, linkedHighlight:linked, centreReading:centre!==original,"
            + "sameRounding:centre===JSON.parse(d.getElementById('fq-data').textContent).fields[mark.dataset.displayField].text+'%',"
            + "tracedMetrics:!!svg.querySelector('[data-overlap-field][data-rho-field][data-n-field]'), appVisible:!d.getElementById('app').hidden};";
        HtmlReportBrowserChecks(Path.Combine(folder, "native-browser"), new[] { (Name: "reference-wide", Payload: payload, Width: 1366), (Name: "reference-narrow", Payload: payload, Width: 390) }, browserCheck);
        Check("comparison tables remain in Word beyond the ordinary detail cutoff", figureLayout.Document.Sections[0].Blocks.OfType<ReportTable>()
            .Count(t => t.Id.StartsWith(ReportReferenceComparison.Prefix, StringComparison.Ordinal)) == 2);
        var testView = new CurationViewModel(file); var previous = file.ReferenceCompositions;
        Check("reference metadata edit is one reversible project change", testView.ApplyReferenceCompositions(new[] { second }) && testView.UndoStack.Count == 1);
        testView.UndoStack[^1].Restore(file);
        Check("Undo restores reference metadata without changing family IDs", ReferenceEquals(file.ReferenceCompositions, previous) && file.MyExtendedFastaItems.Select(p => p.UserID).SequenceEqual(Enumerable.Range(1, 10)));
        EnsureApplication();
        var ui = new ReferenceComparisonWindow(file, new QuantManifest(), _ => { });
        Check("reference editor has stored list, figure title/subtitle, mapping grid and explained controls", ui.ReferenceList.Items.Count == 1 && ui.Rows.Columns.Count == 3
            && ui.Rows.ToolTip != null && ui.BaseEditor.ToolTip != null && ui.VariantEditor.ToolTip != null && ui.SaveButton.ToolTip != null
            && ui.FigureTitleEditor.ToolTip != null && ui.FigureSubtitleEditor.ToolTip != null);
        ui.Close();
        var nativeStudy = new FamilyRunSharesResult { MembershipSha256 = FamilyStudyMembership.Fingerprint(file), Policy = SharedPeptidePolicy.FamilyUnique,
            Runs = new() { new() { Run = "reference_run1", AssignedSignal = 104, MeasuredSignal = 200, IdentifiedSignal = 200, TotalIonCurrent = 1000 },
                new() { Run = "reference_run2", AssignedSignal = 1040, MeasuredSignal = 4000, IdentifiedSignal = 4000, TotalIonCurrent = 10000 } },
            Families = fixture.Headline.Select(f => new FamilyRunShareSummary { FamilyUserId = int.Parse(f.Key[5..], CultureInfo.InvariantCulture), MeanShare = f.HeadlinePercent / 104,
                AvailableRunCount = 2, StandardDeviation = 0, MeanShareOfMeasuredSignal = f.HeadlinePercent * .00375, MeanShareOfTic = f.HeadlinePercent / 1000,
                PooledShare = f.HeadlinePercent / 104, PooledSignal = f.HeadlinePercent!.Value * 11,
                Runs = new() { new() { Run = "reference_run1", Signal = f.HeadlinePercent!.Value, IdentifiedSignal = f.HeadlinePercent, ShareOfAssignedSignal = f.HeadlinePercent / 104,
                        ShareOfMeasuredSignal = f.HeadlinePercent / 200, ShareOfTic = f.HeadlinePercent / 1000 },
                    new() { Run = "reference_run2", Signal = f.HeadlinePercent!.Value * 10, IdentifiedSignal = f.HeadlinePercent * 10, ShareOfAssignedSignal = f.HeadlinePercent / 104,
                        ShareOfMeasuredSignal = f.HeadlinePercent / 400, ShareOfTic = f.HeadlinePercent / 1000 } } }).ToList() };
        var storedManifest = new QuantManifest { FamilyRunShares = nativeStudy };
        var spreadStudy = new FamilyRunSharesResult { MembershipSha256 = FamilyStudyMembership.Fingerprint(file), Policy = SharedPeptidePolicy.FamilyUnique,
            Runs = new() { new() { Run = "r1", AssignedSignal = 100 }, new() { Run = "r2", AssignedSignal = 100 } },
            Families = new() {
                new() { FamilyUserId = 1, MeanShare = .29, AvailableRunCount = 2, Runs = new() { new() { Run = "r1", ShareOfAssignedSignal = .1 }, new() { Run = "r2", ShareOfAssignedSignal = .48 } } },
                new() { FamilyUserId = 2, MeanShare = .36, AvailableRunCount = 2, Runs = new() { new() { Run = "r1", ShareOfAssignedSignal = .4 }, new() { Run = "r2", ShareOfAssignedSignal = .32 } } },
                new() { FamilyUserId = 3, MeanShare = .35, AvailableRunCount = 2, Runs = new() { new() { Run = "r1", ShareOfAssignedSignal = .5 }, new() { Run = "r2", ShareOfAssignedSignal = .2 } } },
            } };
        var spreadManifest = new QuantManifest { FamilyRunShares = spreadStudy };
        var spreadReference = new ReferenceComposition { Name = "Whisker fixture", NormalizeTo = "CreditedFamilies", Rows = new()
            { new() { Label = "A", Percent = 50, FamilyKey = "user:1" }, new() { Label = "B", Percent = 50, FamilyKey = "user:2" } } };
        var spreadResult = ReferenceComparisonStudy.Build(file, spreadManifest, spreadReference);
        var spreads = ReferenceComparisonStudy.RunSpread(file, spreadManifest, new[] { "user:1", "user:2" }, "CreditedFamilies");
        double expectedSd = Math.Sqrt(800);
        Check("whisker SD comes from each run rescaled to the common families", Math.Abs(spreads["user:1"].SampleSdPercent - expectedSd) < 1e-12
            && spreads["user:1"].Runs == 2);
        var spreadFigure = ReferenceComparisonFigure.Build(new[] { spreadResult }, colourMap, project: file, manifest: spreadManifest);
        var spreadSvg = System.Xml.Linq.XElement.Parse(spreadFigure.Scene.BuildSvg());
        var whisker = spreadSvg.Elements().Single(e => e.Attribute("data-plot-role")?.Value == "whisker" && e.Attribute("data-family")?.Value == "user:1");
        var circle = spreadSvg.Elements().Single(e => e.Attribute("data-plot-role")?.Value == "familyquant" && e.Attribute("data-family")?.Value == "user:1");
        double headlinePoint = spreadFigure.Profiles[0].Values.Single(f => f.Key == "user:1").Percent;
        Check("whisker is centred on the rescaled headline point, even when run-wise mean differs",
            Math.Abs(double.Parse(whisker.Attribute("data-whisker-low")!.Value, CultureInfo.InvariantCulture) - (headlinePoint - expectedSd)) < 1e-12
            && Math.Abs(double.Parse(whisker.Attribute("data-whisker-high")!.Value, CultureInfo.InvariantCulture) - (headlinePoint + expectedSd)) < 1e-12
            && whisker.Attribute("data-plot-y")!.Value == circle.Attribute("data-plot-y")!.Value
            && Math.Abs(headlinePoint - 40) > 4);
        Check("sample whisker is about one print pixel and uses quiet grey", whisker.Attribute("stroke")?.Value == FamilyColours.PublicationMuted
            && double.Parse(whisker.Attribute("stroke-width")!.Value, CultureInfo.InvariantCulture) <= .35);
        Check("whisker method and run count are stated in the methods table", spreadFigure.ThreeProfileTable.Caption.Contains("whiskers: +- 1 sample SD of each run's shares after that run is rescaled to the default common families (n runs, denominator n - 1), centred on the plotted headline point")
            && spreadFigure.ThreeProfileTable.Caption.Contains("Complete runs for whiskers: 2"));
        double[] shifts = { 4, -4, 2, -2, 1, -1, 0 };
        var visualStudy = new FamilyRunSharesResult { MembershipSha256 = FamilyStudyMembership.Fingerprint(file), Policy = SharedPeptidePolicy.FamilyUnique,
            Runs = new() { new() { Run = "visual_run1", AssignedSignal = 100 }, new() { Run = "visual_run2", AssignedSignal = 100 } },
            Families = fixture.Headline.Take(7).Select((f, i) => new FamilyRunShareSummary { FamilyUserId = i + 1,
                MeanShare = f.HeadlinePercent / 100, AvailableRunCount = 2,
                Runs = new() { new() { Run = "visual_run1", ShareOfAssignedSignal = (f.HeadlinePercent + shifts[i]) / 100 },
                    new() { Run = "visual_run2", ShareOfAssignedSignal = (f.HeadlinePercent - shifts[i]) / 100 } } }).ToList() };
        var visualManifest = new QuantManifest { FamilyRunShares = visualStudy };
        var finalWide = ReferenceComparisonFigure.Build(new[] { result, secondResult }, colourMap,
            project: file, manifest: visualManifest, variants: new[] { variantResult }, allVariants: true);
        var wideFolder = Path.Combine(folder, "final-175"); Directory.CreateDirectory(wideFolder);
        var finalWideFiles = ReferenceComparisonFigure.Write(finalWide, Path.Combine(wideFolder, "figure"));
        var finalNarrow = ReferenceComparisonFigure.Build(new[] { result, secondResult }, colourMap, PublicationSize.SingleColumn,
            project: file, manifest: visualManifest, variants: new[] { variantResult }, allVariants: true);
        var narrowFolder = Path.Combine(folder, "final-85"); Directory.CreateDirectory(narrowFolder);
        var finalNarrowFiles = ReferenceComparisonFigure.Write(finalNarrow, Path.Combine(narrowFolder, "figure"));
        Check("final three-profile figure writes whiskers and caption at both widths",
            new[] { finalWideFiles, finalNarrowFiles }.All(paths => File.Exists(paths.Svg) && File.Exists(paths.Png) && File.Exists(paths.Pdf))
            && new[] { finalWide, finalNarrow }.All(figure => figure.ThreeProfileTable.Caption.Contains("centred on the plotted headline point"))
            && new[] { wideFolder, narrowFolder }.All(dir => File.ReadAllText(Path.Combine(dir, "caption.txt")).Contains("Overlap sums the smaller family percentages")
                && File.ReadAllText(Path.Combine(dir, "caption.txt")).Length <= 1200)
            && System.Xml.Linq.XElement.Parse(finalWide.Scene.BuildSvg()).Elements()
                .Count(e => e.Attribute("data-plot-role")?.Value == "whisker") == 7
            && System.Xml.Linq.XElement.Parse(finalWide.Scene.BuildSvg()).Elements()
                .Any(e => e.Attribute("data-label")?.Value == "centre-runs" && e.Value == "2 runs"));
        foreach (var files in new[] { finalWideFiles, finalNarrowFiles })
            Check("RC1 every rendered text element reaches 4.5:1 on its actual background at " + files.Geometry.WidthMm + " mm",
                files.Geometry.TextContrasts.Count > 0 && files.Geometry.TextContrasts.All(pair => pair.Ratio >= 4.5),
                PublicationContrastSummary("RC1", files.Geometry));
        Console.WriteLine("Final 175 mm SVG: " + finalWideFiles.Svg);
        Console.WriteLine("Final 175 mm PNG: " + finalWideFiles.Png);
        Console.WriteLine("Final 175 mm PDF: " + finalWideFiles.Pdf);
        Console.WriteLine("Final 85 mm SVG: " + finalNarrowFiles.Svg);
        Console.WriteLine("Final 85 mm PNG: " + finalNarrowFiles.Png);
        Console.WriteLine("Final 85 mm PDF: " + finalNarrowFiles.Pdf);
        var reportHeadline = ReferenceComparisonStudy.Headline(file, storedManifest, "CreditedFamilies");
        Check("comparison headline equals the native stored mean", Math.Abs(reportHeadline.Single(f => f.Key == "user:1").HeadlinePercent!.Value - nativeStudy.Families[0].MeanShare!.Value * 100) < 1e-12);
        var measuredHeadline = ReferenceComparisonStudy.Headline(file, storedManifest, "IdentifiedAndDeNovo");
        Check("selected-base mean uses the report accessor, never pooled shares", Math.Abs(measuredHeadline.Single(f => f.Key == "user:1").HeadlinePercent!.Value - 11.25) < 1e-12
            && Math.Abs(measuredHeadline.Single(f => f.Key == "user:1").HeadlinePercent!.Value - 100d * 330 / 4200) > 1);
        var sourceFile = file.DeepCopy(); sourceFile.ReferenceCompositions = null;
        string cliInput = Path.Combine(folder, "cli-input.fqproj"), cliRef = Path.Combine(folder, "cli-reference.csv"), cliOutput = Path.Combine(folder, "cli-output");
        ProjectStore.WriteFqproj(cliInput, sourceFile, new[] { Qr("identified", "reference_run1", 1, 2, "ACDEFGHIK", 100, 150),
            Qr("identified", "reference_run2", 2, 2, "ACDEFGHIK", 1000, 1500) }, storedManifest);
        File.WriteAllText(cliRef, ReferenceCompositionText.Write(fixture.Reference));
        byte[] inputBefore = System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(cliInput));
        Check("reproducibility command completes the native saved-project route", ReferenceComparisonCommand(new[] { "--reference-comparison", cliInput, cliRef, cliOutput }) == 0);
        Check("reproducibility command never writes the source project", inputBefore.SequenceEqual(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(cliInput)))
            && ProjectStore.ReadFqproj(cliInput).fcf.ReferenceCompositions == null);
        Check("reproducibility command writes its successful geometry gate result", File.ReadAllLines(Path.Combine(cliOutput, "geometry.txt"))
            .Any(line => line.StartsWith("geometry: ok", StringComparison.Ordinal)));
        string exportedHtml = File.ReadAllText(Path.Combine(cliOutput, "comparison.html"));
        Check("named mapping variants are reported together", exportedHtml.Contains("mapping variants", StringComparison.Ordinal)
            && Directory.GetFiles(Path.Combine(cliOutput, "comparison_data"), "reference_variants_*.csv").Length == 1);
        string figureDir = Path.Combine(cliOutput, "figures");
        Check("command writes stable 175 mm and 85 mm figure names",
            File.Exists(Path.Combine(figureDir, "reference_comparison_175mm.svg"))
            && File.Exists(Path.Combine(figureDir, "reference_comparison_85mm.svg"))
            && File.Exists(Path.Combine(figureDir, "reference_comparison_175mm.png"))
            && File.Exists(Path.Combine(figureDir, "reference_comparison_85mm.png"))
            && !Directory.GetFiles(figureDir).Any(path => System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(path), "^reference_\\d+_")));
        Check("command writes four outputs and a reference-bearing project copy", File.Exists(Path.Combine(cliOutput, "comparison.docx")) && File.Exists(Path.Combine(cliOutput, "comparison.html"))
            && File.Exists(Path.Combine(cliOutput, "comparison_supplement.xlsx")) && Directory.GetFiles(Path.Combine(cliOutput, "comparison_data"), "reference_comparison_*.csv").Length == 2
            && Directory.GetFiles(Path.Combine(cliOutput, "comparison_data"), "three_profile_comparison_*.csv").Length == 1
            && ProjectStore.ReadFqproj(Path.Combine(cliOutput, "reference_copy.fqproj")).fcf.ReferenceCompositions![0].Variants.Count == 1);
        Check("all HTML reference numbers independently trace to saved Word and workbook", ReportNumberTrace.RunHtml(Path.Combine(cliOutput, "comparison.html"), cliOutput,
            Path.Combine(folder, "reference-html-trace.csv"), Path.Combine(cliOutput, "reference_copy.fqproj")) == 0);
        ReferenceComparisonPf3CommandTests(Path.Combine(cliOutput, "reference_copy.fqproj"), folder);
        var (panelFile, _, panelHits, panelAssigned, panelManifest) = EffectivePanelFixture();
        EffectivePanelFamilyStudy.Store(panelManifest, panelAssigned, panelHits, panelFile);
        string storedBefore = JsonSerializer.Serialize(panelManifest);
        var panelValues = ReferenceComparisonStudy.Headline(panelFile, panelManifest, "CreditedFamilies");
        Check("panel comparison reuses the effective headline, not summed source families", panelValues.Single(f => f.Key == "panel:main").HeadlinePercent == 50);
        var panelOptions = ReferenceComparisonStudy.Options(panelFile);
        Check("panel aliases and source User IDs resolve to one canonical family", panelOptions.Count == 2
            && new[] { "main", "alias", "panel:alias", "Main group", "11", "22", "user:22" }.All(key => ReferenceComparisonStudy.Resolve(key, panelOptions) == "panel:main"));
        var panelReference = new ReferenceComposition { Name = "Panel comparison fixture", NormalizeTo = "CreditedFamilies", Rows = new()
            { new() { Label = "Main", Percent = 60, FamilyKey = "panel:main" }, new() { Label = "Other", Percent = 40, FamilyKey = "panel:other" } } };
        Check("panel profile comparison has known overlap 90 and leaves stored numbers unchanged", ReferenceComparisonStudy.Build(panelFile, panelManifest, panelReference).Overlap == 90
            && JsonSerializer.Serialize(panelManifest) == storedBefore);
        ReferenceThreeProfileCounterexamples();
        ReferenceComparisonConflictTests();
        PublicationGeometryTests(folder);
        Console.WriteLine("Reference fixture: " + folder);
    }

    private static void ReferenceComparisonCaptionSemanticsTests()
    {
        var reference = new ReferenceComposition { Id = "caption-counterexample", Name = "Synthetic reversed profile", NormalizeTo = "Tic",
            Rows = new() { new() { Label = "Family X", FamilyKey = "user:1", Percent = 10 }, new() { Label = "Family Y", FamilyKey = "user:2", Percent = 90 } } };
        var headline = new[] { new ReferenceFamilyValue("user:1", "Family X", 90), new ReferenceFamilyValue("user:2", "Family Y", 10) };
        var comparison = ReferenceComparisonStudy.Compare(reference, headline);
        var colours = new FamilyColours(); colours.Ensure(headline.Select(f => new FamilyColourRank(f.Key, f.HeadlinePercent)));
        var drawing = ReferenceComparisonFigure.Build(new[] { comparison }, colours);
        Check("PF2 FIG5 native overlap is 20 although both profiles put 100 percent in shared families", comparison.N == 2
            && comparison.Families.Sum(f => f.FamilyQuantPercent) == 100 && comparison.Families.Sum(f => f.ReferencePercent) == 100 && comparison.Overlap == 20);
        Check("PF2 FIG5 legend defines the sum of smaller pairwise-rescaled percentages", drawing.Caption.Contains("smaller", StringComparison.Ordinal)
            && !drawing.Caption.Contains("percent of signal in families present in both", StringComparison.Ordinal));
        Check("PF2 FIG5 legend and methods name the actual selected TIC base", comparison.BaseName == "TIC" && drawing.Caption.Contains("TIC", StringComparison.Ordinal)
            && drawing.ThreeProfileTable.Caption.Contains("TIC", StringComparison.Ordinal)
            && !drawing.ThreeProfileTable.Caption.Contains("percentages of the signal credited to families", StringComparison.Ordinal));
    }

    private static void ReferenceThreeProfileCounterexamples()
    {
        Section("RC1 three-profile and variant counterexamples");
        var headline = new[] { new ReferenceFamilyValue("user:1", "A", 50), new("user:2", "B", 50), new("user:3", "C", 50) };
        ReferenceComposition Ref(string id, string name, (string Label, string Key)[] rows) => new() { Id = id, Name = name,
            NormalizeTo = "CreditedFamilies", Rows = rows.Select(row => new ReferenceCompositionRow { Label = row.Label, FamilyKey = row.Key, Percent = 50 }).ToList() };
        var colours = new FamilyColours(); colours.Ensure(headline.Select(value => new FamilyColourRank(value.Key, value.HeadlinePercent)));
        var ab = Ref("ab", "A and B", new[] { ("A", "user:1"), ("B", "user:2") });
        var bc = Ref("bc", "B and C", new[] { ("B", "user:2"), ("C", "user:3") });
        var left = ReferenceComparisonStudy.Compare(ab, headline);
        var right = ReferenceComparisonStudy.Compare(bc, headline);
        var three = ReferenceComparisonFigure.Build(new[] { left, right }, colours);
        Check("pairwise B is 50 while named three-profile B is 100 in all plotted profiles",
            left.Families.Single(f => f.Key == "user:2").ReferencePercent == 50
            && right.Families.Single(f => f.Key == "user:2").ReferencePercent == 50
            && three.ThreeProfileTable.Rows.Count(row => row[0] == "Default" && row[2] == "user:2" && row[5] == "100.0") == 3
            && three.ThreeProfileTable.Caption.Contains("pairwise comparison tables") && three.ThreeProfileTable.Caption.Contains("three-profile comparison table"));
        var threeCsv = ReportCsvTable.Build(three.ThreeProfileTable.Id, three.ThreeProfileTable.Title,
            ReportReferenceComparison.Csv(three.ThreeProfileTable), three.ThreeProfileTable.Caption);
        Check("three-profile counterexample table and CSV cells agree", threeCsv.Rows.Zip(three.ThreeProfileTable.Rows)
            .All(pair => pair.First.SequenceEqual(pair.Second)));
        var baseReference = Ref("base", "Default A B", new[] { ("A", "user:1"), ("B", "user:2") });
        baseReference.Variants.Add(new() { Id = "remap", Name = "A C", Reason = "Move B to C",
            Mappings = new() { ["B"] = "user:3" } });
        var expanded = ReferenceComparisonStudy.Expand(baseReference);
        var defaultResult = ReferenceComparisonStudy.Compare(expanded[0], headline);
        var variantResult = ReferenceComparisonStudy.Compare(expanded[1], headline);
        var withVariant = ReferenceComparisonFigure.Build(new[] { defaultResult }, colours, variants: new[] { variantResult }, allVariants: true);
        Check("A/B to A/C variant recomputes its own set and draws newly admitted C",
            withVariant.ThreeProfileTable.Rows.Any(row => row[0] == variantResult.Reference.Name && row[2] == "user:3" && row[5] == "50.0")
            && withVariant.ThreeProfileTable.Rows.Any(row => row[0] == "Default" && row[2] == "user:3" && row[6] == "Outside default three-profile common set")
            && System.Xml.Linq.XElement.Parse(withVariant.Scene.BuildSvg()).Elements().Any(e =>
                e.Attribute("data-plot-role")?.Value == "variant-0" && e.Attribute("data-family")?.Value == "user:3"));
        EnsureApplication();
        var variantPreview = new ReferencePublicationView(withVariant);
        variantPreview.Measure(new System.Windows.Size(900, double.PositiveInfinity));
        variantPreview.Arrange(new System.Windows.Rect(new System.Windows.Point(), variantPreview.DesiredSize));
        var variantBitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(900, (int)Math.Ceiling(variantPreview.DesiredSize.Height),
            96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        variantBitmap.Render(variantPreview);
        bool variantHoverWorks = false;
        try
        {
            variantPreview.Highlight("user:3"); variantBitmap.Render(variantPreview);
            variantHoverWorks = variantPreview.HighlightedFamily == "user:3"
                && variantPreview.ToolTip.ToString()!.Contains("50.0%", StringComparison.Ordinal);
        }
        catch (InvalidOperationException) { }
        Check("native preview can highlight a variant-only family using its named F1 value", variantHoverWorks);
        variantPreview.Highlight(null);
        var variantOnlyMarker = System.Xml.Linq.XElement.Parse(withVariant.Scene.BuildSvg()).Elements().Single(mark =>
            mark.Attribute("data-plot-role")?.Value == "variant-0" && mark.Attribute("data-family")?.Value == "user:3");
        double previewScale = variantPreview.ActualWidth / withVariant.Scene.Width;
        variantPreview.HighlightAt(new System.Windows.Point(
            double.Parse(variantOnlyMarker.Attribute("data-marker-x")!.Value, CultureInfo.InvariantCulture) * previewScale,
            double.Parse(variantOnlyMarker.Attribute("data-marker-y")!.Value, CultureInfo.InvariantCulture) * previewScale));
        variantBitmap.Render(variantPreview);
        Check("native mouse hit testing reaches a variant-only marker without inventing default shares",
            variantPreview.HighlightedFamily == "user:3" && variantPreview.HighlightedShareText(0) == null
            && variantPreview.ToolTip.ToString()!.Contains("Outside default three-profile common set", StringComparison.Ordinal)
            && variantPreview.ToolTip.ToString()!.Contains("50.0%", StringComparison.Ordinal));
        variantPreview.Highlight(null);
        var keyboardKeys = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < 3; i++) { variantPreview.MoveHighlight(1); keyboardKeys.Add(variantPreview.HighlightedFamily!); }
        Check("native keyboard navigation visits every drawn key including the variant-only family",
            keyboardKeys.SetEquals(new[] { "user:1", "user:2", "user:3" }));
        variantPreview.Highlight(null); variantPreview.MoveHighlight(-1);
        Check("reverse native navigation can start on the variant-only family", variantPreview.HighlightedFamily == "user:3");
        var precisionRef = Ref("precision", "Precision", new[] { ("A", "user:1"), ("B", "user:2") });
        precisionRef.Rows[0].Percent = 1.234; precisionRef.Rows[1].Percent = 98.766;
        var precisionResult = ReferenceComparisonStudy.Compare(precisionRef,
            new[] { new ReferenceFamilyValue("user:1", "A", 1.234), new ReferenceFamilyValue("user:2", "B", 98.766) });
        var precisionFigure = ReferenceComparisonFigure.Build(new[] { precisionResult }, colours);
        var precisionView = new ReferencePublicationView(precisionFigure); precisionView.Highlight("user:1");
        Check("native preview tooltip uses the named table's F1 lexeme instead of R or G3", precisionView.ToolTip.ToString()!
            .Contains("FamilyQuant: A 1.2%", StringComparison.Ordinal)
            && !precisionView.ToolTip.ToString()!.Contains("1.234%", StringComparison.Ordinal));
        string namedDisplay = precisionFigure.ThreeProfileTable.Rows.Single(row => row[0] == "Default" && row[1] == "FamilyQuant" && row[2] == "user:1")[5];
        precisionView.Measure(new System.Windows.Size(900, double.PositiveInfinity));
        precisionView.Arrange(new System.Windows.Rect(new System.Windows.Point(), precisionView.DesiredSize));
        var precisionBitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(900, (int)Math.Ceiling(precisionView.DesiredSize.Height),
            96, 96, System.Windows.Media.PixelFormats.Pbgra32); precisionBitmap.Render(precisionView);
        Check("native highlighted centre and tooltip share the named F1 cell", namedDisplay == "1.2"
            && precisionView.HighlightedShareText(0) == namedDisplay && precisionView.HighlightedShareText(1) == namedDisplay
            && precisionView.ToolTip.ToString()!.Contains(namedDisplay + "%", StringComparison.Ordinal));
        var excludedWideFigure = ReferenceComparisonFigure.Build(new[] { defaultResult }, colours, variants: new[] { variantResult }, allVariants: true);
        var excludedNarrowFigure = ReferenceComparisonFigure.Build(new[] { defaultResult }, colours,
            PublicationSize.SingleColumn, variants: new[] { variantResult }, allVariants: true);
        var excludedWide = System.Xml.Linq.XElement.Parse(excludedWideFigure.Scene.BuildSvg());
        var excludedNarrow = System.Xml.Linq.XElement.Parse(excludedNarrowFigure.Scene.BuildSvg());
        bool FullExclusion(System.Xml.Linq.XElement svg) => string.Join(" ", svg.Elements()
            .Where(e => e.Attribute("data-variant-excluded") != null).Select(e => e.Value)).Contains("excluded in variant", StringComparison.Ordinal);
        Check("both publication widths spell out excluded in variant at its marker lane", FullExclusion(excludedWide) && FullExclusion(excludedNarrow));
        Check("85 mm full exclusion wraps as two grey italic lines inside its family band",
            excludedNarrow.Elements().Where(mark => mark.Attribute("data-variant-excluded") != null).Select(mark => mark.Value)
                .SequenceEqual(new[] { "excluded in", "variant" })
            && excludedNarrow.Elements().Where(mark => mark.Attribute("data-variant-excluded") != null).All(mark =>
                mark.Attribute("font-style")?.Value == "italic" && mark.Attribute("fill")?.Value == FamilyColours.PublicationMuted
                && excludedNarrow.Elements().Any(band => band.Attribute("data-row-family")?.Value == mark.Attribute("data-variant-row")?.Value
                    && double.Parse(mark.Attribute("y")!.Value, CultureInfo.InvariantCulture) > double.Parse(band.Attribute("data-row-top")!.Value, CultureInfo.InvariantCulture)
                    && double.Parse(mark.Attribute("y")!.Value, CultureInfo.InvariantCulture) < double.Parse(band.Attribute("data-row-bottom")!.Value, CultureInfo.InvariantCulture))));
        var wideGeometry = PublicationFigureGeometry.Check(excludedWideFigure.Scene);
        var narrowGeometry = PublicationFigureGeometry.Check(excludedNarrowFigure.Scene);
        Check("175 mm label containment uses the same geometry gate as export", !wideGeometry.Issues.Any(issue => issue.Kind == "label-outside-family-band"), string.Join("\n", wideGeometry.Lines));
        Check("85 mm label containment uses the same geometry gate as export", !narrowGeometry.Issues.Any(issue => issue.Kind == "label-outside-family-band"), string.Join("\n", narrowGeometry.Lines));
        var withoutB = Ref("withoutB", "Without B", new[] { ("A", "user:1"), ("B", "user:2") });
        withoutB.Variants.Add(new() { Id = "drop", Name = "A only", Reason = "Map B to unobserved C", Mappings = new() { ["B"] = "user:3" } });
        var dropped = ReferenceComparisonStudy.Expand(withoutB);
        var axisHeadline = new[] { new ReferenceFamilyValue("user:1", "A", 50), new("user:2", "B", 50), new("user:3", "C", 0) };
        var axisFigure = ReferenceComparisonFigure.Build(new[] { ReferenceComparisonStudy.Compare(dropped[0], axisHeadline) }, colours,
            variants: new[] { ReferenceComparisonStudy.Compare(dropped[1], axisHeadline) }, allVariants: true);
        var axisXml = System.Xml.Linq.XElement.Parse(axisFigure.Scene.BuildSvg());
        Check("axis reaches a variant that becomes 100 percent and keeps every marker within the plot",
            axisXml.Elements().Any(e => e.Attribute("data-axis-value")?.Value == "100")
            && axisXml.Elements().Where(e => e.Attribute("data-marker-x") != null).All(e =>
                double.Parse(e.Attribute("data-marker-x")!.Value, CultureInfo.InvariantCulture) is >= 95 and <= 349));
        var axisNarrow = System.Xml.Linq.XElement.Parse(ReferenceComparisonFigure.Build(
            new[] { ReferenceComparisonStudy.Compare(dropped[0], axisHeadline) }, colours, PublicationSize.SingleColumn,
            variants: new[] { ReferenceComparisonStudy.Compare(dropped[1], axisHeadline) }, allVariants: true).Scene.BuildSvg());
        Check("85 mm axis covers the variant and keeps every marker inside its plot", axisNarrow.Elements()
            .Any(e => e.Attribute("data-axis-value")?.Value == "100")
            && axisNarrow.Elements().Where(e => e.Attribute("data-marker-x") != null).All(e =>
                double.Parse(e.Attribute("data-marker-x")!.Value, CultureInfo.InvariantCulture) is >= 55 and <= 140));
        var midpoint = new ReferenceComposition { Id = "midpoint", Name = "Midpoint", NormalizeTo = "CreditedFamilies", Rows = new()
            { new() { Label = "A", Percent = 63.5, FamilyKey = "user:1" }, new() { Label = "B", Percent = 18.25, FamilyKey = "user:2" },
                new() { Label = "C", Percent = 18.25, FamilyKey = "user:3" } } };
        var midpointHeadline = new[] { new ReferenceFamilyValue("user:1", "A", 50), new("user:2", "B", 25), new("user:3", "C", 25) };
        var midpointResult = ReferenceComparisonStudy.Compare(midpoint, midpointHeadline);
        var midpointFigure = ReferenceComparisonFigure.Build(new[] { midpointResult }, colours);
        var midpointSvg = System.Xml.Linq.XElement.Parse(midpointFigure.Scene.BuildSvg());
        var midpointDocument = new ReportDocument { Sections = new[] { new ReportSection(ReportSectionIds.Results, "Results",
            new ReportBlock[] { ReportReferenceComparison.Table(midpointResult), midpointFigure.ThreeProfileTable, midpointFigure.Inputs }) } };
        var midpointLayout = ReportSupplementLayout.Apply(midpointDocument, new Dictionary<string, string>());
        var midpointSheets = ReportTableSupplements.Complete(midpointLayout.Document, midpointLayout.Sheets);
        var midpointHtml = HtmlReportPayloadBuilder.Build(midpointLayout.Document, midpointSheets,
            context: new HtmlReportContext { ReferenceDrawings = new[] { midpointFigure } });
        var midpointHtmlSvg = System.Xml.Linq.XElement.Parse(midpointHtml.ReferenceDrawings.Single().Svg);
        var midpointCentre = midpointHtmlSvg.Elements().Single(e => e.Attribute("data-label")?.Value == "centre-overlap");
        Check("86.5 overlap uses the same F0 tie rounding in static and HTML views",
            midpointResult.Overlap == 86.5 && midpointSvg.Elements().Any(e => e.Attribute("data-label")?.Value == "centre-overlap" && e.Value == "86%")
            && midpointHtml.Fields[midpointCentre.Attribute("data-overlap-field")!.Value].Text == "86"
            && ReportReferenceComparison.Table(midpointResult).Rows.Any(row => row[1] == "Profile overlap (%)" && row[2] == "86.5"));
        var clampProject = new FamilyClusterFile { MyExtendedFastaItems = new()
        { new() { SequenceIdentifier = "clamp_a", Sequence = "ACDEFGHIK", UserID = 1, USearchID = 1 },
            new() { SequenceIdentifier = "clamp_b", Sequence = "LMNPQRSTV", UserID = 2, USearchID = 2 } } };
        var clampStudy = new FamilyRunSharesResult { MembershipSha256 = FamilyStudyMembership.Fingerprint(clampProject), Policy = SharedPeptidePolicy.FamilyUnique,
            Runs = new() { new() { Run = "r1", AssignedSignal = 1 }, new() { Run = "r2", AssignedSignal = 1 } },
            Families = new() {
                new() { FamilyUserId = 1, MeanShare = .1, AvailableRunCount = 2,
                    Runs = new() { new() { Run = "r1", ShareOfAssignedSignal = 0 }, new() { Run = "r2", ShareOfAssignedSignal = .2 } } },
                new() { FamilyUserId = 2, MeanShare = .9, AvailableRunCount = 2,
                    Runs = new() { new() { Run = "r1", ShareOfAssignedSignal = 1 }, new() { Run = "r2", ShareOfAssignedSignal = .8 } } },
            } };
        var clampManifest = new QuantManifest { FamilyRunShares = clampStudy };
        var clampRef = Ref("clamp", "Clamp", new[] { ("A", "user:1"), ("B", "user:2") });
        var clampResult = ReferenceComparisonStudy.Build(clampProject, clampManifest, clampRef);
        var clampFigure = ReferenceComparisonFigure.Build(new[] { clampResult }, colours, project: clampProject, manifest: clampManifest);
        var clampSvg = System.Xml.Linq.XElement.Parse(clampFigure.Scene.BuildSvg());
        var clampedWhisker = clampSvg.Elements().Single(e => e.Attribute("data-plot-role")?.Value == "whisker"
            && e.Attribute("data-family")?.Value == "user:1");
        var clampRow = clampFigure.Inputs.Rows.Single(row => row[0] == "0" && row[3] == "user:1");
        Check("negative sample-SD whisker end is clamped and visibly marked at zero",
            double.Parse(clampRow[7], CultureInfo.InvariantCulture) < 0 && clampRow[12] == "0"
            && clampedWhisker.Attribute("data-whisker-low")?.Value == "0"
            && clampedWhisker.Attribute("data-whisker-lower-clamped")?.Value == "1"
            && clampSvg.Elements().Count(e => e.Attribute("data-whisker-clamp-mark")?.Value == "1") == 2
            && clampFigure.ThreeProfileTable.Caption.Contains("n - 1") && clampFigure.ThreeProfileTable.Caption.Contains("clamped at zero"));
        var narrowClamp = System.Xml.Linq.XElement.Parse(ReferenceComparisonFigure.Build(new[] { clampResult }, colours,
            PublicationSize.SingleColumn, project: clampProject, manifest: clampManifest).Scene.BuildSvg());
        Check("85 mm lower whisker clamp stays on the axis floor", narrowClamp.Elements().Any(e =>
            e.Attribute("data-plot-role")?.Value == "whisker" && e.Attribute("data-family")?.Value == "user:1"
            && e.Attribute("data-whisker-low")?.Value == "0" && e.Attribute("data-whisker-lower-clamped")?.Value == "1")
            && narrowClamp.Elements().Where(e => e.Attribute("data-marker-x") != null).All(e =>
                double.Parse(e.Attribute("data-marker-x")!.Value, CultureInfo.InvariantCulture) is >= 55 and <= 140));
        for (int width = 0; width < 2; width++)
        {
            var tiedHeadline = new[] { new ReferenceFamilyValue("user:1", "A", 1), new("user:2", "B", 1), new("user:3", "C", 1) };
            var tiedReference = new ReferenceComposition { Id = "tie", Name = "Tie", NormalizeTo = "CreditedFamilies", Rows = new()
                { new() { Label = "A", FamilyKey = "user:1", Percent = 1 }, new() { Label = "B", FamilyKey = "user:2", Percent = 1 },
                    new() { Label = "C", FamilyKey = "user:3", Percent = 1 } } };
            var same = ReferenceComparisonStudy.Compare(tiedReference, tiedHeadline);
            var tiedSecond = Ref("tie2", "Tie two", new[] { ("A", "user:1"), ("B", "user:2"), ("C", "user:3") });
            tiedSecond.Rows.ForEach(row => row.Percent = 1);
            var second = ReferenceComparisonStudy.Compare(tiedSecond, tiedHeadline);
            var coincident = new ReferenceComposition { Id = "tie:variant", SourceReferenceId = "tie", Name = "Tie variant",
                NormalizeTo = "CreditedFamilies", Rows = tiedReference.Rows.Select(row => new ReferenceCompositionRow
                    { Label = row.Label, FamilyKey = row.FamilyKey, Percent = row.Percent }).ToList() };
            var variant = ReferenceComparisonStudy.Compare(coincident, tiedHeadline);
            var tiedFigure = ReferenceComparisonFigure.Build(new[] { same, second }, colours,
                width == 0 ? PublicationSize.DoubleColumn : PublicationSize.SingleColumn, variants: new[] { variant }, allVariants: true);
            var tieGeometry = PublicationFigureGeometry.Check(tiedFigure.Scene);
            Check((width == 0 ? "175" : "85") + " mm three-way tie plus coincident variant passes the export geometry gate",
                tieGeometry.IsValid, string.Join("\n", tieGeometry.Lines));
        }
        var oldPlacement = new PublicationFigure(PublicationSize.DoubleColumn, 40, "Pre-fix label placement");
        oldPlacement.Path("M 15 20 H 490 V 48 H 15 Z", FamilyColours.PublicationRowBand);
        oldPlacement.TagLastAttribute("data-row-family", "user:1");
        oldPlacement.Text(92, 36, "Synthetic long family label X", 8, "end");
        oldPlacement.TagLastAttribute("data-band-family", "user:1");
        oldPlacement.Circle(95, 34, 3.4, FamilyColours.Palette[0]);
        var oldGeometry = PublicationFigureGeometry.Check(oldPlacement);
        Check("pre-fix 175 mm anchor still trips label-outside-family-band and marker-label",
            oldGeometry.Issues.Any(issue => issue.Kind == "label-outside-family-band" && issue.Family == "user:1")
            && oldGeometry.Issues.Any(issue => issue.Kind == "marker-label" && issue.Family == "user:1"),
            string.Join("\n", oldGeometry.Lines));
        var oldHeaders = new PublicationFigure(PublicationSize.DoubleColumn, 30, "Pre-fix value headers");
        oldHeaders.Text(438, 20, "Referenceone Titletwo", 7, "end");
        oldHeaders.Text(487, 20, "Referenceone Titlethree", 7, "end");
        var oldHeaderGeometry = PublicationFigureGeometry.Check(oldHeaders);
        Check("pre-fix 49 pt header gap still trips text-text",
            oldHeaderGeometry.Issues.Any(issue => issue.Kind == "text-text"), string.Join("\n", oldHeaderGeometry.Lines));
        var longHeadline = new[]
        {
            new ReferenceFamilyValue("user:1", "Synthetic long family label X", 0.4),
            new ReferenceFamilyValue("user:2", "Other family", 15),
            new ReferenceFamilyValue("user:3", "Third family", 35),
            new ReferenceFamilyValue("user:4", "Fourth family", 50),
        };
        ReferenceComposition LongRef(string id, string title) => new()
        {
            Id = id, Name = title, FigureTitle = title, FigureSubtitle = "Published shares", NormalizeTo = "CreditedFamilies",
            Rows = new()
            {
                new() { Label = "Small", FamilyKey = "user:1", Percent = 0.4 },
                new() { Label = "Mid", FamilyKey = "user:2", Percent = 15 },
                new() { Label = "High", FamilyKey = "user:3", Percent = 35 },
                new() { Label = "Top", FamilyKey = "user:4", Percent = 50 },
            },
        };
        var longColours = new FamilyColours();
        longColours.Ensure(longHeadline.Select(value => new FamilyColourRank(value.Key, value.HeadlinePercent)));
        var longLeft = ReferenceComparisonStudy.Compare(LongRef("long-a", "Referenceone Titletwo"), longHeadline);
        var longRight = ReferenceComparisonStudy.Compare(LongRef("long-b", "Referenceone Titlethree"), longHeadline);
        for (int width = 0; width < 2; width++)
        {
            var fixedFigure = ReferenceComparisonFigure.Build(new[] { longLeft, longRight }, longColours,
                width == 0 ? PublicationSize.DoubleColumn : PublicationSize.SingleColumn);
            var fixedGeometry = PublicationFigureGeometry.Check(fixedFigure.Scene);
            Check((width == 0 ? "175" : "85") + " mm long labels, a near-zero marker and two long headers clear the gate",
                fixedGeometry.IsValid, string.Join("\n", fixedGeometry.Lines));
        }
    }

    private static void ReferenceComparisonConflictTests()
    {
        Section("RC1 assignment conflict stays out of the comparison");
        var file = new FamilyClusterFile
        {
            FamilyPanel = new()
            {
                Families = new()
                {
                    new() { Key = "kept", DisplayName = "Kept group" },
                    new() { Key = "split", DisplayName = "Split group" },
                }
            },
            MyExtendedFastaItems = new()
            {
                new() { SequenceIdentifier = "conflict_kept", UserID = 41, USearchID = 41, Sequence = "ACDEFGHIK", Description = "Kept synthetic family" },
                new() { SequenceIdentifier = "conflict_split_a", UserID = 42, USearchID = 42, Sequence = "ACDEFGHIKLM", Description = "Split synthetic family" },
                new() { SequenceIdentifier = "conflict_split_b", UserID = 42, USearchID = 42, Sequence = "ACDEFGHIKLMNP", Description = "Split synthetic family" },
            },
            PanelProteinAssignments = new()
            {
                new() { ProteinIndex = 0, Identifier = "conflict_kept", FamilyUserId = 41, IsApplied = true, PanelFamilyKey = "kept" },
                new() { ProteinIndex = 1, Identifier = "conflict_split_a", FamilyUserId = 42, IsApplied = true, PanelFamilyKey = "kept" },
                new() { ProteinIndex = 2, Identifier = "conflict_split_b", FamilyUserId = 42, IsApplied = true, PanelFamilyKey = "split" },
            }
        };
        MakePanelAssignmentsCurrent(file, new EvidenceClassificationOptions { ScopeTerms = new[] { "selected" } });
        var map = PanelAssignmentEvidenceStore.GetCurrentFamilyMap(file);
        Check("current map flags only the two-key family", map.IsCurrent && map.UserFamilies[42].HasConflict
            && map.UserFamilies[41].PanelFamilyKey == "kept" && !map.UserFamilies[41].HasConflict);
        var manifest = new QuantManifest
        {
            FamilyRunShares = new()
            {
                MembershipSha256 = FamilyStudyMembership.Fingerprint(file),
                Method = FamilyCompositionStudy.RunSharesMethod,
                Policy = SharedPeptidePolicy.FamilyUnique,
                Runs = { new() { Run = "conflict_run", AssignedSignal = 100, MeasuredSignal = 100, IdentifiedSignal = 100, TotalIonCurrent = 100 } },
                Families =
                {
                    new() { FamilyUserId = 41, MeanShare = 0.5, AvailableRunCount = 1, PooledShare = 0.5, PooledSignal = 50,
                        Runs = { new() { Run = "conflict_run", Signal = 50, IdentifiedSignal = 50, ShareOfAssignedSignal = 0.5, ShareOfMeasuredSignal = 0.5, ShareOfTic = 0.5 } } },
                    new() { FamilyUserId = 42, MeanShare = 0.5, AvailableRunCount = 1, PooledShare = 0.5, PooledSignal = 50,
                        Runs = { new() { Run = "conflict_run", Signal = 50, IdentifiedSignal = 50, ShareOfAssignedSignal = 0.5, ShareOfMeasuredSignal = 0.5, ShareOfTic = 0.5 } } },
                }
            }
        };
        var headline = ReferenceComparisonStudy.Headline(file, manifest, "CreditedFamilies");
        var kept = headline.Single(f => f.Key == "panel:kept");
        var split = headline.Single(f => f.Key == "panel:split");
        var user = headline.FirstOrDefault(f => f.Key == "user:42");
        Check("a clean family that shares a panel key with a conflict keeps its headline", kept.UnavailableReason == null && kept.HeadlinePercent == 50);
        Check("a panel key reached only through a conflict is not a zero observation", split.UnavailableReason == "assignment conflict" && split.HeadlinePercent == null);
        Check("a stored user id of a conflicted family is named as a conflict", user != null && user.UnavailableReason == "assignment conflict" && user.HeadlinePercent == null);
        var reference = new ReferenceComposition
        {
            Name = "Conflict mapping fixture", NormalizeTo = "CreditedFamilies",
            Rows = new()
            {
                new() { Label = "Kept row", Percent = 70, FamilyKey = "panel:kept" },
                new() { Label = "Split row", Percent = 20, FamilyKey = "panel:split" },
                new() { Label = "Conflict user", Percent = 10, FamilyKey = "user:42" },
            }
        };
        var result = ReferenceComparisonStudy.Build(file, manifest, reference);
        Console.WriteLine("Conflict exclusions: " + string.Join(" | ", result.Excluded.Select(r => r.Label + " = " + r.Reason)));
        Check("assignment conflict rows are excluded by that reason and are not compared",
            result.Families.Count == 1 && result.Families[0].Key == "panel:kept" && result.Families[0].HeadlinePercent == 50
            && result.Excluded.Any(r => r.Label == "Split row" && r.Reason == "assignment conflict")
            && result.Excluded.Any(r => r.Label == "Conflict user" && r.Reason == "assignment conflict")
            && result.Excluded.All(r => r.Label != "Kept row"));
    }
}
