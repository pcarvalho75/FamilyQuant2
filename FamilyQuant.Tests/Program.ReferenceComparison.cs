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
            args => args.Length > 0 && args[0] == "--test-reference-comparison", (_, _) =>
            {
                ReferenceComparisonTests();
                Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
                return failed == 0 ? 0 : 1;
            }),
    ];

    private static (ReferenceComposition Reference, ReferenceFamilyValue[] Headline) ReferenceFixture()
    {
        double[] a = { 30, 25, 15, 10, 8, 7, 5 }, b = { 25, 30, 10, 15, 5, 8, 7 };
        var reference = new ReferenceComposition { Id = "known-seven", Name = "Classical venomics", Citation = "Synthetic Author et al. 2016",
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
        var file = new FamilyClusterFile { ReferenceCompositions = new() { fixture.Reference }, MyExtendedFastaItems = Enumerable.Range(1, 10)
            .Select(i => new FastaItemExtended { SequenceIdentifier = "reference_target_" + i, Sequence = "ACDEFGHIK", Description = "Synthetic family " + i, UserID = i, USearchID = i }).ToList() };
        var options = ReferenceComparisonStudy.Options(file);
        string csv = ReferenceCompositionText.Write(fixture.Reference);
        var read = ReferenceCompositionText.Read(csv, options);
        Check("raw CSV round trip keeps values, traces, citation and mapping", read.Rows.Select(r => r.Percent).SequenceEqual(fixture.Reference.Rows.Select(r => r.Percent))
            && read.Rows.Select(r => r.FamilyKey).SequenceEqual(fixture.Reference.Rows.Select(r => r.FamilyKey)) && read.Citation == fixture.Reference.Citation);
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
        var second = new ReferenceComposition { Id = "second-seven", Name = "Shotgun, spectral counts", Citation = "Synthetic Author et al. 2017", BasisNote = "Synthetic count basis", NormalizeTo = fixture.Reference.NormalizeTo,
            Rows = fixture.Headline.Take(7).Select(f => new ReferenceCompositionRow { Label = f.Label, Percent = f.HeadlinePercent, FamilyKey = f.Key }).ToList() };
        var secondResult = ReferenceComparisonStudy.Compare(second, fixture.Headline);
        var drawing = ReferenceComparisonFigure.Build(new[] { result, secondResult }, colourMap, variants: new[] { variantResult });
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
        Check("publication figure names and cites each reference", firstSvg.Elements().Any(e => e.Attribute("data-reference-name")?.Value == fixture.Reference.Name)
            && firstSvg.Elements().Any(e => e.Attribute("data-reference-name")?.Value == second.Name)
            && firstSvg.Elements().Any(e => e.Attribute("data-citation")?.Value == fixture.Reference.Citation && e.Attribute("fill")?.Value == "#666666"));
        Check("figure key sits above the rows and rounded metrics sit in donut centres", firstSvg.Elements().Count(e => e.Attribute("data-legend-profile") != null) == 3
            && firstSvg.Elements().Any(e => e.Attribute("data-label")?.Value == "centre-overlap" && e.Value == "87%")
            && firstSvg.Elements().Any(e => e.Attribute("data-label")?.Value == "centre-rho" && e.Value == "ρ = 0.82, n = 7")
            && !firstSvg.Value.Contains("Common families; each displayed profile", StringComparison.Ordinal));
        Check("changed mapping is daggered and surviving variant values use smaller pale symbols",
            firstSvg.Elements().Any(e => e.Name.LocalName == "text" && e.Value == "Family 1†")
            && firstSvg.Elements().Any(e => e.Attribute("data-plot-role")?.Value == "variant-0"
                && e.Attribute("stroke")?.Value != colourMap.Get(e.Attribute("data-family")!.Value))
            && drawing.Caption.Contains("Synthetic reason", StringComparison.Ordinal));
        var axisTicks = firstSvg.Elements().Where(e => e.Attribute("data-axis-value") != null)
            .Select(e => double.Parse(e.Attribute("data-axis-value")!.Value, CultureInfo.InvariantCulture)).ToArray();
        Check("dot plot ticks use whole tens and extend above the maximum", axisTicks.SequenceEqual(new[] { 0d, 10d, 20d, 30d, 40d }));
        Check("all publication numbers use tabular figures and no text falls below 7 pt", firstSvg.Elements().Where(e => e.Name.LocalName == "text")
            .All(e => e.Attribute("font-variant-numeric")?.Value == "tabular-nums"
                && double.Parse(e.Attribute("font-size")!.Value, CultureInfo.InvariantCulture) >= 7
                && e.Attribute("font-weight")?.Value is "400" or "500"));
        var figurePaths = ReferenceComparisonFigure.Write(drawing, Path.Combine(folder, "comparison-first"));
        Console.WriteLine("First comparison SVG: " + figurePaths.Svg); Console.WriteLine("First comparison PNG: " + figurePaths.Png);
        Check("caption carries methods and full reference provenance beside figure", File.ReadAllText(Path.Combine(folder, "caption.txt")).Contains(fixture.Reference.Citation)
            && File.ReadAllText(Path.Combine(folder, "caption.txt")).Contains("Points: mean of per-run shares"));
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
            && nativeView.ToolTip.ToString()!.Contains("30%", StringComparison.Ordinal));
        var figureDoc = document with { Sections = new[] { new ReportSection(ReportSectionIds.Results, "Results", new ReportBlock[] { table, ReportReferenceComparison.Table(secondResult), drawing.Inputs }) } };
        var figureLayout = ReportSupplementLayout.Apply(figureDoc, new Dictionary<string, string>());
        var figureSheets = ReportTableSupplements.Complete(figureLayout.Document, figureLayout.Sheets);
        var payload = HtmlReportPayloadBuilder.Build(figureLayout.Document, figureSheets, context: new HtmlReportContext { ReferenceDrawings = new[] { drawing } });
        Check("native HTML carries both exact tables and an interactive SVG", payload.ReferenceComparisons.Count == 2 && payload.ReferenceDrawings.Count == 1
            && payload.ReferenceDrawings[0].Svg.Contains("data-family") && payload.ReferenceDrawings[0].Svg.Contains("data-field"));
        var svgMarks = System.Xml.Linq.XElement.Parse(payload.ReferenceDrawings[0].Svg).Elements().Where(e => e.Attribute("data-field") != null).ToArray();
        Check("every native scientific chart mark binds to a workbook source", svgMarks.Length > 0 && svgMarks.All(e =>
            payload.Fields[e.Attribute("data-field")!.Value].Source.Kind == "workbook-cell" && payload.Fields[e.Attribute("data-field")!.Value].Value.HasValue));
        var centres = System.Xml.Linq.XElement.Parse(payload.ReferenceDrawings[0].Svg).Elements()
            .Where(e => e.Attribute("data-label")?.Value is "centre-overlap" or "centre-rho").ToArray();
        Check("native donut metrics bind to exact Word cells", centres.Length == 4 && centres.All(e => new[] { "data-overlap-field", "data-rho-field", "data-n-field" }
                .All(a => payload.Fields[e.Attribute(a)!.Value].Source.Kind == "word-cell")));
        const string browserCheck = "const host=d.getElementById('reference-native-figures'), svg=host.querySelector('svg');"
            + "const mark=svg.querySelector('[data-family][data-field][data-profile=\"1\"]');const original=svg.querySelector('[data-label=centre-overlap]').textContent;mark.dispatchEvent(new w.Event('pointerenter'));"
            + "const linked=Array.from(svg.querySelectorAll('[data-family]')).filter(e=>e.dataset.family&&e.dataset.family!==mark.dataset.family).every(e=>e.style.opacity==='0.16');"
            + "const centre=svg.querySelector('[data-label=centre-overlap]').textContent;mark.dispatchEvent(new w.Event('pointerleave'));"
            + "return {nativeSvg:!!svg, tables:d.querySelectorAll('#reference-native-tables table').length===2, linkedHighlight:linked, centreReading:centre!==original,"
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
        Check("reference editor has stored list, mapping grid and explained controls", ui.ReferenceList.Items.Count == 1 && ui.Rows.Columns.Count == 3
            && ui.Rows.ToolTip != null && ui.BaseEditor.ToolTip != null && ui.VariantEditor.ToolTip != null && ui.SaveButton.ToolTip != null);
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
        Check("whisker method and run count are stated in caption", spreadFigure.Caption.Contains("whiskers: +- 1 SD of the per-run rescaled shares (n runs), centred on the point")
            && spreadFigure.Caption.Contains("Complete runs for whiskers: 2"));
        double[] shifts = { 4, -4, 2, -2, 1, -1, 0 };
        var visualStudy = new FamilyRunSharesResult { MembershipSha256 = FamilyStudyMembership.Fingerprint(file), Policy = SharedPeptidePolicy.FamilyUnique,
            Runs = new() { new() { Run = "visual_run1", AssignedSignal = 100 }, new() { Run = "visual_run2", AssignedSignal = 100 } },
            Families = fixture.Headline.Take(7).Select((f, i) => new FamilyRunShareSummary { FamilyUserId = i + 1,
                MeanShare = f.HeadlinePercent / 100, AvailableRunCount = 2,
                Runs = new() { new() { Run = "visual_run1", ShareOfAssignedSignal = (f.HeadlinePercent + shifts[i]) / 100 },
                    new() { Run = "visual_run2", ShareOfAssignedSignal = (f.HeadlinePercent - shifts[i]) / 100 } } }).ToList() };
        var visualManifest = new QuantManifest { FamilyRunShares = visualStudy };
        var finalWide = ReferenceComparisonFigure.Build(new[] { result, secondResult }, colourMap,
            project: file, manifest: visualManifest, variants: new[] { variantResult });
        var wideFolder = Path.Combine(folder, "final-175"); Directory.CreateDirectory(wideFolder);
        var finalWideFiles = ReferenceComparisonFigure.Write(finalWide, Path.Combine(wideFolder, "figure"));
        var finalNarrow = ReferenceComparisonFigure.Build(new[] { result, secondResult }, colourMap, PublicationSize.SingleColumn,
            project: file, manifest: visualManifest, variants: new[] { variantResult });
        var narrowFolder = Path.Combine(folder, "final-85"); Directory.CreateDirectory(narrowFolder);
        var finalNarrowFiles = ReferenceComparisonFigure.Write(finalNarrow, Path.Combine(narrowFolder, "figure"));
        Check("final three-profile figure writes whiskers and caption at both widths",
            new[] { finalWideFiles, finalNarrowFiles }.All(paths => File.Exists(paths.Svg) && File.Exists(paths.Png) && File.Exists(paths.Pdf))
            && new[] { wideFolder, narrowFolder }.All(dir => File.ReadAllText(Path.Combine(dir, "caption.txt")).Contains("centred on the point"))
            && System.Xml.Linq.XElement.Parse(finalWide.Scene.BuildSvg()).Elements()
                .Count(e => e.Attribute("data-plot-role")?.Value == "whisker") == 7
            && System.Xml.Linq.XElement.Parse(finalWide.Scene.BuildSvg()).Elements()
                .Any(e => e.Attribute("data-label")?.Value == "centre-runs" && e.Value == "2 runs"));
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
        string exportedHtml = File.ReadAllText(Path.Combine(cliOutput, "comparison.html"));
        Check("named mapping variants are reported together", exportedHtml.Contains("mapping variants", StringComparison.Ordinal)
            && Directory.GetFiles(Path.Combine(cliOutput, "comparison_data"), "reference_variants_*.csv").Length == 1);
        Check("command writes four outputs and a reference-bearing project copy", File.Exists(Path.Combine(cliOutput, "comparison.docx")) && File.Exists(Path.Combine(cliOutput, "comparison.html"))
            && File.Exists(Path.Combine(cliOutput, "comparison_supplement.xlsx")) && Directory.GetFiles(Path.Combine(cliOutput, "comparison_data"), "reference_comparison_*.csv").Length == 2
            && ProjectStore.ReadFqproj(Path.Combine(cliOutput, "reference_copy.fqproj")).fcf.ReferenceCompositions![0].Variants.Count == 1);
        Check("all HTML reference numbers independently trace to saved Word and workbook", ReportNumberTrace.RunHtml(Path.Combine(cliOutput, "comparison.html"), cliOutput,
            Path.Combine(folder, "reference-html-trace.csv"), Path.Combine(cliOutput, "reference_copy.fqproj")) == 0);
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
        ReferenceComparisonConflictTests();
        Console.WriteLine("Reference fixture: " + folder);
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
