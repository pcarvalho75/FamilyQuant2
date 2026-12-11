using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    // Machado, Oliveira and Fernandes (2009), full-severity matrices as exposed by Colour:
    // https://colour.readthedocs.io/en/latest/generated/colour.matrix_cvd_Machado2009.html
    // Apply to linear sRGB, encode again, then measure the existing CIE76 house distance.
    private static double MinimumSimulated(IEnumerable<string> hexes, bool protanopia)
    {
        double[,] matrix = protanopia ? new double[,] { { .152286, 1.052583, -.204868 }, { .114503, .786281, .099216 }, { -.003882, -.048116, 1.051998 } }
            : new double[,] { { .367322, .860646, -.227968 }, { .280085, .672501, .047413 }, { -.011820, .042940, .968881 } };
        SolidColorBrush Simulate(string hex)
        {
            double[] rgb = new[] { 1, 3, 5 }.Select(i => int.Parse(hex.Substring(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255d)
                .Select(v => v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4)).ToArray();
            byte Byte(int channel)
            {
                double linear = Math.Clamp(Enumerable.Range(0, 3).Sum(i => matrix[channel, i] * rgb[i]), 0, 1);
                double encoded = linear <= .0031308 ? 12.92 * linear : 1.055 * Math.Pow(linear, 1 / 2.4) - .055;
                return (byte)Math.Round(encoded * 255);
            }
            return new(Color.FromRgb(Byte(0), Byte(1), Byte(2)));
        }
        var simulated = hexes.Select(Simulate).ToArray();
        return Enumerable.Range(0, simulated.Length).SelectMany(i => Enumerable.Range(i + 1, simulated.Length - i - 1)
            .Select(j => ChartPalette.PerceptualDistance(simulated[i], simulated[j]))).Min();
    }

    [TestCommandTable]
    private static IEnumerable<TestCommand> FamilyColourPublicationCommandTable() =>
    [
        new("--test-family-colour-publication", 10, TestCommandPhase.Raw,
            args => args.Length > 0 && args[0] == "--test-family-colour-publication", (_, _) =>
            {
                FamilyColourPublicationTests();
                Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
                return failed == 0 ? 0 : 1;
            }),
    ];

    private static void FamilyColourPublicationTests()
    {
        Section("RC1a stable family colours and publication drawing");
        string[] publicationOrder =
        {
            "#0072B2", "#EE6C2B", "#573CDD", "#22C38E", "#882255", "#1CB6C4", "#763E19",
            "#AA4499", "#4477AA", "#6699CC",
        };
        static SolidColorBrush BrushOf(string hex) => new(Color.FromRgb(
            byte.Parse(hex.Substring(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(hex.Substring(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(hex.Substring(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
        static double Distance(string left, string right) =>
            ChartPalette.PerceptualDistance(BrushOf(left), BrushOf(right));
        double nearest = double.PositiveInfinity, closest = double.PositiveInfinity;
        for (int i = 0; i < 7; i++)
        {
            if (i < 6) nearest = Math.Min(nearest, Distance(FamilyColours.Palette[i], FamilyColours.Palette[i + 1]));
            for (int j = i + 1; j < 7; j++)
                closest = Math.Min(closest, Distance(FamilyColours.Palette[i], FamilyColours.Palette[j]));
        }
        Check("publication palette leads with seven mutually audited colours and parks the closer blues",
            FamilyColours.Palette.SequenceEqual(publicationOrder));
        Check("adjacent colours in the first seven clear the house distance",
            nearest >= 45, nearest.ToString("F2", CultureInfo.InvariantCulture));
        Check("all 21 first-seven pairs are separated in normal colour",
            closest >= 30, closest.ToString("F2", CultureInfo.InvariantCulture));
        double protan = MinimumSimulated(FamilyColours.Palette.Take(7), protanopia: true);
        double deutan = MinimumSimulated(FamilyColours.Palette.Take(7), protanopia: false);
        Check("all 21 pairs remain distinct under simulated protanopia and deuteranopia",
            protan >= 25 && deutan >= 25, "protan " + protan.ToString("F2", CultureInfo.InvariantCulture)
                + "; deutan " + deutan.ToString("F2", CultureInfo.InvariantCulture));
        Console.WriteLine("First-seven CIE76 minimum (21 pairs): normal " + closest.ToString("F2", CultureInfo.InvariantCulture)
            + "; simulated protanopia " + protan.ToString("F2", CultureInfo.InvariantCulture)
            + "; simulated deuteranopia " + deutan.ToString("F2", CultureInfo.InvariantCulture));
        Check("publication text variant preserves an already readable colour exactly", FamilyColours.TextVariant("#0072B2") == "#0072B2");
        string greenText = FamilyColours.TextVariant("#22C38E");
        Check("publication text variant darkens only L* until paper contrast reaches 4.5", greenText == "#008757"
            && FamilyColours.ContrastRatio(greenText, FamilyColours.PublicationPaper) >= 4.5,
            greenText + " " + FamilyColours.ContrastRatio(greenText, FamilyColours.PublicationPaper).ToString("F2", CultureInfo.InvariantCulture) + ":1");
        var textVariants = FamilyColours.Palette.Take(7).Select(colour => (Source: colour, Text: FamilyColours.TextVariant(colour))).ToArray();
        Check("every first-seven text variant passes on paper and compliant sources stay exact", textVariants.All(pair =>
            FamilyColours.ContrastRatio(pair.Text, FamilyColours.PublicationPaper) >= 4.5
            && (FamilyColours.ContrastRatio(pair.Source, FamilyColours.PublicationPaper) < 4.5 || pair.Text == pair.Source)),
            string.Join("; ", textVariants.Select(pair => pair.Source + " -> " + pair.Text)));
        Check("publication muted grey reaches 4.5:1 on paper", FamilyColours.ContrastRatio(FamilyColours.PublicationMuted, FamilyColours.PublicationPaper) >= 4.5,
            FamilyColours.ContrastRatio(FamilyColours.PublicationMuted, FamilyColours.PublicationPaper).ToString("F2", CultureInfo.InvariantCulture) + ":1");
        Check("PF3 FIG2 shared is neutral slate, distinct from CTL orange and the residual greys",
            FamilyColours.PublicationSharedResidual == "#6B7A8F"
            && FamilyColours.Cie76(FamilyColours.PublicationSharedResidual, FamilyColours.Palette[1]) >= 30
            && FamilyColours.ContrastRatio(FamilyColours.PublicationSharedResidual, FamilyColours.PublicationUnattributedResidual) >= 1.5
            && FamilyColours.ContrastRatio(FamilyColours.PublicationSharedResidual, FamilyColours.PublicationContaminantResidual) >= 1.5,
            "CTL CIE76 " + FamilyColours.Cie76(FamilyColours.PublicationSharedResidual, FamilyColours.Palette[1]).ToString("F2", CultureInfo.InvariantCulture)
            + "; unattributed " + FamilyColours.ContrastRatio(FamilyColours.PublicationSharedResidual, FamilyColours.PublicationUnattributedResidual).ToString("F2", CultureInfo.InvariantCulture)
            + ":1; contaminants " + FamilyColours.ContrastRatio(FamilyColours.PublicationSharedResidual, FamilyColours.PublicationContaminantResidual).ToString("F2", CultureInfo.InvariantCulture) + ":1");
        var colours = new FamilyColours();
        var ranking = new[] { new FamilyColourRank("panel:a", .2), new FamilyColourRank("panel:b", .5), new FamilyColourRank("user:3", .1) };
        Check("colours assigned by full headline ranking", colours.Ensure(ranking)
            && colours.Get("panel:b") == "#0072B2" && colours.Get("panel:a") == "#EE6C2B" && colours.Get("user:3") == "#573CDD");
        string original = JsonSerializer.Serialize(colours);
        Check("reversed and partial rankings never reassign colours", !colours.Ensure(ranking.Reverse())
            && !colours.Ensure(ranking.Take(1)) && JsonSerializer.Serialize(colours) == original);
        Check("new family gets next colour without moving old entries", colours.Ensure(new[] { new FamilyColourRank("panel:new", .9) })
            && colours.Get("panel:b") == "#0072B2" && colours.Get("panel:new") == FamilyColours.Palette[3]);
        Check("reserved buckets have fixed neutral order", FamilyColours.NeutralOrder.SequenceEqual(new[] { "others", "shared between families", "unattributed", "contaminants" })
            && FamilyColours.Neutral("others") == "#777777" && FamilyColours.Neutral("contaminants") == "#555555");
        string folder = Path.Combine(Path.GetTempPath(), "FamilyQuant.Publication.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var file = new FamilyClusterFile { FamilyColours = colours };
        string project = Path.Combine(folder, "colours.fqproj");
        ProjectStore.WriteFqproj(project, file, Array.Empty<QuantRow>(), new QuantManifest());
        var reopened = ProjectStore.ReadFqproj(project).fcf;
        Check("project round trip retains every assigned colour", JsonSerializer.Serialize(reopened.FamilyColours) == JsonSerializer.Serialize(colours));
        Check("reopen then different ranking preserves colours", !reopened.FamilyColours!.Ensure(ranking.Reverse())
            && reopened.FamilyColours.Get("panel:a") == "#EE6C2B");
        var scene = new PublicationFigure(PublicationSize.DoubleColumn, 55, "Synthetic publication palette");
        scene.Text(18, 20, "Family colours", 11, bold: true);
        for (int i = 0; i < FamilyColours.Palette.Count; i++)
        {
            double x = 22 + i * 46;
            scene.Circle(x, 45, 9, FamilyColours.Palette[i]);
            scene.Text(x, 66, FamilyColours.Palette[i], 7, "middle");
        }
        scene.Text(18, 95, "85 / 175 mm presets; Arial text; minimum 7 pt; PNG 300 DPI", 8);
        scene.Text(18, 116, "Shared uses slate; Others / unattributed / contaminants use neutral greys", 8);
        scene.Text(18, 135, "Genus species", 8, italic: true);
        string svg = scene.BuildSvg();
        var xml = XDocument.Parse(svg); XNamespace ns = "http://www.w3.org/2000/svg";
        Check("double column preset is 175 mm and vector text remains text", xml.Root!.Attribute("width")!.Value == "175mm"
            && xml.Descendants(ns + "text").Count() == 14 && !xml.Descendants(ns + "image").Any());
        Check("publication text retains optional italics without changing other text", xml.Descendants(ns + "text")
            .Single(t => t.Value == "Genus species").Attribute("font-style")?.Value == "italic"
            && xml.Descendants(ns + "text").Where(t => t.Value != "Genus species").All(t => t.Attribute("font-style")?.Value == "normal"));
        Check("single column preset is 85 mm", new PublicationFigure(PublicationSize.SingleColumn, 40, "Single").WidthMm == 85);
        bool rejected = false;
        try { scene.Text(1, 1, "Too small", 6.9); } catch (ArgumentOutOfRangeException) { rejected = true; }
        Check("text smaller than 7 pt is refused", rejected);
        var paths = PublicationFigureWriter.Write(scene, Path.Combine(folder, "palette"));
        var swatches = new PublicationFigure(PublicationSize.SingleColumn, 14, "First seven family colours at print size");
        swatches.Text(swatches.Width / 2, 7, "First seven families, 3 mm each", 6, "middle");
        string Coord(double value) => value.ToString("R", CultureInfo.InvariantCulture);
        double square = 3 * 72 / 25.4, gap = 4, start = (swatches.Width - (7 * square + 6 * gap)) / 2;
        for (int i = 0; i < 7; i++)
        {
            double left = start + i * (square + gap), top = 12;
            swatches.Path("M " + Coord(left) + " " + Coord(top) + " h " + Coord(square)
                + " v " + Coord(square) + " h " + Coord(-square) + " Z", FamilyColours.Palette[i]);
            swatches.Text(left + square / 2, top + square + 9, (i + 1).ToString(CultureInfo.InvariantCulture), 6, "middle");
        }
        var strip = PublicationFigureWriter.Write(swatches, Path.Combine(folder, "first-seven-3mm"), 300);
        var stripFrame = BitmapDecoder.Create(new Uri(strip.Png), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        var converted = new FormatConvertedBitmap(stripFrame, PixelFormats.Bgra32, null, 0);
        byte[] pixels = new byte[converted.PixelWidth * converted.PixelHeight * 4]; converted.CopyPixels(pixels, converted.PixelWidth * 4, 0);
        double stripScale = converted.PixelWidth / swatches.Width;
        var sampled = new List<string>();
        for (int i = 0; i < 7; i++)
        {
            int x = (int)Math.Round((start + i * (square + gap) + square / 2) * stripScale);
            int y = (int)Math.Round((12 + square / 2) * stripScale);
            int offset = (y * converted.PixelWidth + x) * 4;
            sampled.Add($"#{pixels[offset + 2]:X2}{pixels[offset + 1]:X2}{pixels[offset]:X2}");
        }
        Check("300 DPI strip paints seven exact 3 mm palette swatches", strip.Dpi == 300 && sampled.SequenceEqual(FamilyColours.Palette.Take(7)));
        double sampledNormal = Enumerable.Range(0, 7).SelectMany(i => Enumerable.Range(i + 1, 6 - i)
            .Select(j => Distance(sampled[i], sampled[j]))).Min();
        double sampledProtan = MinimumSimulated(sampled, protanopia: true), sampledDeutan = MinimumSimulated(sampled, protanopia: false);
        Check("printed swatches retain all 21-pair separations under both simulations", sampledNormal >= 30 && sampledProtan >= 25 && sampledDeutan >= 25);
        Console.WriteLine("3 mm swatch PNG: " + strip.Png);
        Console.WriteLine("3 mm swatch CIE76 minimum: normal " + sampledNormal.ToString("F2", CultureInfo.InvariantCulture)
            + "; protanopia " + sampledProtan.ToString("F2", CultureInfo.InvariantCulture)
            + "; deuteranopia " + sampledDeutan.ToString("F2", CultureInfo.InvariantCulture));
        var png = BitmapDecoder.Create(new Uri(paths.Png), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        Check("PNG has the stated 300 DPI physical dimensions", paths.Dpi == 300 && png.Frames[0].PixelWidth == paths.PixelWidth
            && png.Frames[0].PixelHeight == paths.PixelHeight && Math.Abs(png.Frames[0].DpiX - 300) < .1);
        Check("PDF is produced from the same scene", File.ReadAllBytes(paths.Pdf).Take(5).SequenceEqual(new byte[] { 37, 80, 68, 70, 45 })
            && new FileInfo(paths.Pdf).Length > 1000 && File.ReadAllText(paths.Svg) == svg);
        bool overwrite = false;
        try { PublicationFigureWriter.Write(scene, Path.Combine(folder, "palette")); } catch (IOException) { overwrite = true; }
        Check("publication files cannot silently overwrite an earlier drawing", overwrite);
        Console.WriteLine("Publication SVG: " + paths.Svg);
        Console.WriteLine("Publication PNG: " + paths.Png);
        Console.WriteLine("Publication PDF: " + paths.Pdf);
    }
}
