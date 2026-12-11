using FamilyQuant.Operations;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace FamilyQuant.Report;

/// <summary>Fills the offline template with one safely encoded payload. No analysis or clock.
/// Field keys and object properties have fixed ordinal order; array order belongs to the producer.</summary>
public static class HtmlReportWriter
{
    private const string Marker = "<script id=\"fq-data\" type=\"application/json\"></script>";
    private static readonly JsonSerializerOptions Options = CreateOptions();

    public static string PathForReport(string wordPath) => Path.ChangeExtension(wordPath, ".html");

    public static byte[] BuildBytes(HtmlReportPayload payload)
    {
        using var memory = new MemoryStream();
        Write(memory, payload);
        return memory.ToArray();
    }

    public static void Write(string htmlPath, HtmlReportPayload payload, OperationContext? operation = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(htmlPath);
        ArgumentNullException.ThrowIfNull(payload);
        operation?.ThrowIfCancellationRequested();
        string destination = Path.GetFullPath(htmlPath);
        string temporary = Path.Combine(Path.GetDirectoryName(destination)!, ".fq-html-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            // Keep streaming, but publish only a completed page. A serializer failure or
            // cancellation must not replace an existing report with a partial template/JSON.
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                Write(stream, payload);
            operation?.ThrowIfCancellationRequested();
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    // A stored peptide-sharing table can make the page larger than one .NET string. Write the
    // template and the JSON in parts; the bytes match a single insertion.
    private static void Write(Stream stream, HtmlReportPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        using var resource = typeof(HtmlReportWriter).Assembly.GetManifestResourceStream("FamilyQuant.Report.Html.Template")
            ?? throw new InvalidOperationException("The HTML report template is unavailable.");
        using var reader = new StreamReader(resource, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        string template = reader.ReadToEnd().ReplaceLineEndings("\n");
        int position = template.IndexOf(Marker, StringComparison.Ordinal);
        if (position < 0 || template.IndexOf(Marker, position + Marker.Length, StringComparison.Ordinal) >= 0)
            throw new InvalidDataException("The HTML report template must contain one data insertion point.");
        var ordered = payload with { Fields = new SortedDictionary<string, HtmlReportField>(
            payload.Fields.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal), StringComparer.Ordinal) };
        // Default encoding escapes HTML-sensitive characters in every string, including dictionary keys.
        // Never interpolate data into executable script, markup or attributes.
        int insertion = position + Marker.IndexOf('>') + 1;
        var utf8 = new UTF8Encoding(false);
        stream.Write(utf8.GetBytes(template[..insertion]));
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = JavaScriptEncoder.Default, Indented = false }))
            JsonSerializer.Serialize(json, ordered, Options);
        stream.Write(utf8.GetBytes(template[insertion..]));
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(info =>
        {
            if (info.Kind != JsonTypeInfoKind.Object) return;
            var properties = info.Properties.OrderBy(property => property.Name, StringComparer.Ordinal).ToArray();
            info.Properties.Clear();
            foreach (var property in properties) info.Properties.Add(property);
        });
        return new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Encoder = JavaScriptEncoder.Default,
            TypeInfoResolver = resolver,
            WriteIndented = false,
        };
    }
}
