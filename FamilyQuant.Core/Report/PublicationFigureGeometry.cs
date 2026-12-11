using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace FamilyQuant.Report;

public sealed record PublicationGeometryIssue(string Kind, string Family, string Element, string? OtherElement = null);
public sealed record PublicationTextContrast(string Element, string Text, string Foreground, string Background, double Ratio);

public sealed record PublicationGeometryResult(string Figure, double WidthMm, IReadOnlyList<PublicationGeometryIssue> Issues)
{
    public IReadOnlyList<PublicationTextContrast> TextContrasts { get; init; } = Array.Empty<PublicationTextContrast>();
    public bool IsValid => Issues.Count == 0;
    private static string Line(string value) => value.Replace('\r', ' ').Replace('\n', ' ');
    public IReadOnlyList<string> Lines => IsValid
        ? new[] { "geometry: ok | width=" + WidthMm.ToString("R", CultureInfo.InvariantCulture) + " mm | figure=" + Line(Figure) }
        : Issues.Select(issue => "geometry: collision | width=" + WidthMm.ToString("R", CultureInfo.InvariantCulture)
            + " mm | family=" + Line(issue.Family) + " | element=" + Line(issue.Element) + " | kind=" + issue.Kind + " | figure=" + Line(Figure)
            + (issue.OtherElement == null ? "" : " | with=" + Line(issue.OtherElement))).ToArray();
}

public sealed class PublicationGeometryException : IOException
{
    public PublicationGeometryResult Result { get; }
    public IReadOnlyList<PublicationGeometryResult> Results { get; }
    public PublicationGeometryException(PublicationGeometryResult result) : this(new[] { result }) { }
    public PublicationGeometryException(IReadOnlyList<PublicationGeometryResult> results)
        : base(string.Join(Environment.NewLine, results.SelectMany(result => result.Lines)))
    {
        Results = results.ToArray();
        Result = Results.First(result => !result.IsValid);
    }
}

/// <summary>The export gate and tests share this checker. Bounds come from the final SVG after
/// fonts/layout are ready in the same Edge renderer used by publication PNG/PDF. No WPF dependency.</summary>
public static class PublicationFigureGeometry
{
    private sealed record Measured(int Index, double X, double Y, double Width, double Height);
    private sealed record Box(double X, double Y, double Width, double Height)
    {
        internal double Right => X + Width;
        internal double Bottom => Y + Height;
        internal Box Inflate(double value) => new(X - value, Y - value, Width + 2 * value, Height + 2 * value);
        internal bool Contains(Box other, double inset) => other.X >= X + inset - .01 && other.Y >= Y + inset - .01
            && other.Right <= Right - inset + .01 && other.Bottom <= Bottom - inset + .01;
        internal bool Overlaps(Box other) => Math.Min(Right, other.Right) - Math.Max(X, other.X) > .01
            && Math.Min(Bottom, other.Bottom) - Math.Max(Y, other.Y) > .01;
        internal bool ContainsCentre(Box other) => other.X + other.Width / 2 >= X - .01 && other.X + other.Width / 2 <= Right + .01
            && other.Y + other.Height / 2 >= Y - .01 && other.Y + other.Height / 2 <= Bottom + .01;
    }
    private sealed record Item(int Index, XElement Element, Box Bounds)
    {
        internal string Family => new[] { (string?)Element.Attribute("data-band-family"), (string?)Element.Attribute("data-variant-row"),
            (string?)Element.Attribute("data-family") }.FirstOrDefault(value => !string.IsNullOrEmpty(value)) ?? "(figure)";
        internal string Name => Element.Name.LocalName + "#" + Index.ToString(CultureInfo.InvariantCulture)
            + ((string?)Element.Attribute("data-plot-role") is string role ? " " + role : "")
            + (Element.Name.LocalName == "text" ? " \"" + Element.Value + "\"" : "");
    }

    public static PublicationGeometryResult Check(PublicationFigure figure)
    {
        ArgumentNullException.ThrowIfNull(figure);
        string svg = figure.BuildSvg();
        var elements = XElement.Parse(svg).Elements().ToArray();
        var measured = Measure(svg);
        string[] supported = { "text", "path", "circle", "line", "rect", "ellipse", "polygon", "polyline" };
        int[] expected = elements.Select((element, index) => (element, index)).Where(pair => supported.Contains(pair.element.Name.LocalName))
            .Select(pair => pair.index).ToArray();
        if (!measured.Select(value => value.Index).Order().SequenceEqual(expected))
            throw new InvalidDataException("The renderer did not measure every publication element exactly once.");
        var items = measured.Select(value =>
        {
            if (value.Index < 0 || value.Index >= elements.Length || !new[] { value.X, value.Y, value.Width, value.Height }.All(double.IsFinite)
                || value.Width < 0 || value.Height < 0) throw new InvalidDataException("Publication geometry measurement is invalid.");
            return new Item(value.Index, elements[value.Index], new Box(value.X, value.Y, value.Width, value.Height));
        }).ToArray();
        var issues = new List<PublicationGeometryIssue>();
        var contrasts = new List<PublicationTextContrast>();
        var bands = items.Where(item => item.Element.Attribute("data-row-family") != null)
            .ToDictionary(item => item.Element.Attribute("data-row-family")!.Value, StringComparer.Ordinal);
        var text = items.Where(item => item.Element.Name.LocalName == "text" && item.Bounds.Width > 0 && item.Bounds.Height > 0).ToArray();
        foreach (var label in text)
        {
            var background = items.Where(item => item.Index < label.Index
                && item.Element.Name.LocalName is "path" or "circle" or "rect" or "ellipse" or "polygon" or "polyline"
                && item.Element.Attribute("fill")?.Value is string fill && fill != "none" && item.Bounds.ContainsCentre(label.Bounds)).LastOrDefault();
            string backgroundColour = background?.Element.Attribute("fill")?.Value ?? FamilyColours.PublicationPaper;
            string textColour = label.Element.Attribute("fill")?.Value ?? FamilyColours.PublicationInk;
            double ratio = FamilyColours.ContrastRatio(textColour, backgroundColour);
            contrasts.Add(new(label.Name, label.Element.Value, textColour, backgroundColour, ratio));
            if (ratio < 4.5)
                issues.Add(new("text-contrast", label.Family, label.Name + " | fill=" + textColour + " | contrast="
                    + ratio.ToString("F3", CultureInfo.InvariantCulture) + ":1", backgroundColour));
        }
        foreach (var label in text.Where(item => item.Element.Attribute("data-band-family") != null || item.Element.Attribute("data-variant-row") != null))
        {
            double inset = label.Element.Attribute("data-variant-row") != null ? 3 : 0;
            if (!bands.TryGetValue(label.Family, out var band) || !band.Bounds.Contains(label.Bounds, inset))
                issues.Add(new("label-outside-family-band", label.Family, label.Name, band?.Name));
        }
        var markers = items.Where(item => item.Element.Attribute("data-marker-x") != null
                || item.Element.Attribute("data-legend-profile") != null || item.Element.Name.LocalName == "circle")
            .Select(item =>
            {
                string? stroke = (string?)item.Element.Attribute("stroke");
                double inflation = stroke is not (null or "none") && double.TryParse((string?)item.Element.Attribute("stroke-width"),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out double width) ? width / 2 : 0;
                return item with { Bounds = item.Bounds.Inflate(inflation) };
            }).ToArray();
        for (int i = 0; i < markers.Length; i++)
        {
            for (int j = i + 1; j < markers.Length; j++)
                if (markers[i].Bounds.Inflate(.5).Overlaps(markers[j].Bounds.Inflate(.5)))
                    issues.Add(new("marker-marker", Family(markers[i], markers[j]), markers[i].Name, markers[j].Name));
            foreach (var label in text)
                if (markers[i].Bounds.Overlaps(label.Bounds))
                    issues.Add(new("marker-label", Family(markers[i], label), markers[i].Name, label.Name));
        }
        for (int i = 0; i < text.Length; i++)
            for (int j = i + 1; j < text.Length; j++)
                if (text[i].Bounds.Overlaps(text[j].Bounds))
                    issues.Add(new("text-text", Family(text[i], text[j]), text[i].Name, text[j].Name));
        return new(figure.Title, figure.WidthMm, issues) { TextContrasts = contrasts };
    }

    private static string Family(Item a, Item b) => a.Family == b.Family ? a.Family
        : a.Family == "(figure)" ? b.Family : b.Family == "(figure)" ? a.Family : a.Family + "; " + b.Family;

    private static IReadOnlyList<Measured> Measure(string svg)
    {
        string? edge = new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles }
            .Select(folder => Path.Combine(Environment.GetFolderPath(folder), "Microsoft", "Edge", "Application", "msedge.exe")).FirstOrDefault(File.Exists);
        if (edge == null) throw new FileNotFoundException("Publication geometry verification requires Microsoft Edge.");
        string parent = Path.Combine(Path.GetTempPath(), "FamilyQuant.Publication.Geometry");
        string stage = Path.Combine(parent, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(stage);
        try
        {
            // getBBox is in SVG user units, independent of the exported DPI. FontFaceSet.ready
            // completes font loading/layout before measurement; only the native renderer measures.
            // https://developer.mozilla.org/en-US/docs/Web/API/SVGGraphicsElement/getBBox
            // https://developer.mozilla.org/en-US/docs/Web/API/FontFaceSet/ready
            const string script = "document.fonts.ready.then(()=>{const rows=Array.from(document.querySelector('svg').children).flatMap((e,index)=>{"
                + "if(!['text','path','circle','line','rect','ellipse','polygon','polyline'].includes(e.localName))return [];"
                + "const b=e.getBBox();return [{index,x:b.x,y:b.y,width:b.width,height:b.height}];});"
                + "document.getElementById('publication-geometry').textContent=JSON.stringify(rows);});";
            string path = Path.Combine(stage, "geometry.html");
            File.WriteAllText(path, "<!doctype html><meta charset=\"utf-8\">" + svg
                + "<pre id=\"publication-geometry\" hidden></pre><script>" + script + "</script>", new UTF8Encoding(false));
            var start = new ProcessStartInfo(edge) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string argument in new[] { "--headless=new", "--disable-gpu", "--no-first-run", "--no-default-browser-check", "--disable-background-networking",
                "--disable-component-update", "--user-data-dir=" + Path.Combine(stage, "profile"), "--dump-dom", "--virtual-time-budget=2000", new Uri(path).AbsoluteUri })
                start.ArgumentList.Add(argument);
            using var process = Process.Start(start) ?? throw new IOException("Could not start the publication geometry renderer.");
            var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
            try
            {
                if (!process.WaitForExit(45000)) throw new TimeoutException("Publication geometry verification timed out.");
                if (process.ExitCode != 0) throw new IOException("Publication geometry verification failed: " + stderr.GetAwaiter().GetResult());
                string dom = stdout.GetAwaiter().GetResult();
                var match = Regex.Match(dom, "<pre[^>]*id=\"publication-geometry\"[^>]*>(.*?)</pre>", RegexOptions.Singleline | RegexOptions.CultureInvariant);
                if (!match.Success || match.Groups[1].Length == 0) throw new InvalidDataException("The renderer did not return publication geometry measurements.");
                return JsonSerializer.Deserialize<List<Measured>>(WebUtility.HtmlDecode(match.Groups[1].Value),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? throw new InvalidDataException("Publication geometry measurements are missing.");
            }
            finally
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                process.WaitForExit(); _ = stdout.GetAwaiter().GetResult(); _ = stderr.GetAwaiter().GetResult();
            }
        }
        finally
        {
            if (Path.GetDirectoryName(Path.GetFullPath(stage)) == parent)
                try { Directory.Delete(stage, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
