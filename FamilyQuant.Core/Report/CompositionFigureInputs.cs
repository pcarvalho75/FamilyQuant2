using Microsoft.VisualBasic.FileIO;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FamilyQuant.Report;

public sealed record CompositionDecoySummary(int DecoyOnlyPsms, int MixedPsms, int ReversedSpectra, int? TotalSpectra);

/// <summary>Imports native producer outputs, without a new search or signal allocation.</summary>
public sealed class CompositionFigureInputs
{
    public IReadOnlyList<CompositionClosureRow>? Closure { get; init; }
    public IReadOnlySet<string>? MovedProteins { get; init; }
    public PeptideSharingResult? OwnershipStudy { get; init; }
    public CompositionDecoySummary? Decoys { get; init; }
    public IReadOnlyList<CompositionInputReceipt> Receipts { get; init; } = Array.Empty<CompositionInputReceipt>();
    public IReadOnlyList<string> Notices { get; init; } = Array.Empty<string>();
    public static readonly string[] ClosureKeys = { "Family-unique", "Shared between families", "Contaminants", "Unattributed", PeptideSharingStudy.AssignmentConflicts };

    public static CompositionFigureInputs Read(FamilyClusterFile project, List<QuantRow> rows, QuantManifest manifest,
        string? pu1Folder = null, string? moves = null, string? decoys = null, CompositionInputReceipt? projectReceipt = null)
    {
        var receipts = new List<CompositionInputReceipt>(); var notices = new List<string>();
        if (projectReceipt != null) receipts.Add(projectReceipt);
        string? Existing(string kind, string? path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                string reason = kind + ": NA; " + (string.IsNullOrWhiteSpace(path) ? "input not supplied." : "input file is absent.");
                receipts.Add(new(kind, path ?? "", "", reason)); notices.Add(reason); return null;
            }
            path = Path.GetFullPath(path);
            receipts.Add(new(kind, path, FileFingerprint.Sha256(path), "Read")); return path;
        }
        string? pu1 = Existing("PU1", pu1Folder == null ? null : Path.Combine(pu1Folder, PeptideSharingReport.CsvFile));
        if (pu1 != null && File.Exists(Path.Combine(Path.GetDirectoryName(pu1)!, "peptide_sharing_provenance.csv")))
            _ = Existing("PU1 provenance sidecar", Path.Combine(Path.GetDirectoryName(pu1)!, "peptide_sharing_provenance.csv"));
        var closure = pu1 == null ? null : ReadPu1(pu1);
        string? movesFile = Existing("CF1 moves", moves), decoyFile = Existing("Decoy check", decoys);
        IReadOnlySet<string>? moved = movesFile == null ? null : ReadMoves(movesFile);
        PeptideSharingResult? ownership = null;
        if (pu1 != null)
        {
            ownership = manifest.PeptideSharing;
            if (ownership == null)
            {
                string copyPath = Path.Combine(Path.GetDirectoryName(pu1)!, "peptide_sharing.fqproj");
                string? copy = File.Exists(copyPath) || moved != null ? Existing("PU1 ownership project", copyPath) : null;
                if (copy != null)
                {
                    using var archive = ZipFile.OpenRead(copy);
                    var entry = archive.GetEntry("manifest.json") ?? throw new InvalidDataException("The PU1 ownership project has no manifest.");
                    using var stream = entry.Open();
                    ownership = JsonSerializer.Deserialize<OwnershipManifest>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })?.PeptideSharing;
                }
            }
            if (ownership != null)
            {
                PeptideSharingStudy.RequireCurrent(ownership, rows, project);
                VerifyClosureStudy(closure!, ownership);
            }
            else if (moved != null) notices.Add("CF1 overlay: NA; no current stored PU1 representative ownership is available.");
        }
        var decoySummary = decoyFile == null ? null : ReadDecoys(decoyFile);
        foreach (var receipt in receipts.Where(r => r.Sha256.Length > 0 && r.Kind != "Project"))
            if (FileFingerprint.Sha256(receipt.File) != receipt.Sha256) throw new IOException("A composition source changed while it was read: " + receipt.Kind);
        return new() { Closure = closure, MovedProteins = moved, OwnershipStudy = ownership,
            Decoys = decoySummary, Receipts = receipts, Notices = notices };
    }

    private sealed class OwnershipManifest { public PeptideSharingResult? PeptideSharing { get; set; } }

    private static TextFieldParser CsvReader(string path)
    {
        var parser = new TextFieldParser(path) { HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = false };
        parser.SetDelimiters(","); return parser;
    }
    private static Dictionary<string, int> Header(TextFieldParser parser, params string[] required)
    {
        string[] columns = parser.ReadFields() ?? throw new InvalidDataException("An input CSV has no header.");
        if (columns.Length > 0) columns[0] = columns[0].TrimStart('\uFEFF');
        if (columns.Distinct(StringComparer.Ordinal).Count() != columns.Length) throw new InvalidDataException("An input CSV has duplicate columns.");
        var header = columns.Select((name, index) => (name, index)).ToDictionary(p => p.name, p => p.index, StringComparer.Ordinal);
        foreach (string name in required) if (!header.ContainsKey(name)) throw new InvalidDataException("Input CSV is missing column " + name + ".");
        return header;
    }
    private static double? Number(string text)
    {
        if (text.Length == 0) return null;
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || !double.IsFinite(value))
            throw new InvalidDataException("Input CSV contains a non-finite or invalid number.");
        return value;
    }

    /// <summary>PeptideSharingReport.Csv: exact value_fraction columns are used; display cells are retained.</summary>
    public static IReadOnlyList<CompositionClosureRow> ReadPu1(string path)
    {
        using var parser = CsvReader(path);
        var header = Header(parser, "basis", "scope", "rule", "statistic", "run", "numerator", "base", "value", "unit",
            "sample_sd", "available_runs", "value_fraction", "sample_sd_fraction");
        var selected = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.Ordinal);
        while (!parser.EndOfData)
        {
            string[] cells = parser.ReadFields() ?? Array.Empty<string>();
            if (cells.Length != header.Count) throw new InvalidDataException("PU1 CSV has an inconsistent row width.");
            string Cell(string key) => cells[header[key]];
            if (Cell("basis") != "PSM and de novo" || Cell("scope") != "Overall ion current" || !ClosureKeys.Contains(Cell("rule"), StringComparer.Ordinal)) continue;
            string key = Cell("rule");
            if (!selected.ContainsKey(key)) selected[key] = new();
            selected[key].Add(header.ToDictionary(p => p.Key, p => cells[p.Value], StringComparer.Ordinal));
        }
        return ClosureKeys.Select(key =>
        {
            if (!selected.TryGetValue(key, out var values)) throw new InvalidDataException("PU1 CSV is missing the supplementary closure row " + key + ".");
            var means = values.Where(row => row["statistic"] == "Run mean").ToArray();
            if (means.Length != 1) throw new InvalidDataException("PU1 CSV needs exactly one run mean per closure bucket.");
            var mean = means[0];
            if (mean["unit"] != "%" || !int.TryParse(mean["available_runs"], NumberStyles.None, CultureInfo.InvariantCulture, out int n))
                throw new InvalidDataException("PU1 closure has an invalid unit or available-run count.");
            var runs = values.Where(row => row["statistic"] == "Per run").Select(row => new CompositionClosureReading(row["run"],
                Number(row["numerator"]), Number(row["base"]), Number(row["value_fraction"]), row["value"])).ToArray();
            if (runs.GroupBy(r => r.Run, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() != 1)) throw new InvalidDataException("PU1 closure repeats a run.");
            return new CompositionClosureRow(key, key == "Family-unique" ? "Families" : key == PeptideSharingStudy.AssignmentConflicts ? "Assignment conflicts" : key, runs,
                Number(mean["value_fraction"]), Number(mean["sample_sd_fraction"]), n, mean["value"], mean["sample_sd"], "%",
                Number(mean["value_fraction"]).HasValue ? "" : "PU1 measured base is unavailable.");
        }).ToArray();
    }

    /// <summary>PanelConflictResolver.MovesCsv: Protein is the complete stored identifier.</summary>
    public static IReadOnlySet<string> ReadMoves(string path)
    {
        using var parser = CsvReader(path);
        var header = Header(parser, "Protein", "FromUserID", "ToUserID", "Rule");
        var identifiers = new HashSet<string>(StringComparer.Ordinal);
        while (!parser.EndOfData)
        {
            var cells = parser.ReadFields() ?? Array.Empty<string>();
            if (cells.Length != header.Count || string.IsNullOrWhiteSpace(cells[header["Protein"]])) throw new InvalidDataException("CF1 moves has an invalid row.");
            if (!identifiers.Add(cells[header["Protein"]])) throw new InvalidDataException("CF1 moves repeats a protein identifier.");
        }
        return identifiers;
    }

    /// <summary>bm1_checks.py decoys(), lines 305-320: global PSM counts and the explicit gate.</summary>
    public static CompositionDecoySummary ReadDecoys(string path)
    {
        string text = File.ReadAllText(path);
        var counts = Regex.Match(text, @"SEPro AllPSMs naming a decoy: decoy only (\d+), mixed (\d+); FDRResult ReversedSpectra ([^,\r\n]+), TotalSpectra (\S+)", RegexOptions.CultureInvariant);
        var gate = Regex.Match(text, @"decoy-only count equals ReversedSpectra: (yes|NO); decoy-only PSMs reaching a family: (\d+)", RegexOptions.CultureInvariant);
        if (!counts.Success || !gate.Success) throw new InvalidDataException("The decoy-check summary lacks its native counts or gate.");
        int? Value(int group, bool optional = false)
        {
            string token = counts.Groups[group].Value;
            if (optional && token == "?") return null;
            if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double count)
                || !double.IsFinite(count) || count < 0 || count > int.MaxValue || Math.Truncate(count) != count)
                throw new InvalidDataException("The native decoy-check count is invalid.");
            return (int)count;
        }
        if (gate.Groups[1].Value != "yes" || gate.Groups[2].Value != "0" || Value(1) != Value(3))
            throw new InvalidDataException("The supplied decoy check did not pass.");
        return new(Value(1)!.Value, Value(2)!.Value, Value(3)!.Value, Value(4, optional: true));
    }

    private static void VerifyClosureStudy(IReadOnlyList<CompositionClosureRow> closure, PeptideSharingResult study)
    {
        foreach (var row in closure)
        {
            var source = study.Series.Single(s => s.Basis == "PSM and de novo" && s.Population == "Ion current"
                && !s.FamilyUserId.HasValue && s.Metric == row.Key);
            if (source.Mean != row.Mean || source.SampleSd != row.SampleSd || source.Runs.Count != row.Runs.Count)
                throw new InvalidDataException("The PU1 CSV and ownership study disagree.");
            foreach (var run in row.Runs)
            {
                var stored = source.Runs.Single(r => string.Equals(r.Run, run.Run, StringComparison.OrdinalIgnoreCase));
                if (stored.Numerator != run.Numerator || stored.Base != run.Base || stored.Fraction != run.Fraction)
                    throw new InvalidDataException("The PU1 CSV and ownership study disagree for a run.");
            }
        }
    }
}
