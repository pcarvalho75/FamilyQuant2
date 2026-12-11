using FamilyQuant.Panels;
using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FamilyQuant.Evidence;

/// <summary>One protein of a same-type sister family joining its row's family.</summary>
public sealed record SisterMove(int ProteinIndex, string Identifier, string Description, int FromFamily, string FromFamilyName,
    int ToFamily, string Row, string Evidence, string Reason);

/// <summary>A same-type sister family that joined its row, with the share it carried.</summary>
public sealed record SisterFamilyMove(int Family, string FamilyName, string Row, string RowName, int ToFamily, bool StaysInPlace, int Members,
    string Evidence, string Reason, string ShareStatus, double? MeanShare, double? ShareStandardDeviation, IReadOnlyList<double?> RunShares);

/// <summary>A same-type sister family that is not moved, and why.</summary>
public sealed record SisterUndecided(int Family, string FamilyName, string Rows, string Reason);

/// <summary>A row's gain from the sister families that joined it, per run.</summary>
public sealed record SisterRowChange(string Row, string RowName, int ToFamily, IReadOnlyList<int> Families, int WithoutShare,
    IReadOnlyList<double?> RunShares, double? MeanShare, double? ShareStandardDeviation);

public sealed class SisterResolution
{
    public SisterAuditResult Audit { get; init; } = new();
    public IReadOnlyList<SisterMove> Moves { get; init; } = Array.Empty<SisterMove>();
    public IReadOnlyList<SisterFamilyMove> Families { get; init; } = Array.Empty<SisterFamilyMove>();
    public IReadOnlyList<SisterUndecided> Undecided { get; init; } = Array.Empty<SisterUndecided>();
    public IReadOnlyList<SisterRowChange> RowChanges { get; init; } = Array.Empty<SisterRowChange>();
    public bool Changed { get; init; }
    public GroupingSnapshot? Undo { get; init; }
}

public static partial class CurationSisterAudit
{
    public const string SeveralRows = "same protein type for several rows";
    public const string HandMoved = "a member was moved by hand after Apply grouping";
    public const string SeveralHolders = "the row is held by several families";

    /// <summary>
    /// CA1 applied (Paulo, 12-10): every sister family the audit calls the same protein type as exactly one row joins that
    /// row's family; a row no family holds takes its largest same-type sister in place (most target members, then the
    /// lowest number) and the others join it. The members take the row in the facts (Resolved by the evidence, with the
    /// audit's evidence) and the row family's name. A family that is the same type for several rows, a row held by several
    /// families, and a family with a member moved by hand are listed and not moved; different families stay apart. A family
    /// that joins brings its UniProt families to the row, so the audit is repeated with the joined families taken as in their
    /// rows until nothing more joins, and all joins are applied together: a second run finds nothing to move. A row with no
    /// holder whose largest sister also has a contaminant member gets a new family number instead, so no conflict is made.
    /// The move is the program's own (BatchCuration, EX2 facts) and one Undo step, colours following as in CF1.
    /// </summary>
    public static SisterResolution Resolve(FamilyClusterFile curation, QuantManifest? sharesManifest = null, FamilyClusterFile? sharesCuration = null,
        string shareSource = "")
    {
        var audit = Run(curation, sharesManifest, sharesCuration, shareSource);
        var map = PanelAssignmentEvidenceStore.GetCurrentFamilyMap(curation);
        var facts = PanelAssignmentEvidenceStore.Current(curation)!.ToDictionary(row => row.ProteinIndex);
        var proteins = curation.MyExtendedFastaItems;
        var members = proteins.Select((protein, index) => (protein, index))
            .Where(p => !NearestReviewed.IsDecoy(p.protein) && !SequenceLabels.IsContaminant(p.protein.SequenceIdentifier))
            .GroupBy(p => p.protein.UserID).ToDictionary(g => g.Key, g => g.Select(p => p.index).ToArray());
        var holders = map.UserFamilies.Values.Where(f => !f.HasConflict && f.PanelFamilyKey != null)
            .GroupBy(f => f.PanelFamilyKey!, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Select(f => f.FamilyUserId).Order().ToArray(), StringComparer.Ordinal);
        bool Hand(int index) => facts.TryGetValue(index, out var row) && ((row.EvidenceKind & (PanelAssignmentEvidenceKind.MovedByYou
            | PanelAssignmentEvidenceKind.RegroupedByWords)) != 0 || row.Reason.StartsWith(PanelMembershipEdit.MovedByYou, StringComparison.Ordinal)
            || row.Reason.StartsWith(PanelMembershipEdit.RegroupedByWords, StringComparison.Ordinal));
        static string Evidence(SisterAuditRow row) => string.Join("; ", new[]
        {
            row.SharedDomains.Count > 0 ? "shared domain " + string.Join(", ", row.SharedDomains) : "",
            row.SameUniProtFamilies.Count > 0 ? "same UniProt family " + string.Join(", ", row.SameUniProtFamilies) : "",
        }.Where(part => part.Length > 0));

        var undecided = new Dictionary<int, SisterUndecided>();
        var joining = new List<SisterAuditRow>();
        var joined = new Dictionary<int, string>();
        for (var round = audit; ; round = Run(curation, sharesManifest, sharesCuration, shareSource, joined))
        {
            int before = joined.Count;
            foreach (var family in round.Rows.Where(r => r.SameType && !joined.ContainsKey(r.FamilyUserId)).GroupBy(r => r.FamilyUserId).OrderBy(g => g.Key))
            {
                string[] rows = family.Select(r => r.Row).Distinct(StringComparer.Ordinal).ToArray();
                if (rows.Length > 1) undecided[family.Key] = new(family.Key, family.First().Family, string.Join(";", rows), SeveralRows);
                else if (members[family.Key].Any(Hand)) undecided[family.Key] = new(family.Key, family.First().Family, rows[0], HandMoved);
                else { undecided.Remove(family.Key); joining.Add(family.First()); joined[family.Key] = rows[0]; }
            }
            if (joined.Count == before) break;
        }

        var moves = new List<SisterMove>();
        var families = new List<SisterFamilyMove>();
        var changes = new List<SisterRowChange>();
        var joins = new Dictionary<int, (string Row, string Reason)>();
        var names = new Dictionary<int, string>();
        var newHolders = new List<(int Family, string Row)>();
        int fresh = EvidenceApply.MaximumId(curation);
        foreach (var byRow in joining.GroupBy(r => r.Row, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            int[] held = holders.GetValueOrDefault(byRow.Key) ?? Array.Empty<int>();
            if (held.Length > 1)
            {
                foreach (var r in byRow) undecided[r.FamilyUserId] = new(r.FamilyUserId, r.Family, r.Row, SeveralHolders);
                continue;
            }
            int destination = held.Length == 1 ? held[0]
                : byRow.OrderByDescending(r => members[r.FamilyUserId].Length).ThenBy(r => r.FamilyUserId).First().FamilyUserId;
            if (held.Length == 0 && proteins.Any(p => p.UserID == destination && !NearestReviewed.IsDecoy(p) && SequenceLabels.IsContaminant(p.SequenceIdentifier)))
                destination = ++fresh;
            if (held.Length == 0) newHolders.Add((destination, byRow.Key));
            names[destination] = held.Length == 1 ? FamilyNaming.Name(members[destination].Select(i => proteins[i])) : byRow.First().RowName;
            foreach (var sister in byRow.OrderBy(r => r.FamilyUserId))
            {
                string evidence = Evidence(sister);
                string reason = PanelMembershipEdit.ResolvedByEvidence + ": the same protein type as list row " + sister.Row + " (" + evidence + "); "
                    + sister.VerdictReason;
                foreach (int index in members[sister.FamilyUserId])
                {
                    moves.Add(new(index, proteins[index].SequenceIdentifier, proteins[index].Description ?? "", sister.FamilyUserId, sister.Family,
                        destination, sister.Row, evidence, sister.VerdictReason));
                    joins[index] = (sister.Row, reason);
                }
                families.Add(new(sister.FamilyUserId, sister.Family, sister.Row, sister.RowName, destination, sister.FamilyUserId == destination,
                    members[sister.FamilyUserId].Length, evidence, sister.VerdictReason, sister.ShareStatus, sister.MeanShare,
                    sister.ShareStandardDeviation, sister.RunShares));
            }
            var gained = families.Where(f => f.Row == byRow.Key).ToArray();
            var counted = gained.Where(f => f.RunShares.All(share => share != null)).ToArray();
            double?[] perRun = audit.Runs.Select((_, i) => (double?)counted.Sum(f => f.RunShares[i]!.Value)).ToArray();
            var (mean, sd) = Statistics(perRun);
            changes.Add(new(byRow.Key, byRow.First().RowName, destination, gained.Select(f => f.Family).ToArray(), gained.Length - counted.Length,
                perRun, mean, sd));
        }
        moves = moves.OrderBy(move => move.ProteinIndex).ToList();
        var result = new SisterResolution { Audit = audit, Moves = moves, Families = families, RowChanges = changes,
            Undecided = undecided.Values.OrderBy(u => u.Family).ToArray() };
        if (moves.Count == 0) return result;

        var undo = GroupingSnapshot.Capture(curation, moves.Select(move => proteins[move.ProteinIndex]));
        undo.KeepFamilyColours(curation);
        var edit = PanelAssignmentEvidenceStore.BeginMembershipEdit(curation) ?? throw new InvalidOperationException(PanelAssignmentEvidenceStore.RebuildMessage);
        foreach (var group in moves.GroupBy(move => move.ToFamily))
        {
            var movers = group.Where(move => move.FromFamily != move.ToFamily).Select(move => proteins[move.ProteinIndex]).ToList();
            if (movers.Count > 0) BatchCuration.Apply(curation, movers, group.Key, names[group.Key]);
            foreach (var move in group.Where(move => move.FromFamily == move.ToFamily)) proteins[move.ProteinIndex].UserAnnotation = names[group.Key];
            curation.LockedUserIds.Add(group.Key);
        }
        if (edit.Commit(PanelMembershipEdit.ResolvedByEvidence, undo, joins: joins) != moves.Count)
        {
            undo.Restore(curation);
            throw new InvalidOperationException("The family assignment facts could not follow the sister families. Nothing was changed.");
        }
        // A family that became a row's holder keeps its stored colour under the row, as CF1 does for a resolved conflict.
        if (curation.FamilyColours is { } stored)
            foreach (var (family, row) in newHolders)
                if (stored.ByFamily.TryGetValue(FamilyColours.UserKey(family), out string? colour) && !stored.ByFamily.ContainsKey(FamilyColours.PanelKey(row)))
                {
                    stored.ByFamily.Remove(FamilyColours.UserKey(family)); stored.ByFamily[FamilyColours.PanelKey(row)] = colour;
                }
        return new SisterResolution { Audit = audit, Moves = moves, Families = families, RowChanges = changes, Undecided = result.Undecided,
            Changed = true, Undo = undo };
    }

    public static IReadOnlyList<ExportTable> ResolutionTables(SisterResolution resolution)
    {
        static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
        static string R(double? value) => value?.ToString("R", CultureInfo.InvariantCulture) ?? "";
        string method = "CA1 applied: same-protein-type sister families join their row's family (BatchCuration, EX2 facts, one Undo step). " + Method;
        ExportTable Table(string file, string name, string[] columns, IEnumerable<IReadOnlyList<string>> rows) =>
            new(file, name, new ReportTable(file, name, columns, rows.ToArray(), method));
        string[] runColumns = resolution.Audit.Runs.Select(run => "share_" + run).ToArray();
        return new[]
        {
            Table("sister_moves.csv", "Moves", new[] { "protein", "accession", "description", "from_family", "from_family_name", "to_family", "row", "evidence", "reason" },
                resolution.Moves.Select(m => (IReadOnlyList<string>)new[] { m.Identifier, NearestReviewed.EntryAccession(m.Identifier), m.Description,
                    N(m.FromFamily), m.FromFamilyName, N(m.ToFamily), m.Row, m.Evidence, m.Reason })),
            Table("sister_families_moved.csv", "Families moved", new[] { "family_user_id", "family", "row", "row_name", "to_family", "stays_in_place",
                    "members", "evidence", "reason", "share_status", "mean_share_of_measured_signal", "sd_share_of_measured_signal" }.Concat(runColumns).ToArray(),
                resolution.Families.Select(f => (IReadOnlyList<string>)new[] { N(f.Family), f.FamilyName, f.Row, f.RowName, N(f.ToFamily),
                    f.StaysInPlace ? "yes" : "no", N(f.Members), f.Evidence, f.Reason, f.ShareStatus, R(f.MeanShare), R(f.ShareStandardDeviation) }
                    .Concat(f.RunShares.Select(R)).ToArray())),
            Table("sister_row_changes.csv", "Row changes", new[] { "row", "row_name", "to_family", "families", "family_ids", "families_without_share",
                    "mean_share_gained", "sd_share_gained" }.Concat(runColumns).ToArray(),
                resolution.RowChanges.Select(c => (IReadOnlyList<string>)new[] { c.Row, c.RowName, N(c.ToFamily), N(c.Families.Count),
                    string.Join(";", c.Families.Select(N)), N(c.WithoutShare), R(c.MeanShare), R(c.ShareStandardDeviation) }
                    .Concat(c.RunShares.Select(R)).ToArray())),
            Table("sister_undecided.csv", "Not moved", new[] { "family_user_id", "family", "rows", "reason" },
                resolution.Undecided.Select(u => (IReadOnlyList<string>)new[] { N(u.Family), u.FamilyName, u.Rows, u.Reason })),
        };
    }
}
