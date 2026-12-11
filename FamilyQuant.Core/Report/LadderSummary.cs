using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace FamilyQuant.Report;

public sealed record LadderSummaryRow(string Statistic, string Step, string Rule, string Family, string Value, string Unit, string Definition);

/// <summary>Arithmetic over completed native ladder tables; no search, lineage lookup or attribution.</summary>
public static partial class LadderSummary
{
    public static IReadOnlyList<LadderSummaryRow> Build(WithholdingLadderResult result) => FromTables(WithholdingLadder.Tables(result), result.RuleKey);
    public static readonly IReadOnlyList<string> SourceFiles = Array.AsReadOnly(new[] { "ladder_steps.csv", "leak_matrix.csv", "leak_matrix_by_run.csv",
        "rule_sensitivity.csv", "rule_full_database_by_rule.csv", "rule_full_database.csv" });
    public static IReadOnlyList<LadderSummaryRow> FromTables(IEnumerable<WithholdingLadder.ExportTable> tables, string? primary) =>
        FromCsv(tables.Where(t => SourceFiles.Contains(t.FileName, StringComparer.Ordinal)).ToDictionary(t => t.FileName, t => t.Csv(), StringComparer.Ordinal), primary);
    public static IReadOnlyList<LadderSummaryRow> FromCsv(IReadOnlyDictionary<string, string> tables, string? primary)
    {
        ArgumentNullException.ThrowIfNull(tables);
        return new Builder(tables, primary).Build();
    }
    public static IReadOnlyList<LadderSummaryRow> Unavailable(string reason) => FromCsv(new Dictionary<string, string>(), null)
        .Select(r => r with { Definition = r.Definition + " " + reason }).ToArray();
    public static string Csv(IEnumerable<LadderSummaryRow> rows) => new WithholdingLadder.ExportTable("ladder_summary.csv", "Ladder summary",
        new[] { "statistic", "step", "rule", "family", "value", "unit", "definition" }, rows.Select(r => (IReadOnlyList<string>)new[]
        { r.Statistic, r.Step, r.Rule, r.Family, r.Value, r.Unit, r.Definition }).ToArray()).Csv();

    private sealed class Table
    {
        internal string Name { get; }
        internal HashSet<string> Columns { get; } = new(StringComparer.Ordinal);
        internal List<Dictionary<string, string>> Rows { get; } = new();
        internal Table(string name, IReadOnlyDictionary<string, string> sources)
        {
            Name = name;
            if (!sources.TryGetValue(name, out string? text)) return;
            var parsed = ReportCsvTable.Parse(text);
            if (parsed.Count == 0) return;
            if (parsed[0].Count != parsed[0].Distinct(StringComparer.Ordinal).Count() || parsed.Skip(1).Any(r => r.Count != parsed[0].Count))
                throw new InvalidDataException(name + " has duplicate columns or an inconsistent row width.");
            Columns.UnionWith(parsed[0]);
            Rows.AddRange(parsed.Skip(1).Select(row => parsed[0].Select((column, i) => (column, row[i])).ToDictionary(p => p.column, p => p.Item2, StringComparer.Ordinal)));
        }
        internal string? Require(params string[] names) => names.All(Columns.Contains) ? null : Name + " is absent or lacks " + string.Join(", ", names.Where(n => !Columns.Contains(n))) + ".";
    }
    private sealed partial class Builder
    {
        private readonly List<LadderSummaryRow> rows = new();
        private readonly Table steps, leak, byRun, sensitivity, full;
        private readonly string? primary;
        private readonly string? genus;
        private readonly string? genusProblem;
        private readonly Dictionary<string, string> labels = new(StringComparer.Ordinal);
        internal Builder(IReadOnlyDictionary<string, string> sources, string? selected)
        {
            steps = new("ladder_steps.csv", sources); leak = new("leak_matrix.csv", sources); byRun = new("leak_matrix_by_run.csv", sources);
            sensitivity = new("rule_sensitivity.csv", sources); full = new("rule_full_database_by_rule.csv", sources);
            var legacyFull = new Table("rule_full_database.csv", sources);
            var recorded = legacyFull.Rows.Select(r => Cell(r, "after_rule")).Where(v => v.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
            primary = string.IsNullOrWhiteSpace(selected) ? recorded.Length == 1 ? recorded[0] : null : selected;
            if (primary != null && recorded.Length > 0 && (recorded.Length != 1 || recorded[0] != primary))
                throw new InvalidDataException("The recorded primary rule disagrees between summary.json and rule_full_database.csv.");
            var genera = steps.Rows.Where(r => string.Equals(Cell(r, "rank"), "genus", StringComparison.OrdinalIgnoreCase)).Select(r => Cell(r, "step")).Distinct(StringComparer.Ordinal).ToArray();
            genusProblem = steps.Require("step", "rank") ?? (genera.Length == 1 ? null : "the stored ladder has no unique genus step.");
            genus = genera.Length == 1 ? genera[0] : null;
            foreach (var row in leak.Rows)
            {
                foreach (var side in new[] { "from", "to" })
                    if (Cell(row, side + "_family_user_id") is { Length: > 0 } id && Cell(row, side + "_family") is { Length: > 0 } label)
                        labels.TryAdd(id, label);
            }
        }
        private static string Cell(Dictionary<string, string> row, string field) => row.GetValueOrDefault(field, "");
        private static double? Number(Dictionary<string, string> row, string field)
        {
            string cell = Cell(row, field);
            if (cell.Length == 0 || cell is "NA" or "n/a") return null;
            // Native guarded CSV prefixes signed numeric cells to keep spreadsheets from treating them as formulas.
            if (cell.Length > 1 && cell[0] == '\'' && cell[1] is '+' or '-') cell = cell[1..];
            if (!double.TryParse(cell, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                throw new InvalidDataException("Invalid native numeric cell: " + field + ".");
            return double.IsFinite(value) ? value : null;
        }
        private string Family(string id, string fallback = "") => id.Length == 0 ? fallback : "F" + id + (labels.TryGetValue(id, out string? label) ? " " + label : "");
        private void Add(string statistic, string? step, string? rule, string family, double? value, string unit, string definition, string? problem = null)
            => rows.Add(new(statistic, step ?? "NA", rule ?? "NA", family, problem == null && value is double v && double.IsFinite(v)
                ? v.ToString("R", CultureInfo.InvariantCulture) : "NA", unit,
                definition + (problem != null ? " Unavailable: " + problem : value is not double n || !double.IsFinite(n) ? " Unavailable: no defined value or positive denominator." : "")));
        internal IReadOnlyList<LadderSummaryRow> Build()
        {
            LargestLeak(); GenusRecovery(); WrongRate("wrong_family_rate_before", "HR1"); WrongRate("wrong_family_rate_after", primary);
            RuleChange(); FullChange("hr1_full_database_max_delta", "old", "HR1"); FullChange("full_database_max_delta", "HR1", primary);
            return rows;
        }
    }
}
