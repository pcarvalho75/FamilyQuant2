using FamilyQuant.Panels;
using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace FamilyQuant.Evidence;

/// <summary>One family outside every list row that resembles a row, with the evidence for and against the row.</summary>
public sealed record SisterAuditRow(int FamilyUserId, string Family, string Row, string RowName, bool SameType, string VerdictReason,
    IReadOnlyList<string> SharedDomains, IReadOnlyList<string> SameUniProtFamilies, int Members, int Reviewed, int Unreviewed,
    int ReviewUnknown, string UniProtFamilies, string UniProtSubfamilies, string SubfamilyNote, string PfamDomains, string WhyNotPlaced, string MemberOutcomes,
    string ShareStatus, double? MeanShare, double? ShareStandardDeviation, IReadOnlyList<double?> RunShares);

/// <summary>A row's same-protein-type sisters: their summed share of the measured signal per run.</summary>
public sealed record SisterAuditRowTotal(string Row, string RowName, IReadOnlyList<int> SameTypeFamilies, int DifferentFamilies,
    int SameTypeWithoutShare, IReadOnlyList<double?> RunShares, double? MeanShare, double? ShareStandardDeviation);

public sealed class SisterAuditResult
{
    public IReadOnlyList<string> Runs { get; init; } = Array.Empty<string>();
    public IReadOnlyList<SisterAuditRow> Rows { get; init; } = Array.Empty<SisterAuditRow>();
    public IReadOnlyList<SisterAuditRowTotal> Totals { get; init; } = Array.Empty<SisterAuditRowTotal>();
    public string ShareSource { get; init; } = string.Empty;
    public int FamiliesOutsideRows { get; init; }
    public int ContaminantOnlyFamilies { get; init; }
    public IReadOnlyList<int> MembershipDiffers { get; init; } = Array.Empty<int>();
    public string Method { get; init; } = CurationSisterAudit.Method;
}

/// <summary>
/// CA1, a report that changes no curation. A family the walk placed in no list row is a sister of a row when one of its
/// target members carries a Pfam domain the row lists, or a UniProt family a member applied to the row carries (or the
/// row names). It is the same protein type by FamilyQuant's own evidence when every member with a UniProt family carries
/// one the row names or its walked members carry, or when no member carries a UniProt family and every member with a listed domain supports the
/// row alone by the Panel links domain rule with no domain another row owns; otherwise it is different, with the evidence
/// that says so. Why the walk did not place it is the current proposal for each member, computed again as CF1 does. Shares
/// are the stored full-database family run shares of the measured signal, used only for a family whose membership equals
/// the quantified project's. No protein, family or domain is named here.
/// </summary>
public static partial class CurationSisterAudit
{
    public const string Method = "CA1 sister audit: families outside every list row that share a row's Pfam domain or a row member's UniProt family. " +
        "Same protein type: every member with a UniProt family carries one the row names or its walked members carry, or no member carries a UniProt " +
        "family and every member " +
        "with a listed domain supports the row alone (most shared domains, then the most complete row) with no domain another row owns. " +
        "Why not placed: the current panel proposal for each member (Family, flag codes, Reason, scope). Shares: stored family run shares of the " +
        "measured signal, family-unique policy, sample SD over runs; a family whose membership differs from the quantified project has no share. Report only.";

    public static SisterAuditResult Run(FamilyClusterFile curation, QuantManifest? sharesManifest = null, FamilyClusterFile? sharesCuration = null,
        string shareSource = "")
    {
        ArgumentNullException.ThrowIfNull(curation);
        var map = PanelAssignmentEvidenceStore.GetCurrentFamilyMap(curation);
        if (!map.IsCurrent) throw new InvalidOperationException(map.Message);
        var facts = PanelAssignmentEvidenceStore.Current(curation) ?? throw new InvalidOperationException(PanelAssignmentEvidenceStore.RebuildMessage);
        var recipe = curation.EvidenceRecipe!;
        var panel = curation.FamilyPanel!;
        var proposal = ManualFamilyChoices.Overlay(PanelEvidenceClassifier.Propose(curation, recipe.Options, recipe.SessionSearch,
            recipe.SessionReferences, recipe.FamilyPanel), recipe.ManualChoices ?? new(), curation);
        var proposed = proposal.Proteins.ToDictionary(row => row.ProteinIndex);
        string? Effective(string key) => FamilyPanelValidation.ResolveFamilyKey(panel, key);
        var judge = new PanelEvidenceClassifier.ClassificationContext(panel, Array.Empty<PanelFamilyLinkProposal>());
        var comparer = StringComparer.OrdinalIgnoreCase;

        // Each effective row: the domains its rows list and the UniProt families it names or its applied members carry. A sister
        // that joined the row (CA1 applied) does not count: the row's type comes from the walk, so joins never cascade.
        var rows = panel.Families.Where(f => Effective(f.Key) != null).GroupBy(f => Effective(f.Key)!, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => (Key: g.Key,
                Name: panel.Families.First(f => f.Key == g.Key).DisplayName is { Length: > 0 } name ? name : g.Key,
                Domains: g.SelectMany(f => f.Pfam).Select(d => d.Accession).ToHashSet(StringComparer.Ordinal),
                Families: g.SelectMany(f => f.UniProtFamilies).Select(f => f.Trim()).Where(f => f.Length > 0)
                    .Concat(facts.Where(row => row.IsApplied && row.PanelFamilyKey != null && Effective(row.PanelFamilyKey) == g.Key
                            && !row.Reason.StartsWith(JoinReason, StringComparison.Ordinal))
                        .SelectMany(row => PanelEvidenceClassifier.SourceFamilies(curation.MyExtendedFastaItems[row.ProteinIndex].Evidence)))
                    .ToHashSet(comparer),
                Subfamilies: facts.Where(row => row.IsApplied && row.PanelFamilyKey != null && Effective(row.PanelFamilyKey) == g.Key)
                    .SelectMany(row => Subfamilies(curation.MyExtendedFastaItems[row.ProteinIndex].Evidence)).ToHashSet(comparer))).ToArray();
        var listed = panel.Families.SelectMany(f => f.Pfam).Select(d => d.Accession).ToHashSet(StringComparer.Ordinal);

        bool Target(FastaItemExtended protein) => !NearestReviewed.IsDecoy(protein) && !SequenceLabels.IsContaminant(protein.SequenceIdentifier);
        var walked = map.UserFamilies.Values.Where(f => f.PanelKeys.Count > 0).Select(f => f.FamilyUserId).ToHashSet();
        var families = curation.MyExtendedFastaItems.Select((protein, index) => (protein, index)).Where(p => !NearestReviewed.IsDecoy(p.protein))
            .GroupBy(p => p.protein.UserID).Where(g => !walked.Contains(g.Key)).ToArray();
        int contaminantOnly = families.Count(g => !g.Any(p => Target(p.protein)));

        // Shares: the stored run shares, only for a family whose target membership equals the quantified project's.
        var shares = sharesManifest?.FamilyRunShares;
        // The stored shares must be current for the quantified project's own membership (FamilyStudyMembership), as every
        // other reader of a stored study requires; a project's old quantitation of another grouping gives no share.
        string? unusable = shares == null ? "no stored quantitation"
            : shares.MembershipSha256 != FamilyStudyMembership.Fingerprint(sharesCuration ?? curation)
                ? "the stored run shares belong to another family membership" : null;
        string[] runs = shares?.Runs.Select(r => r.Run).ToArray() ?? Array.Empty<string>();
        var byFamily = shares?.Families.ToDictionary(f => f.FamilyUserId) ?? new();
        Dictionary<int, HashSet<string>> Membership(FamilyClusterFile file) => file.MyExtendedFastaItems.Where(Target)
            .GroupBy(p => p.UserID).ToDictionary(g => g.Key, g => g.Select(p => p.SequenceIdentifier).ToHashSet(StringComparer.Ordinal));
        var here = Membership(curation);
        var there = sharesCuration == null || ReferenceEquals(sharesCuration, curation) ? here : Membership(sharesCuration);
        var differs = new SortedSet<int>();
        (string Status, double? Mean, double? Sd, double?[] Runs) Share(int id)
        {
            if (unusable != null) return (unusable, null, null, runs.Select(_ => (double?)null).ToArray());
            if (!here.TryGetValue(id, out var members) || !there.TryGetValue(id, out var quantified) || !members.SetEquals(quantified))
            {
                differs.Add(id);
                return ("membership differs from the quantified project", null, null, runs.Select(_ => (double?)null).ToArray());
            }
            if (!byFamily.TryGetValue(id, out var family))
                return ("no attributed peptide (0)", 0, 0, runs.Select(_ => (double?)0).ToArray());
            var perRun = runs.Select(run => family.Runs.FirstOrDefault(r => r.Run == run)?.ShareOfMeasuredSignal ?? (double?)0).ToArray();
            return ("stored", family.MeanShareOfMeasuredSignal, family.StandardDeviationOfMeasuredSignal, perRun);
        }

        var found = new List<SisterAuditRow>();
        foreach (var group in families)
        {
            var members = group.Where(p => Target(p.protein)).ToArray();
            if (members.Length == 0) continue;
            var sources = members.Select(p => PanelEvidenceClassifier.SourceFamilies(p.protein.Evidence)).ToArray();
            var domains = members.Select(p => EvidenceDomains.Ordered(p.protein.Evidence)).ToArray();
            var memberDomains = domains.SelectMany(d => d).ToHashSet(StringComparer.Ordinal);
            var memberFamilies = sources.SelectMany(s => s).ToHashSet(comparer);
            foreach (var row in rows)
            {
                string[] shared = memberDomains.Where(row.Domains.Contains).Order(StringComparer.Ordinal).ToArray();
                string[] same = memberFamilies.Where(row.Families.Contains).Order(StringComparer.OrdinalIgnoreCase).ToArray();
                if (shared.Length == 0 && same.Length == 0) continue;
                var (sameType, reason) = Verdict(row.Key, row.Families, members.Select(p => p.protein.Evidence).ToArray(), sources, domains, listed, judge);
                var share = Share(group.Key);
                found.Add(new(group.Key, FamilyNaming.Name(members.Select(p => p.protein)), row.Key, row.Name, sameType, reason, shared, same,
                    members.Length, members.Count(p => p.protein.Evidence?.Reviewed == true), members.Count(p => p.protein.Evidence?.Reviewed == false),
                    members.Count(p => p.protein.Evidence?.Reviewed == null), Counted(sources.SelectMany(s => s.Distinct(comparer)), comparer),
                    Counted(members.SelectMany(p => Subfamilies(p.protein.Evidence)), comparer), SubfamilyNote(members, row.Subfamilies),
                    Counted(members.SelectMany(p => (p.protein.Evidence?.Pfam ?? new()).GroupBy(d => d.Accession, StringComparer.Ordinal)
                        .Select(d => d.Key + (d.First().Name is { Length: > 0 } n ? " " + n : ""))), StringComparer.Ordinal),
                    WhyNotPlaced(members.Select(p => proposed[p.index]).ToArray(), out string outcomes), outcomes,
                    share.Status, share.Mean, share.Sd, share.Runs));
            }
        }
        var ordered = found.OrderBy(r => r.Row, StringComparer.Ordinal).ThenByDescending(r => r.SameType)
            .ThenByDescending(r => r.MeanShare ?? -1).ThenBy(r => r.FamilyUserId).ToArray();
        var totals = rows.Select(row =>
        {
            var sisters = ordered.Where(r => r.Row == row.Key).ToArray();
            var sameType = sisters.Where(r => r.SameType).ToArray();
            var withShare = sameType.Where(r => r.RunShares.All(share => share != null)).ToArray();
            double?[] perRun = runs.Select((_, i) => unusable != null ? null : (double?)withShare.Sum(r => r.RunShares[i] ?? 0)).ToArray();
            var (mean, sd) = Statistics(perRun);
            return new SisterAuditRowTotal(row.Key, row.Name, sameType.Select(r => r.FamilyUserId).ToArray(), sisters.Length - sameType.Length,
                sameType.Length - withShare.Length, perRun, mean, sd);
        }).Where(t => t.SameTypeFamilies.Count + t.DifferentFamilies > 0).ToArray();
        return new()
        {
            Runs = runs, Rows = ordered, Totals = totals, ShareSource = shareSource, FamiliesOutsideRows = families.Length - contaminantOnly,
            ContaminantOnlyFamilies = contaminantOnly, MembershipDiffers = differs.ToArray(),
        };
    }

    // A UniProt subfamily, reported beside the family the classifier compares; it never changes the verdict.
    private static string[] Subfamilies(ProteinEvidence? evidence) => evidence == null ? Array.Empty<string>()
        : (evidence.FamilyMemberships?.Select(m => m.Subfamily) ?? new[] { evidence.Subfamily }).Select(s => s.Trim()).Where(s => s.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    private static string SubfamilyNote((FastaItemExtended protein, int index)[] members, HashSet<string> rowSubfamilies)
    {
        string[] own = members.SelectMany(p => Subfamilies(p.protein.Evidence)).Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase).ToArray();
        if (own.Length == 0) return "no subfamily recorded";
        string[] other = own.Where(s => !rowSubfamilies.Contains(s)).ToArray();
        return other.Length == 0 ? "the row's subfamily" : rowSubfamilies.Count == 0 ? "the row's members record no subfamily"
            : "another subfamily: " + string.Join("; ", other);
    }

    private static (bool SameType, string Reason) Verdict(string row, HashSet<string> rowFamilies, ProteinEvidence?[] evidence,
        string[][] sources, string[][] domains, HashSet<string> listed, PanelEvidenceClassifier.ClassificationContext judge)
    {
        var comparer = StringComparer.OrdinalIgnoreCase;
        int withFamily = sources.Count(s => s.Length > 0);
        // CA1-fix (desk M13, within D156): a member's UniProt family that the row's own evidence (named, or carried by its walked
        // members) does not hold makes the sister another protein type, also for a row with no UniProt evidence at all. Only a
        // sister with no UniProt family anywhere is left to the domain rule.
        string[] other = sources.SelectMany(s => s).Where(family => !rowFamilies.Contains(family))
            .Distinct(comparer).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        int otherMembers = sources.Count(s => s.Any(family => !rowFamilies.Contains(family)));
        bool uniProt = rowFamilies.Count > 0 && withFamily > 0 && other.Length == 0;
        int[] withDomains = Enumerable.Range(0, evidence.Length).Where(i => domains[i].Any(listed.Contains)).ToArray();
        var support = withDomains.Select(i => (Rows: PanelEvidenceClassifier.DomainRows(judge.Panel, evidence[i]),
            Owned: judge.OwnedElsewhere(domains[i], row).ToArray())).ToArray();
        bool domainSupport = other.Length == 0 && withDomains.Length > 0
            && support.All(s => s.Rows.SequenceEqual(new[] { row }, StringComparer.Ordinal) && s.Owned.Length == 0);
        if (uniProt || domainSupport)
            return (true, (uniProt ? "every member with a UniProt family carries the row's" : "no member carries a UniProt family")
                + (domainSupport ? "; every member with a listed domain supports the row alone, with no domain another row owns"
                    : withDomains.Length == 0 ? "; no member carries a listed domain" : ""));
        var reasons = new List<string>();
        if (other.Length > 0) reasons.Add(otherMembers.ToString(CultureInfo.InvariantCulture)
            + " of " + withFamily.ToString(CultureInfo.InvariantCulture) + " members with a UniProt family carry "
            + (rowFamilies.Count == 0 ? "one, and the row has no UniProt evidence (it names none, and no walked member carries one): "
                : "one the row's own evidence does not hold: ") + string.Join("; ", other));
        string[] owned = support.SelectMany(s => s.Owned).Select(o => o.Domain + " (row " + o.Owner + ")").Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal).ToArray();
        if (owned.Length > 0) reasons.Add("a member carries a domain another row owns: " + string.Join(", ", owned));
        string[] elsewhere = support.Where(s => !s.Rows.SequenceEqual(new[] { row }, StringComparer.Ordinal))
            .Select(s => s.Rows.Count == 0 ? "none" : string.Join("+", s.Rows)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        if (elsewhere.Length > 0) reasons.Add("domains support " + string.Join(" / ", elsewhere) + " rather than the row alone");
        if (reasons.Count == 0) reasons.Add("no member carries a UniProt family or a listed domain that decides");
        return (false, string.Join("; ", reasons));
    }

    private static string WhyNotPlaced(EvidenceProteinProposal[] rows, out string outcomes)
    {
        var groups = rows.GroupBy(row => (Family: row.Family.Length > 0 ? "placed in " + row.Family : "no row",
                Flags: string.Join("+", row.Flags.Select(f => f.Code).Distinct(StringComparer.Ordinal)),
                row.Reason, Scope: row.HasScopeAnnotation ? "in scope" : "outside the scope words"))
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key.Reason, StringComparer.Ordinal).ToArray();
        static string Text((string Family, string Flags, string Reason, string Scope) key) =>
            key.Family + " | " + (key.Flags.Length > 0 ? key.Flags + " | " : "") + key.Scope + " | " + key.Reason;
        outcomes = string.Join("; ", groups.Select(g => g.Count().ToString(CultureInfo.InvariantCulture) + " x " + Text(g.Key)));
        var top = groups[0].Key;
        return (top.Flags.Length > 0 ? top.Flags : top.Family) + ", " + top.Scope + ": " + top.Reason;
    }

    private static string Counted(IEnumerable<string> values, StringComparer comparer) => string.Join("; ", values.GroupBy(v => v, comparer)
        .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
        .Select(g => g.Key + " (" + g.Count().ToString(CultureInfo.InvariantCulture) + ")"));

    private static (double? Mean, double? StandardDeviation) Statistics(double?[] values)
    {
        if (values.Length == 0 || values.Any(v => v == null)) return (null, null);
        double mean = values.Average(v => v!.Value);
        double? sd = values.Length < 2 ? null : Math.Sqrt(values.Sum(v => (v!.Value - mean) * (v.Value - mean)) / (values.Length - 1));
        return (mean, sd);
    }

    public sealed record ExportTable(string FileName, string SheetName, ReportTable Table)
    {
        public string Csv()
        {
            var text = new StringBuilder();
            text.Append(string.Join(",", Table.Columns.Select(CsvFormatting.Guarded))).Append("\r\n");
            foreach (var row in Table.Rows) text.Append(string.Join(",", row.Select(CsvFormatting.Guarded))).Append("\r\n");
            return text.ToString();
        }
    }

    public static IReadOnlyList<ExportTable> Tables(SisterAuditResult result)
    {
        static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
        static string R(double? value) => value?.ToString("R", CultureInfo.InvariantCulture) ?? "";
        ExportTable Table(string file, string name, string[] columns, IEnumerable<IReadOnlyList<string>> rows) =>
            new(file, name, new ReportTable(file, name, columns, rows.ToArray(), result.Method));
        string[] runColumns = result.Runs.Select(run => "share_" + run).ToArray();
        var sisters = Table("sister_audit.csv", "Sister audit", new[]
        {
            "family_user_id", "family", "row", "row_name", "verdict", "verdict_reason", "evidence", "shared_domains", "same_uniprot_families",
            "members", "reviewed", "unreviewed", "review_unknown", "uniprot_families", "uniprot_subfamilies", "subfamily_note", "pfam_domains",
            "why_not_placed", "member_outcomes",
            "share_status", "mean_share_of_measured_signal", "sd_share_of_measured_signal",
        }.Concat(runColumns).ToArray(), result.Rows.Select(r => (IReadOnlyList<string>)new[]
        {
            N(r.FamilyUserId), r.Family, r.Row, r.RowName, r.SameType ? "same protein type" : "different", r.VerdictReason,
            string.Join(" and ", new[] { r.SharedDomains.Count > 0 ? "shared domain" : "", r.SameUniProtFamilies.Count > 0 ? "same UniProt family" : "" }
                .Where(e => e.Length > 0)),
            string.Join(";", r.SharedDomains), string.Join("; ", r.SameUniProtFamilies), N(r.Members), N(r.Reviewed), N(r.Unreviewed),
            N(r.ReviewUnknown), r.UniProtFamilies, r.UniProtSubfamilies, r.SubfamilyNote, r.PfamDomains, r.WhyNotPlaced, r.MemberOutcomes,
            r.ShareStatus, R(r.MeanShare),
            R(r.ShareStandardDeviation),
        }.Concat(r.RunShares.Select(R)).ToArray()));
        var totals = Table("sister_rows.csv", "Per row", new[]
        {
            "row", "row_name", "same_type_families", "same_type_family_ids", "same_type_without_share", "different_families",
            "mean_share_of_measured_signal", "sd_share_of_measured_signal",
        }.Concat(runColumns).ToArray(), result.Totals.Select(t => (IReadOnlyList<string>)new[]
        {
            t.Row, t.RowName, N(t.SameTypeFamilies.Count), string.Join(";", t.SameTypeFamilies.Select(N)), N(t.SameTypeWithoutShare),
            N(t.DifferentFamilies), R(t.MeanShare), R(t.ShareStandardDeviation),
        }.Concat(t.RunShares.Select(R)).ToArray()));
        var method = Table("sister_method.csv", "Method", new[] { "item", "value" }, new IReadOnlyList<string>[]
        {
            new[] { "Method", result.Method }, new[] { "Share source", result.ShareSource },
            new[] { "Families outside every list row (with a target member)", N(result.FamiliesOutsideRows) },
            new[] { "Contaminant-only families, not audited", N(result.ContaminantOnlyFamilies) },
            new[] { "Families whose membership differs from the quantified project (no share)", string.Join(";", result.MembershipDiffers.Select(N)) },
            new[] { "Blank numeric cell", "Unavailable; not zero." },
        });
        return new[] { sisters, totals, method };
    }

    public static byte[] Workbook(SisterAuditResult result)
    {
        var section = new ReportSection("curation-sister-audit", "Curation sister audit", Array.Empty<ReportBlock>());
        var document = new ReportDocument { Title = "Curation sister audit", Sections = new[] { section } };
        var sheets = Tables(result).Select(t => new ReportSupplementSheet(t.Table.Id, section.Id, t.SheetName, t.Table)).ToArray();
        return ReportSupplementWorkbook.BuildBytes(document, sheets);
    }
}
