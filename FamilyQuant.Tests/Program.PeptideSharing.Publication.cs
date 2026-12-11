using FamilyQuant.Report;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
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
            Check("PU1 paper figure has exact publication width " + size, drawing.WidthMm == (size == PublicationSize.SingleColumn ? 85 : 175)
                && xml.Root!.Attribute("width")!.Value == (size == PublicationSize.SingleColumn ? "85mm" : "175mm"));
            Check("PU1 paper figure retains vector text and minimum type size " + size, !xml.Descendants(svg + "image").Any()
                && xml.Descendants(svg + "text").All(t => double.Parse(t.Attribute("font-size")!.Value, CultureInfo.InvariantCulture) >= 7));
            string colour = project.FamilyColours!.Get(study.ColourKeys[1]);
            var protein = xml.Descendants(svg + "path").Single(p => p.Attribute("fill")?.Value == colour);
            var family = xml.Descendants(svg + "path").Single(p => p.Attribute("stroke")?.Value == colour);
            double Width(XElement path) => double.Parse(Regex.Match(path.Attribute("d")!.Value, @" h ([^ ]+)").Groups[1].Value, CultureInfo.InvariantCulture);
            Check("PU1 paired bar widths use the native 10/30 ratio " + size, Math.Abs(Width(protein) / Width(family) - 1.0 / 3) < 1e-14);
            Check("PU1 paper figure labels base, both kept percentages and grey closure rows " + size,
                xml.Descendants(svg + "text").Any(t => t.Value.Contains("PSM only", StringComparison.Ordinal))
                && xml.Descendants(svg + "text").Any(t => t.Value.Contains("Protein-unique  10%", StringComparison.Ordinal))
                && xml.Descendants(svg + "text").Any(t => t.Value.Contains("Family-unique  30%", StringComparison.Ordinal))
                && new[] { "shared between families", "unattributed", "contaminants" }.All(bucket =>
                    xml.Descendants(svg + "path").Any(p => p.Attribute("fill")?.Value == FamilyColours.Neutral(bucket))));
        }
        Check("PU1 changing figure size changes no stored colour or quantity", JsonSerializer.Serialize(project.FamilyColours) == colours
            && JsonSerializer.Serialize(study.Series) == numbers);
        var wide = Directory.GetFiles(output, "peptide_sharing_175mm.svg", SearchOption.AllDirectories).OrderBy(File.GetLastWriteTimeUtc).Last();
        var png = BitmapDecoder.Create(new Uri(Path.ChangeExtension(wide, ".png")), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        Check("PU1 command produces 175 mm PNG at 300 DPI", Math.Abs(png.DpiX - 300) < .1 && png.PixelWidth == (int)Math.Round(175 * 300 / 25.4));
        Check("PU1 command produces SVG and PDF through the shared writer", File.ReadAllBytes(Path.ChangeExtension(wide, ".pdf")).Take(5)
            .SequenceEqual(new byte[] { 37, 80, 68, 70, 45 }) && File.ReadAllText(wide).Contains("Arial", StringComparison.Ordinal));
        Check("PU1 command produces the matching 85 mm vector figure", Directory.GetFiles(output, "peptide_sharing_85mm.svg", SearchOption.AllDirectories).Any());
        Console.WriteLine("PU1 publication figure: " + wide);
    }
}
