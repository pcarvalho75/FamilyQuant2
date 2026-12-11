using FamilyQuant.Panels;
using System;
using System.Collections.Generic;
using System.Linq;

namespace FamilyQuant.Evidence;

/// <summary>EX2: a family change made in the program after Apply grouping (Edit selected proteins, a typed User ID,
/// Group by keywords, Recluster by words, Resolve panel conflicts) moves the facts of the proteins it moved with them, so the evidence stays
/// current and the report exports. A moved protein keeps its own list row; one outside every row takes the row of the
/// family it joined when that family holds one row. A family left with two rows, or a row and outside proteins, is
/// reported without a link, as any conflict. Undo of the change restores the facts with the membership.</summary>
public sealed class PanelMembershipEdit
{
    public const string MovedByYou = "Moved by you";
    public const string RegroupedByWords = "Regrouped by words";
    public const string ResolvedByEvidence = "Resolved by the evidence";
    private readonly FamilyClusterFile file;
    private readonly int[] before;
    private readonly string fingerprint;

    internal PanelMembershipEdit(FamilyClusterFile file, int[] before, string fingerprint)
    {
        this.file = file; this.before = before; this.fingerprint = fingerprint;
    }

    /// <summary>Call after the change, with the Undo step taken before it. Returns the number of moved proteins, plus the
    /// standing ones: D151, proteins by index that stay in their family and take the one row it holds, each with its recorded
    /// reason; a standing protein that moved, was already applied, or whose family holds no single row fails the commit.
    /// CA1 joins: proteins by index, moved or not, that take the given row with the given reason; one already applied, or a
    /// family left holding another row as well, fails the commit.</summary>
    public int Commit(string reason, GroupingSnapshot? undo, IReadOnlyDictionary<int, string>? stands = null,
        IReadOnlyDictionary<int, (string Row, string Reason)>? joins = null)
    {
        var rows = file.PanelProteinAssignments;
        var recipe = file.EvidenceRecipe;
        if (rows == null || recipe?.PanelProteinAssignments == null || recipe.PanelProteinAssignments.Count != rows.Count
            || file.MyExtendedFastaItems.Count != before.Length || file.PanelProteinAssignmentsFingerprint != fingerprint) return 0;
        int[] moved = Enumerable.Range(0, rows.Count)
            .Where(i => file.MyExtendedFastaItems[rows[i].ProteinIndex].UserID != before[rows[i].ProteinIndex]).ToArray();
        int[] standing = stands == null ? Array.Empty<int>() : Enumerable.Range(0, rows.Count).Where(i => stands.ContainsKey(rows[i].ProteinIndex)).ToArray();
        if (standing.Length != (stands?.Count ?? 0) || standing.Intersect(moved).Any()) return 0;
        int[] joined = joins == null ? Array.Empty<int>() : Enumerable.Range(0, rows.Count).Where(i => joins.ContainsKey(rows[i].ProteinIndex)).ToArray();
        if (joined.Length != (joins?.Count ?? 0) || joined.Intersect(standing).Any()) return 0;
        int[] changed = moved.Concat(standing).Concat(joined).Distinct().ToArray();
        if (changed.Length == 0) return 0;
        var after = rows.ToList();
        foreach (int i in changed)
        {
            after[i] = EvidenceApply.Clone(rows[i]);
            after[i].FamilyUserId = file.MyExtendedFastaItems[rows[i].ProteinIndex].UserID;
        }
        var held = after.Where(r => r.IsApplied && r.PanelFamilyKey != null && r.FamilyUserId.HasValue).GroupBy(r => r.FamilyUserId!.Value)
            .ToDictionary(g => g.Key, g => g.Select(r => r.PanelFamilyKey!).Distinct(StringComparer.Ordinal).ToArray());
        var kind = reason switch
        {
            RegroupedByWords => PanelAssignmentEvidenceKind.RegroupedByWords,
            ResolvedByEvidence => PanelAssignmentEvidenceKind.ResolvedByEvidence,
            _ => PanelAssignmentEvidenceKind.MovedByYou,
        };
        foreach (int i in moved.Except(joined))
        {
            var row = after[i];
            string previous = row.Reason;
            foreach (string prefix in new[] { MovedByYou + ". ", RegroupedByWords + ". ", ResolvedByEvidence + ". " })
                if (previous.StartsWith(prefix, StringComparison.Ordinal)) previous = previous[prefix.Length..];
            if (!row.IsApplied && held.TryGetValue(row.FamilyUserId!.Value, out var keys) && keys.Length == 1)
            {
                row.PanelFamilyKey = keys[0]; row.IsApplied = true; row.EvidenceKind = kind;
                row.Reason = reason + " into a family of this list row.";
            }
            else row.Reason = reason + ". " + previous;
        }
        foreach (int i in standing)
        {
            var row = after[i];
            if (row.IsApplied || !held.TryGetValue(row.FamilyUserId!.Value, out var keys) || keys.Length != 1) return 0;
            row.PanelFamilyKey = keys[0]; row.IsApplied = true; row.EvidenceKind |= PanelAssignmentEvidenceKind.ResolvedByEvidence;
            row.Reason = stands![row.ProteinIndex];
        }
        foreach (int i in joined)
        {
            var row = after[i];
            var (key, because) = joins![row.ProteinIndex];
            if (row.IsApplied) return 0;
            row.PanelFamilyKey = key; row.IsApplied = true; row.EvidenceKind |= PanelAssignmentEvidenceKind.ResolvedByEvidence; row.Reason = because;
        }
        foreach (int family in joined.Select(i => after[i].FamilyUserId!.Value).Distinct())
            if (after.Where(r => r.FamilyUserId == family && r.IsApplied && r.PanelFamilyKey != null).Select(r => r.PanelFamilyKey!)
                .Distinct(StringComparer.Ordinal).Count() != 1) return 0;
        // The state before the change must still be the recorded one; a stale project keeps its refusal. A full fingerprint
        // verified earlier is compared in its digest form, so the change hashes the evidence source's digest, not its JSON.
        string expected = PanelAssignmentEvidenceStore.VerifiedDigest(file) ?? fingerprint;
        bool digest = expected.StartsWith(PanelAssignmentEvidenceStore.DigestPrefix, StringComparison.Ordinal);
        string[] prints = PanelAssignmentEvidenceStore.Fingerprints(file, recipe, file.EvidenceSource, true, false,
            (rows, index => before[index], digest), (after, index => file.MyExtendedFastaItems[index].UserID, true));
        // XP2: written before 2.1.19, a fingerprint also hashed the stored UniProt family world.
        if (prints[0] != expected && file.EvidenceSource?.FamilyWorld != null)
            prints[0] = PanelAssignmentEvidenceStore.Fingerprints(file, recipe, file.EvidenceSource, true, true, (rows, index => before[index], digest))[0];
        if (prints[0] != expected) return 0;
        undo?.KeepMembershipFacts(file, changed.ToDictionary(i => i, i => EvidenceApply.Clone(rows[i])));
        foreach (int i in changed) { rows[i] = after[i]; recipe.PanelProteinAssignments[i] = EvidenceApply.Clone(after[i]); }
        file.PanelProteinAssignmentsFingerprint = recipe.PanelProteinAssignmentsFingerprint = prints[1];
        return changed.Length;
    }
}
