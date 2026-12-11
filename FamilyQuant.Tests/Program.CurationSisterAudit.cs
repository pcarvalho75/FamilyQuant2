using FamilyQuant.Evidence;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> CurationSisterAuditCommands() =>
    [
        new("--curation-sister-audit", 10, TestCommandPhase.Raw,
            args => args.Length > 0 && args[0] == "--curation-sister-audit", (args, _) => CurationSisterAuditCommand(args)),
        new("--test-curation-sister-audit", 10, TestCommandPhase.Raw,
            args => args.Contains("--test-curation-sister-audit", StringComparer.Ordinal), (_, _) =>
            {
                CurationSisterAuditTests(Path.Combine(Path.GetTempPath(), "FamilyQuant.Tests", "curation-sister-audit"));
                Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
                return failed == 0 ? 0 : 1;
            }),
    ];

    /// <summary>CA1: reads a project (and optionally another project's stored quantitation) and writes the sister audit to a
    /// fresh directory. Nothing is written to either input.</summary>
    private static int CurationSisterAuditCommand(string[] args)
    {
        if (args.Length is not (3 or 5) || args.Length == 5 && args[3] != "--shares")
        { Console.WriteLine("Use --curation-sister-audit <project.fqproj> <fresh-outdir> [--shares <quantified.fqproj>]."); return 1; }
        string input = Path.GetFullPath(args[1]), output = Path.GetFullPath(args[2]);
        string? sharesPath = args.Length == 5 ? Path.GetFullPath(args[4]) : null;
        if (File.Exists(output) || Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
        { Console.WriteLine("Use a fresh, empty output directory."); return 1; }
        string inputHash = FileFingerprint.Sha256(input), sharesHash = sharesPath == null ? "" : FileFingerprint.Sha256(sharesPath);
        var (file, _, manifest) = ProjectStore.ReadFqproj(input);
        FamilyClusterFile? sharesCuration = null; var sharesManifest = manifest;
        if (sharesPath != null) (sharesCuration, _, sharesManifest) = ProjectStore.ReadFqproj(sharesPath);
        string source = sharesManifest.FamilyRunShares == null ? "none: no stored family run shares"
            : (sharesPath ?? input) + " (stored FamilyRunShares, " + sharesManifest.FamilyRunShares.Policy + ")";
        var result = CurationSisterAudit.Run(file, sharesManifest, sharesCuration ?? file, source);
        Directory.CreateDirectory(output);
        foreach (var table in CurationSisterAudit.Tables(result))
            File.WriteAllText(Path.Combine(output, table.FileName), table.Csv(), new UTF8Encoding(false));
        File.WriteAllBytes(Path.Combine(output, "sister_audit.xlsx"), CurationSisterAudit.Workbook(result));
        string summary = SisterAuditSummary(result, input, inputHash, sharesPath, sharesHash);
        File.WriteAllText(Path.Combine(output, "summary.txt"), summary, new UTF8Encoding(false));
        if (FileFingerprint.Sha256(input) != inputHash || sharesPath != null && FileFingerprint.Sha256(sharesPath) != sharesHash)
            throw new InvalidDataException("An input project changed during the audit.");
        Console.Write(summary);
        return 0;
    }

    private static string SisterAuditSummary(SisterAuditResult result, string input, string inputHash, string? sharesPath, string sharesHash)
    {
        static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
        static string P(double? value) => value == null ? "unavailable" : (100 * value.Value).ToString("0.000", CultureInfo.InvariantCulture) + "%";
        var text = new StringBuilder();
        text.Append("Curation sister audit (CA1), report only\r\n");
        text.Append("Curation: ").Append(input).Append("\r\nCuration SHA-256: ").Append(inputHash).Append("\r\n");
        if (sharesPath != null) text.Append("Shares from: ").Append(sharesPath).Append("\r\nShares SHA-256: ").Append(sharesHash).Append("\r\n");
        text.Append("Share source: ").Append(result.ShareSource).Append("\r\n");
        text.Append("Families outside every list row: ").Append(N(result.FamiliesOutsideRows)).Append(" (contaminant-only families not audited: ")
            .Append(N(result.ContaminantOnlyFamilies)).Append(")\r\n");
        int same = result.Rows.Where(r => r.SameType).Select(r => r.FamilyUserId).Distinct().Count();
        text.Append("Sister families: ").Append(N(result.Rows.Select(r => r.FamilyUserId).Distinct().Count())).Append(" (family-row pairs ")
            .Append(N(result.Rows.Count)).Append("); same protein type: ").Append(N(same)).Append(" families\r\n");
        text.Append("Families without a share because their membership differs from the quantified project: ")
            .Append(result.MembershipDiffers.Count == 0 ? "none" : string.Join(", ", result.MembershipDiffers.Select(N))).Append("\r\n");
        text.Append("Per row, same-protein-type sisters outside the row (share of the measured signal, mean and sample SD over runs):\r\n");
        foreach (var total in result.Totals)
            text.Append("  ").Append(total.Row).Append(" (").Append(total.RowName).Append("): ").Append(N(total.SameTypeFamilies.Count))
                .Append(" same type, ").Append(N(total.DifferentFamilies)).Append(" different; ").Append(P(total.MeanShare))
                .Append(" SD ").Append(P(total.ShareStandardDeviation))
                .Append(total.SameTypeWithoutShare > 0 ? "; " + N(total.SameTypeWithoutShare) + " same-type families without a share" : "").Append("\r\n");
        var large = result.Rows.Where(r => r.SameType && r.MeanShare >= 0.001).ToArray();
        text.Append("Same-protein-type sisters at or above 0.1% of the measured signal: ").Append(N(large.Length)).Append("\r\n");
        foreach (var row in large)
            text.Append("  ").Append(N(row.FamilyUserId)).Append(" ").Append(row.Family).Append(" -> ").Append(row.Row).Append(": ")
                .Append(P(row.MeanShare)).Append(" SD ").Append(P(row.ShareStandardDeviation)).Append("; ").Append(row.VerdictReason)
                .Append("; why not placed: ").Append(row.WhyNotPlaced).Append("\r\n");
        text.Append("Other same-protein-type family-row pairs (below 0.1% or without a share): ")
            .Append(N(result.Rows.Count(r => r.SameType) - large.Length)).Append("\r\n");
        return text.ToString();
    }

    /// <summary>CA1 known answers: after Apply grouping, a family with the row's UniProt family and one sharing only the
    /// row's domains are the same protein type; one with another UniProt family and another row's domain is different;
    /// the placed family and an unrelated family never appear; shares follow membership.</summary>
    private static void CurationSisterAuditTests(string output)
    {
        Directory.CreateDirectory(output);
        static FastaItemExtended Protein(string id, string name, string source, bool inScope, int userId, params string[] domains) => new()
        {
            SequenceIdentifier = id, Description = name + " OS=Synthetic", Sequence = new string("CDEFGHILMNPQ"[userId], 12) + "K", UserID = userId,
            USearchID = userId, Evidence = new() { Accession = NearestReviewed.EntryAccession(id), Family = source,
                Reviewed = id.StartsWith("sp|", StringComparison.Ordinal), Keywords = inScope ? new() { "selected" } : new() { "other" },
                Pfam = domains.Select(domain => new EvidenceDomain { Accession = domain }).ToList() },
        };
        var file = new FamilyClusterFile
        {
            FamilyPanel = new() { Families = new()
            {
                new() { Key = "ring", DisplayName = "Ring group", Pfam = new() { new() { Accession = "domain-g" }, new() { Accession = "domain-k" } } },
                new() { Key = "lectin", DisplayName = "Lectin group", Pfam = new() { new() { Accession = "domain-h" } } },
            } },
            MyExtendedFastaItems = new()
            {
                Protein("sp|P57001|SYNTHETIC", "Ring toxin one", "Source ring family", true, 1, "domain-g", "domain-k"),
                Protein("sp|P57002|SYNTHETIC", "Ring toxin two", "Source ring family", true, 2, "domain-g", "domain-k"),
                Protein("tr|P57003|SYNTHETIC", "Ring relative", "Source ring family", false, 3, "domain-q"),
                Protein("tr|P57004|SYNTHETIC", "Ring fragment", "", false, 4, "domain-g"),
                Protein("tr|P57005|SYNTHETIC", "Housekeeping enzyme", "Source other family", false, 5, "domain-g", "domain-h"),
                Protein("tr|P57006|SYNTHETIC", "Unrelated protein", "Source unrelated family", false, 6, "domain-z"),
                Protein("tr|P57007|SYNTHETIC", "Lectin relative", "Source lectin family", false, 7, "domain-h"),
            },
        };
        var proposal = PanelEvidenceClassifier.Propose(file, new EvidenceClassificationOptions { ScopeTerms = new[] { "selected" } });
        EvidenceApply.Apply(file, proposal, new EvidenceApplySelection { SourceFingerprint = proposal.SourceFingerprint,
            SelectedProteinIndices = proposal.Proteins.Where(p => p.SuggestedSelected).Select(p => p.ProteinIndex).ToArray(),
            FamilyPanel = Panels.FamilyPanelValidation.Clone(file.FamilyPanel!) }, "fixture");
        int placed = file.MyExtendedFastaItems[0].UserID;
        var manifest = new QuantManifest { FamilyRunShares = new()
        {
            Runs = new() { new() { Run = "run_a", MeasuredSignal = 100 }, new() { Run = "run_b", MeasuredSignal = 100 } },
            Families = new[] { (3, 0.02, 0.04), (4, 0.01, 0.01), (5, 0.5, 0.5), (placed, 0.3, 0.3) }.Select(f => new FamilyRunShareSummary
            {
                FamilyUserId = f.Item1, MeanShareOfMeasuredSignal = (f.Item2 + f.Item3) / 2,
                StandardDeviationOfMeasuredSignal = Math.Abs(f.Item2 - f.Item3) / Math.Sqrt(2),
                Runs = new() { new() { Run = "run_a", ShareOfMeasuredSignal = f.Item2 }, new() { Run = "run_b", ShareOfMeasuredSignal = f.Item3 } },
            }).ToList(),
        } };
        string before = System.Text.Json.JsonSerializer.Serialize(file);
        var result = CurationSisterAudit.Run(file, manifest, file, "fixture");
        SisterAuditRow? Pair(int id, string row) => result.Rows.SingleOrDefault(r => r.FamilyUserId == id && r.Row == row);
        Check("CA1 the placed family and an unrelated family never appear", file.MyExtendedFastaItems[1].UserID == placed
            && result.Rows.All(r => r.FamilyUserId != placed && r.FamilyUserId != 6));
        Check("CA1 a family with the row's UniProt family is the same protein type, with why the walk left it out",
            Pair(3, "ring") is { SameType: true, SharedDomains.Count: 0 } same && same.SameUniProtFamilies.SequenceEqual(new[] { "Source ring family" })
            && same.WhyNotPlaced.Contains("outside the scope words", StringComparison.Ordinal) && same.MemberOutcomes.StartsWith("1 x no row", StringComparison.Ordinal));
        Check("CA1 a family sharing only the row's domains, with no other UniProt family, is the same protein type",
            Pair(4, "ring") is { SameType: true, SameUniProtFamilies.Count: 0 } domains && domains.SharedDomains.SequenceEqual(new[] { "domain-g" })
            && domains.VerdictReason.Contains("supports the row alone", StringComparison.Ordinal));
        Check("CA1 a family with another UniProt family and another row's domain is different, with the evidence",
            Pair(5, "ring") is { SameType: false } different && different.VerdictReason.Contains("Source other family", StringComparison.Ordinal)
            && different.VerdictReason.Contains("domain-h (row lectin)", StringComparison.Ordinal) && Pair(5, "lectin") is { SameType: false });
        var ring = result.Totals.Single(t => t.Row == "ring");
        Check("CA1 the row total sums its same-type sisters per run (mean and sample SD)", ring.SameTypeFamilies.SequenceEqual(new[] { 3, 4 })
            && ring.DifferentFamilies == 1 && Math.Abs(ring.RunShares[0]!.Value - 0.03) < 1e-12 && Math.Abs(ring.RunShares[1]!.Value - 0.05) < 1e-12
            && Math.Abs(ring.MeanShare!.Value - 0.04) < 1e-12 && Math.Abs(ring.ShareStandardDeviation!.Value - Math.Sqrt(0.0002)) < 1e-12);
        Check("CA1 a row with no UniProt family to compare leaves its sisters to the domain rule", Pair(7, "lectin") is { SameType: true } lectin
            && lectin.VerdictReason.StartsWith("the row has no UniProt family to compare", StringComparison.Ordinal)
            && lectin.SubfamilyNote == "no subfamily recorded" && lectin.SharedDomains.SequenceEqual(new[] { "domain-h" }));
        Check("CA1 the audit changes nothing", System.Text.Json.JsonSerializer.Serialize(file) == before);
        var moved = new FamilyClusterFile { MyExtendedFastaItems = file.MyExtendedFastaItems.Select((p, i) => new FastaItemExtended
            { SequenceIdentifier = p.SequenceIdentifier, Sequence = p.Sequence, UserID = i == 3 ? 3 : p.UserID }).ToList() };
        var differing = CurationSisterAudit.Run(file, manifest, moved, "fixture");
        Check("CA1 a family whose membership differs from the quantified project gets no share and is named",
            differing.Rows.Single(r => r.FamilyUserId == 4 && r.Row == "ring").MeanShare == null && differing.MembershipDiffers.SequenceEqual(new[] { 3, 4 })
            && differing.Totals.Single(t => t.Row == "ring").SameTypeWithoutShare == 2);

        string path = Path.Combine(output, Guid.NewGuid().ToString("N") + ".fqproj"), outdir = path + ".out";
        ProjectStore.WriteFqproj(path, file, Array.Empty<QuantRow>(), manifest);
        string hash = FileFingerprint.Sha256(path);
        int exit = CurationSisterAuditCommand(new[] { "--curation-sister-audit", path, outdir });
        Check("CA1 the command writes the audit, its per-row table, workbook and summary and leaves the input unchanged", exit == 0
            && FileFingerprint.Sha256(path) == hash && File.ReadAllLines(Path.Combine(outdir, "sister_audit.csv")).Length == 1 + result.Rows.Count
            && File.Exists(Path.Combine(outdir, "sister_rows.csv")) && File.Exists(Path.Combine(outdir, "sister_audit.xlsx"))
            && File.ReadAllText(Path.Combine(outdir, "summary.txt")).Contains("ring (Ring group): 2 same type, 1 different; 4.000% SD 1.414%", StringComparison.Ordinal));
    }
}
