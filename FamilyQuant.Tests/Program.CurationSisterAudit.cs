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
        new("--resolve-sister-families", 10, TestCommandPhase.Raw,
            args => args.Length > 0 && args[0] == "--resolve-sister-families", (args, _) => ResolveSisterFamiliesCommand(args)),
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

    /// <summary>CA1 applied (Paulo, 12-10): on a copy, same-protein-type sister families join their row; writes the resolved
    /// project (the input's bytes when nothing moves), the audit before, the moves, the families moved with their shares, the
    /// per-row change, the families not moved and a summary. The inputs are only read.</summary>
    private static int ResolveSisterFamiliesCommand(string[] args)
    {
        if (args.Length is not (3 or 5) || args.Length == 5 && args[3] != "--shares")
        { Console.WriteLine("Use --resolve-sister-families <project.fqproj> <fresh-outdir> [--shares <quantified.fqproj>]."); return 1; }
        string input = Path.GetFullPath(args[1]), output = Path.GetFullPath(args[2]);
        string? sharesPath = args.Length == 5 ? Path.GetFullPath(args[4]) : null;
        if (File.Exists(output) || Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
        { Console.WriteLine("Use a fresh, empty output directory."); return 1; }
        string inputHash = FileFingerprint.Sha256(input), sharesHash = sharesPath == null ? "" : FileFingerprint.Sha256(sharesPath);
        var (file, rows, manifest) = ProjectStore.ReadFqproj(input);
        FamilyClusterFile? sharesCuration = null; var sharesManifest = manifest;
        if (sharesPath != null) (sharesCuration, _, sharesManifest) = ProjectStore.ReadFqproj(sharesPath);
        string source = sharesManifest.FamilyRunShares == null ? "none: no stored family run shares"
            : (sharesPath ?? input) + " (stored FamilyRunShares, " + sharesManifest.FamilyRunShares.Policy + ")";
        var resolution = CurationSisterAudit.Resolve(file, sharesManifest, sharesCuration ?? file, source);
        Directory.CreateDirectory(output);
        string resolved = Path.Combine(output, "resolved.fqproj");
        if (resolution.Changed) ProjectStore.WriteFqproj(resolved, file, rows, manifest);
        else File.Copy(input, resolved);
        var reopened = ProjectStore.ReadFqproj(resolved).fcf;
        var after = Evidence.PanelAssignmentEvidenceStore.GetCurrentFamilyMap(reopened);
        foreach (var table in CurationSisterAudit.Tables(resolution.Audit).Concat(CurationSisterAudit.ResolutionTables(resolution)))
            File.WriteAllText(Path.Combine(output, table.FileName), table.Csv(), new UTF8Encoding(false));
        File.WriteAllBytes(Path.Combine(output, "sister_audit.xlsx"), CurationSisterAudit.Workbook(resolution.Audit));
        static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
        static string P(double? value) => value == null ? "unavailable" : (100 * value.Value).ToString("0.0000", CultureInfo.InvariantCulture) + "%";
        var text = new StringBuilder(SisterAuditSummary(resolution.Audit, input, inputHash, sharesPath, sharesHash));
        text.Append("\r\nApplied (Paulo, 12-10): same-protein-type sister families join their row\r\n");
        text.Append("Families moved: ").Append(N(resolution.Families.Count)).Append(" (proteins ").Append(N(resolution.Moves.Count)).Append(")\r\n");
        var domainOnly = CurationSisterAudit.DomainOnlyJoinSummary(resolution);
        text.Append("Domain-only joined families: ").Append(domainOnly.Value).Append("\r\n").Append(domainOnly.Definition).Append("\r\n");
        foreach (var change in resolution.RowChanges)
            text.Append("  ").Append(change.Row).Append(" (").Append(change.RowName).Append(") <- ").Append(N(change.Families.Count)).Append(" families into ")
                .Append(N(change.ToFamily)).Append(": +").Append(P(change.MeanShare)).Append(" SD ").Append(P(change.ShareStandardDeviation))
                .Append(change.WithoutShare > 0 ? "; " + N(change.WithoutShare) + " without a share" : "").Append("\r\n");
        text.Append("Not moved (sister_undecided.csv): ").Append(N(resolution.Undecided.Count)).Append("\r\n");
        foreach (var group in resolution.Undecided.GroupBy(u => u.Reason).OrderBy(g => g.Key, StringComparer.Ordinal))
            text.Append("  ").Append(group.Key).Append(": ").Append(N(group.Count())).Append("\r\n");
        text.Append("Reopened resolved project: facts current ").Append(after.IsCurrent ? "yes" : "no: " + after.Message).Append("; conflicts ")
            .Append(N(after.ConflictingUserIds.Count)).Append("\r\nResolved project: resolved.fqproj").Append(resolution.Changed ? "" : " (an unchanged copy of the input)").Append("\r\n");
        File.WriteAllText(Path.Combine(output, "summary.txt"), text.ToString(), new UTF8Encoding(false));
        if (FileFingerprint.Sha256(input) != inputHash || sharesPath != null && FileFingerprint.Sha256(sharesPath) != sharesHash)
            throw new InvalidDataException("An input project changed during the resolution.");
        Console.Write(text);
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
        FamilyClusterFile Fixture()
        {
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
                Protein("tr|P57008|SYNTHETIC", "Lectin cousin", "Source lectin family", false, 8, "domain-y"),
                Protein("tr|P57009|SYNTHETIC", "Lectin fragment", "", false, 9, "domain-h"),
                Protein("tr|P57010|SYNTHETIC", "Ring transporter", "Source transporter family", false, 10, "domain-g"),
                Protein("tr|P57011|SYNTHETIC", "Mixed ring transporter", "Source ring family", false, 11, "domain-g"),
            },
        };
        file.MyExtendedFastaItems[^1].Evidence!.FamilyMemberships = new()
        {
            new() { Family = "Source ring family" }, new() { Family = "Source transporter family" },
        };
        var proposal = PanelEvidenceClassifier.Propose(file, new EvidenceClassificationOptions { ScopeTerms = new[] { "selected" } });
        EvidenceApply.Apply(file, proposal, new EvidenceApplySelection { SourceFingerprint = proposal.SourceFingerprint,
            SelectedProteinIndices = proposal.Proteins.Where(p => p.SuggestedSelected).Select(p => p.ProteinIndex).ToArray(),
            FamilyPanel = Panels.FamilyPanelValidation.Clone(file.FamilyPanel!) }, "fixture");
        return file;
        }
        var file = Fixture();
        int placed = file.MyExtendedFastaItems[0].UserID;
        var manifest = new QuantManifest { FamilyRunShares = new()
        {
            MembershipSha256 = FamilyStudyMembership.Fingerprint(file),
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
            && ring.DifferentFamilies == 3 && Math.Abs(ring.RunShares[0]!.Value - 0.03) < 1e-12 && Math.Abs(ring.RunShares[1]!.Value - 0.05) < 1e-12
            && Math.Abs(ring.MeanShare!.Value - 0.04) < 1e-12 && Math.Abs(ring.ShareStandardDeviation!.Value - Math.Sqrt(0.0002)) < 1e-12);
        Check("CA1-fix a sister carrying a UniProt family is another type for a row with no UniProt evidence", Pair(7, "lectin") is { SameType: false } carried
            && carried.VerdictReason.Contains("the row has no UniProt evidence", StringComparison.Ordinal) && carried.SharedDomains.SequenceEqual(new[] { "domain-h" }));
        Check("CA1-fix a family-less sister sharing only the row's domain is still the same type", Pair(9, "lectin") is { SameType: true } lectin
            && lectin.VerdictReason.StartsWith("no member carries a UniProt family", StringComparison.Ordinal)
            && lectin.SubfamilyNote == "no subfamily recorded" && lectin.SharedDomains.SequenceEqual(new[] { "domain-h" }));
        Check("CA1-fix a transporter sharing only the row's domain, with its own UniProt family, is not joined to a row of venom members",
            Pair(10, "ring") is { SameType: false } transporter && transporter.VerdictReason.Contains("Source transporter family", StringComparison.Ordinal));
        Check("CA1-fix a member carrying both the row's family and another family makes its sister different",
            Pair(11, "ring") is { SameType: false } mixed && mixed.VerdictReason.StartsWith("1 of 1 members", StringComparison.Ordinal)
            && mixed.VerdictReason.Contains("Source transporter family", StringComparison.Ordinal));
        Check("CA1 the audit changes nothing", System.Text.Json.JsonSerializer.Serialize(file) == before);
        var moved = new FamilyClusterFile { MyExtendedFastaItems = file.MyExtendedFastaItems.Select((p, i) => new FastaItemExtended
            { SequenceIdentifier = p.SequenceIdentifier, Sequence = p.Sequence, UserID = i == 3 ? 3 : p.UserID }).ToList() };
        var movedManifest = System.Text.Json.JsonSerializer.Deserialize<QuantManifest>(System.Text.Json.JsonSerializer.Serialize(manifest))!;
        movedManifest.FamilyRunShares!.MembershipSha256 = FamilyStudyMembership.Fingerprint(moved);
        var differing = CurationSisterAudit.Run(file, movedManifest, moved, "fixture");
        Check("CA1 a family whose membership differs from the quantified project gets no share and is named",
            differing.Rows.Single(r => r.FamilyUserId == 4 && r.Row == "ring").MeanShare == null && differing.MembershipDiffers.SequenceEqual(new[] { 3, 4 })
            && differing.Totals.Single(t => t.Row == "ring").SameTypeWithoutShare == 2);

        var stale = CurationSisterAudit.Run(file, movedManifest, file, "fixture");
        Check("CA1 stored shares of another family membership give no share at all", stale.Rows.All(r => r.MeanShare == null
            && r.ShareStatus == "the stored run shares belong to another family membership") && stale.Totals.All(t => t.MeanShare == null));

        string path = Path.Combine(output, Guid.NewGuid().ToString("N") + ".fqproj"), outdir = path + ".out";
        ProjectStore.WriteFqproj(path, file, Array.Empty<QuantRow>(), manifest);
        string hash = FileFingerprint.Sha256(path);
        int exit = CurationSisterAuditCommand(new[] { "--curation-sister-audit", path, outdir });
        Check("CA1 the command writes the audit, its per-row table, workbook and summary and leaves the input unchanged", exit == 0
            && FileFingerprint.Sha256(path) == hash && File.ReadAllLines(Path.Combine(outdir, "sister_audit.csv")).Length == 1 + result.Rows.Count
            && File.Exists(Path.Combine(outdir, "sister_rows.csv")) && File.Exists(Path.Combine(outdir, "sister_audit.xlsx"))
            && File.ReadAllText(Path.Combine(outdir, "summary.txt")).Contains("ring (Ring group): 2 same type, 3 different; 4.000% SD 1.414%", StringComparison.Ordinal));

        // Applied (Paulo, 12-10): the same-type sisters join their row; the different family and the unrelated one stay apart.
        var applied = Fixture(); var items = applied.MyExtendedFastaItems; int ringFamily = items[0].UserID;
        string appliedBefore = System.Text.Json.JsonSerializer.Serialize(applied);
        var resolution = CurationSisterAudit.Resolve(applied, manifest, applied, "fixture");
        var facts = applied.PanelProteinAssignments!.ToDictionary(r => r.ProteinIndex);
        var appliedMap = PanelAssignmentEvidenceStore.GetCurrentFamilyMap(applied);
        Check("CA1 apply: the sisters of a held row join its family and take the row, recorded as resolved by the evidence",
            resolution.Changed && items[2].UserID == ringFamily && items[3].UserID == ringFamily && facts[2].IsApplied && facts[2].PanelFamilyKey == "ring"
            && facts[3].PanelFamilyKey == "ring" && (facts[3].EvidenceKind & Panels.PanelAssignmentEvidenceKind.ResolvedByEvidence) != 0
            && facts[3].Reason.Contains("the same protein type as list row ring", StringComparison.Ordinal) && items[3].UserAnnotation == items[0].UserAnnotation);
        Check("CA1 apply: a row no family holds takes its sister in place, locked; different and unrelated families stay apart",
            items[8].UserID == 9 && facts[8].PanelFamilyKey == "lectin" && applied.LockedUserIds.Contains(9) && appliedMap.UserFamilies[9].PanelFamilyKey == "lectin"
            && items[6].UserID == 7 && !facts[6].IsApplied && items[9].UserID == 10 && !facts[9].IsApplied
            && items[10].UserID == 11 && !facts[10].IsApplied
            && items[4].UserID == 5 && !facts[4].IsApplied && items[5].UserID == 6 && appliedMap.IsCurrent && appliedMap.ConflictingUserIds.Count == 0
            && PanelAssignmentEvidenceStore.Current(applied) != null);
        var ringChange = resolution.RowChanges.Single(c => c.Row == "ring");
        Check("CA1 apply: every move is logged with its evidence, and the row change sums the moved families' shares",
            resolution.Moves.Select(m => m.ProteinIndex).SequenceEqual(new[] { 2, 3, 8 }) && resolution.Moves.All(m => m.Evidence.Length > 0)
            && ringChange.Families.SequenceEqual(new[] { 3, 4 }) && Math.Abs(ringChange.MeanShare!.Value - 0.04) < 1e-12
            && resolution.Families.Single(f => f.Family == 9).StaysInPlace);
        Check("CA1 apply: a joined sister does not make its UniProt family the row's, so nothing cascades",
            items[7].UserID == 8 && !facts[7].IsApplied && resolution.Families.All(f => f.Family != 8));
        string appliedState = System.Text.Json.JsonSerializer.Serialize(applied);
        Check("CA1 apply: a second run changes nothing", !CurationSisterAudit.Resolve(applied, manifest, applied, "fixture").Changed
            && System.Text.Json.JsonSerializer.Serialize(applied) == appliedState);
        resolution.Undo!.Restore(applied);
        Check("CA1 apply: one Undo restores the membership, labels, locks and facts", System.Text.Json.JsonSerializer.Serialize(applied) == appliedBefore
            && PanelAssignmentEvidenceStore.Current(applied) != null);

        var hand = Fixture(); var handEdit = PanelAssignmentEvidenceStore.BeginMembershipEdit(hand)!;
        var handStep = GroupingSnapshot.Capture(hand); BatchCuration.Apply(hand, new[] { hand.MyExtendedFastaItems[3] }, 99, null);
        handEdit.Commit(PanelMembershipEdit.MovedByYou, handStep);
        var handResolution = CurationSisterAudit.Resolve(hand, manifest, hand, "fixture");
        Check("CA1 apply: a family holding a protein moved by hand is listed, not moved", hand.MyExtendedFastaItems[3].UserID == 99
            && handResolution.Undecided.Any(u => u.Family == 99 && u.Reason == CurationSisterAudit.HandMoved)
            && hand.MyExtendedFastaItems[2].UserID == hand.MyExtendedFastaItems[0].UserID);

        string applyPath = Path.Combine(output, Guid.NewGuid().ToString("N") + "-apply.fqproj"), applyOut = applyPath + ".out", againOut = applyPath + ".again";
        ProjectStore.WriteFqproj(applyPath, Fixture(), Array.Empty<QuantRow>(), manifest);
        string applyHash = FileFingerprint.Sha256(applyPath);
        bool applyRun = ResolveSisterFamiliesCommand(new[] { "--resolve-sister-families", applyPath, applyOut }) == 0;
        bool againRun = applyRun && ResolveSisterFamiliesCommand(new[] { "--resolve-sister-families", Path.Combine(applyOut, "resolved.fqproj"), againOut }) == 0;
        Check("CA1 apply: the command resolves a copy, logs the moves, and a second run copies its result byte for byte", applyRun && againRun
            && FileFingerprint.Sha256(applyPath) == applyHash && File.ReadAllLines(Path.Combine(applyOut, "sister_moves.csv")).Length == 4
            && File.ReadAllText(Path.Combine(applyOut, "summary.txt")).Contains("conflicts 0", StringComparison.Ordinal)
            && File.ReadAllBytes(Path.Combine(againOut, "resolved.fqproj")).SequenceEqual(File.ReadAllBytes(Path.Combine(applyOut, "resolved.fqproj"))));
        Check("STAT2 sister summary counts domain-only family joins including the in-place holder",
            File.ReadAllText(Path.Combine(applyOut, "summary.txt")).Contains("Domain-only joined families: 2", StringComparison.Ordinal));
        SisterMovesSummaryTests(Path.Combine(applyOut, "sister_families_moved.csv"), output);
    }
}
