using FamilyQuant.Panels;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace FamilyQuant.Evidence;

/// <summary>One protein the resolution moves: its family before and after, and the evidence rule that sends it.</summary>
public sealed record PanelConflictMove(int ProteinIndex, string Identifier, string Description, int FromUserId, string FromPanelKey,
    int ToUserId, string ToFamilyName, bool NewFamily, string Rule, string Reason);

/// <summary>D151: a member the proposal refused only for an accompanying domain another row lists, kept in its family's
/// row because its links and the domains of every member of the family support that row.</summary>
public sealed record PanelConflictStand(int ProteinIndex, string Identifier, string Description, int UserId, string PanelKey, string Overruled, string Reason);

/// <summary>One protein of a conflicting family the proposal cannot place. It is never moved.</summary>
public sealed record PanelConflictUndecided(int ProteinIndex, string Identifier, string Description, int UserId, string PanelKey, string Category, string Reason);

public sealed class PanelConflictPlan
{
    public IReadOnlyList<int> ConflictsBefore { get; init; } = Array.Empty<int>();
    public IReadOnlyList<PanelConflictMove> Moves { get; init; } = Array.Empty<PanelConflictMove>();
    public IReadOnlyList<PanelConflictUndecided> Undecided { get; init; } = Array.Empty<PanelConflictUndecided>();
    public IReadOnlyList<PanelConflictStand> Stands { get; init; } = Array.Empty<PanelConflictStand>();
}

/// <summary>A resolved family's stored figure colour: moved from its User ID key to its list-row key, or kept on the list
/// row that already had one.</summary>
public sealed record PanelConflictColour(int UserId, string PanelKey, string UserColour, string PanelColour, bool Moved);

public sealed class PanelConflictResolution
{
    public PanelConflictPlan Plan { get; init; } = new();
    public IReadOnlyList<int> ConflictsAfter { get; init; } = Array.Empty<int>();
    public bool Changed { get; init; }
    public GroupingSnapshot? Undo { get; init; }
    public IReadOnlyList<PanelConflictColour> Colours { get; init; } = Array.Empty<PanelConflictColour>();
}

/// <summary>
/// CF1: a family that holds proteins applied to a list row and proteins outside it (or applied to two rows) is reported
/// without a link. That happens when Apply grouping gives a list row the number of an earlier family whose other members
/// the proposal does not place: those keep their number. The current proposal, computed again from the stored evidence
/// and recipe, decides where each such protein goes. Applied members of the family's row stay. A member the proposal
/// places in another row joins the one family that holds that row. A member the proposal places in no row, by its rules,
/// leaves into a new locked family, one per source family and destination (in scope outside the list, outside the scope,
/// or a database contaminant), named after its proteins. A member the proposal cannot place (a tie, contradictory panel
/// keys or a missing result), or one moved by hand after Apply grouping, is listed as undecided and not moved. D151: a
/// member refused only because an accompanying domain is listed by another row stays and takes its family's row when
/// its links name that row and the domains of every member support that row alone; the objection is recorded as
/// overruled. A family holding two rows keeps the row Apply grouping gave its number. The move is the program's own: BatchCuration, with
/// the facts following it (EX2) and one Undo step. No protein, family or domain is named here.
/// </summary>
public static class PanelConflictResolver
{
    public const string InScopeDestination = "In scope, in no family of the list";
    public const string OutsideScopeDestination = "Outside the scope";
    public const string ContaminantDestination = "A database contaminant";
    public const string TieCategory = "A tie between list rows or references";
    public const string ContradictionCategory = "Contradictory list rows";
    public const string MissingCategory = "A missing neighbour result";
    public const string NotSelectedCategory = "Placed in its own family's list row but not selected for application";
    public const string NoHolderCategory = "Placed in a list row that no single family holds";
    public const string HandCategory = "Moved by hand after Apply grouping";

    public static PanelConflictPlan Plan(FamilyClusterFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var map = PanelAssignmentEvidenceStore.GetCurrentFamilyMap(file);
        if (!map.IsCurrent) throw new InvalidOperationException(map.Message);
        if (map.ConflictingUserIds.Count == 0) return new();
        var facts = PanelAssignmentEvidenceStore.Current(file) ?? throw new InvalidOperationException(PanelAssignmentEvidenceStore.RebuildMessage);
        var recipe = file.EvidenceRecipe!;
        var panel = file.FamilyPanel!;
        var proposal = ManualFamilyChoices.Overlay(PanelEvidenceClassifier.Propose(file, recipe.Options, recipe.SessionSearch,
            recipe.SessionReferences, recipe.FamilyPanel), recipe.ManualChoices ?? new(), file);
        var proposed = proposal.Proteins.ToDictionary(row => row.ProteinIndex);
        string Key(string key) => FamilyPanelValidation.ResolveFamilyKey(panel, key) ?? key;

        // A family keeps the row it holds; holding two, it keeps the row Apply grouping gave its number, when there is one.
        var identities = recipe.FamilyIdentities ?? new();
        var home = map.UserFamilies.Values.Where(family => family.PanelKeys.Count > 0).ToDictionary(family => family.FamilyUserId, family =>
        {
            if (family.PanelKeys.Count == 1) return family.PanelKeys[0];
            string[] anchors = identities.Where(identity => identity.FamilyId == family.FamilyUserId && identity.PanelFamily)
                .Select(identity => Key(identity.Family)).Distinct(StringComparer.Ordinal).ToArray();
            return anchors.Length == 1 && family.PanelKeys.Contains(anchors[0], StringComparer.Ordinal) ? anchors[0] : null;
        });
        var holders = home.Where(pair => pair.Value != null).GroupBy(pair => pair.Value!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(pair => pair.Key).ToArray(), StringComparer.Ordinal);
        var names = new Dictionary<int, string>();
        string NameOf(int id) => names.TryGetValue(id, out string? name) ? name
            : names[id] = FamilyNaming.Name(file.MyExtendedFastaItems.Where(protein => protein.UserID == id && !NearestReviewed.IsDecoy(protein)));

        var conflicts = map.ConflictingUserIds.ToHashSet();
        var moves = new List<PanelConflictMove>();
        var undecided = new List<PanelConflictUndecided>();
        var leaving = new List<(PanelProteinAssignment Row, string Destination, string Reason)>();
        var domainRefused = new List<(PanelProteinAssignment Row, string Category, string Objection)>();
        foreach (var row in facts.Where(row => conflicts.Contains(row.FamilyUserId!.Value)).OrderBy(row => row.FamilyUserId).ThenBy(row => row.ProteinIndex))
        {
            int source = row.FamilyUserId!.Value;
            string? homeKey = home[source];
            var protein = file.MyExtendedFastaItems[row.ProteinIndex];
            var placement = proposed[row.ProteinIndex];
            string? applied = row.IsApplied ? Key(row.PanelFamilyKey!) : null;
            if (applied != null && applied == homeKey) continue;
            void Undecided(string category, string reason) => undecided.Add(new(row.ProteinIndex, row.Identifier, protein.Description ?? "", source,
                applied ?? homeKey ?? "", category, reason));
            string where = placement.Family.Length > 0 ? "in list row " + placement.Family + "." : "in no family of the list.";
            // A family change made in the program after Apply grouping is the user's choice; the evidence does not undo it.
            if ((row.EvidenceKind & (PanelAssignmentEvidenceKind.MovedByYou | PanelAssignmentEvidenceKind.RegroupedByWords)) != 0
                || row.Reason.StartsWith(PanelMembershipEdit.MovedByYou, StringComparison.Ordinal)
                || row.Reason.StartsWith(PanelMembershipEdit.RegroupedByWords, StringComparison.Ordinal))
            {
                Undecided(HandCategory, "It was moved into this family after Apply grouping; the proposal places it " + where);
                continue;
            }
            if (applied != null && applied != placement.Family)
            {
                Undecided(ContradictionCategory, "Its applied list row " + applied + " differs from the proposal, which places it " + where);
                continue;
            }
            if (placement.Family.Length > 0)
            {
                string target = placement.Family;
                if (target == homeKey)
                {
                    Undecided(NotSelectedCategory, "The proposal places it in this family's list row " + target + ", but it was not selected for application.");
                    continue;
                }
                int[] families = holders.TryGetValue(target, out var held) ? held : Array.Empty<int>();
                if (families.Length != 1)
                {
                    Undecided(NoHolderCategory, "The proposal places it in list row " + target + ", which "
                        + (families.Length == 0 ? "no family holds." : "more than one family holds."));
                    continue;
                }
                moves.Add(new(row.ProteinIndex, row.Identifier, protein.Description ?? "", source, applied ?? homeKey ?? "", families[0],
                    NameOf(families[0]), false, "Placed by the proposal in list row " + target, placement.Reason));
                continue;
            }
            if (UndecidedReason(placement) is var (category, why))
            {
                if (placement.Flags.Any(flag => flag.Code == "panel_domain_conflict" && flag.Message == why)) domainRefused.Add((row, category, why));
                else Undecided(category, why);
                continue;
            }
            string destination = SequenceLabels.IsContaminant(row.Identifier) ? ContaminantDestination
                : placement.HasScopeAnnotation ? InScopeDestination : OutsideScopeDestination;
            leaving.Add((row, destination, placement.Reason));
        }

        // D151: the family's own row stands for a member refused only for an accompanying domain another row lists, when
        // its links name that row and the domains of every member support it alone, by the rule Panel links use.
        var links = proposal.PanelContext?.Links.ToDictionary(link => link.Key, StringComparer.Ordinal) ?? new();
        var stands = new List<PanelConflictStand>();
        bool DomainsSupport(int id, string key) => facts.Where(member => member.FamilyUserId == id).All(member =>
            PanelEvidenceClassifier.DomainRows(panel, file.MyExtendedFastaItems[member.ProteinIndex].Evidence).SequenceEqual(new[] { key }, StringComparer.Ordinal));
        var supported = new Dictionary<int, bool>();
        foreach (var (row, category, objection) in domainRefused)
        {
            int source = row.FamilyUserId!.Value;
            var protein = file.MyExtendedFastaItems[row.ProteinIndex];
            if (home[source] is string key && row.LinkKeys.Count > 0 && row.LinkKeys.All(link => links.TryGetValue(link, out var found)
                    && found.SelectedFamilyKey != null && Key(found.SelectedFamilyKey) == key)
                && (supported.TryGetValue(source, out bool all) ? all : supported[source] = DomainsSupport(source, key)))
            {
                string[] observed = EvidenceDomains.Ordered(protein.Evidence);
                string shared = string.Join(", ", panel.Families.GroupBy(family => Key(family.Key), StringComparer.Ordinal)
                    .Select(group => (Row: group.Key, Count: group.SelectMany(family => family.Pfam).Select(domain => domain.Accession)
                        .Distinct(StringComparer.Ordinal).Count(observed.Contains)))
                    .Where(item => item.Count > 0).OrderByDescending(item => item.Count).ThenBy(item => item.Row, StringComparer.Ordinal)
                    .Select(item => item.Row + " " + item.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                stands.Add(new(row.ProteinIndex, row.Identifier, protein.Description ?? "", source, key, objection,
                    PanelMembershipEdit.ResolvedByEvidence + ": the row stands. Its links and the Pfam domains of every member of this family support list row "
                    + key + " (shared domains: " + shared + "); the proposal's objection is overruled: " + objection));
            }
            else undecided.Add(new(row.ProteinIndex, row.Identifier, protein.Description ?? "", source, home[source] ?? "", category, objection));
        }

        int next = EvidenceApply.MaximumId(file);
        foreach (var group in leaving.GroupBy(item => (Source: item.Row.FamilyUserId!.Value, item.Destination))
            .OrderBy(group => group.Key.Source).ThenBy(group => group.Key.Destination, StringComparer.Ordinal))
        {
            if (next == int.MaxValue) throw new InvalidOperationException("There are no unused family numbers above the existing numbers.");
            next++;
            string name = FamilyNaming.FromProteinNames(group.Select(item => file.MyExtendedFastaItems[item.Row.ProteinIndex]));
            foreach (var item in group)
                moves.Add(new(item.Row.ProteinIndex, item.Row.Identifier, file.MyExtendedFastaItems[item.Row.ProteinIndex].Description ?? "",
                    group.Key.Source, home[group.Key.Source] ?? "", next, name, true, group.Key.Destination, item.Reason));
        }
        return new()
        {
            ConflictsBefore = map.ConflictingUserIds.ToArray(),
            Moves = moves.OrderBy(move => move.FromUserId).ThenBy(move => move.ProteinIndex).ToArray(),
            Undecided = undecided.OrderBy(item => item.UserId).ThenBy(item => item.ProteinIndex).ToArray(),
            Stands = stands.ToArray(),
        };
    }

    /// <summary>Why the proposal cannot place a protein it left outside every row: a tie between rows or references,
    /// contradictory panel keys, or a missing neighbour result. Null when its rules place the protein outside the list.</summary>
    public static (string Category, string Reason)? UndecidedReason(EvidenceProteinProposal row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Family.Length > 0) return null;
        foreach (var flag in row.Flags)
        {
            if (flag.Code == "panel_link_ambiguous" || flag.Code == "neighbour_refused"
                && flag.Message.StartsWith(PanelEvidenceClassifier.TiedReferenceReason, StringComparison.Ordinal)) return (TieCategory, flag.Message);
            if (flag.Code is "panel_link_conflict" or "panel_domain_conflict") return (ContradictionCategory, flag.Message);
            if (flag.Code == "neighbour_refused" && flag.Message == PanelEvidenceClassifier.UnrecordedTiesReason) return (MissingCategory, flag.Message);
        }
        return row.Reason == PanelEvidenceClassifier.NoNeighbourResultReason ? (MissingCategory, row.Reason) : null;
    }

    /// <summary>Plans and applies the moves as one change, the facts following the moved proteins. A resolved family's
    /// stored figure colour moves from its User ID key to its list-row key, unless that key already has one. Undo restores
    /// the membership, annotations, locks, facts and colours. A project with no conflict, or with only undecided proteins,
    /// is untouched.</summary>
    public static PanelConflictResolution Resolve(FamilyClusterFile file)
    {
        var plan = Plan(file);
        if (plan.Moves.Count == 0 && plan.Stands.Count == 0) return new() { Plan = plan, ConflictsAfter = plan.ConflictsBefore };
        var proteins = file.MyExtendedFastaItems;
        var undo = GroupingSnapshot.Capture(file, plan.Moves.Select(move => proteins[move.ProteinIndex]));
        undo.KeepFamilyColours(file);
        var edit = PanelAssignmentEvidenceStore.BeginMembershipEdit(file) ?? throw new InvalidOperationException(PanelAssignmentEvidenceStore.RebuildMessage);
        foreach (var group in plan.Moves.GroupBy(move => (move.ToUserId, move.ToFamilyName)))
        {
            var members = group.Select(move => proteins[move.ProteinIndex]).ToList();
            BatchCuration.Apply(file, members, group.Key.ToUserId, group.Key.ToFamilyName);
            // A family with no protein name keeps no label of the family its proteins left.
            if (group.Key.ToFamilyName.Length == 0) foreach (var protein in members) protein.UserAnnotation = string.Empty;
        }
        if (edit.Commit(PanelMembershipEdit.ResolvedByEvidence, undo, plan.Stands.ToDictionary(stand => stand.ProteinIndex, stand => stand.Reason))
            != plan.Moves.Count + plan.Stands.Count)
        {
            undo.Restore(file);
            throw new InvalidOperationException("The family assignment facts could not follow the moved proteins. Nothing was changed.");
        }
        var after = PanelAssignmentEvidenceStore.GetCurrentFamilyMap(file);
        // A figure colour is stored under the family's key: its User ID while in conflict, its list row once resolved.
        // RC1a never reassigns a stored colour, so the resolved family keeps its colour only if the colour moves with it.
        var colours = new List<PanelConflictColour>();
        foreach (int id in plan.ConflictsBefore)
        {
            if (file.FamilyColours is not { } stored || after.UserFamilies.GetValueOrDefault(id) is not { HasConflict: false, PanelFamilyKey: string key }
                || !stored.ByFamily.TryGetValue(FamilyColours.UserKey(id), out string? colour)) continue;
            string panelKey = FamilyColours.PanelKey(key);
            if (stored.ByFamily.TryGetValue(panelKey, out string? kept)) { colours.Add(new(id, key, colour, kept, false)); continue; }
            stored.ByFamily.Remove(FamilyColours.UserKey(id)); stored.ByFamily[panelKey] = colour;
            colours.Add(new(id, key, colour, colour, true));
        }
        return new() { Plan = plan, Changed = true, Undo = undo, ConflictsAfter = after.ConflictingUserIds.ToArray(), Colours = colours };
    }

    public static string MovesCsv(PanelConflictPlan plan) => Csv("Protein,Accession,Description,FromUserID,FromListRow,ToUserID,ToFamily,NewFamily,Rule,Reason",
        plan.Moves.Select(move => new[] { move.Identifier, NearestReviewed.EntryAccession(move.Identifier), move.Description, CsvFormatting.Number(move.FromUserId),
            move.FromPanelKey, CsvFormatting.Number(move.ToUserId), move.ToFamilyName, move.NewFamily ? "yes" : "no", move.Rule, move.Reason }));

    public static string UndecidedCsv(PanelConflictPlan plan) => Csv("Protein,Accession,Description,UserID,ListRow,Category,Reason",
        plan.Undecided.Select(item => new[] { item.Identifier, NearestReviewed.EntryAccession(item.Identifier), item.Description, CsvFormatting.Number(item.UserId),
            item.PanelKey, item.Category, item.Reason }));

    public static string StandsCsv(PanelConflictPlan plan) => Csv("Protein,Accession,Description,UserID,ListRow,Overruled,Reason",
        plan.Stands.Select(item => new[] { item.Identifier, NearestReviewed.EntryAccession(item.Identifier), item.Description, CsvFormatting.Number(item.UserId),
            item.PanelKey, item.Overruled, item.Reason }));

    private static string Csv(string header, IEnumerable<string[]> rows)
    {
        var csv = new StringBuilder(header).Append("\r\n");
        foreach (string[] row in rows) csv.Append(string.Join(",", row.Select(CsvFormatting.Guarded))).Append("\r\n");
        return csv.ToString();
    }
}
