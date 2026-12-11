using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using FamilyQuant.DeNovo;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> TerminalMarkerCommands() =>
    [
        new("--nterm-measure", 100, TestCommandPhase.Raw,
            args => args.Length > 0 && args[0] == "--nterm-measure", (args, _) => RunTerminalMarkerMeasurement(args)),
    ];

    /// <summary>
    /// The sequence with PatternLab's terminal-modification markers removed: "n[...]" before the first residue and
    /// "c[...]" after the last, inside SEPro flanking residues when present. The flank rule itself is left to the
    /// normalizer. NT1 measures the normalizer applied to this text against the normalizer applied to the original.
    /// </summary>
    private static string WithoutTerminalMarkers(string? sequence)
    {
        string text = (sequence ?? string.Empty).Trim();
        bool flanked = text.Length > 4 && text[1] == '.' && text[^2] == '.';
        string inner = flanked ? text.Substring(2, text.Length - 4) : text;
        static int Close(char open) => open == '(' ? ')' : open == '[' ? ']' : '}';
        if (inner.Length > 2 && inner[0] == 'n' && inner[1] is '(' or '[' or '{')
        {
            int end = inner.IndexOf((char)Close(inner[1]), 2);
            if (end > 0) inner = inner.Substring(end + 1);
        }
        if (inner.Length > 2 && inner[^1] is ')' or ']' or '}')
        {
            char open = inner[^1] == ')' ? '(' : inner[^1] == ']' ? '[' : '{';
            int start = inner.LastIndexOf(open);
            if (start >= 1 && inner[start - 1] == 'c') inner = inner.Substring(0, start - 1);
        }
        return flanked ? text.Substring(0, 2) + inner + text.Substring(text.Length - 2) : inner;
    }

    private static bool TerminalMarker(string? sequence, bool nTerminal)
    {
        string text = (sequence ?? string.Empty).Trim();
        if (text.Length > 4 && text[1] == '.' && text[^2] == '.') text = text.Substring(2, text.Length - 4);
        if (nTerminal) return text.Length > 2 && text[0] == 'n' && text[1] is '(' or '[' or '{';
        if (text.Length < 3 || text[^1] is not (')' or ']' or '}')) return false;
        int start = text.LastIndexOf(text[^1] == ')' ? '(' : text[^1] == ']' ? '[' : '{');
        return start >= 1 && text[start - 1] == 'c';
    }

    private static bool HasTerminalMarker(string? sequence) =>
        !string.Equals(WithoutTerminalMarkers(sequence), (sequence ?? string.Empty).Trim(), StringComparison.Ordinal);

    /// <summary>--nterm-measure project.fqproj new-output-directory. Reads a stored project (never writes it) and
    /// compares the current sequence normalization with the normalization after dropping the terminal markers.</summary>
    private static int RunTerminalMarkerMeasurement(string[] args)
    {
        if (args.Length != 3) throw new ArgumentException("--nterm-measure <project.fqproj> <new-output-directory>");
        string project = Path.GetFullPath(args[1]);
        string output = Path.GetFullPath(args[2]);
        if (Directory.Exists(output) || File.Exists(output)) throw new IOException("Use a new output directory.");
        string original = TestFileHash.Upper(project);
        var (curation, rows, manifest) = ProjectStore.ReadFqproj(project);
        Directory.CreateDirectory(output);
        var report = new Dictionary<string, object?>
        {
            ["Project"] = project, ["ProjectSha256"] = original, ["AppVersion"] = manifest.AppVersion,
            ["AttributionMethod"] = manifest.FamilyMapping?.Method ?? "not recorded",
        };
        string Key(string? s) => DeNovoReconciler.NormalizeSequence(s ?? string.Empty);
        string Corrected(string? s) => DeNovoReconciler.NormalizeSequence(WithoutTerminalMarkers(s));
        string id = NativeQuantFractions.SideIdentified, dn = NativeQuantFractions.SideDeNovo;

        // 1. Representatives and sequences.
        List<NativePeptideQuant> peptides = FamilyEnvelopeQuant.PreparePeptides(rows);
        var identified = peptides.Where(p => p.Side == id).ToList();
        var marked = identified.Where(p => HasTerminalMarker(p.Sequence)).ToList();
        double identifiedSignal = identified.Sum(p => p.EnvelopeSum), markedSignal = marked.Sum(p => p.EnvelopeSum);
        var rawIdentified = rows.Where(r => r.Side == id).Select(r => r.Sequence ?? string.Empty).Distinct(StringComparer.Ordinal).ToList();
        var rawMarked = rawIdentified.Where(HasTerminalMarker).ToList();
        report["IdentifiedRepresentatives"] = identified.Count;
        report["MarkedRepresentatives"] = marked.Count;
        report["MarkedRepresentativesNTerminal"] = marked.Count(p => TerminalMarker(p.Sequence, nTerminal: true));
        report["MarkedRepresentativesCTerminal"] = marked.Count(p => TerminalMarker(p.Sequence, nTerminal: false));
        report["IdentifiedEnvelope"] = identifiedSignal;
        report["MarkedEnvelope"] = markedSignal;
        report["MarkedEnvelopeShareOfIdentified"] = identifiedSignal > 0 ? markedSignal / identifiedSignal : null;
        report["DistinctRawIdentifiedSequences"] = rawIdentified.Count;
        report["DistinctRawMarkedSequences"] = rawMarked.Count;
        report["DistinctIdentifiedKeysCurrent"] = rawIdentified.Select(Key).Where(k => k.Length > 0).Distinct(StringComparer.Ordinal).Count();
        report["DistinctIdentifiedKeysCorrected"] = rawIdentified.Select(Corrected).Where(k => k.Length > 0).Distinct(StringComparer.Ordinal).Count();
        report["DeNovoSequencesWithMarkers"] = rows.Where(r => r.Side == dn).Select(r => r.Sequence).Distinct(StringComparer.Ordinal).Count(HasTerminalMarker);
        var collisions = rawMarked.Select(Key).Intersect(rawIdentified.Where(s => !HasTerminalMarker(s)).Select(Key), StringComparer.Ordinal).ToList();
        var ambiguous = rawMarked.GroupBy(Key, StringComparer.Ordinal).Count(g => g.Select(Corrected).Distinct(StringComparer.Ordinal).Count() > 1);
        report["CurrentKeyCollisionsWithUnmarked"] = collisions.Count;
        report["CurrentKeysWithSeveralCorrectedKeys"] = ambiguous;

        // 2. Exact containment (PU1-style): target proteins containing each key, I/L folded, decoys excluded.
        var targets = curation.MyExtendedFastaItems.Where(p => p != null && !SequenceLabels.IsDecoy(p.SequenceIdentifier ?? string.Empty)).ToList();
        var starts = new List<int>();
        var concatenated = new StringBuilder();
        foreach (FastaItemExtended protein in targets)
        {
            starts.Add(concatenated.Length);
            concatenated.Append((protein.Sequence ?? string.Empty).ToUpperInvariant().Replace('I', 'L')).Append('|');
        }
        string database = concatenated.ToString();
        var containing = new Dictionary<string, int>(StringComparer.Ordinal);
        int Proteins(string key)
        {
            if (key.Length == 0) return 0;
            if (containing.TryGetValue(key, out int known)) return known;
            var hits = new HashSet<int>();
            for (int at = database.IndexOf(key, StringComparison.Ordinal); at >= 0; at = database.IndexOf(key, at + 1, StringComparison.Ordinal))
            {
                int index = starts.BinarySearch(at);
                hits.Add(index >= 0 ? index : ~index - 1);
            }
            return containing[key] = hits.Count;
        }
        object Containment(Func<NativePeptideQuant, string> key) => new
        {
            ProteinUniqueRepresentatives = identified.Count(p => Proteins(key(p)) == 1),
            ProteinUniqueEnvelope = identified.Where(p => Proteins(key(p)) == 1).Sum(p => p.EnvelopeSum),
            SeveralProteinsRepresentatives = identified.Count(p => Proteins(key(p)) > 1),
            NoProteinRepresentatives = identified.Count(p => Proteins(key(p)) == 0),
            NoProteinEnvelope = identified.Where(p => Proteins(key(p)) == 0).Sum(p => p.EnvelopeSum),
            ProteinUniqueDistinctKeys = identified.Select(key).Distinct(StringComparer.Ordinal).Count(k => Proteins(k) == 1),
        };
        report["ContainmentCurrent"] = Containment(p => Key(p.Sequence));
        report["ContainmentCorrected"] = Containment(p => Corrected(p.Sequence));
        report["MarkedKeysContainedCurrent"] = marked.Select(p => Key(p.Sequence)).Distinct(StringComparer.Ordinal).Count(k => Proteins(k) > 0);
        report["MarkedKeysContainedCorrected"] = marked.Select(p => Corrected(p.Sequence)).Distinct(StringComparer.Ordinal).Count(k => Proteins(k) > 0);
        report["MarkedDistinctKeys"] = marked.Select(p => Key(p.Sequence)).Distinct(StringComparer.Ordinal).Count();

        // 3. Family attribution: the production rule on the current keys, and on the corrected keys of the same
        // representatives (deduplication and the cross-side identity are unchanged by the normalizer).
        var options = Homology.HomologyDefaults.ForStoredMapping(manifest.FamilyMapping);
        PeptideFamilyAttribution before = FamilyEnvelopeQuant.BuildAttributionFromCuration(rows, curation, options);
        var correctedRows = rows.Where(r => r.Side == id && HasTerminalMarker(r.Sequence))
            .Select(r => new QuantRow { Side = id, Run = r.Run, Scan = r.Scan, Charge = r.Charge, PrecursorMz = r.PrecursorMz,
                Sequence = WithoutTerminalMarkers(r.Sequence), IsotopeAreas = r.IsotopeAreas, EnvelopeSum = r.EnvelopeSum }).ToList();
        PeptideFamilyAttribution correctedSearch = FamilyEnvelopeQuant.BuildAttributionFromCuration(correctedRows, curation, options);
        FamilyPeptideAttribution currentAssigned = FamilyEnvelopeQuant.AttributePeptides(peptides, before);
        // After the change only a marked identified representative's key moves: its families are those of its corrected
        // key. Every other representative, and which de novo representatives are suppressed (the cross-side identity
        // does not use the normalizer), stay as they are. Families are taken per representative, so a marked key that
        // equals an unmarked sequence's key leaves that unmarked sequence untouched.
        IReadOnlyList<int> After(FamilyAttributedPeptide a) => a.Peptide.Side == id && HasTerminalMarker(a.Peptide.Sequence)
            ? (correctedSearch.IdentifiedBySequence.TryGetValue(Corrected(a.Peptide.Sequence), out IReadOnlyList<int>? f) ? f : Array.Empty<int>())
            : a.FamilyUserIds;
        var contaminants = FamilyContaminants.OnlyIds(curation);
        string State(IReadOnlyList<int> f) => f.Count == 0 ? "unattributed" : f.Count > 1 ? "shared" : contaminants.Contains(f[0]) ? "contaminant family" : "one family";
        var transitions = new SortedDictionary<string, (int Count, double Signal)>(StringComparer.Ordinal);
        foreach (FamilyAttributedPeptide a in currentAssigned.Peptides.Where(a => a.Peptide.Side == id && HasTerminalMarker(a.Peptide.Sequence)))
        {
            IReadOnlyList<int> was = a.FamilyUserIds, now = After(a);
            string change = was.OrderBy(x => x).SequenceEqual(now.OrderBy(x => x)) ? "same families"
                : State(was) == "one family" && State(now) == "one family" ? "one family to another family"
                : State(was) + " to " + State(now) + (State(was) == State(now) ? " (different families)" : "");
            var entry = transitions.GetValueOrDefault(change);
            transitions[change] = (entry.Count + 1, entry.Signal + a.Peptide.EnvelopeSum);
        }
        report["MarkedRepresentativeTransitions"] = transitions.ToDictionary(t => t.Key, t => new { t.Value.Count, Envelope = t.Value.Signal, ShareOfIdentified = identifiedSignal > 0 ? t.Value.Signal / identifiedSignal : 0 });

        // 4. Family shares as the report computes them: per file, family-unique identified plus de novo signal over the
        // credited total, then the running mean over runs, in the order and arithmetic of BuildRunShares.
        FamilyRunSharesResult sharesBefore = FamilyCompositionStudy.BuildRunShares(currentAssigned, manifest.PerRunTic.Keys, SharedPeptidePolicy.FamilyUnique, manifest.PerRunTic);
        List<string> runNames = sharesBefore.Runs.Select(r => r.Run).ToList();
        Dictionary<int, double?> MeanShares(Func<FamilyAttributedPeptide, IReadOnlyList<int>> families)
        {
            var ids = currentAssigned.Peptides.SelectMany(a => families(a)).Distinct().OrderBy(x => x).ToList();
            var perRun = new List<Dictionary<int, double?>>();
            foreach (string run in runNames)
            {
                var sums = new Dictionary<int, (double Identified, double DeNovo)>();
                foreach (FamilyAttributedPeptide a in currentAssigned.Peptides.Where(a => string.Equals(DeNovoReconciler.NormalizeRunName(a.Peptide.Run), run, StringComparison.OrdinalIgnoreCase)))
                {
                    IReadOnlyList<int> f = families(a);
                    if (f.Count != 1) continue;
                    var sum = sums.GetValueOrDefault(f[0]);
                    sums[f[0]] = a.Peptide.Side == id ? (sum.Identified + a.Peptide.EnvelopeSum, sum.DeNovo) : (sum.Identified, sum.DeNovo + a.Peptide.EnvelopeSum);
                }
                double Signal(int family) => sums.TryGetValue(family, out var v) ? v.Identified + v.DeNovo : 0;
                double total = ids.Sum(Signal);
                perRun.Add(ids.ToDictionary(x => x, x => total > 0 ? Signal(x) / total : (double?)null));
            }
            return ids.ToDictionary(x => x, x =>
            {
                double mean = 0;
                int count = 0;
                foreach (double v in perRun.Where(r => r[x].HasValue).Select(r => r[x]!.Value)) { count++; mean += (v - mean) / count; }
                return count > 0 ? mean : (double?)null;
            });
        }
        Dictionary<int, double?> shareBefore = MeanShares(a => a.FamilyUserIds), shareAfter = MeanShares(After);
        report["ShareArithmeticReproducesBuildRunShares"] = shareBefore.Count == sharesBefore.Families.Count
            && sharesBefore.Families.All(f => shareBefore.TryGetValue(f.FamilyUserId, out double? r) && r == f.MeanShare);
        if (manifest.FamilyRunShares is { } stored)
        {
            int compared = 0, equal = 0;
            foreach (FamilyRunShareSummary family in stored.Families)
                foreach (FamilyRunShare run in family.Runs)
                {
                    double? mine = sharesBefore.Families.FirstOrDefault(f => f.FamilyUserId == family.FamilyUserId)?.Runs
                        .FirstOrDefault(r => string.Equals(r.Run, run.Run, StringComparison.OrdinalIgnoreCase))?.Signal;
                    if ((mine ?? 0) == 0 && run.Signal == 0) continue;
                    compared++;
                    if (mine == run.Signal) equal++;
                }
            report["StoredRunSharesReproduced"] = equal.ToString(CultureInfo.InvariantCulture) + " of " + compared.ToString(CultureInfo.InvariantCulture) + " family-run signals equal";
        }
        else report["StoredRunSharesReproduced"] = "not stored";
        var grouping = FamilyReportThreshold.Build(sharesBefore, curation);
        Dictionary<int, string> labels = FamilyNaming.Names(targets);
        Dictionary<int, string> keys = new();
        try
        {
            var basis = FamilyQuant.Report.ReportCompositionBasis.Select(curation, manifest);
            foreach (var pair in basis.Labels) labels[pair.Key] = pair.Value;
            if (basis.Map != null) foreach (var pair in basis.Map.UserFamilies) if (pair.Value.PanelFamilyKey is string k) keys[pair.Key] = k;
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException) { report["ReportBasis"] = "unavailable: " + ex.Message; }
        var familyRows = new List<string> { "family_user_id,panel_key,name,listed,mean_share_before,mean_share_after,change_pp" };
        var ranked = new List<object>();
        foreach (int family in shareBefore.Keys.Union(shareAfter.Keys).OrderByDescending(f => shareBefore.GetValueOrDefault(f) ?? 0).ThenBy(f => f))
        {
            double? b = shareBefore.GetValueOrDefault(family), a = shareAfter.GetValueOrDefault(family);
            bool listed = grouping.ListedFamilies.Any(l => l.FamilyUserId == family);
            double change = (a ?? 0) - (b ?? 0);
            string name = ProteinNameFormatting.ForNewOutput(labels.GetValueOrDefault(family, ""));
            familyRows.Add(string.Join(",", family.ToString(CultureInfo.InvariantCulture), keys.GetValueOrDefault(family, ""),
                "\"" + name.Replace("\"", "\"\"") + "\"", listed ? "yes" : "no",
                b?.ToString("R", CultureInfo.InvariantCulture) ?? "", a?.ToString("R", CultureInfo.InvariantCulture) ?? "",
                (100 * change).ToString("R", CultureInfo.InvariantCulture)));
            if (listed) ranked.Add(new { Family = keys.GetValueOrDefault(family, name), ShareBefore = b, ShareAfter = a, ChangePp = 100 * change });
        }
        report["RankedFamilyShareChanges"] = ranked;
        report["FamiliesWithAnyShareChange"] = shareBefore.Keys.Union(shareAfter.Keys).Count(f => shareBefore.GetValueOrDefault(f) != shareAfter.GetValueOrDefault(f));
        report["LargestAbsoluteShareChangePp"] = shareBefore.Keys.Union(shareAfter.Keys)
            .Select(f => Math.Abs(100 * ((shareAfter.GetValueOrDefault(f) ?? 0) - (shareBefore.GetValueOrDefault(f) ?? 0)))).DefaultIfEmpty(0).Max();
        double measured = currentAssigned.Peptides.Sum(a => a.Peptide.EnvelopeSum);
        double Part(Func<FamilyAttributedPeptide, IReadOnlyList<int>> families, Func<int, bool> count) =>
            currentAssigned.Peptides.Where(a => count(families(a).Count)).Sum(a => a.Peptide.EnvelopeSum) / measured;
        report["MeasuredBasis"] = new
        {
            SharedShareBefore = Part(a => a.FamilyUserIds, n => n > 1), SharedShareAfter = Part(After, n => n > 1),
            UnattributedShareBefore = Part(a => a.FamilyUserIds, n => n == 0), UnattributedShareAfter = Part(After, n => n == 0),
        };

        // 5. Stored spectrum rows: de novo calls at a PSM's scan whose equivalence to the PSM flips. The reconciler
        // drops a de novo call equivalent to the PSM as redundant, so these change the quant rows at the next Compute.
        var spectrum = manifest.SpectrumComparisonRows ?? new List<SpectrumComparisonRow>();
        var markedRows = spectrum.Where(r => HasTerminalMarker(r.PatternLabSequence)).ToList();
        int Flips(Func<SpectrumComparisonRow, string> deNovo) => markedRows.Count(r => deNovo(r).Length > 0
            && !DeNovoReconciler.SequencesEquivalent(deNovo(r), r.PatternLabSequence) && DeNovoReconciler.SequencesEquivalent(deNovo(r), WithoutTerminalMarkers(r.PatternLabSequence)));
        var flipRows = markedRows.Where(r => new[] { r.PeaksDeNovoSequence ?? "", r.DeepNovoSequence ?? "" }.Any(s => s.Length > 0
            && !DeNovoReconciler.SequencesEquivalent(s, r.PatternLabSequence) && DeNovoReconciler.SequencesEquivalent(s, WithoutTerminalMarkers(r.PatternLabSequence)))).ToList();
        report["SpectrumRows"] = spectrum.Count;
        report["SpectrumRowsWithMarkedPsm"] = markedRows.Count;
        report["PeaksCallsBecomingEquivalent"] = Flips(r => r.PeaksDeNovoSequence ?? "");
        report["DeepNovoCallsBecomingEquivalent"] = Flips(r => r.DeepNovoSequence ?? "");
        report["FlipRowsCreditedDeNovo"] = flipRows.Count(r => r.QuantSide == dn && r.QuantCreditedInPrimaryTotals);
        report["FlipRowsCreditedDeNovoEnvelope"] = flipRows.Where(r => r.QuantSide == dn && r.QuantCreditedInPrimaryTotals).Sum(r => r.QuantEnvelopeObserved ?? 0);
        report["DistinctPtmCleanIdentifiedCurrent"] = rawIdentified.Select(s => DeNovoReconciler.NormalizeSequenceIgnoringPtm(s, false)).Where(s => s.Length > 0).Distinct(StringComparer.Ordinal).Count();
        report["DistinctPtmCleanIdentifiedCorrected"] = rawIdentified.Select(s => DeNovoReconciler.NormalizeSequenceIgnoringPtm(WithoutTerminalMarkers(s), false)).Where(s => s.Length > 0).Distinct(StringComparer.Ordinal).Count();

        if (TestFileHash.Upper(project) != original) throw new InvalidOperationException("The project changed during the measurement.");
        File.WriteAllText(Path.Combine(output, "nterm-measurement.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(output, "nterm-family-shares.csv"), string.Join("\r\n", familyRows) + "\r\n", new UTF8Encoding(false));
        foreach (var pair in report.Where(p => p.Key is not ("RankedFamilyShareChanges" or "MarkedRepresentativeTransitions")))
            Console.WriteLine(pair.Key + ": " + JsonSerializer.Serialize(pair.Value));
        Console.WriteLine("Transitions: " + JsonSerializer.Serialize(report["MarkedRepresentativeTransitions"]));
        Console.WriteLine("Ranked: " + JsonSerializer.Serialize(report["RankedFamilyShareChanges"]));
        Console.WriteLine("Output: " + output);
        return 0;
    }
}
