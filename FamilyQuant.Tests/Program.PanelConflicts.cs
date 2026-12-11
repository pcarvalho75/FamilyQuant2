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
    private static IEnumerable<TestCommand> PanelConflictCommands() =>
    [
        new("--resolve-panel-conflicts", 10, TestCommandPhase.Raw,
            args => args.Length > 0 && args[0] == "--resolve-panel-conflicts", (args, _) => ResolvePanelConflictsCommand(args)),
        new("--test-resolve-panel-conflicts", 10, TestCommandPhase.Raw,
            args => args.Contains("--test-resolve-panel-conflicts", StringComparer.Ordinal), (_, _) =>
        {
            ResolvePanelConflictTests(Path.Combine(Path.GetTempPath(), "FamilyQuant.Tests", "resolve-panel-conflicts"));
            Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
            return failed == 0 ? 0 : 1;
        }),
    ];

    /// <summary>CF1 on the walk's path: Apply grouping, Unlock every family, a new list, Apply grouping again. The second
    /// Apply gives each row the number of its earlier family, and the members the new proposal does not place keep it.
    /// Resolution sends each where the proposal puts it, lists the undecidable one without moving it, leaves a project
    /// with no conflict byte for byte, keeps a hand move, and one Undo restores the membership, labels, locks and facts.</summary>
    private static void ResolvePanelConflictTests(string output)
    {
        Directory.CreateDirectory(output);
        static FastaItemExtended Protein(string id, string name, string source, string sequence, int userId, string domain) => new()
        {
            SequenceIdentifier = id, Description = name + " OS=Synthetic", Sequence = sequence, UserID = userId, USearchID = userId,
            Evidence = new() { Accession = NearestReviewed.EntryAccession(id), Family = source, Reviewed = true, Keywords = new() { "selected" },
                Pfam = new() { new EvidenceDomain { Accession = domain } } },
        };
        static Panels.FamilyPanel Panel(params (string Key, string[] Domains)[] rows) => new()
        {
            Families = rows.Select(row => new Panels.FamilyPanelFamily { Key = row.Key, DisplayName = row.Key + " group",
                Pfam = row.Domains.Select(domain => new Panels.FamilyPanelDomain { Accession = domain }).ToList() }).ToList(),
        };
        static void ApplyList(FamilyClusterFile file, Panels.FamilyPanel panel, params int[] unticked)
        {
            file.FamilyPanel = panel;
            var proposal = PanelEvidenceClassifier.Propose(file, new EvidenceClassificationOptions { ScopeTerms = new[] { "selected" } });
            EvidenceApply.Apply(file, proposal, new EvidenceApplySelection { SourceFingerprint = proposal.SourceFingerprint,
                SelectedProteinIndices = proposal.Proteins.Where(p => p.SuggestedSelected && !unticked.Contains(p.ProteinIndex)).Select(p => p.ProteinIndex).ToArray(),
                FamilyPanel = Panels.FamilyPanelValidation.Clone(panel) }, "fixture");
        }
        static FamilyClusterFile FirstList()
        {
            var file = new FamilyClusterFile { MyExtendedFastaItems = new()
            {
                Protein("sp|P55001|SYNTHETIC", "Main enzyme one", "Source main family", "AAAAAAAKCCCCCCCKGGGGGGGK", 1, "domain-a"),
                Protein("sp|P55002|SYNTHETIC", "Main enzyme two", "Source main family", "AAAAAAAKDDDDDDDKHHHHHHHK", 2, "domain-a"),
                Protein("sp|P55003|SYNTHETIC", "Moving binder", "Source binder family", "EEEEEEEKFFFFFFFK", 3, "domain-e"),
                Protein("sp|P55004|SYNTHETIC", "Leaving peptide", "Source leaving family", "MMMMMMMKNNNNNNNK", 4, "domain-f"),
                Protein("sp|P55005|SYNTHETIC", "Side toxin", "Source side family", "SSSSSSSKTTTTTTTK", 5, "domain-g"),
                Protein("sp|P55006|SYNTHETIC", "Tied toxin", "Source tied family", "WWWWWWWKYYYYYYYK", 6, "domain-c"),
                Protein("sp|P55007|SYNTHETIC", "Other binder", "Source other family", "PPPPPPPKQQQQQQQK", 7, "domain-b"),
            } };
            ApplyList(file, Panel(("main", new[] { "domain-a", "domain-e", "domain-f" }), ("side", new[] { "domain-g", "domain-c" }), ("other", new[] { "domain-b" })));
            return file;
        }
        static FamilyClusterFile Walked()
        {
            // As --family-list-walk --unlock-all: every family unlocked through the program's action, then a new list applied.
            // The user unticks the binder the new list places in the other row.
            var file = FirstList();
            EvidenceApply.PreserveIdentitiesForUnlock(file, file.LockedUserIds.ToArray()); file.LockedUserIds.Clear();
            ApplyList(file, Panel(("main", new[] { "domain-a" }), ("side", new[] { "domain-g" }), ("other", new[] { "domain-b", "domain-e" }),
                ("twin", new[] { "domain-c" }), ("twin2", new[] { "domain-c" })), 2);
            return file;
        }
        static string State(FamilyClusterFile file) => System.Text.Json.JsonSerializer.Serialize(file);

        var file = Walked(); var items = file.MyExtendedFastaItems;
        int main = items[0].UserID, side = items[4].UserID, other = items[6].UserID, earlier = EvidenceApplyMaximumId(file);
        var map = PanelAssignmentEvidenceStore.GetCurrentFamilyMap(file);
        bool Resolved(FamilyClusterFile project) => PanelAssignmentEvidenceStore.GetCurrentFamilyMap(project) is { IsCurrent: true } current
            && !current.ConflictingUserIds.Contains(project.MyExtendedFastaItems[0].UserID) && project.MyExtendedFastaItems[2].UserID == project.MyExtendedFastaItems[6].UserID
            && project.MyExtendedFastaItems[3].UserID != project.MyExtendedFastaItems[0].UserID;
        Check("CF1 the walk's path reproduces the conflict: applied and outside members share the reused numbers",
            map.IsCurrent && map.ConflictingUserIds.SequenceEqual(new[] { main, side }.Order()) && items.Take(4).All(p => p.UserID == main)
            && items[5].UserID == side && map.UserFamilies[main].HasOutsideMembers && file.EvidenceRecipe!.Assignments.Any(a => a.FamilyId == main && a.PreviousFamilyId == main));
        Check("CF1 fails first: before resolution the main family is reported in conflict", !Resolved(file));
        string before = State(file);
        var plan = PanelConflictResolver.Plan(file);
        Check("CF1 planning changes nothing", State(file) == before);
        var resolution = PanelConflictResolver.Resolve(file);
        var after = PanelAssignmentEvidenceStore.GetCurrentFamilyMap(file);
        Check("CF1 passes after: the main family keeps only its applied members and maps to its row", Resolved(file)
            && items[0].UserID == main && items[1].UserID == main && after.UserFamilies[main].PanelFamilyKey == "main" && !after.UserFamilies[main].HasConflict);
        var moved = file.PanelProteinAssignments!.Single(row => row.ProteinIndex == 2);
        Check("CF1 an outside member the proposal places in another row joins that row's family and takes its row",
            items[2].UserID == other && moved.IsApplied && moved.PanelFamilyKey == "other"
            && (moved.EvidenceKind & Panels.PanelAssignmentEvidenceKind.ResolvedByEvidence) != 0 && items[2].UserAnnotation == items[6].UserAnnotation
            && PanelAuditCsv.BuildCsv(file).Contains(PanelMembershipEdit.ResolvedByEvidence, StringComparison.Ordinal));
        var leaving = resolution.Plan.Moves.Single(move => move.ProteinIndex == 3);
        Check("CF1 an outside member the proposal leaves out by its rules goes to a new locked family named after its proteins",
            items[3].UserID == earlier + 1 && file.LockedUserIds.Contains(items[3].UserID) && items[3].UserAnnotation == "Leaving peptide OS=Synthetic"
            && leaving.NewFamily && leaving.Rule == PanelConflictResolver.InScopeDestination && leaving.FromUserId == main
            && !file.PanelProteinAssignments!.Single(row => row.ProteinIndex == 3).IsApplied);
        var undecided = resolution.Plan.Undecided.SingleOrDefault();
        Check("CF1 the tied member is listed undecided with its reason and never moved", undecided?.ProteinIndex == 5
            && undecided.Category == PanelConflictResolver.TieCategory && items[5].UserID == side && items[5].UserAnnotation == "side group"
            && resolution.ConflictsAfter.SequenceEqual(new[] { side }) && resolution.Plan.Moves.All(move => move.ProteinIndex != 5));
        Check("CF1 the plan is what Resolve did, and the facts stay current", resolution.Changed && resolution.Plan.Moves.Count == 2
            && plan.Moves.Select(m => (m.ProteinIndex, m.ToUserId)).SequenceEqual(resolution.Plan.Moves.Select(m => (m.ProteinIndex, m.ToUserId)))
            && PanelAssignmentEvidenceStore.Current(file) != null);
        string resolvedState = State(file);
        Check("CF1 resolving again changes nothing more", !PanelConflictResolver.Resolve(file).Changed && State(file) == resolvedState);
        resolution.Undo!.Restore(file);
        Check("CF1 one Undo restores the membership, labels, locks and facts", State(file) == before && PanelAssignmentEvidenceStore.Current(file) != null);

        var plain = FirstList(); string plainState = State(plain);
        Check("CF1 a project with no conflict is untouched", PanelAssignmentEvidenceStore.GetCurrentFamilyMap(plain).ConflictingUserIds.Count == 0
            && PanelConflictResolver.Resolve(plain) is { Changed: false, Undo: null } && State(plain) == plainState);
        string plainPath = Path.Combine(output, Guid.NewGuid().ToString("N") + "-plain.fqproj"), plainOut = plainPath + ".out";
        ProjectStore.WriteFqproj(plainPath, plain, Array.Empty<QuantRow>(), new QuantManifest());
        Check("CF1 the command copies a project with no conflict byte for byte", ResolvePanelConflictsCommand(new[] { "--resolve-panel-conflicts", plainPath, plainOut }) == 0
            && File.ReadAllBytes(Path.Combine(plainOut, "resolved.fqproj")).SequenceEqual(File.ReadAllBytes(plainPath))
            && File.ReadAllText(Path.Combine(plainOut, "moves.csv")).Count(c => c == '\n') == 1);

        var walked = Walked(); string walkedPath = Path.Combine(output, Guid.NewGuid().ToString("N") + "-walked.fqproj"), walkedOut = walkedPath + ".out";
        ProjectStore.WriteFqproj(walkedPath, walked, Array.Empty<QuantRow>(), new QuantManifest());
        string walkedHash = FileFingerprint.Sha256(walkedPath);
        int exit = ResolvePanelConflictsCommand(new[] { "--resolve-panel-conflicts", walkedPath, walkedOut });
        var reopened = exit == 0 ? ProjectStore.ReadFqproj(Path.Combine(walkedOut, "resolved.fqproj")).fcf : null;
        string summary = exit == 0 ? File.ReadAllText(Path.Combine(walkedOut, "summary.txt")) : "";
        Check("CF1 the command resolves a copy, leaves its input unchanged and writes the lists", exit == 0 && FileFingerprint.Sha256(walkedPath) == walkedHash
            && reopened != null && Resolved(reopened) && reopened.MyExtendedFastaItems[5].UserID == walked.MyExtendedFastaItems[5].UserID
            && File.ReadAllLines(Path.Combine(walkedOut, "moves.csv")).Length == 3 && File.ReadAllLines(Path.Combine(walkedOut, "undecided.csv")).Length == 2
            && summary.Contains("Conflicts before: 2", StringComparison.Ordinal) && summary.Contains("Conflicts after (resolved project, reopened): 1", StringComparison.Ordinal));
        Check("CF1 the command refuses an output directory that is not empty",
            ResolvePanelConflictsCommand(new[] { "--resolve-panel-conflicts", walkedPath, walkedOut }) == 1);

        // Desk M2: a stored figure colour follows a resolved family from its User ID key to its list-row key.
        var coloured = Walked(); int colouredMain = coloured.MyExtendedFastaItems[0].UserID, colouredSide = coloured.MyExtendedFastaItems[4].UserID;
        coloured.FamilyColours = new() { ByFamily = new(StringComparer.Ordinal) { [FamilyColours.UserKey(colouredMain)] = FamilyColours.Palette[0],
            [FamilyColours.PanelKey("other")] = FamilyColours.Palette[1], [FamilyColours.UserKey(colouredSide)] = FamilyColours.Palette[2] } };
        string colouredBefore = State(coloured);
        var colouredResult = PanelConflictResolver.Resolve(coloured);
        Check("CF1 a resolved family's stored colour moves from user:X to panel:X and user:X is gone; a family still in conflict keeps its key",
            coloured.FamilyColours.ByFamily.GetValueOrDefault(FamilyColours.PanelKey("main")) == FamilyColours.Palette[0]
            && !coloured.FamilyColours.ByFamily.ContainsKey(FamilyColours.UserKey(colouredMain))
            && coloured.FamilyColours.ByFamily[FamilyColours.UserKey(colouredSide)] == FamilyColours.Palette[2] && coloured.FamilyColours.ByFamily.Count == 3
            && colouredResult.Colours.Count == 1 && colouredResult.Colours[0] is { Moved: true, PanelKey: "main" });
        colouredResult.Undo!.Restore(coloured);
        Check("CF1 Undo puts the colour back on the User ID key", State(coloured) == colouredBefore);
        var taken = Walked(); int takenMain = taken.MyExtendedFastaItems[0].UserID;
        taken.FamilyColours = new() { ByFamily = new(StringComparer.Ordinal) { [FamilyColours.UserKey(takenMain)] = FamilyColours.Palette[0],
            [FamilyColours.PanelKey("main")] = FamilyColours.Palette[3] } };
        string takenPath = Path.Combine(output, Guid.NewGuid().ToString("N") + "-taken.fqproj"), takenOut = takenPath + ".out";
        ProjectStore.WriteFqproj(takenPath, taken, Array.Empty<QuantRow>(), new QuantManifest());
        bool takenRun = ResolvePanelConflictsCommand(new[] { "--resolve-panel-conflicts", takenPath, takenOut }) == 0;
        var takenColours = takenRun ? ProjectStore.ReadFqproj(Path.Combine(takenOut, "resolved.fqproj")).fcf.FamilyColours : null;
        Check("CF1 a list row that already has a colour keeps it, and the summary says so", takenRun
            && takenColours?.ByFamily[FamilyColours.PanelKey("main")] == FamilyColours.Palette[3]
            && takenColours.ByFamily[FamilyColours.UserKey(takenMain)] == FamilyColours.Palette[0]
            && File.ReadAllText(Path.Combine(takenOut, "summary.txt")).Contains("panel:main already had " + FamilyColours.Palette[3] + " and keeps it", StringComparison.Ordinal));

        // D151: a member refused only because an accompanying domain is listed by another row stays and takes its family's
        // row when its links name that row and the domains of every member support it alone. One member without domain
        // evidence leaves the case undecided.
        static FastaItemExtended Ring(string id, string name, string source, string sequence, int userId, params string[] domains) => new()
        {
            SequenceIdentifier = id, Description = name + " OS=Synthetic", Sequence = sequence, UserID = userId, USearchID = userId,
            Evidence = new() { Accession = NearestReviewed.EntryAccession(id), Family = source, Reviewed = id.StartsWith("sp|", StringComparison.Ordinal),
                Keywords = new() { "selected" }, Pfam = domains.Select(domain => new EvidenceDomain { Accession = domain }).ToList() },
        };
        static FamilyClusterFile RowStands(bool memberWithoutDomains)
        {
            var file = new FamilyClusterFile { MyExtendedFastaItems = new()
            {
                Ring("sp|P56001|SYNTHETIC", "Ring toxin one", "Source ring family", "AAAAAAAKCCCCCCCK", 1, "domain-g", "domain-k"),
                Ring("tr|P56002|SYNTHETIC", "Ring toxin two", "Source ring family", "DDDDDDDKEEEEEEEK", 2, "domain-g", "domain-k", "domain-h"),
                Ring("sp|P56003|SYNTHETIC", "Lectin one", "Source lectin family", "FFFFFFFKGGGGGGGK", 3, "domain-h"),
            } };
            if (memberWithoutDomains) file.MyExtendedFastaItems.Add(Ring("tr|P56004|SYNTHETIC", "Ring toxin three", "Source ring family", "HHHHHHHKIIIIIIIK", 4));
            ApplyList(file, Panel(("ring", new[] { "domain-g", "domain-k" })));
            EvidenceApply.PreserveIdentitiesForUnlock(file, file.LockedUserIds.ToArray()); file.LockedUserIds.Clear();
            ApplyList(file, Panel(("ring", new[] { "domain-g", "domain-k" }), ("lectin", new[] { "domain-h" })));
            return file;
        }
        var standing = RowStands(false); int ring = standing.MyExtendedFastaItems[0].UserID;
        string standingBefore = State(standing);
        Check("D151 the known answer starts in conflict: the second member is refused for the domain another row lists",
            standing.MyExtendedFastaItems[1].UserID == ring && PanelAssignmentEvidenceStore.GetCurrentFamilyMap(standing).ConflictingUserIds.SequenceEqual(new[] { ring }));
        var standingResult = PanelConflictResolver.Resolve(standing);
        var stood = standing.PanelProteinAssignments!.Single(row => row.ProteinIndex == 1);
        Check("D151 the family's own row stands: the member stays, takes the row, and the objection is recorded as overruled",
            standingResult.Plan.Stands.Count == 1 && standingResult.Plan.Stands[0] is { ProteinIndex: 1, PanelKey: "ring" } kept
            && kept.Overruled == "The accompanying domains support a different panel context." && standingResult.Plan.Undecided.Count == 0
            && standingResult.Plan.Moves.Count == 0 && standing.MyExtendedFastaItems[1].UserID == ring && stood.IsApplied && stood.PanelFamilyKey == "ring"
            && (stood.EvidenceKind & Panels.PanelAssignmentEvidenceKind.ResolvedByEvidence) != 0 && stood.Reason.Contains("shared domains: ring 2, lectin 1", StringComparison.Ordinal)
            && standingResult.ConflictsAfter.Count == 0 && PanelAssignmentEvidenceStore.Current(standing) != null);
        standingResult.Undo!.Restore(standing);
        Check("D151 Undo restores the refused member's facts", State(standing) == standingBefore && PanelAssignmentEvidenceStore.Current(standing) != null);
        string standingPath = Path.Combine(output, Guid.NewGuid().ToString("N") + "-stands.fqproj"), standingOut = standingPath + ".out";
        ProjectStore.WriteFqproj(standingPath, standing, Array.Empty<QuantRow>(), new QuantManifest());
        bool standingRun = ResolvePanelConflictsCommand(new[] { "--resolve-panel-conflicts", standingPath, standingOut }) == 0;
        string standingSummary = standingRun ? File.ReadAllText(Path.Combine(standingOut, "summary.txt")) : "";
        Check("D151 the command keeps the member, lists it in kept.csv and the reopened copy has no conflict", standingRun
            && File.ReadAllLines(Path.Combine(standingOut, "kept.csv")).Length == 2
            && standingSummary.Contains("objection overruled (kept.csv): 1", StringComparison.Ordinal)
            && standingSummary.Contains("Conflicts after (resolved project, reopened): 0", StringComparison.Ordinal));
        var mixed = RowStands(true); string mixedBefore = State(mixed); int mixedRing = mixed.MyExtendedFastaItems[0].UserID;
        var mixedResult = PanelConflictResolver.Resolve(mixed);
        Check("D151 a member without domain evidence leaves the refused member undecided and the project unchanged",
            !mixedResult.Changed && mixedResult.Plan.Stands.Count == 0 && mixedResult.Plan.Undecided.SingleOrDefault() is { ProteinIndex: 1 } left
            && left.Category == PanelConflictResolver.ContradictionCategory && mixedResult.ConflictsAfter.SequenceEqual(new[] { mixedRing })
            && State(mixed) == mixedBefore);

        // A protein moved by hand into the main family after Apply grouping stays there, listed, not moved back.
        var hand = Walked(); var edit = PanelAssignmentEvidenceStore.BeginMembershipEdit(hand)!;
        var step = GroupingSnapshot.Capture(hand); BatchCuration.Apply(hand, new[] { hand.MyExtendedFastaItems[6] }, hand.MyExtendedFastaItems[0].UserID, null);
        edit.Commit(PanelMembershipEdit.MovedByYou, step);
        var handPlan = PanelConflictResolver.Plan(hand);
        Check("CF1 a protein moved by hand is listed undecided, not moved back by the evidence", handPlan.Undecided.Any(item => item.ProteinIndex == 6
            && item.Category == PanelConflictResolver.HandCategory) && handPlan.Moves.All(move => move.ProteinIndex != 6));
    }

    private static int EvidenceApplyMaximumId(FamilyClusterFile file) => file.MyExtendedFastaItems.Select(p => Math.Max(p.UserID, p.USearchID))
        .Concat(file.LockedUserIds).Append(0).Max();

    /// <summary>CF1: resolves a copy of the project's panel assignment conflicts by the evidence and writes the resolved
    /// project, moves.csv, undecided.csv and summary.txt to a fresh directory. The input is only read.</summary>
    private static int ResolvePanelConflictsCommand(string[] args)
    {
        if (args.Length != 3) { Console.WriteLine("Use --resolve-panel-conflicts <project.fqproj> <fresh-outdir>."); return 1; }
        string input = Path.GetFullPath(args[1]), output = Path.GetFullPath(args[2]);
        if (File.Exists(output) || Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
        { Console.WriteLine("Use a fresh, empty output directory."); return 1; }
        string inputHash = FileFingerprint.Sha256(input);
        var (file, rows, manifest) = ProjectStore.ReadFqproj(input);
        var before = PanelAssignmentEvidenceStore.GetCurrentFamilyMap(file);
        var resolution = PanelConflictResolver.Resolve(file);
        Directory.CreateDirectory(output);
        string resolved = Path.Combine(output, "resolved.fqproj");
        // Nothing moved: the copy is the input's bytes.
        if (resolution.Changed) ProjectStore.WriteFqproj(resolved, file, rows, manifest);
        else File.Copy(input, resolved);
        var after = PanelAssignmentEvidenceStore.GetCurrentFamilyMap(ProjectStore.ReadFqproj(resolved).fcf);
        var plan = resolution.Plan;
        File.WriteAllText(Path.Combine(output, "moves.csv"), PanelConflictResolver.MovesCsv(plan), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(output, "undecided.csv"), PanelConflictResolver.UndecidedCsv(plan), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(output, "kept.csv"), PanelConflictResolver.StandsCsv(plan), new UTF8Encoding(false));
        string summary = PanelConflictSummary(input, inputHash, before, after, plan, resolution.Changed, file.FamilyColours != null, resolution.Colours);
        File.WriteAllText(Path.Combine(output, "summary.txt"), summary, new UTF8Encoding(false));
        if (FileFingerprint.Sha256(input) != inputHash) throw new InvalidDataException("The input project changed.");
        Console.Write(summary);
        return 0;
    }

    private static string PanelConflictSummary(string input, string inputHash, Panels.PanelFamilyMap before, Panels.PanelFamilyMap after,
        PanelConflictPlan plan, bool changed, bool storedColours, IReadOnlyList<PanelConflictColour> colours)
    {
        static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
        static string Ids(IEnumerable<int> ids) => ids.Any() ? " (" + string.Join(", ", ids.Select(N)) + ")" : "";
        var text = new StringBuilder();
        text.Append("Resolve panel assignment conflicts by the evidence (CF1)\r\n");
        text.Append("Input: ").Append(input).Append("\r\nInput SHA-256: ").Append(inputHash).Append("\r\n");
        text.Append("Conflicts before: ").Append(N(before.ConflictingUserIds.Count)).Append(Ids(before.ConflictingUserIds)).Append("\r\n");
        text.Append("Conflicts after (resolved project, reopened): ").Append(N(after.ConflictingUserIds.Count)).Append(Ids(after.ConflictingUserIds)).Append("\r\n");
        text.Append("Family assignment facts current after reopening: ").Append(after.IsCurrent ? "yes" : "no: " + after.Message).Append("\r\n");
        text.Append("Proteins moved: ").Append(N(plan.Moves.Count)).Append("\r\n");
        foreach (var group in plan.Moves.GroupBy(move => move.NewFamily ? "into a new family: " + move.Rule : "into another family of the list: " + move.Rule)
            .OrderBy(group => group.Key, StringComparer.Ordinal))
            text.Append("  ").Append(group.Key).Append(": ").Append(N(group.Count())).Append("\r\n");
        text.Append("New families: ").Append(N(plan.Moves.Where(move => move.NewFamily).Select(move => move.ToUserId).Distinct().Count()))
            .Append(Ids(plan.Moves.Where(move => move.NewFamily).Select(move => move.ToUserId).Distinct().Order())).Append("\r\n");
        text.Append("Kept in their own list row by the domain evidence, objection overruled (kept.csv): ").Append(N(plan.Stands.Count)).Append("\r\n");
        text.Append("Undecided (not moved; undecided.csv): ").Append(N(plan.Undecided.Count)).Append("\r\n");
        foreach (var group in plan.Undecided.GroupBy(item => item.Category).OrderBy(group => group.Key, StringComparer.Ordinal))
            text.Append("  ").Append(group.Key).Append(": ").Append(N(group.Count())).Append("\r\n");
        text.Append("Families in conflict before, after:\r\n");
        foreach (int id in before.ConflictingUserIds)
        {
            var was = before.UserFamilies[id];
            after.UserFamilies.TryGetValue(id, out var now);
            text.Append("  ").Append(N(id)).Append(": list rows ").Append(string.Join("; ", was.PanelKeys))
                .Append(was.HasOutsideMembers ? " and outside members" : "").Append("; moved ").Append(N(plan.Moves.Count(move => move.FromUserId == id)))
                .Append(", kept ").Append(N(plan.Stands.Count(item => item.UserId == id)))
                .Append(", undecided ").Append(N(plan.Undecided.Count(item => item.UserId == id))).Append("; now ")
                .Append(now == null ? "absent" : now.HasConflict ? "still in conflict" : "mapped to list row " + now.PanelFamilyKey
                    + " (panel decision " + now.Decision + ") without conflict")
                .Append("\r\n");
        }
        text.Append("Stored figure colours:").Append(!storedColours ? " none in this project" : colours.Count == 0 ? " no resolved family had one" : "")
            .Append("\r\n");
        foreach (var colour in colours)
            text.Append("  ").Append(colour.Moved
                ? FamilyColours.UserKey(colour.UserId) + " moved to " + FamilyColours.PanelKey(colour.PanelKey) + ": " + colour.PanelColour
                : FamilyColours.PanelKey(colour.PanelKey) + " already had " + colour.PanelColour + " and keeps it; "
                    + FamilyColours.UserKey(colour.UserId) + " keeps " + colour.UserColour + ", which the resolved family no longer uses").Append("\r\n");
        text.Append("Resolved project: resolved.fqproj").Append(changed ? "" : " (an unchanged copy of the input)").Append("\r\n");
        return text.ToString();
    }
}
