using Microsoft.VisualBasic.FileIO;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace FamilyQuant.Report;

/// <summary>Values already selected for drawing. Registration never computes a study statistic.
/// Error and error bounds use the value's unit; N is absent when the source does not supply it.</summary>
public sealed record PublicationDatum(string Panel, string Series, string Category, double? Value,
    string Unit, string Study, string Field, double? Error = null, int? N = null, string ErrorKind = "",
    double? ErrorLow = null, double? ErrorHigh = null, string Cell = "", IReadOnlyDictionary<string, double?>? Values = null);

public sealed partial class PublicationFigure
{
    private readonly Dictionary<XElement, PublicationDatum> sources = new();
    private readonly Dictionary<string, JsonElement> studies = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, string> labelKeys = new(StringComparer.Ordinal);
    private PublicationDatum? currentSource;
    public string Caption { get; set; } = "";

    private void AddMark(XElement mark)
    {
        mark.SetAttributeValue("data-source-id", marks.Count.ToString(CultureInfo.InvariantCulture));
        marks.Add(mark);
        if (currentSource != null) sources.Add(mark, currentSource);
    }

    public void RegisterStudy(string name, object study) => studies[name] = JsonSerializer.SerializeToElement(study,
        new JsonSerializerOptions { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals });

    public void SourceLast(PublicationDatum datum)
    {
        if (marks.Count == 0) throw new InvalidOperationException("Draw a mark before registering its source.");
        Validate(datum); sources[marks[^1]] = datum;
    }

    /// <summary>Every primitive drawn inside the scope inherits this exact datum, including hatches,
    /// whisker caps and multi-line value labels. Cell groups export one record per map cell.</summary>
    public IDisposable Source(PublicationDatum datum)
    {
        Validate(datum); var previous = currentSource; currentSource = datum;
        return new SourceScope(() => currentSource = previous);
    }
    private sealed class SourceScope(Action restore) : IDisposable
    {
        private Action? pending = restore;
        public void Dispose() { pending?.Invoke(); pending = null; }
    }
    private static void Validate(PublicationDatum datum)
    {
        if (new[] { datum.Value, datum.Error, datum.ErrorLow, datum.ErrorHigh }.Concat(datum.Values?.Values ?? Array.Empty<double?>())
            .Any(value => value.HasValue && !double.IsFinite(value.Value)) || datum.N < 0)
            throw new ArgumentException("Figure source values must be finite and N must be nonnegative.");
    }

    /// <summary>One shared print-label rule. The caller supplies approved labels/abbreviations from
    /// the project. Tight labels and all 85 mm figures use the abbreviation; the full name gets a key.</summary>
    public string FamilyLabel(string fullName, string abbreviation, double room, double points, bool tight = false)
    {
        if (string.IsNullOrWhiteSpace(abbreviation)) abbreviation = AbbreviationOf(fullName);
        if (abbreviation.Length == 0 || !tight && WidthMm > 85 && LabelWidth(fullName, points) <= room) return fullName;
        if (fullName != abbreviation)
        {
            if (labelKeys.TryGetValue(abbreviation, out string? previous) && previous != fullName)
                throw new InvalidDataException("A figure abbreviation names more than one family: " + abbreviation);
            labelKeys[abbreviation] = fullName;
        }
        return abbreviation;
    }
    /// <summary>The abbreviation an approved label carries in its closing parentheses ("Name (ABBR)"), or empty.</summary>
    public static string AbbreviationOf(string fullName)
    {
        var match = Regex.Match(fullName, @"\(([^()]+)\)\s*$", RegexOptions.CultureInvariant);
        return match.Success && !match.Groups[1].Value.Any(char.IsWhiteSpace)
            && (match.Groups[1].Value.Count(char.IsUpper) >= 2 || match.Groups[1].Value.Any(char.IsDigit)) ? match.Groups[1].Value : string.Empty;
    }
    /// <summary>The label-width estimate <see cref="FamilyLabel"/> uses, in points, for laying out a label column.</summary>
    public static double TextWidth(string value, double points) => LabelWidth(value, points);
    private static double LabelWidth(string value, double points) => 1.05 * points * value.Sum(c => c switch
    {
        ' ' or 'i' or 'l' or 'I' or 'j' or '.' or ',' or ':' or ';' => .278,
        't' or 'f' or 'r' or '(' or ')' or '/' or '-' => .35,
        'W' => .95, 'M' or 'm' => .84, 'w' => .74,
        >= 'A' and <= 'Z' => .70, >= '0' and <= '9' => .556,
        _ when c > 255 => 1, _ => .56,
    });
    public string LabelKeyText() => string.Join("\n", labelKeys.Select(pair => pair.Key + " = " + pair.Value))
        + (labelKeys.Count > 0 ? "\n" : "");
    public string CaptionText() => (Caption.Length == 0 ? Title : Caption)
        + (labelKeys.Count == 0 ? "" : "\n\nFamily label key:\n" + LabelKeyText());

    public string SourceStudyJson() => JsonSerializer.Serialize(new
    {
        schema = "FamilyQuant publication source data 1", title = Title, width_mm = WidthMm, height_mm = HeightMm,
        familyquant_version = typeof(PublicationFigure).Assembly.GetName().Version?.ToString() ?? "",
        producer_command = Environment.GetCommandLineArgs().Skip(1).FirstOrDefault(argument => argument.StartsWith("--", StringComparison.Ordinal)) ?? "UI export",
        caption = Caption, studies, scene = marks.Select((mark, index) => new { id = index, svg = mark.ToString(SaveOptions.DisableFormatting),
            source = sources.GetValueOrDefault(mark) }), label_key = labelKeys,
    }, new JsonSerializerOptions { WriteIndented = true });

    public static PublicationFigure FromSourceData(string csv)
    {
        var rows = PublicationFigureSourceData.Read(csv);
        var root = XElement.Parse(PublicationFigureSourceData.ReplotSvg(csv));
        double width = double.Parse(rows[0]["width_mm"], CultureInfo.InvariantCulture);
        if (width != 85 && width != 175) throw new InvalidDataException("A publication source must use 85 or 175 mm width.");
        var figure = new PublicationFigure(width == 85 ? PublicationSize.SingleColumn : PublicationSize.DoubleColumn,
            double.Parse(rows[0]["height_mm"], CultureInfo.InvariantCulture), rows[0]["figure_title"]);
        figure.Caption = rows[0].GetValueOrDefault("caption") ?? "";
        figure.RegisterStudy("original_source_csv", rows);
        foreach (var mark in root.Elements().Where(element => element.Name.LocalName != "title")) figure.AddMark(new XElement(mark));
        for (int index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            double? Number(string field) => row[field].Length == 0 ? null : double.Parse(row[field], CultureInfo.InvariantCulture);
            var datum = new PublicationDatum(row["panel"], row["series_or_family"], row["x_or_category"], Number("value"), row["unit"],
                "original_source_csv", "[" + index + "].value; original field " + row["source_field"], Number("error"),
                row["n"].Length == 0 ? null : int.Parse(row["n"], CultureInfo.InvariantCulture), row["error_kind"], Number("error_low"), Number("error_high"),
                Cell: row["element_ids"].Contains(';') ? "restored-cell-" + index : "",
                Values: row["other_values_json"].Length == 0 ? null : JsonSerializer.Deserialize<Dictionary<string, double?>>(row["other_values_json"]));
            Validate(datum);
            foreach (string id in row["element_ids"].Split(';')) figure.sources[figure.marks[int.Parse(id, CultureInfo.InvariantCulture)]] = datum;
        }
        if (rows[0]["label_key_json"].Length > 0)
            foreach (var pair in JsonSerializer.Deserialize<Dictionary<string, string>>(rows[0]["label_key_json"])!) figure.labelKeys.Add(pair.Key, pair.Value);
        return figure;
    }

    public string SourceDataCsv(string sourceStudyFile)
    {
        var text = new StringBuilder();
        void Row(IEnumerable<string> fields) => text.AppendJoin(',', fields.Select(CsvFormatting.AlwaysQuoted)).Append('\n');
        Row(new[] { "panel", "series_or_family", "x_or_category", "value", "error", "error_kind", "error_low", "error_high", "n", "unit",
            "source_study_file", "source_field", "source_study", "other_values_json", "element_ids", "element_types", "drawn_label", "drawing_svg",
            "figure_title", "width_mm", "height_mm", "label_key_json", "drawn_numbers_json", "caption" });
        string Number(double? value) => value.HasValue ? N(value.Value) : "";
        var cells = marks.Where(mark => !string.IsNullOrEmpty(sources.GetValueOrDefault(mark)?.Cell))
            .GroupBy(mark => sources[mark].Cell, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);
        var usedCells = new HashSet<string>(StringComparer.Ordinal);
        for (int index = 0; index < marks.Count; index++)
        {
            XElement mark = marks[index]; PublicationDatum? datum = sources.GetValueOrDefault(mark);
            var group = new List<XElement> { mark };
            if (!string.IsNullOrEmpty(datum?.Cell))
            {
                if (!usedCells.Add(datum.Cell)) continue;
                group = cells[datum.Cell];
            }
            if (!string.IsNullOrEmpty(datum?.Study) && !studies.ContainsKey(datum.Study))
                throw new InvalidDataException("Figure source study was not registered: " + datum.Study);
            string tagged = (string?)mark.Attribute("data-value") ?? "";
            double? value = datum?.Value ?? (double.TryParse(tagged, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                && double.IsFinite(number) ? number : null);
            string label = string.Join("\n", group.Where(item => item.Name.LocalName == "text").Select(item => item.Value));
            Row(new[] { datum?.Panel ?? "", datum?.Series ?? (string?)mark.Attribute("data-family") ?? (string?)mark.Attribute("data-profile") ?? "",
                datum?.Category ?? (string?)mark.Attribute("data-label") ?? "", Number(value), Number(datum?.Error), datum?.ErrorKind ?? "",
                Number(datum?.ErrorLow), Number(datum?.ErrorHigh), datum?.N?.ToString(CultureInfo.InvariantCulture) ?? "", datum?.Unit ?? "scene geometry in pt",
                sourceStudyFile, datum?.Field ?? "scene[" + index.ToString(CultureInfo.InvariantCulture) + "].svg", datum?.Study ?? "scene",
                datum?.Values == null ? "" : JsonSerializer.Serialize(datum.Values),
                string.Join(";", group.Select(item => item.Attribute("data-source-id")!.Value)),
                string.Join(";", group.Select(item => item.Name.LocalName)), label,
                string.Join("\n", group.Select(item => item.ToString(SaveOptions.DisableFormatting))), Title, N(WidthMm), N(HeightMm),
                index == 0 ? JsonSerializer.Serialize(labelKeys) : "",
                JsonSerializer.Serialize(Regex.Matches(label, @"[+\-\u2212]?(?:\d{1,3}(?:,\d{3})+|\d+)(?:\.\d+)?(?:[eE][+\-]?\d+)?")
                    .Select(match => match.Value).ToArray()), index == 0 ? Caption : "" });
        }
        return text.ToString();
    }
}

/// <summary>The source CSV is sufficient to redraw every vector primitive without reopening a
/// project or recomputing statistics. Original mark order survives map-cell grouping.</summary>
public static class PublicationFigureSourceData
{
    public static IReadOnlyList<IReadOnlyDictionary<string, string>> Read(string csv)
    {
        using var reader = new TextFieldParser(new StringReader(csv)) { HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = false };
        reader.SetDelimiters(",");
        string[] header = reader.ReadFields() ?? throw new InvalidDataException("Figure source header is missing.");
        var rows = new List<IReadOnlyDictionary<string, string>>();
        while (!reader.EndOfData)
        {
            string[] fields = reader.ReadFields() ?? Array.Empty<string>();
            if (fields.Length != header.Length) throw new InvalidDataException("Figure source row has the wrong number of fields.");
            rows.Add(header.Select((name, index) => (name, fields[index])).ToDictionary(pair => pair.name, pair => pair.Item2, StringComparer.Ordinal));
        }
        return rows;
    }
    public static string ReplotSvg(string csv)
    {
        var rows = Read(csv); if (rows.Count == 0) throw new InvalidDataException("Figure source has no drawn marks.");
        var first = rows[0];
        if (rows.Any(row => row["figure_title"] != first["figure_title"] || row["width_mm"] != first["width_mm"] || row["height_mm"] != first["height_mm"]))
            throw new InvalidDataException("Figure source mixes different canvases.");
        double width = double.Parse(first["width_mm"], CultureInfo.InvariantCulture), height = double.Parse(first["height_mm"], CultureInfo.InvariantCulture);
        var elements = rows.SelectMany(row => XElement.Parse("<g>" + row["drawing_svg"] + "</g>").Elements())
            .OrderBy(element => int.Parse(element.Attribute("data-source-id")!.Value, CultureInfo.InvariantCulture)).ToArray();
        foreach (var element in elements)
            element.Attributes().Where(attribute => attribute.IsNamespaceDeclaration && attribute.Name.LocalName == "xmlns"
                && attribute.Value == "http://www.w3.org/2000/svg").Remove();
        if (elements.Select(element => element.Attribute("data-source-id")!.Value).Distinct().Count() != elements.Length)
            throw new InvalidDataException("Figure source repeats a drawn element.");
        string[] allowed = { "text", "path", "line", "circle", "rect", "ellipse", "polygon", "polyline", "image" };
        static bool InertChild(XElement parent, XElement child)
        {
            if (child.Name.NamespaceName != "http://www.w3.org/2000/svg" || child.HasElements) return false;
            if (parent.Name.LocalName == "image" && child.Name.LocalName == "desc") return !child.HasAttributes;
            return parent.Name.LocalName == "text" && child.Name.LocalName == "tspan"
                && child.Attributes().All(a => a.Name == "font-style" && a.Value is "normal" or "italic");
        }
        if (elements.Any(element => element.Name.NamespaceName != "http://www.w3.org/2000/svg" || !allowed.Contains(element.Name.LocalName)
            || element.Elements().Any(child => !InertChild(element, child))
            || element.Attributes().Any(attribute => attribute.Name.LocalName.StartsWith("on", StringComparison.OrdinalIgnoreCase)
                || attribute.Name.LocalName == "style" || attribute.Name.LocalName == "href" && !attribute.Value.StartsWith("data:image/png;base64,", StringComparison.Ordinal)
                || attribute.Name.LocalName is "fill" or "stroke" && attribute.Value.Contains("url(", StringComparison.OrdinalIgnoreCase))))
            throw new InvalidDataException("Figure sources allow only inert publication primitives and embedded PNG images.");
        XNamespace svg = "http://www.w3.org/2000/svg";
        return new XDocument(new XElement(svg + "svg", new XAttribute("width", PublicationFigure.N(width) + "mm"),
            new XAttribute("height", PublicationFigure.N(height) + "mm"),
            new XAttribute("viewBox", "0 0 " + PublicationFigure.N(width * 72 / 25.4) + " " + PublicationFigure.N(height * 72 / 25.4)),
            new XAttribute("font-family", "Arial, sans-serif"), new XAttribute("role", "img"), new XElement(svg + "title", first["figure_title"]), elements)).ToString();
    }
}
