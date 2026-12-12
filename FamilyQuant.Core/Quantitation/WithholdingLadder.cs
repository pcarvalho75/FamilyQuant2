using FamilyQuant.DeNovo;
using FamilyQuant.Operations;
using System;
using System.Collections.Generic;
using System.Linq;

namespace FamilyQuant
{
    /// <summary>How a peptide representative reached its families at one ladder step.</summary>
    public enum WithholdingRoute
    {
        /// <summary>Identified, on the identified rule (a target it reached in the full database remains), and a remaining
        /// target the rule reaches contains it exactly (I/L folded).</summary>
        IdentifiedContained,
        /// <summary>Identified, on the identified rule (a target it reached in the full database remains), but no target
        /// the rule reaches at the step contains it: the best-score tie credits it through homologous windows, or it
        /// reaches no target.</summary>
        IdentifiedNotContained,
        /// <summary>Identified, every target it reached in the full database withheld: searched with the de novo
        /// homology options.</summary>
        IdentifiedHomology,
        /// <summary>A de novo peptide, re-mapped by homology against the remaining targets.</summary>
        DeNovo,
    }

    /// <summary>Where a full-database family-unique feature's signal went at a step.</summary>
    public static class WithholdingDestination
    {
        public const string Shared = "shared between families";
        public const string Unattributed = "not attributed to any family";
        public const string Contaminants = "contaminants";
        public static string Family(int id) => "family " + id.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>A family X of the leak matrix: a non-contaminant family credited family-unique signal in the full database.</summary>
    public sealed class WithholdingFamily
    {
        public int FamilyUserId { get; set; }
        public string Label { get; set; } = string.Empty;
        public double FullSignal { get; set; }
    }

    /// <summary>One cell of the leak matrix in one run: X's full-database family-unique signal that went to a destination.</summary>
    public sealed class WithholdingLeakCell
    {
        public int Step { get; set; }
        public string Run { get; set; } = string.Empty;
        public int FromFamily { get; set; }
        public string To { get; set; } = string.Empty;
        public int? ToFamily { get; set; }
        public double BaseSignal { get; set; }
        public double IdentifiedContained { get; set; }
        public double IdentifiedNotContained { get; set; }
        public double IdentifiedHomology { get; set; }
        public double DeNovo { get; set; }
        /// <summary>Identified parts, then de novo: the order the family table adds them in.</summary>
        public double Signal => IdentifiedContained + IdentifiedNotContained + IdentifiedHomology + DeNovo;
        public double Fraction => BaseSignal > 0 ? Signal / BaseSignal : double.NaN;
    }

    /// <summary>KO1-leak: one sequence behind a leak at a step, its representatives and the destination proteins that
    /// credit it (searched again with the options of the route that credited it).</summary>
    public sealed class WithholdingLeakPeptide
    {
        public int Step { get; set; }
        public int FromFamily { get; set; }
        public int ToFamily { get; set; }
        public string Sequence { get; set; } = string.Empty;
        public string Route { get; set; } = string.Empty;
        public int IdentifiedRepresentatives { get; set; }
        public int DeNovoRepresentatives { get; set; }
        /// <summary>Measured envelope summed over the runs.</summary>
        public double Signal { get; set; }
        /// <summary>Identical residues in the best destination window (I/L as the options fold them); null if none was found again.</summary>
        public int? Identities { get; set; }
        public IReadOnlyList<string> DestinationAccessions { get; set; } = Array.Empty<string>();
        public string DestinationWindow { get; set; } = string.Empty;
        /// <summary>Every homology window is the peptide's own length.</summary>
        public int WindowLength => Sequence.Length;
    }

    /// <summary>Mean and sample SD over the runs where the value is defined.</summary>
    public sealed class WithholdingStatistic
    {
        public double? Mean { get; set; }
        public double? StandardDeviation { get; set; }
        public int RunCount { get; set; }

        internal static WithholdingStatistic Of(IEnumerable<double> values)
        {
            int count = 0;
            double mean = 0, m2 = 0;
            foreach (double value in values)
            {
                count++;
                double delta = value - mean;
                mean += delta / count;
                m2 += delta * (value - mean);
            }
            return new WithholdingStatistic
            {
                RunCount = count,
                Mean = count > 0 ? mean : null,
                StandardDeviation = count > 1 ? Math.Sqrt(Math.Max(0, m2 / (count - 1))) : null,
            };
        }
    }

    /// <summary>A leak-matrix cell summarised over runs, as fractions of X's full-database signal.</summary>
    public sealed class WithholdingLeakSummary
    {
        public int Step { get; set; }
        public int FromFamily { get; set; }
        public string To { get; set; } = string.Empty;
        public int? ToFamily { get; set; }
        public WithholdingStatistic Fraction { get; set; } = new();
        public WithholdingStatistic IdentifiedContained { get; set; } = new();
        public WithholdingStatistic IdentifiedNotContained { get; set; } = new();
        public WithholdingStatistic IdentifiedHomology { get; set; } = new();
        public WithholdingStatistic DeNovo { get; set; } = new();
    }

    /// <summary>A family's or bucket's share of the run's measured signal, at the full database and at a step.</summary>
    public sealed class WithholdingCompositionCell
    {
        public int Step { get; set; }
        public string Run { get; set; } = string.Empty;
        public string Part { get; set; } = string.Empty;
        public int? FamilyUserId { get; set; }
        public double MeasuredSignal { get; set; }
        public double FullSignal { get; set; }
        public double StepSignal { get; set; }
        public double FullShare => MeasuredSignal > 0 ? FullSignal / MeasuredSignal : double.NaN;
        public double StepShare => MeasuredSignal > 0 ? StepSignal / MeasuredSignal : double.NaN;
        /// <summary>Centred log-ratio change of this family within the families with signal at both; NaN otherwise.</summary>
        public double CenteredLogRatioChange { get; set; } = double.NaN;
    }

    public sealed class WithholdingCompositionSummary
    {
        public int Step { get; set; }
        public string Part { get; set; } = string.Empty;
        public int? FamilyUserId { get; set; }
        public WithholdingStatistic FullShare { get; set; } = new();
        public WithholdingStatistic StepShare { get; set; } = new();
        public WithholdingStatistic CenteredLogRatioChange { get; set; } = new();
    }

    /// <summary>Subcompositional coherence in one run: the Aitchison distance between the full and the step
    /// subcompositions of the families with signal at both. Zero when the remaining families keep their ratios.</summary>
    public sealed class WithholdingCoherence
    {
        public int Step { get; set; }
        public string Run { get; set; } = string.Empty;
        public int FamiliesAtBoth { get; set; }
        public int FamiliesLost { get; set; }
        public double AitchisonDistance { get; set; } = double.NaN;
    }

    /// <summary>X's signal whose every full-database target was withheld, and the part credited back to X.</summary>
    public sealed class WithholdingRecall
    {
        public int Step { get; set; }
        public string Run { get; set; } = string.Empty;
        public int FamilyUserId { get; set; }
        public double BaseSignal { get; set; }
        public double WithheldIdentified { get; set; }
        public double WithheldDeNovo { get; set; }
        public double BroughtBackIdentified { get; set; }
        public double BroughtBackDeNovo { get; set; }
        public double Withheld => WithheldIdentified + WithheldDeNovo;
        public double BroughtBack => BroughtBackIdentified + BroughtBackDeNovo;
    }

    public sealed class WithholdingRecallSummary
    {
        public int Step { get; set; }
        public int FamilyUserId { get; set; }
        /// <summary>Withheld signal as a fraction of X's full-database signal.</summary>
        public WithholdingStatistic WithheldFraction { get; set; } = new();
        /// <summary>Part of the withheld signal credited back to X, over runs with withheld signal.</summary>
        public WithholdingStatistic BroughtBackFraction { get; set; } = new();
    }

    /// <summary>Peptide counts per step and route, for the summary.</summary>
    public sealed class WithholdingStepCounts
    {
        public int Step { get; set; }
        public int IdentifiedSequences { get; set; }
        /// <summary>Identified sequences a target contains exactly (I/L folded) in the full database: a diagnostic of
        /// how many reach their proteins by containment rather than by the best homolog.</summary>
        public int IdentifiedContainedInFullDatabase { get; set; }
        public int IdentifiedKeptSequences { get; set; }
        /// <summary>Kept identified sequences that reach a target at the step, none of which contains them exactly.</summary>
        public int IdentifiedKeptNotContainedSequences { get; set; }
        public int IdentifiedHomologySequences { get; set; }
        public int IdentifiedHomologyMapped { get; set; }
        public int DeNovoSequences { get; set; }
        public int DeNovoMapped { get; set; }
    }

    public sealed class WithholdingLadderResult
    {
        public WithholdingLadderPlan Plan { get; set; } = new();
        public string Method { get; set; } = WithholdingLadder.Method;
        public double IdentityThreshold { get; set; }
        public List<string> Runs { get; set; } = new();
        public List<WithholdingFamily> Families { get; set; } = new();
        public List<int> ContaminantFamilies { get; set; } = new();
        public Dictionary<int, string> Labels { get; set; } = new();
        public List<WithholdingStepCounts> Counts { get; set; } = new();
        public List<WithholdingLeakCell> Leak { get; set; } = new();
        public List<WithholdingLeakSummary> LeakSummary { get; set; } = new();
        public List<WithholdingCompositionCell> Composition { get; set; } = new();
        public List<WithholdingCompositionSummary> CompositionSummary { get; set; } = new();
        public List<WithholdingCoherence> Coherence { get; set; } = new();
        public List<WithholdingRecall> Recall { get; set; } = new();
        public List<WithholdingRecallSummary> RecallSummary { get; set; } = new();
        /// <summary>D150: the minimum length of a credit by homology this ladder applied, and where it was read from.</summary>
        public int? MinimumHomologyLength { get; set; }
        public string MinimumHomologyLengthSource { get; set; } = string.Empty;
        /// <summary>The same ladder without the minimum homology length (the rule before D150), for the rule
        /// sensitivity readout; null when the two rules are one.</summary>
        public WithholdingLadderResult? WithoutMinimumLength { get; set; }
        public string RuleKey { get; set; } = "";
        public Homology.HomologyOptions? AppliedOptions { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public IReadOnlyList<WithholdingLadderResult> RuleRuns { get; set; } = Array.Empty<WithholdingLadderResult>();
        public IReadOnlyList<WithholdingDomainCoverage> DomainCoverage { get; set; } = Array.Empty<WithholdingDomainCoverage>();
        /// <summary>KO1-leak: every sequence behind a leak of a family's full-database family-unique signal to one other family.</summary>
        public List<WithholdingLeakPeptide> LeakPeptides { get; set; } = new();
        /// <summary>Pfam accessions of the families the leak readouts involve, from stored evidence (union over target members).</summary>
        public Dictionary<int, string[]> FamilyPfam { get; set; } = new();

        /// <summary>L[X to X] at a step: X's recovery.</summary>
        public WithholdingLeakSummary? Recovery(int step, int family) =>
            LeakSummary.FirstOrDefault(s => s.Step == step && s.FromFamily == family && s.ToFamily == family);
    }

    /// <summary>
    /// The withholding ladder (in-place knockout). It keeps every quantified peptide representative of a computed
    /// project (same run, side, peptidoform, charge and measured envelope) and the families of the full curation,
    /// and withholds taxa from ATTRIBUTION only, step by step up the sample's lineage. Each feature is compared with
    /// itself, so ionization cancels. It is not a new database search: the spectra keep the identifications made
    /// against the full database.
    /// </summary>
    public static partial class WithholdingLadder
    {
        public const string Method =
            "Families frozen from the full curation (User IDs); withheld targets and their reversed decoys leave the " +
            "searched database. Identified peptides: the stored identified rule (target proteins tied at the best " +
            "homology score, i.e. the proteins containing them, I/L folded) while a target it reached in the full " +
            "database remains; when every such target is withheld, the stored de novo homology options instead. De novo peptides: the stored " +
            "de novo homology options against the remaining targets. Family-unique credit, measured isotope envelope, " +
            "per run; mean and sample SD (n-1) over runs where the base is positive. v1 2026-12-10";

        /// <summary>Runs the ladder over a stored project's quantitation and curation. Only reads its inputs.</summary>
        /// <param name="labels">Family display names by User ID (for example the report's), or null for the family names.</param>
        public static WithholdingLadderResult Run(IReadOnlyList<QuantRow> rows, QuantManifest manifest,
            FamilyClusterFile curation, WithholdingLadderPlan plan, OperationContext? operation = null,
            Action<string>? log = null, IReadOnlyDictionary<int, string>? labels = null,
            Homology.HomologyShortWindowEvidenceScope? shortWindowEvidenceScope = null,
            Homology.HomologyShortWindowEvidenceScope? sharedDomainAttributionScope = null,
            Homology.SharedDomainAttributionScope? sharedDomainAttributionSelection = null)
        {
            ArgumentNullException.ThrowIfNull(rows);
            ArgumentNullException.ThrowIfNull(manifest);
            ArgumentNullException.ThrowIfNull(curation);
            ArgumentNullException.ThrowIfNull(plan);
            if (plan.Steps.Count == 0 || plan.Steps[0].WithheldIdentifiers.Count != 0)
                throw new ArgumentException("A ladder starts with the full database.", nameof(plan));

            if (sharedDomainAttributionScope != null && sharedDomainAttributionSelection != null)
                throw new ArgumentException("Supply one shared-domain attribution selection.");
            return RunRuleSensitivity(rows, manifest, curation, plan, operation, log, labels, shortWindowEvidenceScope,
                sharedDomainAttributionSelection ?? (sharedDomainAttributionScope is { } scope
                    ? Homology.SharedDomainAttributionScopes.FromRuleScope(scope) : null));
        }

        /// <summary>The Pfam accessions of every family a leak readout names: the union of LO1's per-protein domain list
        /// (<see cref="Evidence.EvidenceDomains.Ordered"/>) over the family's target members' stored evidence.</summary>
        private static Dictionary<int, string[]> FamilyPfam(FamilyClusterFile curation, IEnumerable<WithholdingLadderResult> results)
        {
            var wanted = new HashSet<int>();
            foreach (WithholdingLadderResult r in results)
            {
                wanted.UnionWith(r.Families.Select(f => f.FamilyUserId));
                wanted.UnionWith(r.LeakSummary.Where(s => s.ToFamily != null).Select(s => s.ToFamily!.Value));
                wanted.UnionWith(r.LeakPeptides.Select(p => p.ToFamily));
            }
            return curation.MyExtendedFastaItems.Where(i => i != null && wanted.Contains(i.UserID) && !SequenceLabels.IsDecoy(i.SequenceIdentifier ?? string.Empty))
                .GroupBy(i => i.UserID).ToDictionary(g => g.Key, g => g.SelectMany(i => Evidence.EvidenceDomains.Ordered(i.Evidence))
                    .Distinct(StringComparer.Ordinal).OrderBy(d => d, StringComparer.Ordinal).ToArray());
        }

        private static WithholdingLadderResult RunWith(IReadOnlyList<QuantRow> rows, FamilyClusterFile curation, WithholdingLadderPlan plan,
            Homology.HomologyOptions options, OperationContext? operation, Action<string>? log, IReadOnlyDictionary<int, string>? labels,
            Action<CurationHomologyHits>? fullDatabase = null)
        {
            options = options.Clone();
            if (options.SharedDomainAttribution != null) options.SharedDomainContext = new SharedDomainAttributionContext(curation);
            List<QuantRow> rowList = rows.Where(r => r != null).ToList();
            List<NativePeptideQuant> peptides = FamilyEnvelopeQuant.PreparePeptides(rowList);
            List<FastaItemExtended> items = curation.MyExtendedFastaItems.Where(i => i != null).ToList();
            string decoyLabel = options.DecoyLabel ?? string.Empty;
            List<FastaItemExtended> targets = items.Where(i => decoyLabel.Length == 0
                || !(i.SequenceIdentifier ?? string.Empty).StartsWith(decoyLabel, StringComparison.Ordinal)).ToList();
            var contaminants = FamilyContaminants.OnlyIds(curation);
            var result = new WithholdingLadderResult
            {
                Plan = plan,
                ContaminantFamilies = contaminants.OrderBy(id => id).ToList(),
                Labels = DisplayLabels(labels?.ToDictionary(p => p.Key, p => p.Value) ?? FamilyNaming.Names(targets)),
            };

            log?.Invoke("Step 0, " + plan.Steps[0].Label + ": searching " + items.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " proteins");
            StepMapping full = MapStep(rowList, curation, items, options, null, plan.Steps[0].WithheldIdentifiers, operation, "ladder-0");
            result.IdentityThreshold = full.IdentityThreshold;
            FamilyPeptideAttribution fullAttribution = Attribute(peptides, full);
            if (fullDatabase != null) fullDatabase(full.Hits ?? throw new InvalidOperationException("No full-database search was retained."));
            full.Hits = null;
            full.Targets = null;
            var mappings = new List<(WithholdingStep Step, StepMapping Mapping, FamilyPeptideAttribution Attribution)>
            {
                (plan.Steps[0], full, fullAttribution),
            };
            foreach (WithholdingStep step in plan.Steps.Skip(1))
            {
                log?.Invoke("Step " + step.Index.ToString(System.Globalization.CultureInfo.InvariantCulture) + ", " + step.Label + " "
                    + step.TaxonName + ": withholding " + step.WithheldTargets.ToString(System.Globalization.CultureInfo.InvariantCulture) + " targets");
                List<FastaItemExtended> remaining = items.Where(i => !step.WithheldIdentifiers.Contains(i.SequenceIdentifier ?? string.Empty)).ToList();
                var reduced = new FamilyClusterFile { MyExtendedFastaItems = remaining };
                StepMapping mapping = MapStep(rowList, reduced, remaining, options, full, step.WithheldIdentifiers, operation,
                    "ladder-" + step.Index.ToString(System.Globalization.CultureInfo.InvariantCulture));
                FamilyPeptideAttribution attribution = Attribute(peptides, mapping);
                mappings.Add((step, mapping, attribution));
                // KO1-leak: the sequences behind each leak, while this step's database is still at hand; then let it go.
                result.LeakPeptides.AddRange(LeakPeptides(step.Index, fullAttribution, attribution, mapping, contaminants, operation));
                mapping.Hits = null;
                mapping.Targets = null;
            }

            // The same prepared peptides in the same order at every step: suppression does not depend on families.
            foreach (var (_, _, attribution) in mappings)
                if (attribution.Peptides.Count != fullAttribution.Peptides.Count
                    || attribution.Peptides.Where((p, i) => !ReferenceEquals(p.Peptide, fullAttribution.Peptides[i].Peptide)).Any())
                    throw new InvalidOperationException("A ladder step changed the peptide representatives.");

            result.DomainCoverage = mappings.Where(m => m.Mapping.SharedDomainAudit != null)
                .Select(m => new WithholdingDomainCoverage(m.Step.Index, m.Mapping.SharedDomainAudit!)).ToArray();
            Readouts(result, fullAttribution, full, mappings, contaminants);
            return result;
        }

        /// <summary>Family names without the header's organism tail; a name several families share carries the User ID.</summary>
        private static Dictionary<int, string> DisplayLabels(Dictionary<int, string> names)
        {
            var labels = names.ToDictionary(p => p.Key, p => ProteinNameFormatting.ForNewOutput(p.Value).Trim());
            var repeated = labels.Values.Where(v => v.Length > 0).GroupBy(v => v, StringComparer.Ordinal)
                .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
            foreach (int id in labels.Keys.ToList())
                if (labels[id].Length == 0 || repeated.Contains(labels[id]))
                    labels[id] = (labels[id].Length == 0 ? "Family" : labels[id]) + " (" + id.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";
            return labels;
        }

        /// <summary>The families every distinct sequence reaches at one step, and its route.</summary>
        private sealed class StepMapping
        {
            public SharedDomainRuleAudit? SharedDomainAudit { get; set; }
            public double IdentityThreshold { get; init; }
            public Dictionary<string, IReadOnlyList<int>> Identified { get; } = new(StringComparer.Ordinal);
            public Dictionary<string, IReadOnlyList<int>> DeNovo { get; } = new(StringComparer.Ordinal);
            public HashSet<string> Homology { get; } = new(StringComparer.Ordinal);
            /// <summary>Kept identified sequences that no target the identified rule reaches at this step contains.</summary>
            public HashSet<string> NotContained { get; } = new(StringComparer.Ordinal);
            /// <summary>Target proteins each sequence reached (full step only), to tell which signal a step withholds.</summary>
            public Dictionary<string, string[]> IdentifiedTargets { get; } = new(StringComparer.Ordinal);
            public Dictionary<string, string[]> DeNovoTargets { get; } = new(StringComparer.Ordinal);
            public WithholdingStepCounts Counts { get; } = new();
            /// <summary>The step's search (database and options) and its targets by identifier, kept only until the
            /// step's leak peptides are read.</summary>
            public CurationHomologyHits? Hits { get; set; }
            public Dictionary<string, FastaItemExtended>? Targets { get; set; }
        }

        private static string RouteName(WithholdingRoute route) => route switch
        {
            WithholdingRoute.IdentifiedContained or WithholdingRoute.IdentifiedNotContained => "identified, target kept",
            WithholdingRoute.IdentifiedHomology => "identified homology",
            _ => "de novo",
        };

        /// <summary>Every sequence whose full-database family-unique signal (one non-contaminant family X) goes to one
        /// other non-contaminant family Y at this step, with its representatives, and the proteins of Y that credit it,
        /// found again with the options of its route.</summary>
        private static List<WithholdingLeakPeptide> LeakPeptides(int step, FamilyPeptideAttribution full, FamilyPeptideAttribution at,
            StepMapping mapping, IReadOnlySet<int> contaminants, OperationContext? operation)
        {
            var groups = new Dictionary<(int From, int To, string Key, WithholdingRoute Route), WithholdingLeakPeptide>();
            for (int i = 0; i < full.Peptides.Count; i++)
            {
                IReadOnlyList<int> before = full.Peptides[i].FamilyUserIds, after = at.Peptides[i].FamilyUserIds;
                if (before.Count != 1 || after.Count != 1 || after[0] == before[0] || contaminants.Contains(before[0]) || contaminants.Contains(after[0])) continue;
                NativePeptideQuant peptide = full.Peptides[i].Peptide;
                WithholdingRoute route = Route(peptide, mapping);
                var key = (before[0], after[0], Key(peptide), route);
                if (!groups.TryGetValue(key, out WithholdingLeakPeptide? leak))
                    groups[key] = leak = new WithholdingLeakPeptide { Step = step, FromFamily = before[0], ToFamily = after[0], Sequence = Key(peptide), Route = RouteName(route) };
                if (Identified(peptide)) leak.IdentifiedRepresentatives++;
                else leak.DeNovoRepresentatives++;
                leak.Signal += peptide.EnvelopeSum;
            }
            if (groups.Count > 0 && mapping.Hits?.Database is Homology.HomologyDatabase database && mapping.Targets is { } targets)
                foreach (var byOptions in groups.GroupBy(g => (Kept: g.Key.Route is WithholdingRoute.IdentifiedContained or WithholdingRoute.IdentifiedNotContained,
                    Identified: g.Key.Route != WithholdingRoute.DeNovo)))
                {
                    Homology.HomologyOptions options = (byOptions.Key.Kept ? mapping.Hits.IdentifiedOptions : mapping.Hits.EffectiveOptions).Clone();
                    options.CreditRoute = byOptions.Key.Identified ? Homology.HomologyQueryRole.Identified : Homology.HomologyQueryRole.DeNovo;
                    List<string> keys = byOptions.Select(g => g.Key.Key).Distinct(StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal).ToList();
                    var found = new Dictionary<string, Homology.HomologyResult>(StringComparer.Ordinal);
                    foreach (Homology.HomologyResult r in Homology.HomologySearch.Search(keys, database, options, operation, progressStage: "ladder-leak"))
                        found[r.IsRejected ? r.Peptide : r.NormalizedPeptide] = r;
                    foreach (var g in byOptions)
                    {
                        if (!found.TryGetValue(g.Key.Key, out Homology.HomologyResult? r)) continue;
                        List<Homology.HomologyHit> hits = r.Hits.Where(h => targets.TryGetValue(h.ProteinId, out FastaItemExtended? item) && item.UserID == g.Key.To
                                && FamilyEnvelopeQuant.CreditsAtLength(r.NormalizedPeptide, h, options.MinimumHomologyLength))
                            .OrderByDescending(h => h.IdentityFraction).ThenByDescending(h => h.Score).ThenBy(h => h.ProteinId, StringComparer.Ordinal).ToList();
                        if (hits.Count == 0) continue;
                        g.Value.Identities = (int)Math.Round(hits[0].IdentityFraction * r.NormalizedPeptide.Length);
                        g.Value.DestinationWindow = hits[0].MatchedSubsequence;
                        g.Value.DestinationAccessions = hits.Select(h => FamilyNaming.Accession(h.ProteinId)).Distinct(StringComparer.Ordinal)
                            .OrderBy(a => a, StringComparer.Ordinal).ToArray();
                    }
                }
            return groups.Values.OrderBy(p => p.FromFamily).ThenBy(p => p.ToFamily).ThenBy(p => p.Sequence, StringComparer.Ordinal)
                .ThenBy(p => p.Route, StringComparer.Ordinal).ToList();
        }

        private static StepMapping MapStep(List<QuantRow> rows, FamilyClusterFile curation, List<FastaItemExtended> items,
            Homology.HomologyOptions options, StepMapping? full, IReadOnlySet<string> withheld, OperationContext? operation, string progress)
        {
            // The production search and family join (FamilyCurationAttribution): the identified side with the
            // best-score rule, the de novo side with every protein past the identity gate.
            CurationHomologyHits hits = FamilyEnvelopeQuant.SearchCuration(rows, curation, options,
                FamilyEnvelopeQuant.IdentifiedBestScoreOnlyDefault, operation, progress);
            PeptideFamilyAttribution joined = FamilyEnvelopeQuant.AttributeHits(hits, curation);
            var mapping = new StepMapping { IdentityThreshold = hits.IdentityThreshold, SharedDomainAudit = joined.SharedDomainAudit };
            var domainAudit = options.SharedDomainAttribution == null ? null
                : new SharedDomainAuditBuilder(options.SharedDomainContext?.ContextFingerprint ?? "");
            domainAudit?.Include(joined.SharedDomainAudit);
            foreach (var pair in joined.IdentifiedBySequence) mapping.Identified[pair.Key] = pair.Value;
            foreach (var pair in joined.DeNovoBySequence) mapping.DeNovo[pair.Key] = pair.Value;
            // An identified peptide every target of whose full-database identified rule is withheld (for a peptide in
            // the database: every target containing it) is searched as an unsequenced species' peptide would be found,
            // with the de novo homology options. The rule's targets are the full step's, so a peptide the database
            // never contained exactly (its best homologs carried it) is treated the same way.
            List<string> lost = full == null ? new List<string>()
                : hits.Identified.Select(h => h.Key).Where(k => full.IdentifiedTargets.TryGetValue(k, out string[]? reached)
                        && reached.Length > 0 && reached.All(withheld.Contains))
                    .Distinct(StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal).ToList();
            if (full != null) mapping.Counts.IdentifiedContainedInFullDatabase = full.Counts.IdentifiedContainedInFullDatabase;
            if (hits.Database == null)
            {
                // Nothing left to search: every such peptide is unattributed.
                foreach (string key in lost)
                {
                    mapping.Identified[key] = Array.Empty<int>();
                    mapping.Homology.Add(key);
                }
                mapping.Counts.IdentifiedHomologySequences = lost.Count;
                return mapping;
            }

            string decoyLabel = hits.EffectiveOptions.DecoyLabel ?? string.Empty;
            var targets = new Dictionary<string, FastaItemExtended>(StringComparer.Ordinal);
            foreach (FastaItemExtended item in items)
                if (!string.IsNullOrEmpty(item.SequenceIdentifier)
                    && !(decoyLabel.Length > 0 && item.SequenceIdentifier.StartsWith(decoyLabel, StringComparison.Ordinal)))
                    targets.TryAdd(item.SequenceIdentifier, item);
            mapping.Hits = hits;
            mapping.Targets = targets;
            string[] Targets(int[] proteins) => proteins.Select(p => hits.ProteinIds[p]).Where(targets.ContainsKey)
                .Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal).ToArray();

            // Whether the identified rule reaches a kept peptide by exact containment (I/L folded) or only through the
            // best-scoring homologous windows of proteins that do not contain it.
            var lostKeys = lost.ToHashSet(StringComparer.Ordinal);
            foreach ((string key, int[] proteins) in hits.Identified)
            {
                if (lostKeys.Contains(key)) continue;
                string[] reached = Targets(proteins);
                bool contained = reached.Any(id => (targets[id].Sequence ?? string.Empty).ToUpperInvariant().Replace('I', 'L').Contains(key, StringComparison.Ordinal));
                if (!contained) mapping.NotContained.Add(key);
                if (!contained && reached.Length > 0) mapping.Counts.IdentifiedKeptNotContainedSequences++;
                if (full != null) continue;
                mapping.IdentifiedTargets[key] = reached;
                if (contained) mapping.Counts.IdentifiedContainedInFullDatabase++;
            }
            if (full == null)
                foreach ((string key, int[] proteins) in hits.DeNovo) mapping.DeNovoTargets[key] = Targets(proteins);

            if (lost.Count > 0)
            {
                var rescueOptions = hits.EffectiveOptions.Clone();
                rescueOptions.CreditRoute = Homology.HomologyQueryRole.Identified;
                foreach (Homology.HomologyResult r in Homology.HomologySearch.Search(lost, hits.Database, rescueOptions, operation,
                    progressStage: progress + "-homology", progressLabel: "Identified peptides searched by homology", progressBatchSize: 128))
                {
                    string key = r.IsRejected ? r.Peptide : r.NormalizedPeptide;
                    mapping.Identified[key] = FamilyEnvelopeQuant.FamiliesForRescue(r, targets, rescueOptions, domainAudit);
                    mapping.Homology.Add(key);
                }
            }

            if (domainAudit != null) mapping.SharedDomainAudit = domainAudit.Build();
            mapping.Counts.IdentifiedSequences = hits.Identified.Count;
            mapping.Counts.IdentifiedKeptSequences = hits.Identified.Count - mapping.Homology.Count;
            mapping.Counts.IdentifiedHomologySequences = mapping.Homology.Count;
            mapping.Counts.IdentifiedHomologyMapped = mapping.Homology.Count(k => mapping.Identified[k].Count > 0);
            mapping.Counts.DeNovoSequences = hits.DeNovo.Count;
            mapping.Counts.DeNovoMapped = mapping.DeNovo.Count(p => p.Value.Count > 0);
            return mapping;
        }

        private static FamilyPeptideAttribution Attribute(List<NativePeptideQuant> peptides, StepMapping mapping) =>
            FamilyEnvelopeQuant.AttributePeptides(peptides,
                s => mapping.Identified.TryGetValue(s, out IReadOnlyList<int>? f) ? f : Array.Empty<int>(),
                s => mapping.DeNovo.TryGetValue(s, out IReadOnlyList<int>? f) ? f : Array.Empty<int>());

        private static bool Identified(NativePeptideQuant p) => string.Equals(p.Side, NativeQuantFractions.SideIdentified, StringComparison.Ordinal);

        private static string Key(NativePeptideQuant p) => DeNovoReconciler.NormalizeSequence(p.Sequence ?? string.Empty);

        private static WithholdingRoute Route(NativePeptideQuant p, StepMapping mapping) =>
            !Identified(p) ? WithholdingRoute.DeNovo
                : mapping.Homology.Contains(Key(p)) ? WithholdingRoute.IdentifiedHomology
                : mapping.NotContained.Contains(Key(p)) ? WithholdingRoute.IdentifiedNotContained : WithholdingRoute.IdentifiedContained;

        private static string Destination(IReadOnlyList<int> families, IReadOnlySet<int> contaminants) =>
            families.Count == 0 ? WithholdingDestination.Unattributed
                : families.Count > 1 ? WithholdingDestination.Shared
                : contaminants.Contains(families[0]) ? WithholdingDestination.Contaminants
                : WithholdingDestination.Family(families[0]);

        private static void Readouts(WithholdingLadderResult result, FamilyPeptideAttribution fullAttribution, StepMapping full,
            List<(WithholdingStep Step, StepMapping Mapping, FamilyPeptideAttribution Attribution)> mappings, IReadOnlySet<int> contaminants)
        {
            // Runs by normalized file name, as the per-run family shares group them.
            List<IGrouping<string, int>> runs = Enumerable.Range(0, fullAttribution.Peptides.Count)
                .GroupBy(i => DeNovoReconciler.NormalizeRunName(fullAttribution.Peptides[i].Peptide.Run ?? string.Empty), StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.Key, StringComparer.Ordinal).ToList();
            result.Runs = runs.Select(g => g.Key).ToList();

            // X: non-contaminant families credited family-unique signal in the full database.
            var fullUnique = new Dictionary<int, double>();
            foreach (FamilyAttributedPeptide p in fullAttribution.Peptides)
                if (p.FamilyUserIds.Count == 1 && !contaminants.Contains(p.FamilyUserIds[0]))
                    fullUnique[p.FamilyUserIds[0]] = fullUnique.GetValueOrDefault(p.FamilyUserIds[0]) + p.Peptide.EnvelopeSum;
            result.Families = fullUnique.Where(f => f.Value > 0).OrderByDescending(f => f.Value).ThenBy(f => f.Key)
                .Select(f => new WithholdingFamily { FamilyUserId = f.Key, Label = result.Labels.GetValueOrDefault(f.Key, string.Empty), FullSignal = f.Value })
                .ToList();
            var families = result.Families.Select(f => f.FamilyUserId).ToHashSet();

            foreach (var (step, mapping, attribution) in mappings)
            {
                mapping.Counts.Step = step.Index;
                result.Counts.Add(mapping.Counts);
                foreach (IGrouping<string, int> run in runs)
                {
                    var cells = new Dictionary<(int From, string To), WithholdingLeakCell>();
                    // Identified and de novo sums are kept apart and added at the end, as the family table adds them,
                    // so the full-database step reproduces its numbers to the last digit.
                    var bases = new Dictionary<int, (double Identified, double DeNovo)>();
                    var recall = new Dictionary<int, WithholdingRecall>();
                    var fullParts = new Dictionary<string, (double Identified, double DeNovo)>(StringComparer.Ordinal);
                    var stepParts = new Dictionary<string, (double Identified, double DeNovo)>(StringComparer.Ordinal);
                    (double Identified, double DeNovo) measured = (0, 0);
                    static (double Identified, double DeNovo) Add((double Identified, double DeNovo) sum, bool identified, double value) =>
                        identified ? (sum.Identified + value, sum.DeNovo) : (sum.Identified, sum.DeNovo + value);
                    foreach (int i in run)
                    {
                        NativePeptideQuant peptide = fullAttribution.Peptides[i].Peptide;
                        double signal = peptide.EnvelopeSum;
                        IReadOnlyList<int> before = fullAttribution.Peptides[i].FamilyUserIds;
                        IReadOnlyList<int> after = attribution.Peptides[i].FamilyUserIds;
                        string to = Destination(after, contaminants);
                        bool side = Identified(peptide);
                        measured = Add(measured, side, signal);
                        string from = Destination(before, contaminants);
                        fullParts[from] = Add(fullParts.GetValueOrDefault(from), side, signal);
                        stepParts[to] = Add(stepParts.GetValueOrDefault(to), side, signal);
                        if (before.Count != 1 || !families.Contains(before[0])) continue;

                        int x = before[0];
                        bases[x] = Add(bases.GetValueOrDefault(x), side, signal);
                        if (!cells.TryGetValue((x, to), out WithholdingLeakCell? cell))
                            cells[(x, to)] = cell = new WithholdingLeakCell
                            {
                                Step = step.Index, Run = run.Key, FromFamily = x, To = to,
                                ToFamily = after.Count == 1 && !contaminants.Contains(after[0]) ? after[0] : null,
                            };
                        switch (Route(peptide, mapping))
                        {
                            case WithholdingRoute.IdentifiedContained: cell.IdentifiedContained += signal; break;
                            case WithholdingRoute.IdentifiedNotContained: cell.IdentifiedNotContained += signal; break;
                            case WithholdingRoute.IdentifiedHomology: cell.IdentifiedHomology += signal; break;
                            default: cell.DeNovo += signal; break;
                        }

                        // Signal whose every full-database target this step withholds, and the part credited back to X.
                        string[] reached = Identified(peptide)
                            ? full.IdentifiedTargets.GetValueOrDefault(Key(peptide)) ?? Array.Empty<string>()
                            : full.DeNovoTargets.GetValueOrDefault(Key(peptide)) ?? Array.Empty<string>();
                        if (!recall.TryGetValue(x, out WithholdingRecall? r))
                            recall[x] = r = new WithholdingRecall { Step = step.Index, Run = run.Key, FamilyUserId = x };
                        if (reached.Length == 0 || !reached.All(step.WithheldIdentifiers.Contains)) continue;
                        bool back = after.Count == 1 && after[0] == x;
                        if (Identified(peptide)) { r.WithheldIdentified += signal; if (back) r.BroughtBackIdentified += signal; }
                        else { r.WithheldDeNovo += signal; if (back) r.BroughtBackDeNovo += signal; }
                    }

                    foreach (WithholdingFamily family in result.Families)
                    {
                        int x = family.FamilyUserId;
                        var part = bases.GetValueOrDefault(x);
                        double b = part.Identified + part.DeNovo;
                        // X to X is always written, so a family that lost everything shows 0 rather than no row.
                        if (b > 0 && !cells.ContainsKey((x, WithholdingDestination.Family(x))))
                            cells[(x, WithholdingDestination.Family(x))] = new WithholdingLeakCell
                            { Step = step.Index, Run = run.Key, FromFamily = x, To = WithholdingDestination.Family(x), ToFamily = x };
                        if (recall.TryGetValue(x, out WithholdingRecall? r)) { r.BaseSignal = b; result.Recall.Add(r); }
                    }
                    foreach (WithholdingLeakCell cell in cells.Values.OrderBy(c => result.Families.FindIndex(f => f.FamilyUserId == c.FromFamily))
                        .ThenBy(c => DestinationOrder(c, c.FromFamily)).ThenBy(c => c.ToFamily ?? 0))
                    {
                        var part = bases.GetValueOrDefault(cell.FromFamily);
                        cell.BaseSignal = part.Identified + part.DeNovo;
                        result.Leak.Add(cell);
                    }

                    static Dictionary<string, double> Totals(Dictionary<string, (double Identified, double DeNovo)> parts) =>
                        parts.ToDictionary(p => p.Key, p => p.Value.Identified + p.Value.DeNovo, StringComparer.Ordinal);
                    AddComposition(result, step.Index, run.Key, measured.Identified + measured.DeNovo, Totals(fullParts), Totals(stepParts), contaminants);
                }
            }
            Summarise(result);
        }

        private static int DestinationOrder(WithholdingLeakCell cell, int from) =>
            cell.ToFamily == from ? 0 : cell.ToFamily != null ? 1
                : cell.To == WithholdingDestination.Shared ? 2 : cell.To == WithholdingDestination.Unattributed ? 3 : 4;

        private static void AddComposition(WithholdingLadderResult result, int step, string run, double measured,
            Dictionary<string, double> fullParts, Dictionary<string, double> stepParts, IReadOnlySet<int> contaminants)
        {
            // Families with signal at either, in full-database order, then the three buckets.
            var order = result.Families.Select(f => WithholdingDestination.Family(f.FamilyUserId)).ToList();
            order.AddRange(stepParts.Keys.Concat(fullParts.Keys).Where(k => k.StartsWith("family ", StringComparison.Ordinal))
                .Distinct(StringComparer.Ordinal).Except(order, StringComparer.Ordinal)
                .OrderBy(k => int.Parse(k.Substring(7), System.Globalization.CultureInfo.InvariantCulture)));
            order.AddRange(new[] { WithholdingDestination.Shared, WithholdingDestination.Unattributed, WithholdingDestination.Contaminants });
            var cells = new List<WithholdingCompositionCell>();
            foreach (string part in order)
            {
                double before = fullParts.GetValueOrDefault(part), after = stepParts.GetValueOrDefault(part);
                bool family = part.StartsWith("family ", StringComparison.Ordinal);
                if (family && before == 0 && after == 0) continue;
                cells.Add(new WithholdingCompositionCell
                {
                    Step = step, Run = run, Part = part, MeasuredSignal = measured, FullSignal = before, StepSignal = after,
                    FamilyUserId = family ? int.Parse(part.Substring(7), System.Globalization.CultureInfo.InvariantCulture) : null,
                });
            }

            // Centred log-ratio change over the families with signal at both; the base cancels in every ratio.
            List<WithholdingCompositionCell> both = cells.Where(c => c.FamilyUserId != null && c.FullSignal > 0 && c.StepSignal > 0).ToList();
            var coherence = new WithholdingCoherence
            {
                Step = step, Run = run, FamiliesAtBoth = both.Count,
                FamiliesLost = cells.Count(c => c.FamilyUserId != null && c.FullSignal > 0 && c.StepSignal == 0),
            };
            if (both.Count >= 2)
            {
                double[] change = both.Select(c => Math.Log(c.StepSignal) - Math.Log(c.FullSignal)).ToArray();
                double centre = change.Average();
                double sum = 0;
                for (int i = 0; i < both.Count; i++)
                {
                    both[i].CenteredLogRatioChange = change[i] - centre;
                    sum += both[i].CenteredLogRatioChange * both[i].CenteredLogRatioChange;
                }
                coherence.AitchisonDistance = Math.Sqrt(sum);
            }
            result.Composition.AddRange(cells);
            result.Coherence.Add(coherence);
        }

        private static void Summarise(WithholdingLadderResult result)
        {
            foreach (var group in result.Leak.GroupBy(c => (c.Step, c.FromFamily, c.To)).OrderBy(g => g.Key.Step)
                .ThenBy(g => result.Families.FindIndex(f => f.FamilyUserId == g.Key.FromFamily))
                .ThenBy(g => DestinationOrder(g.First(), g.Key.FromFamily)).ThenBy(g => g.First().ToFamily ?? 0))
            {
                // Over every run where X has signal; a run where X has signal but none went to this destination is 0.
                List<WithholdingLeakCell> withBase = result.Leak.Where(c => c.Step == group.Key.Step && c.FromFamily == group.Key.FromFamily && c.BaseSignal > 0)
                    .GroupBy(c => c.Run, StringComparer.Ordinal).Select(g => g.First()).ToList();
                var byRun = group.ToDictionary(c => c.Run, StringComparer.Ordinal);
                double Part(string run, Func<WithholdingLeakCell, double> value) =>
                    byRun.TryGetValue(run, out WithholdingLeakCell? c) ? value(c) / c.BaseSignal : 0;
                result.LeakSummary.Add(new WithholdingLeakSummary
                {
                    Step = group.Key.Step, FromFamily = group.Key.FromFamily, To = group.Key.To, ToFamily = group.First().ToFamily,
                    Fraction = WithholdingStatistic.Of(withBase.Select(c => Part(c.Run, x => x.Signal))),
                    IdentifiedContained = WithholdingStatistic.Of(withBase.Select(c => Part(c.Run, x => x.IdentifiedContained))),
                    IdentifiedNotContained = WithholdingStatistic.Of(withBase.Select(c => Part(c.Run, x => x.IdentifiedNotContained))),
                    IdentifiedHomology = WithholdingStatistic.Of(withBase.Select(c => Part(c.Run, x => x.IdentifiedHomology))),
                    DeNovo = WithholdingStatistic.Of(withBase.Select(c => Part(c.Run, x => x.DeNovo))),
                });
            }

            foreach (var group in result.Composition.GroupBy(c => (c.Step, c.Part)))
            {
                List<WithholdingCompositionCell> measured = group.Where(c => c.MeasuredSignal > 0).ToList();
                result.CompositionSummary.Add(new WithholdingCompositionSummary
                {
                    Step = group.Key.Step, Part = group.Key.Part, FamilyUserId = group.First().FamilyUserId,
                    FullShare = WithholdingStatistic.Of(measured.Select(c => c.FullShare)),
                    StepShare = WithholdingStatistic.Of(measured.Select(c => c.StepShare)),
                    CenteredLogRatioChange = WithholdingStatistic.Of(group.Select(c => c.CenteredLogRatioChange).Where(double.IsFinite)),
                });
            }

            foreach (var group in result.Recall.GroupBy(r => (r.Step, r.FamilyUserId)))
                result.RecallSummary.Add(new WithholdingRecallSummary
                {
                    Step = group.Key.Step, FamilyUserId = group.Key.FamilyUserId,
                    WithheldFraction = WithholdingStatistic.Of(group.Where(r => r.BaseSignal > 0).Select(r => r.Withheld / r.BaseSignal)),
                    BroughtBackFraction = WithholdingStatistic.Of(group.Where(r => r.Withheld > 0).Select(r => r.BroughtBack / r.Withheld)),
                });
        }
    }
}
