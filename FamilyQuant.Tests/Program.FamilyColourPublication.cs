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
            "#0072B2", "#D55E00", "#009E73", "#CC79A7", "#56B4E9",
            "#882255", "#44AA99", "#AA4499", "#4477AA", "#6699CC",
        };
        static SolidColorBrush BrushOf(string hex) => new(Color.FromRgb(
            byte.Parse(hex.Substring(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(hex.Substring(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(hex.Substring(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
        static double Distance(string left, string right) =>
            ChartPalette.PerceptualDistance(BrushOf(left), BrushOf(right));
        double nearest = double.PositiveInfinity, closest = double.PositiveInfinity;
        for (int i = 0; i < 8; i++)
        {
            if (i < 7) nearest = Math.Min(nearest, Distance(FamilyColours.Palette[i], FamilyColours.Palette[i + 1]));
            for (int j = i + 1; j < 8; j++)
                closest = Math.Min(closest, Distance(FamilyColours.Palette[i], FamilyColours.Palette[j]));
        }
        Check("publication palette leads with eight separable colours and parks the closer blues",
            FamilyColours.Palette.SequenceEqual(publicationOrder));
        Check("adjacent colours in the first eight clear the house distance",
            nearest >= 50, nearest.ToString("F2", CultureInfo.InvariantCulture));
        Check("every pair among the first eight stays apart",
            closest >= 18, closest.ToString("F2", CultureInfo.InvariantCulture));
        Console.WriteLine("First-eight adjacent CIE76 minimum: " + nearest.ToString("F2", CultureInfo.InvariantCulture));
        Console.WriteLine("First-eight closest pair CIE76: " + closest.ToString("F2", CultureInfo.InvariantCulture));
        var colours = new FamilyColours();
        var ranking = new[] { new FamilyColourRank("panel:a", .2), new FamilyColourRank("panel:b", .5), new FamilyColourRank("user:3", .1) };
        Check("colours assigned by full headline ranking", colours.Ensure(ranking)
            && colours.Get("panel:b") == "#0072B2" && colours.Get("panel:a") == "#D55E00" && colours.Get("user:3") == "#009E73");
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
            && reopened.FamilyColours.Get("panel:a") == "#D55E00");
        var scene = new PublicationFigure(PublicationSize.DoubleColumn, 55, "Synthetic publication palette");
        scene.Text(18, 20, "Family colours", 11, bold: true);
        for (int i = 0; i < FamilyColours.Palette.Count; i++)
        {
            double x = 22 + i * 46;
            scene.Circle(x, 45, 9, FamilyColours.Palette[i]);
            scene.Text(x, 66, FamilyColours.Palette[i], 7, "middle");
        }
        scene.Text(18, 95, "85 / 175 mm presets; Arial text; minimum 7 pt; PNG 300 DPI", 8);
        scene.Text(18, 116, "Others / shared / unattributed / contaminants use neutral greys", 8);
        string svg = scene.BuildSvg();
        var xml = XDocument.Parse(svg); XNamespace ns = "http://www.w3.org/2000/svg";
        Check("double column preset is 175 mm and vector text remains text", xml.Root!.Attribute("width")!.Value == "175mm"
            && xml.Descendants(ns + "text").Count() == 13 && !xml.Descendants(ns + "image").Any());
        Check("single column preset is 85 mm", new PublicationFigure(PublicationSize.SingleColumn, 40, "Single").WidthMm == 85);
        bool rejected = false;
        try { scene.Text(1, 1, "Too small", 6.9); } catch (ArgumentOutOfRangeException) { rejected = true; }
        Check("text smaller than 7 pt is refused", rejected);
        var paths = PublicationFigureWriter.Write(scene, Path.Combine(folder, "palette"));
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
