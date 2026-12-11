using FamilyQuant.Report;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    private static void PeptideSharingPublicationTests(FamilyClusterFile project, PeptideSharingResult study, string output)
    {
        Check("PU1 colour assignments persist on the project copy", project.FamilyColours != null && study.ColourRanking.All(r => project.FamilyColours.ByFamily.ContainsKey(r.Key)));
        string colours = JsonSerializer.Serialize(project.FamilyColours), numbers = JsonSerializer.Serialize(study.Series);
        XNamespace svg = "http://www.w3.org/2000/svg";
        foreach (var size in new[] { PublicationSize.SingleColumn, PublicationSize.DoubleColumn })
        {
            var drawing = PeptideSharingPublication.Build(study, project, size);
            var xml = XDocument.Parse(drawing.BuildSvg());
            var contrast = PublicationFigureGeometry.Check(drawing);
            Check("PU1 every rendered text element reaches 4.5:1 on its actual background " + size,
                contrast.TextContrasts.Count > 0 && contrast.TextContrasts.All(pair => pair.Ratio >= 4.5), PublicationContrastSummary("PU1", contrast));
            Check("PU1 paper figure has exact publication width " + size, drawing.WidthMm == (size == PublicationSize.SingleColumn ? 85 : 175)
                && xml.Root!.Attribute("width")!.Value == (size == PublicationSize.SingleColumn ? "85mm" : "175mm"));
            Check("PU1 paper figure retains vector text and minimum type size " + size, !xml.Descendants(svg + "image").Any()
                && xml.Descendants(svg + "text").All(t => double.Parse(t.Attribute("font-size")!.Value, CultureInfo.InvariantCulture) >= 7));
            string colour = project.FamilyColours!.Get(study.ColourKeys[1]);
            var protein = xml.Descendants(svg + "path").Last(p => p.Attribute("fill")?.Value == colour);
            var family = xml.Descendants(svg + "path").Last(p => p.Attribute("fill")?.Value == PeptideSharingPublication.Tint(colour));
            double Width(XElement path) => double.Parse(Regex.Match(path.Attribute("d")!.Value, @" h ([^ ]+)").Groups[1].Value, CultureInfo.InvariantCulture);
            Check("PU1 nested bar widths use the native 10/30 ratio " + size, Math.Abs(Width(protein) / Width(family) - 1.0 / 3) < 1e-14);
            Check("PU1 figure has A/B and compact whole-percent overall readings " + size,
                new[] { "A", "B", "10%", "30%" }.All(value => xml.Descendants(svg + "text").Any(t => t.Value == value))
                && new[] { PeptideSharingPublication.SharedResidualColour, PeptideSharingPublication.UnattributedResidualColour, PeptideSharingPublication.ContaminantResidualColour }.All(fill =>
                    xml.Descendants(svg + "path").Any(p => p.Attribute("fill")?.Value == fill)));
            var overallSegments = xml.Descendants(svg + "path").Where(p => Regex.IsMatch(p.Attribute("d")?.Value ?? "", @"^M [^ ]+ 53 h [^ ]+ v 24 ")).ToArray();
            double ruleFont = size == PublicationSize.DoubleColumn ? 8 : 7;
            Check("PF2 FIG2 rule labels are centred on their bars " + size, new[] { "Protein-unique", "Family-unique" }.Select((name, index) =>
                Math.Abs(double.Parse(xml.Descendants(svg + "text").Single(t => t.Value == name).Attribute("y")!.Value, CultureInfo.InvariantCulture)
                    - (53 + index * 32 + 12 + ruleFont / 3)) < .001).All(value => value));
            string[] residualFills = overallSegments.Skip(2).Take(3).Select(p => p.Attribute("fill")!.Value).ToArray();
            Check("PF2 FIG2 residual slivers have distinct lightness and a chromatic shared bucket " + size, residualFills.Length == 3
                && residualFills.Distinct().Count() == 3 && residualFills.Any(c => c.Substring(1, 2) != c.Substring(3, 2))
                && Enumerable.Range(0, 3).All(a => Enumerable.Range(a + 1, 2 - a).All(b => ChartPalette.ContrastRatio(BrushOf(residualFills[a]), BrushOf(residualFills[b])) >= 1.5)));
            Check("PF2 FIG2 overall protein ink is distinct from the first family's blue " + size, overallSegments.Length >= 1
                && ChartPalette.ContrastRatio(BrushOf(overallSegments[0].Attribute("fill")!.Value), BrushOf(project.FamilyColours!.Get(study.ColourKeys[1]))) >= 1.8);
            Check("PU1 figure contains no title, subtitle, E notation or bold text " + size,
                xml.Descendants(svg + "text").All(t => !t.Value.Contains("Protein-unique against", StringComparison.Ordinal)
                    && !t.Value.Contains("PSM only", StringComparison.Ordinal) && !Regex.IsMatch(t.Value, @"\d(?:\.\d+)?E[+-]\d+")
                    && t.Attribute("font-weight")?.Value == "400"));
            Check("PU1 direct residual labels replace the legend and number block " + size,
                new[] { "shared 30.0", "unattributed 15.0", "contaminants 25.0" }.All(label => xml.Descendants(svg + "text").Any(t => t.Value == label))
                && xml.Descendants(svg + "text").All(t => !t.Value.Contains('±') && t.Value != "Shared" && t.Value != "Family-only"));
            var residualLabels = xml.Descendants(svg + "text").Where(t => t.Value is "shared 30.0" or "unattributed 15.0" or "contaminants 25.0").ToArray();
            Check("PU1 residual labels form one right-aligned stack " + size, residualLabels.Length == 3
                && residualLabels.Select(t => t.Attribute("x")!.Value).Distinct().Count() == 1
                && residualLabels.All(t => t.Attribute("text-anchor")?.Value == "end"));
            var elbowLines = xml.Descendants(svg + "line").Where(l => l.Attribute("stroke-width")?.Value == "0.45").ToArray();
            Check("PU1 residual leaders use elbows without diagonal fan lines " + size, elbowLines.Length == 6
                && elbowLines.All(l => l.Attribute("x1")!.Value == l.Attribute("x2")!.Value || l.Attribute("y1")!.Value == l.Attribute("y2")!.Value));
            double X(XElement path) => double.Parse(Regex.Match(path.Attribute("d")!.Value, @"M ([^ ]+)").Groups[1].Value, CultureInfo.InvariantCulture);
            Check("PU1 overall and family bars have the same left origin " + size,
                X(xml.Descendants(svg + "path").First(p => p.Attribute("data-overall-rule")?.Value == "Protein-unique" && p.Attribute("data-overall-segment")?.Value == "Protein-unique")) == X(protein));
            string oldAnnotation = project.MyExtendedFastaItems[0].UserAnnotation;
            project.MyExtendedFastaItems[0].UserAnnotation = "Snake venom metalloproteinase";
            var longer = XDocument.Parse(PeptideSharingPublication.Build(study, project, size).BuildSvg());
            project.MyExtendedFastaItems[0].UserAnnotation = oldAnnotation;
            Check("PU1 label column adapts to the longest displayed label " + size,
                X(longer.Descendants(svg + "path").First(p => p.Attribute("data-overall-rule")?.Value == "Protein-unique" && p.Attribute("data-overall-segment")?.Value == "Protein-unique"))
                    > X(xml.Descendants(svg + "path").First(p => p.Attribute("data-overall-rule")?.Value == "Protein-unique" && p.Attribute("data-overall-segment")?.Value == "Protein-unique")));
            Check("PU1 wraps labels at spaces without splitting a word that fits " + size,
                longer.Descendants(svg + "text").Any(t => t.Value == "metalloproteinase"));
            Check("PU1 family columns and x-axis are explicitly labelled " + size,
                xml.Descendants(svg + "text").Any(t => t.Value == "% of identified peptide ion current")
                && xml.Descendants(svg + "text").Any(t => t.Value == "kept by")
                && xml.Descendants(svg + "text").Any(t => t.Value.Contains("family-unique", StringComparison.Ordinal) && (t.Value.Contains('/') || t.Value.Contains('%'))));
            Check("PU1 ranked family ratios use primary ink " + size,
                xml.Descendants(svg + "text").Single(t => t.Value == "33%").Attribute("fill")?.Value == FamilyColours.PublicationInk);
            var selected = PeptideSharingPublication.SelectRows(study, project, size);
            Check("PU1 figure uses canonical headline families and an Others row " + size,
                selected.Count == 2 && selected[0].FamilyIds.SequenceEqual(new[] { 1 }) && selected[^1].IsOthers
                && selected[0].Label == "Family" && !selected[0].Label.Contains("(F", StringComparison.Ordinal));
        }
        static SolidColorBrush BrushOf(string hex) => new(Color.FromRgb(
            byte.Parse(hex.Substring(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(hex.Substring(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(hex.Substring(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
        var textBackgrounds = new[] { ("#FFFFFF", FamilyColours.Palette[0]), (FamilyColours.PublicationInk, PeptideSharingPublication.Tint(FamilyColours.Palette[0])) }
            .Append(("#FFFFFF", PeptideSharingPublication.OverallProteinColour))
            .Append((FamilyColours.PublicationInk, PeptideSharingPublication.Tint(PeptideSharingPublication.OverallProteinColour)))
            .Concat(FamilyColours.Palette.Select(colour => (FamilyColours.PublicationInk, PeptideSharingPublication.Tint(colour))))
            .Append((FamilyColours.PublicationInk, PeptideSharingPublication.Tint(FamilyColours.Neutral("shared between families"))));
        double[] contrasts = textBackgrounds.Select(pair => ChartPalette.ContrastRatio(BrushOf(pair.Item1), BrushOf(pair.Item2))).ToArray();
        Check("PU1 text keeps at least 4.5:1 on every text-bearing fill and family tint", contrasts.All(ratio => ratio >= 4.5),
            "lowest " + contrasts.Min().ToString("F2", CultureInfo.InvariantCulture) + ":1");
        Check("PU1 changing figure size changes no stored colour or quantity", JsonSerializer.Serialize(project.FamilyColours) == colours
            && JsonSerializer.Serialize(study.Series) == numbers);
        var variable = JsonSerializer.Deserialize<PeptideSharingResult>(JsonSerializer.Serialize(study))!;
        foreach (var series in variable.Series.Where(s => s.Basis == "PSM only" && !s.FamilyUserId.HasValue && s.Population == "Ion current"))
        {
            double[] values = series.Metric switch
            {
                "Protein-unique" => new[] { .1, .3 }, "Family-unique" => new[] { .4, .4 },
                "Shared between families" => new[] { .6, .6 }, _ => new[] { 0d, 0d },
            };
            series.Runs = values.Select((v, i) => new PeptideSharingReading { Run = "r" + i, Fraction = v }).ToList();
            series.Mean = values.Average(); series.SampleSd = Math.Abs(values[0] - values[1]) / Math.Sqrt(2);
        }
        string uncertainty = PeptideSharingPublication.StatisticsCaption(variable);
        Check("PU1 family-only SD uses paired run differences and their covariance", uncertainty.Split('\n').Count(t => t.EndsWith("20.0 ± 14.1%", StringComparison.Ordinal)) == 2);
        Check("PU1 small SD is bounded in the caption instead of rounded to zero", uncertainty.Contains("± <0.1%", StringComparison.Ordinal)
            && !uncertainty.Contains("± 0.0%", StringComparison.Ordinal));
        var discarded = JsonSerializer.Deserialize<PeptideSharingResult>(JsonSerializer.Serialize(study))!;
        foreach (var series in discarded.Series.Where(s => s.Basis == "PSM only" && s.FamilyUserId == null && s.Population == "Ion current"))
        {
            double value = series.Metric switch { "Protein-unique" => .42, "Family-unique" => .97,
                "Shared between families" => .016, "Unattributed" => .008, "Contaminants" => .006, _ => 0 };
            series.Mean = value; series.Runs.ForEach(r => r.Fraction = value);
        }
        foreach (var size in new[] { PublicationSize.SingleColumn, PublicationSize.DoubleColumn })
        {
            var drawing = XDocument.Parse(PeptideSharingPublication.Build(discarded, project, size).BuildSvg());
            Check("PU1 discarded increment is hatched and both rule increments are direct labels " + size,
                drawing.Descendants(svg + "path").Any(p => p.Attribute("fill")?.Value == PeptideSharingPublication.Tint(FamilyColours.Neutral("shared between families")))
                && drawing.Descendants(svg + "line").Count(l => l.Attribute("stroke")?.Value == FamilyColours.Neutral("unattributed")) > 3
                && drawing.Descendants(svg + "text").Any(t => t.Value == "55% discarded:")
                && drawing.Descendants(svg + "text").Any(t => t.Value == "+55% family-only"));
        }
        var wide = Directory.GetFiles(output, "peptide_sharing_175mm.svg", SearchOption.AllDirectories).OrderBy(File.GetLastWriteTimeUtc).Last();
        var png = BitmapDecoder.Create(new Uri(Path.ChangeExtension(wide, ".png")), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        Check("PU1 command produces 175 mm PNG at 300 DPI", Math.Abs(png.DpiX - 300) < .1 && png.PixelWidth == (int)Math.Round(175 * 300 / 25.4));
        Check("PU1 command produces SVG and PDF through the shared writer", File.ReadAllBytes(Path.ChangeExtension(wide, ".pdf")).Take(5)
            .SequenceEqual(new byte[] { 37, 80, 68, 70, 45 }) && File.ReadAllText(wide).Contains("Arial", StringComparison.Ordinal));
        Check("PU1 command produces the matching 85 mm vector figure", Directory.GetFiles(output, "peptide_sharing_85mm.svg", SearchOption.AllDirectories).Any());
        string caption = File.ReadAllText(Path.Combine(Path.GetDirectoryName(wide)!, "caption.txt"));
        Check("PU1 caption carries the base, definitions, n and SD convention", caption.Contains("PSM-only base", StringComparison.Ordinal)
            && caption.Contains("I/L folded", StringComparison.Ordinal) && caption.Contains("Reverse_ decoys excluded", StringComparison.Ordinal)
            && caption.Contains("n = 1", StringComparison.Ordinal) && caption.Contains("sample SD uses n-1", StringComparison.Ordinal)
            && caption.Contains("full per-family table", StringComparison.Ordinal));
        Check("PF2 FIG2 concise caption names its identified-peptide-ion-current base", PeptideSharingPublication.Caption(study, project).Length <= 900
            && caption.Length <= 1200 && caption.Contains("percentages of identified-peptide ion current", StringComparison.OrdinalIgnoreCase));
        Check("PU1 small printed values never use E notation", PeptideSharingPublication.Value(.00005) == "< 0.1"
            && PeptideSharingPublication.Value(.049) == "< 0.1" && PeptideSharingPublication.Value(9.2633) == "9.3");
        var typeface = new Typeface("Arial");
        Check("PU1 Arial numeric glyphs have tabular advance widths", typeface.TryGetGlyphTypeface(out var glyphs)
            && Enumerable.Range('0', 10).Select(c => glyphs.AdvanceWidths[glyphs.CharacterToGlyphMap[c]]).Distinct().Count() == 1);
        string source = Path.Combine(output, "peptide_sharing.fqproj"), before = FileFingerprint.Sha256(source);
        PeptideSharingFigureExport(source, Path.Combine(output, "figure-only-" + Guid.NewGuid().ToString("N")));
        Check("PU1 figure-only export leaves the reviewed numeric project byte-identical", FileFingerprint.Sha256(source) == before);
        PeptideSharingPublicationMembershipTests();
        PeptideSharingThinLayoutTests(output);
        Console.WriteLine("PU1 publication figure: " + wide);
    }

    private static void PeptideSharingThinLayoutTests(string output)
    {
        var project = new FamilyClusterFile { MyExtendedFastaItems = new()
        {
            new() { SequenceIdentifier = "synthetic-a", UserID = 1, UserAnnotation = "Family A", Sequence = "ACDEFGHIKVVVVVVVKWWWWWWWK" },
            new() { SequenceIdentifier = "synthetic-b", UserID = 1, UserAnnotation = "Family A", Sequence = "VVVVVVVK" },
            new() { SequenceIdentifier = "synthetic-c", UserID = 2, UserAnnotation = "Family B", Sequence = "WWWWWWWK" },
            new() { SequenceIdentifier = "contaminant_synthetic", UserID = 3, UserAnnotation = "Contaminants", Sequence = "QQQQQQQK" },
        } };
        string[] sequences = { "ACDEFGHIK", "VVVVVVVK", "WWWWWWWK", "TTTTTTTK", "QQQQQQQK" };
        double[] signals = { 419, 550, 14, 15, 2 };
        var rows = sequences.Select((sequence, i) => Qr("identified", "thin", i + 1, 2, sequence, signals[i], signals[i])).ToList();
        var manifest = new QuantManifest { PerRunTic = new() { ["thin"] = 10000 } };
        PeptideSharingStudy.Store(manifest, rows, project);
        var study = manifest.PeptideSharing!;
        double Mean(string metric) => study.Series.Single(s => s.Basis == "PSM only" && s.Population == "Ion current" && s.FamilyUserId == null && s.Metric == metric).Mean!.Value;
        Check("PF2 FIG2 thin residual fixture comes from native 419/550/14/15/2 ion currents", Math.Abs(Mean("Protein-unique") - .419) < 1e-12
            && Math.Abs(Mean("Family-unique") - .969) < 1e-12 && Math.Abs(Mean("Shared between families") - .014) < 1e-12
            && Math.Abs(Mean("Unattributed") - .015) < 1e-12 && Math.Abs(Mean("Contaminants") - .002) < 1e-12);
        string before = JsonSerializer.Serialize(study), colours = JsonSerializer.Serialize(project.FamilyColours);
        string beforeCsv = PeptideSharingReport.Csv(study, PeptideSharingReport.Labels(study, project));
        string folder = Path.Combine(output, "pf2-thin-residuals");
        var files = PeptideSharingPublication.Write(study, project, folder, manifest);
        foreach (var file in files)
        {
            XNamespace svg = "http://www.w3.org/2000/svg";
            var xml = XDocument.Load(file.Svg);
            var paths = xml.Descendants(svg + "path").Where(p => Regex.IsMatch(p.Attribute("d")?.Value ?? "", @"^M [^ ]+ 53 h [^ ]+ v 24 ")).ToArray();
            double Width(XElement path) => double.Parse(Regex.Match(path.Attribute("d")!.Value, @" h ([^ ]+)").Groups[1].Value, CultureInfo.InvariantCulture);
            double total = paths.Sum(Width);
            Check("PF2 FIG2 thin residual widths retain exact identified-current shares " + Path.GetFileName(file.Svg), paths.Length == 5
                && new[] { .014, .015, .002 }.Select((share, i) => Math.Abs(Width(paths[i + 2]) / total - share) < 1e-12).All(value => value));
            Check("PF2 FIG2 thin residual caption is concise and names its base " + Path.GetFileName(file.Svg), File.ReadAllText(file.Caption).Length <= 1200
                && File.ReadAllText(file.Caption).Contains("percentages of identified-peptide ion current", StringComparison.OrdinalIgnoreCase));
        }
        Check("PF2 FIG2 presentation changes neither native CSV/study nor stored family colours", before == JsonSerializer.Serialize(study)
            && beforeCsv == (string)PeptideSharingReport.Csv(study, PeptideSharingReport.Labels(study, project)) && colours == JsonSerializer.Serialize(project.FamilyColours));
        Console.WriteLine("PF2 FIG2 synthetic renders: " + folder);
    }

    private static void PeptideSharingPublicationMembershipTests()
    {
        double[] shares = { .18, .16, .14, .12, .10, .08, .07, .05, .04, .03, .02, .01 };
        var project = new FamilyClusterFile { ReportThreshold = .025, MyExtendedFastaItems = shares.Select((_, i) => new FastaItemExtended
            { UserID = i + 1, SequenceIdentifier = "p" + i, Sequence = "AAAAAAAK", Description = "Label " + (i + 1) }).ToList() };
        var study = new PeptideSharingResult();
        for (int i = 0; i < shares.Length; i++)
        {
            int id = i + 1; string key = FamilyColours.UserKey(id);
            study.ColourKeys[id] = key; study.ColourRanking.Add(new(key, shares[i]));
            foreach (string rule in new[] { "Protein-unique", "Family-unique" }) study.Series.Add(new()
                { Basis = "PSM only", FamilyUserId = id, Metric = rule, Mean = shares[i] * (rule == "Protein-unique" ? .5 : 1) });
        }
        var wide = PeptideSharingPublication.SelectRows(study, project, PublicationSize.DoubleColumn);
        var small = PeptideSharingPublication.SelectRows(study, project, PublicationSize.SingleColumn);
        Check("PU1 wide figure respects the report threshold with canonical Others", wide.Count == 11
            && wide[^1].FamilyIds.SequenceEqual(new[] { 11, 12 }) && Math.Abs(wide[^1].FamilyPercent - 3) < 1e-12);
        Check("PU1 85 mm contains top eight plus all remaining eligible families in Others", small.Count == 9
            && small[^1].FamilyIds.SequenceEqual(new[] { 9, 10, 11, 12 }) && Math.Abs(small[^1].FamilyPercent - 10) < 1e-12);
        Check("PU1 row compression conserves the same mean shares", Math.Abs(wide.Sum(r => r.FamilyPercent) - small.Sum(r => r.FamilyPercent)) < 1e-12
            && Math.Abs(wide.Sum(r => r.ProteinPercent) - small.Sum(r => r.ProteinPercent)) < 1e-12);
        project.ReportThreshold = .001;
        var cutoff = PeptideSharingPublication.SelectRows(study, project, PublicationSize.DoubleColumn);
        Check("PU1 figure cutoff is strictly above one percent without changing the report threshold", cutoff.Count(r => !r.IsOthers) == 11
            && cutoff[^1].FamilyIds.SequenceEqual(new[] { 12 }) && project.ReportThreshold == .001);
        var orderedProject = new FamilyClusterFile { ReportThreshold = .001, MyExtendedFastaItems = new[]
        {
            new FastaItemExtended { UserID = 1, SequenceIdentifier = "SVMP", Description = "SVMP" },
            new FastaItemExtended { UserID = 2, SequenceIdentifier = "CTL", Description = "CTL" },
            new FastaItemExtended { UserID = 3, SequenceIdentifier = "SVSP", Description = "SVSP" },
        }.ToList() };
        var orderedStudy = new PeptideSharingResult();
        double[] credited = { .38, .22, .21 }, familyUnique = { .39, .18, .20 };
        for (int i = 0; i < credited.Length; i++)
        {
            int id = i + 1; string key = FamilyColours.UserKey(id);
            orderedStudy.ColourKeys[id] = key;
            orderedStudy.ColourRanking.Add(new(key, credited[i]));
            orderedStudy.Series.Add(new() { Basis = "PSM only", FamilyUserId = id, Metric = "Family-unique", Mean = familyUnique[i] });
            orderedStudy.Series.Add(new() { Basis = "PSM only", FamilyUserId = id, Metric = "Protein-unique", Mean = familyUnique[i] / 2 });
        }
        var ordered = PeptideSharingPublication.SelectRows(orderedStudy, orderedProject, PublicationSize.DoubleColumn);
        Check("PF3 FIG2 follows FIG3's credited-signal order without changing family values",
            ordered.Take(3).Select(row => row.Label).SequenceEqual(new[] { "SVMP", "CTL", "SVSP" })
            && ordered.Take(3).Select(row => row.FamilyPercent).SequenceEqual(new[] { 39d, 18d, 20d })
            && ordered[^1].IsOthers);
        foreach (var series in study.Series.Where(s => s.FamilyUserId > 3)) series.Mean = series.Metric == "Protein-unique" ? .0025 : .005;
        Check("PU1 85 mm shows fewer than eight when fewer families exceed one percent",
            PeptideSharingPublication.SelectRows(study, project, PublicationSize.SingleColumn).Count(r => !r.IsOthers) == 3);
        project.MyExtendedFastaItems[0].Description = "Duplicate"; project.MyExtendedFastaItems[1].Description = "Duplicate";
        var duplicate = PeptideSharingPublication.SelectRows(study, project, PublicationSize.DoubleColumn);
        Check("PU1 appends IDs only to duplicate labels", duplicate[0].Label == "Duplicate (F1)" && duplicate[1].Label == "Duplicate (F2)"
            && duplicate.Where(r => !r.Label.StartsWith("Duplicate", StringComparison.Ordinal)).All(r => !r.Label.Contains("(F", StringComparison.Ordinal)));
        var panel = EffectivePanelFixture();
        var panelStudy = PeptideSharingStudy.Build(panel.Rows, panel.Manifest, panel.File);
        EffectivePanelFamilyStudy.Store(panel.Manifest, panel.Assigned, panel.Hits, panel.File);
        var withBundle = PeptideSharingPublication.SelectRows(panelStudy, panel.File, PublicationSize.DoubleColumn, panel.Manifest);
        var fromRanking = PeptideSharingPublication.SelectRows(panelStudy, panel.File, PublicationSize.DoubleColumn);
        Check("PU1 panel abbreviations and collapsed membership match the report", withBundle.Where(r => !r.IsOthers).Select(r => r.Label).ToHashSet().SetEquals(new[] { "main", "other" })
            && withBundle.Select(r => r.Label).SequenceEqual(fromRanking.Select(r => r.Label))
            && withBundle.Select(r => r.FamilyPercent).SequenceEqual(fromRanking.Select(r => r.FamilyPercent)));
    }
}
