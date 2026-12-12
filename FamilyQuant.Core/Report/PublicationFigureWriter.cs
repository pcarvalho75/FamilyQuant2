using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace FamilyQuant.Report;

public enum PublicationSize { SingleColumn, DoubleColumn }

/// <summary>A literal text run with an explicit style; callers decide meaning from their own metadata.</summary>
public readonly record struct PublicationTextRun(string Text, bool Italic = false);

/// <summary>One vector scene in typographic points. SVG text stays text. The same SVG is rendered
/// offline by Edge to PNG and PDF; no analysis, plotting or number formatting occurs in the browser.</summary>
public sealed partial class PublicationFigure
{
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";
    private readonly List<XElement> marks = new();
    public double MinimumTextPoints { get; }
    public double WidthMm { get; }
    public double HeightMm { get; private set; }
    public double Width => WidthMm * 72 / 25.4;
    public double Height => HeightMm * 72 / 25.4;
    public string Title { get; }
    public PublicationFigure(PublicationSize size, double heightMm, string title)
    {
        if (!double.IsFinite(heightMm) || heightMm <= 0) throw new ArgumentOutOfRangeException(nameof(heightMm));
        WidthMm = size == PublicationSize.SingleColumn ? 85 : 175;
        HeightMm = heightMm; Title = title; MinimumTextPoints = size == PublicationSize.SingleColumn ? 6 : 7;
    }
    internal static string N(double value) => double.IsFinite(value) ? value.ToString("R", CultureInfo.InvariantCulture)
        : throw new ArgumentException("Publication geometry must be finite.");
    internal void SetHeightPoints(double height)
    {
        if (!double.IsFinite(height) || height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
        HeightMm = height * 25.4 / 72;
    }
    public void Text(double x, double y, string text, double points = 8, string anchor = "start",
        string fill = FamilyColours.PublicationInk, bool bold = false, bool italic = false)
    {
        if (!double.IsFinite(points) || points < MinimumTextPoints) throw new ArgumentOutOfRangeException(nameof(points),
            "Publication text is below the selected width's minimum print size.");
        if (anchor is not ("start" or "middle" or "end")) throw new ArgumentException("Unknown text anchor.", nameof(anchor));
        AddMark(new XElement(Svg + "text", new XAttribute("x", N(x)), new XAttribute("y", N(y)),
            new XAttribute("font-size", N(points)), new XAttribute("text-anchor", anchor), new XAttribute("fill", fill),
            new XAttribute("font-weight", bold ? "500" : "400"), new XAttribute("font-style", italic ? "italic" : "normal"),
            new XAttribute("font-variant-numeric", "tabular-nums"), text));
    }
    /// <summary>Mixed upright/italic runs in one SVG text primitive, measured and replayed by the shared writer.</summary>
    public void TextRuns(double x, double y, IEnumerable<PublicationTextRun> runs, double points = 8, string anchor = "start",
        string fill = FamilyColours.PublicationInk, bool bold = false)
    {
        ArgumentNullException.ThrowIfNull(runs);
        var parts = runs.ToArray();
        if (parts.Any(run => run.Text == null)) throw new ArgumentException("Text runs must have literal text.", nameof(runs));
        parts = parts.Where(run => run.Text.Length > 0).ToArray();
        bool baseItalic = parts.Length > 0 && parts[0].Italic;
        // A literal first run makes XML serialization mixed content, so indentation cannot become visible text.
        Text(x, y, parts.Length == 0 ? "" : parts[0].Text, points, anchor, fill, bold, baseItalic);
        var mark = marks[^1]; mark.SetAttributeValue(XNamespace.Xml + "space", "preserve");
        foreach (var run in parts.Skip(1))
            if (run.Italic == baseItalic) mark.Add(new XText(run.Text));
            else mark.Add(new XElement(Svg + "tspan", new XAttribute("font-style", run.Italic ? "italic" : "normal"), run.Text));
    }

    public void Line(double x1, double y1, double x2, double y2, string colour, double width = .6, double opacity = 1)
    {
        if (!double.IsFinite(opacity) || opacity < 0 || opacity > 1) throw new ArgumentOutOfRangeException(nameof(opacity));
        var line = new XElement(Svg + "line", new XAttribute("x1", N(x1)), new XAttribute("y1", N(y1)),
            new XAttribute("x2", N(x2)), new XAttribute("y2", N(y2)), new XAttribute("stroke", colour), new XAttribute("stroke-width", N(width)));
        if (opacity != 1) line.SetAttributeValue("stroke-opacity", N(opacity));
        AddMark(line);
    }
    public void Circle(double x, double y, double radius, string fill, string stroke = "none", double width = .8) =>
        AddMark(new XElement(Svg + "circle", new XAttribute("cx", N(x)), new XAttribute("cy", N(y)), new XAttribute("r", N(radius)),
            new XAttribute("fill", fill), new XAttribute("stroke", stroke), new XAttribute("stroke-width", N(width))));
    /// <summary>An embedded PNG (a rendered program screen, for example), scaled into the box with its aspect kept.
    /// The geometry check measures text and shapes, not images.</summary>
    public void Image(double x, double y, double width, double height, byte[] png, string description)
    {
        ArgumentNullException.ThrowIfNull(png);
        if (width <= 0 || height <= 0 || png.Length == 0) throw new ArgumentException("A figure image needs nonempty pixels and positive dimensions.");
        AddMark(new XElement(Svg + "image", new XAttribute("x", N(x)), new XAttribute("y", N(y)), new XAttribute("width", N(width)),
            new XAttribute("height", N(height)), new XAttribute("preserveAspectRatio", "xMidYMid meet"),
            new XAttribute("href", "data:image/png;base64," + Convert.ToBase64String(png)), new XElement(Svg + "desc", description)));
    }
    public void Path(string path, string fill, string stroke = "none", double width = .8) =>
        AddMark(new XElement(Svg + "path", new XAttribute("d", path), new XAttribute("fill", fill),
            new XAttribute("stroke", stroke), new XAttribute("stroke-width", N(width)), new XAttribute("stroke-linejoin", "round")));
    public void TagLast(string familyKey, string label, string value = "", string profile = "")
    {
        if (marks.Count == 0) throw new InvalidOperationException("Draw a mark before tagging it.");
        var mark = marks[^1];
        mark.SetAttributeValue("data-family", familyKey); mark.SetAttributeValue("data-label", label);
        mark.SetAttributeValue("data-value", value); mark.SetAttributeValue("data-profile", profile);
    }
    public void TagLastAttribute(string name, string value)
    {
        if (marks.Count == 0 || !name.StartsWith("data-", StringComparison.Ordinal))
            throw new ArgumentException("Draw a mark and use a data attribute.", nameof(name));
        marks[^1].SetAttributeValue(name, value);
    }
    public string BuildSvg() => new XDocument(new XElement(Svg + "svg",
        new XAttribute("width", N(WidthMm) + "mm"), new XAttribute("height", N(HeightMm) + "mm"),
        new XAttribute("viewBox", "0 0 " + N(Width) + " " + N(Height)), new XAttribute("font-family", "Arial, sans-serif"),
        new XAttribute("role", "img"), new XElement(Svg + "title", Title), marks)).ToString();
}

public sealed record PublicationFigureFiles(string Svg, string Png, string Pdf, int Dpi, int PixelWidth, int PixelHeight)
{
    public PublicationGeometryResult Geometry { get; init; } = new("", 0, Array.Empty<PublicationGeometryIssue>());
    public string SourceData { get; init; } = "";
    public string SourceStudy { get; init; } = "";
    public string LabelKey { get; init; } = "";
    public string Caption { get; init; } = "";
}

public static class PublicationFigureWriter
{
    /// <summary>Writes to a new basename. The browser is owned, bounded, offline and always reaped.</summary>
    public static PublicationFigureFiles Write(PublicationFigure figure, string basename, int dpi = 300)
    {
        if (dpi < 72 || dpi > 1200) throw new ArgumentOutOfRangeException(nameof(dpi), "Use 72 to 1200 DPI.");
        string full = Path.GetFullPath(basename);
        string[] destinations = { full + ".svg", full + ".png", full + ".pdf", full + ".geometry.txt",
            full + ".source_data.csv", full + ".source_study.json", full + ".label_key.txt", full + ".caption.txt" };
        if (destinations.Any(File.Exists)) throw new IOException("Choose a new publication figure basename.");
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        string sourceData = figure.SourceDataCsv(Path.GetFileName(destinations[5]));
        string sourceStudy = figure.SourceStudyJson();
        var geometry = PublicationFigureGeometry.Check(figure);
        File.WriteAllLines(destinations[3], geometry.Lines, new UTF8Encoding(false));
        if (!geometry.IsValid) throw new PublicationGeometryException(geometry);
        string? edge = new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles }
            .Select(f => Path.Combine(Environment.GetFolderPath(f), "Microsoft", "Edge", "Application", "msedge.exe")).FirstOrDefault(File.Exists);
        if (edge == null) throw new FileNotFoundException("Publication PNG and PDF rendering requires Microsoft Edge.");
        int width = (int)Math.Round(figure.WidthMm * dpi / 25.4), height = (int)Math.Round(figure.HeightMm * dpi / 25.4);
        string stage = Path.Combine(Path.GetTempPath(), "FamilyQuant.Publication", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try
        {
            string svg = figure.BuildSvg(), page = Path.Combine(stage, "figure.html");
            string css = "html,body{margin:0;padding:0;overflow:hidden;background:white}svg{display:block;width:" + width + "px;height:" + height + "px}"
                + "@page{size:" + PublicationFigure.N(figure.WidthMm) + "mm " + PublicationFigure.N(figure.HeightMm) + "mm;margin:0}"
                + "@media print{svg{width:" + PublicationFigure.N(figure.WidthMm) + "mm;height:" + PublicationFigure.N(figure.HeightMm) + "mm}}";
            File.WriteAllText(page, "<!doctype html><meta charset=\"utf-8\"><style>" + css + "</style>" + svg, new UTF8Encoding(false));
            string png = Path.Combine(stage, "figure.png"), pdf = Path.Combine(stage, "figure.pdf");
            void Render(bool print)
            {
                string profile = Path.Combine(stage, print ? "pdf-profile" : "png-profile");
                var start = new ProcessStartInfo(edge) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                foreach (string arg in new[] { "--headless=new", "--disable-gpu", "--no-first-run", "--no-default-browser-check", "--disable-background-networking",
                    "--disable-component-update", "--hide-scrollbars", "--force-device-scale-factor=1", "--user-data-dir=" + profile,
                    "--window-size=" + width.ToString(CultureInfo.InvariantCulture) + "," + height.ToString(CultureInfo.InvariantCulture),
                    print ? "--print-to-pdf=" + pdf : "--screenshot=" + png, "--no-pdf-header-footer", new Uri(page).AbsoluteUri }) start.ArgumentList.Add(arg);
                using var process = Process.Start(start) ?? throw new IOException("Could not start the publication renderer.");
                var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
                try
                {
                    if (!process.WaitForExit(45000)) throw new TimeoutException("The publication renderer timed out.");
                    if (process.ExitCode != 0 || !File.Exists(print ? pdf : png))
                        throw new IOException("The publication renderer failed: " + stderr.GetAwaiter().GetResult());
                }
                finally
                {
                    if (!process.HasExited) process.Kill(entireProcessTree: true);
                    process.WaitForExit();
                    _ = stdout.GetAwaiter().GetResult(); _ = stderr.GetAwaiter().GetResult();
                }
            }
            Render(false); Render(true);
            SetPngDpi(png, dpi);
            File.WriteAllText(destinations[0], svg, new UTF8Encoding(false));
            File.Copy(png, destinations[1]); File.Copy(pdf, destinations[2]);
            File.WriteAllText(destinations[4], sourceData, new UTF8Encoding(false));
            File.WriteAllText(destinations[5], sourceStudy, new UTF8Encoding(false));
            File.WriteAllText(destinations[6], figure.LabelKeyText(), new UTF8Encoding(false));
            File.WriteAllText(destinations[7], figure.CaptionText(), new UTF8Encoding(false));
            return new(destinations[0], destinations[1], destinations[2], dpi, width, height)
                { Geometry = geometry, SourceData = destinations[4], SourceStudy = destinations[5], LabelKey = destinations[6], Caption = destinations[7] };
        }
        finally
        {
            // Only this operation's GUID directory under its literal temp parent is removed.
            if (Path.GetDirectoryName(Path.GetFullPath(stage)) == Path.Combine(Path.GetTempPath(), "FamilyQuant.Publication"))
                try { Directory.Delete(stage, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static void SetPngDpi(string path, int dpi)
    {
        // PNG pHYs records pixels per metre. Preserve every original image byte and add only
        // physical-size metadata after IHDR, replacing any renderer-supplied pHYs chunk.
        byte[] source = File.ReadAllBytes(path);
        using var output = new MemoryStream();
        output.Write(source, 0, 8);
        byte[] chunk = new byte[21];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(chunk.AsSpan(0, 4), 9);
        Encoding.ASCII.GetBytes("pHYs").CopyTo(chunk, 4);
        int metres = (int)Math.Round(dpi / .0254);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(chunk.AsSpan(8, 4), metres);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(chunk.AsSpan(12, 4), metres);
        chunk[16] = 1;
        uint crc = uint.MaxValue;
        foreach (byte value in chunk.AsSpan(4, 13))
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++) crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xEDB88320u : 0);
        }
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(17, 4), ~crc);
        for (int offset = 8; offset < source.Length;)
        {
            int count = checked(System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(source.AsSpan(offset, 4)) + 12);
            string type = Encoding.ASCII.GetString(source, offset + 4, 4);
            if (type != "pHYs") output.Write(source, offset, count);
            if (type == "IHDR") output.Write(chunk);
            offset = checked(offset + count);
        }
        File.WriteAllBytes(path, output.ToArray());
    }
}
