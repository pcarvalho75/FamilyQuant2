using FamilyQuant.Operations;
using System.Threading;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace FamilyQuant.Homology
{
    /// <summary>Deterministic gapless homology search with a lossless positional q3 filter,
    /// mismatch-budget identity scan and matrix-proven BestScoreOnly containment shortcut.
    /// The frozen HomologyMapper remains the equivalence reference.</summary>
    public static partial class HomologySearch
    {
        /// <summary>
        /// Searches every distinct query against the database.
        ///
        /// Queries are deduplicated by their normalised sequence, as ProgramEngine.cs:201-203 groups
        /// its registries by CleanSequence: the same tag sequenced in fifty spectra is one alignment,
        /// not fifty. The returned list carries one result per distinct query, in the order each was
        /// first seen.
        /// </summary>
        public static List<HomologyResult> Search(IEnumerable<string> peptides, HomologyDatabase database,
            HomologyOptions? options = null, OperationContext? operation = null,
            string progressStage = "homology", string? progressLabel = null, int progressBatchSize = 1)
        {
            operation?.ThrowIfCancellationRequested();
            if (peptides == null)
            {
                throw new ArgumentNullException(nameof(peptides));
            }

            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            HomologyOptions opts = (options ?? new HomologyOptions()).Clone();
            opts.Validate();
            bool calibrate = opts.Science?.QueryRole == HomologyQueryRole.DeNovo && opts.Science.DecoyGate?.Enabled == true;
            bool tagErrors = opts.Science?.QueryRole == HomologyQueryRole.DeNovo && opts.Science.TagErrors?.Enabled == true;
            double nominalIdentity = opts.MinIdentity;
            if (calibrate)
            {
                if (!double.IsFinite(nominalIdentity)) throw new ArgumentOutOfRangeException(nameof(opts.MinIdentity));
                opts.MinIdentity = Math.Max(nominalIdentity, opts.Science!.DecoyGate!.MinimumSearchIdentity);
            }
            if (tagErrors && !double.IsFinite(opts.MinIdentity)) throw new ArgumentOutOfRangeException(nameof(opts.MinIdentity));

            if (opts.Strategy == HomologySearchStrategy.SeedIndex && !database.HasSeedIndex)
            {
                throw new InvalidOperationException(
                    "The seed index was forced, but this database was built without one.");
            }

            if (database.HasSeedIndex && opts.SeedLength != database.SeedLength && opts.Strategy != HomologySearchStrategy.BruteForce)
            {
                throw new InvalidOperationException(
                    "The database was indexed with seeds of length " +
                    database.SeedLength.ToString(CultureInfo.InvariantCulture) +
                    " but the search asks for " + opts.SeedLength.ToString(CultureInfo.InvariantCulture) + ".");
            }

            List<(string Raw, string Normalized, string? Rejection)> queries =
                new List<(string, string, string?)>();
            HashSet<string> seenAccepted = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> seenRejected = new HashSet<string>(StringComparer.Ordinal);

            foreach (string peptide in peptides)
            {
                operation?.ThrowIfCancellationRequested();
                if (HomologyScorer.TryNormalizeQuery(peptide, out string normalized, out string rejection))
                {
                    if (seenAccepted.Add(normalized))
                    {
                        queries.Add((peptide, normalized, null));
                    }
                }
                else if (seenRejected.Add(peptide ?? string.Empty))
                {
                    queries.Add((peptide ?? string.Empty, string.Empty, rejection));
                }
            }

            PositionalIndex? positionalIndex = opts.Strategy != HomologySearchStrategy.SeedIndex
                && (queries.Any(q => q.Rejection == null && ShouldUseSeedIndex(q.Normalized, database, opts))
                    || tagErrors && opts.Strategy == HomologySearchStrategy.Auto && database.HasSeedIndex
                        && database.Proteins.Count >= opts.BruteForceProteinLimit && !opts.KQEquivalent)
                ? GetIndex(database, operation) : null;
            if (tagErrors) positionalIndex?.PrepareWeightedSeeds(database, operation);
            HomologyResult[] results = new HomologyResult[queries.Count];

            // Parallel over QUERIES, never inside one: each slot is written by exactly one task, so
            // the output order is the input order whatever the scheduler does. Scoring one peptide in
            // parallel would also have to merge partial argmaxes, and the merge is where a tie-break
            // silently becomes non-deterministic.
            int completed = 0;
            if (progressBatchSize < 1) throw new ArgumentOutOfRangeException(nameof(progressBatchSize));
            if (progressLabel != null) operation?.Report(progressStage, progressLabel, 0, queries.Count);
            object progressGate = new object();
            var parallelOptions = new ParallelOptions { CancellationToken = operation?.CancellationToken ?? CancellationToken.None };
            try
            {
                Parallel.For(0, queries.Count, parallelOptions, i =>
                {
                    (string Raw, string Normalized, string? Rejection) query = queries[i];

                    results[i] = query.Rejection != null
                        ? new HomologyResult(query.Raw, string.Empty, query.Rejection,
                            Array.Empty<HomologyHit>(), false, false, 0, false)
                        : SearchNormalized(query.Raw, query.Normalized, database, opts, operation, positionalIndex);
                    if (operation != null)
                        lock (progressGate)
                        {
                            if (++completed % progressBatchSize == 0 || completed == queries.Count)
                                operation.Report(progressStage, progressLabel == null ? "Searched peptide queries" : progressLabel + " "
                                    + completed.ToString(CultureInfo.InvariantCulture) + " of " + queries.Count.ToString(CultureInfo.InvariantCulture), completed, queries.Count);
                        }
                });
                if (calibrate)
                    ApplyLengthCalibration(queries, results, database, opts, nominalIdentity, operation, positionalIndex, parallelOptions);
            }
            finally
            {
                // Parallel.For has joined every worker; no returned result refers to postings.
                positionalIndex?.Release();
            }

            return new List<HomologyResult>(results);
        }

        /// <summary>Searches a single query. Convenience for callers with one sequence in hand; the
        /// normalisation and the rejection path are identical to <see cref="Search"/>.</summary>
        public static HomologyResult SearchOne(string peptide, HomologyDatabase database,
            HomologyOptions? options = null, OperationContext? operation = null)
        {
            List<HomologyResult> results = Search(new[] { peptide }, database, options, operation);
            return results[0];
        }

        private static HomologyResult SearchNormalized(string raw, string peptide, HomologyDatabase database,
            HomologyOptions options, OperationContext? operation, PositionalIndex? positionalIndex)
        {
            operation?.ThrowIfCancellationRequested();
            int required = RequiredIdentities(peptide.Length, options.MinIdentity);
            int budget = peptide.Length - required;
            char[] foldMap = HomologyScorer.BuildFoldMap(options);
            char[] foldedQuery = peptide.Select(c => Fold(foldMap, c)).ToArray();
            bool useIndex = ShouldUseSeedIndex(peptide, database, options);
            var passed = new List<GateHit>();
            int candidatesExamined;
            bool tagErrors = options.Science?.QueryRole == HomologyQueryRole.DeNovo && options.Science.TagErrors?.Enabled == true;
            bool usedConfidence = false;

            if (tagErrors)
            {
                passed = TagGateProteins(peptide, database, options, operation, positionalIndex,
                    out candidatesExamined, out useIndex, out usedConfidence);
            }
            else if (useIndex && options.Strategy != HomologySearchStrategy.SeedIndex)
            {
                // A passing window has at most e mismatches. Each mismatch spoils at most
                // three q-grams on its own diagonal. Exact gate checks follow this lossless filter.
                int threshold = (int)((long)peptide.Length - 2 - 3L * budget);
                passed = positionalIndex!.PassingProteins(peptide, foldedQuery, foldMap, database,
                    threshold, required, budget, operation, out candidatesExamined);
            }
            else
            {
                // A deliberately forced legacy seed strategy keeps its original candidate set,
                // including its documented lossy behavior. Auto uses the q3 proof or brute force.
                IReadOnlyList<int> candidates = useIndex
                    ? database.CandidatesFor(peptide) : new RangeList(database.Proteins.Count);
                candidatesExamined = candidates.Count;
                foreach (int proteinIndex in candidates)
                {
                    operation?.ThrowIfCancellationRequested();
                    string sequence = database.Proteins[proteinIndex].Sequence;
                    int best = -1, exactOffset = -1;
                    for (int offset = 0, last = sequence.Length - peptide.Length; offset <= last; offset++)
                    {
                        if ((offset & 4095) == 0) operation?.ThrowIfCancellationRequested();
                        int identity = IdentityWithinBudget(foldedQuery, sequence, offset, foldMap, budget);
                        if (identity > best) best = identity;
                        if (identity == peptide.Length)
                        {
                            exactOffset = offset;
                            break; // The maximum and its earliest exact offset are now known.
                        }
                    }
                    if (best >= required) passed.Add(new GateHit(proteinIndex, best, exactOffset));
                }
            }

            bool hasTargets = passed.Any(g => !IsDecoy(g.ProteinIndex));
            bool hasDecoys = passed.Any(g => IsDecoy(g.ProteinIndex));
            bool decoysSuppressed = false, targetsSuppressed = false;
            var hits = new List<HomologyHit>();
            bool containment = !tagErrors && options.BestScoreOnly && passed.Any(g => g.ExactOffset >= 0)
                // K/Q-equivalent gate identities are not literal I/L containment. With Rule B,
                // score/filter those candidates before competition instead of using the shortcut.
                && (options.ShortWindowEvidence == null || !options.KQEquivalent)
                && TryContainmentScore(peptide, foldMap, out _)
                // List.Sort is not stable for duplicate identifiers with equal score/offset.
                // Keep the original complete hit list in that case, including its tie behavior.
                && passed.Select(g => database.Proteins[g.ProteinIndex].Id).Distinct(StringComparer.Ordinal).Count() == passed.Count;
            if (containment)
            {
                TryContainmentScore(peptide, foldMap, out int maximumScore);
                bool decoyWins = passed.Any(g => g.ExactOffset >= 0 && IsDecoy(g.ProteinIndex));
                // Lower-scoring opposing hits still determine the original suppression flags.
                // Gate every candidate first; skipping that work would silently change these fields.
                targetsSuppressed = hasTargets && hasDecoys && decoyWins;
                decoysSuppressed = hasTargets && hasDecoys && !decoyWins;
                foreach (GateHit gate in passed)
                    if (gate.ExactOffset >= 0 && IsDecoy(gate.ProteinIndex) == decoyWins)
                        AddHit(gate, gate.ExactOffset, maximumScore);
                if (options.ShortWindowEvidence is { } exactRule && exactRule.AppliesTo(options.CreditRoute)) hits.RemoveAll(h => !exactRule.Accepts(peptide, h));
            }
            else
            {
                foreach (GateHit gate in passed)
                {
                    operation?.ThrowIfCancellationRequested();
                    int offset = HomologyScorer.BestWindow(peptide, database.Proteins[gate.ProteinIndex].Sequence, out int score);
                    AddHit(gate, offset, score);
                }
                hits = AcceptAndCompete(peptide, hits, options, out decoysSuppressed, out targetsSuppressed);
            }
            hits.Sort(CompareHits);
            if (options.BestScoreOnly && hits.Count > 0)
            {
                int best = hits[0].Score;
                hits.RemoveAll(h => h.Score != best);
            }
            bool science = options.Science?.AnyEnabled == true && options.Science.QueryRole == HomologyQueryRole.DeNovo;
            int beforeTier = hits.Count;
            HomologyScoreTierOptions? tier = science && options.Science!.ScoreTier?.Enabled == true ? options.Science.ScoreTier : null;
            if (tier != null && hits.Count > 0)
            {
                long minimum = (long)hits[0].Score - tier.MaximumPamScoreDrop;
                hits.RemoveAll(h => h.Score < minimum);
            }
            int afterTier = hits.Count;
            if (hits.Count > options.TopHitsPerPeptide)
                hits.RemoveRange(options.TopHitsPerPeptide, hits.Count - options.TopHitsPerPeptide);
            HomologyScienceAudit? audit = science ? new()
            {
                Method = tagErrors ? "De novo zero/one-rewrite confidence-weighted identity gate; original-tag full-window PAM30MS"
                    + (tier == null ? "" : "; integer PAM score tier after target-decoy competition")
                    : tier == null ? "Experimental gate audit" : "De novo integer PAM30MS tier after conservative target-decoy competition",
                QueryRole = HomologyQueryRole.DeNovo, NominalIdentityGate = options.MinIdentity, AppliedIdentityGate = options.MinIdentity,
                GateTargetProteins = passed.Count(g => !IsDecoy(g.ProteinIndex)), GateDecoyProteins = passed.Count(g => IsDecoy(g.ProteinIndex)),
                BestTargetGateIdentity = passed.Where(g => !IsDecoy(g.ProteinIndex)).Select(g => (double?)GateFraction(g)).Max(),
                BestDecoyGateIdentity = passed.Where(g => IsDecoy(g.ProteinIndex)).Select(g => (double?)GateFraction(g)).Max(),
                ProteinsBeforeTier = beforeTier, ProteinsAfterTier = afterTier, ProteinsAfterTopCut = hits.Count,
                MaximumPamScoreDrop = tier?.MaximumPamScoreDrop,
                UsedLocalConfidence = usedConfidence,
                GateAlignments = tagErrors ? passed.Where(g => g.Alignment != null).Select(g => g.Alignment!).ToArray() : null,
                GateVariant = passed.Where(g => g.Alignment != null).OrderByDescending(GateFraction).Select(g => g.Alignment!.Variant).FirstOrDefault(),
                GateVariantOffset = passed.Where(g => g.Alignment != null).OrderByDescending(GateFraction).Select(g => (int?)g.Alignment!.Offset).FirstOrDefault(),
            } : null;
            return new HomologyResult(raw, peptide, null, hits, decoysSuppressed, targetsSuppressed,
                candidatesExamined, useIndex, audit);

            bool IsDecoy(int index) => database.Proteins[index].Id.StartsWith(options.DecoyLabel, StringComparison.Ordinal);
            double GateFraction(GateHit gate) => gate.WeightedIdentity ?? gate.Identities / (double)peptide.Length;
            void AddHit(GateHit gate, int offset, int score)
            {
                HomologyProtein protein = database.Proteins[gate.ProteinIndex];
                var hit = new HomologyHit(protein.Id, offset, score,
                    HomologyScorer.IdentityAt(peptide, protein.Sequence, offset, foldMap) / (double)peptide.Length,
                    GateFraction(gate), protein.Sequence.Substring(offset, peptide.Length), IsDecoy(gate.ProteinIndex));
                hits.Add(hit);
            }
        }

        // Candidate scoring depends only on the query and each protein, not its neighbours.
        // Calibration can reuse full candidate tables, remove a withheld genus, then call this
        // same acceptance/competition seam without repeating the expensive window search.
        internal static List<HomologyHit> AcceptAndCompete(string peptide, IEnumerable<HomologyHit> candidates,
            HomologyOptions options, out bool decoysSuppressed, out bool targetsSuppressed)
        {
            var rule = options.ShortWindowEvidence;
            var hits = candidates.Where(h => rule == null || !rule.AppliesTo(options.CreditRoute) || rule.Accepts(peptide, h)).ToList();
            decoysSuppressed = targetsSuppressed = false;
            if (hits.Any(h => !h.IsDecoy) && hits.Any(h => h.IsDecoy))
            {
                if (hits.Where(h => !h.IsDecoy).Max(h => h.Score) > hits.Where(h => h.IsDecoy).Max(h => h.Score))
                { hits.RemoveAll(h => h.IsDecoy); decoysSuppressed = true; }
                else { hits.RemoveAll(h => !h.IsDecoy); targetsSuppressed = true; }
            }
            return hits;
        }

        private readonly record struct GateHit(int ProteinIndex, int Identities, int ExactOffset,
            double? WeightedIdentity = null, HomologyGateAlignment? Alignment = null);

        // Match the original comparison, including floating-point boundary rounding and NaN.
        // Multiplication/ceiling is not interchangeable with identities/(double)length.
        private static int RequiredIdentities(int length, double minimum)
        {
            int required = 0;
            while (required < length && required / (double)length < minimum) required++;
            return required;
        }

        private static char Fold(char[] map, char residue) => residue < map.Length ? map[residue] : residue;

        private static int IdentityWithinBudget(char[] query, string protein, int offset, char[] map, int budget)
        {
            int mismatches = 0;
            for (int i = 0; i < query.Length; i++)
                if (query[i] != Fold(map, protein[offset + i]) && ++mismatches > budget)
                    return -1; // This window cannot pass, and cannot attain a passing maximum.
            return query.Length - mismatches;
        }

        private static bool TryContainmentScore(string query, char[] fold, out int score)
        {
            long maximum = 0, minimum = 0;
            foreach (char residue in query)
            {
                int diagonal = PamMatrix.Score(residue, residue), rowMinimum = diagonal;
                foreach (char other in PamMatrix.Alphabet)
                {
                    int cell = PamMatrix.Score(residue, other);
                    // Row maximizers must be exactly this gate-equivalence class. This rejects
                    // wildcard rows, raw I under IL folding, L with strict IL, and K/Q folding.
                    if ((Fold(fold, residue) == Fold(fold, other)) != (cell == diagonal) || cell > diagonal)
                    {
                        score = 0;
                        return false;
                    }
                    rowMinimum = Math.Min(rowMinimum, cell);
                }
                maximum += diagonal;
                minimum += rowMinimum;
            }
            score = maximum <= int.MaxValue && minimum >= int.MinValue ? (int)maximum : 0;
            return maximum <= int.MaxValue && minimum >= int.MinValue;
        }

        /// <summary>Score descending, then identifier ordinal ascending. Total, so equal-scoring hits
        /// cannot swap between runs.</summary>
        private static int CompareHits(HomologyHit a, HomologyHit b)
        {
            int byScore = b.Score.CompareTo(a.Score);

            if (byScore != 0)
            {
                return byScore;
            }

            int byId = string.CompareOrdinal(a.ProteinId, b.ProteinId);

            if (byId != 0)
            {
                return byId;
            }

            return a.Offset.CompareTo(b.Offset);
        }

        /// <summary>Whether this query uses an index. Auto uses a positional q3 index only when
        /// the diagonal lemma has a positive threshold and its fold is lossless. Forced SeedIndex
        /// deliberately retains the reference's legacy k-mer candidate semantics.</summary>
        public static bool ShouldUseSeedIndex(string peptide, HomologyDatabase database, HomologyOptions options)
        {
            if (peptide == null) throw new ArgumentNullException(nameof(peptide));
            if (database == null) throw new ArgumentNullException(nameof(database));
            if (options == null) throw new ArgumentNullException(nameof(options));
            if (options.Strategy == HomologySearchStrategy.BruteForce || !database.HasSeedIndex) return false;
            if (options.Strategy == HomologySearchStrategy.SeedIndex) return true;
            if (database.Proteins.Count < options.BruteForceProteinLimit || options.KQEquivalent) return false;
            int budget = peptide.Length - RequiredIdentities(peptide.Length, options.MinIdentity);
            return (long)peptide.Length - 2 - 3L * budget > 0;
        }

        /// <summary>
        /// Turns hits into family assignments against the curated family file.
        ///
        /// The join is on <see cref="PatternTools.FastaTools.FastaItem.SequenceIdentifier"/>, Ordinal,
        /// and the family is <see cref="FastaItemExtended.UserID"/> - the working grouping. USearchID
        /// is the frozen import record and using it here would undo every manual split, which is the
        /// exact regression CLAUDE.md documents for the word reclustering.
        ///
        /// One assignment per result, including rejected and unmatched queries, so the caller can join
        /// the two lists positionally or by peptide without wondering what went missing.
        /// </summary>
        public static List<FamilyAssignment> MapToFamilies(IEnumerable<HomologyResult> results,
            List<FastaItemExtended> database)
        {
            if (results == null)
            {
                throw new ArgumentNullException(nameof(results));
            }

            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            Dictionary<string, FastaItemExtended> byIdentifier =
                new Dictionary<string, FastaItemExtended>(StringComparer.Ordinal);

            foreach (FastaItemExtended item in database)
            {
                if (item == null || string.IsNullOrEmpty(item.SequenceIdentifier))
                {
                    continue;
                }

                // A repeated identifier is refused at import (USearchTools.GenerateFCF), so first wins
                // rather than throwing here on a file that already exists.
                if (!byIdentifier.ContainsKey(item.SequenceIdentifier))
                {
                    byIdentifier.Add(item.SequenceIdentifier, item);
                }
            }

            List<FamilyAssignment> assignments = new List<FamilyAssignment>();

            foreach (HomologyResult result in results)
            {
                SortedSet<int> families = new SortedSet<int>();
                SortedSet<string> mapped = new SortedSet<string>(StringComparer.Ordinal);
                SortedSet<string> unknown = new SortedSet<string>(StringComparer.Ordinal);

                foreach (HomologyHit hit in result.Hits)
                {
                    if (byIdentifier.TryGetValue(hit.ProteinId, out FastaItemExtended? item))
                    {
                        families.Add(item.UserID);
                        mapped.Add(hit.ProteinId);
                    }
                    else
                    {
                        unknown.Add(hit.ProteinId);
                    }
                }

                assignments.Add(new FamilyAssignment(
                    result.IsRejected ? result.Peptide : result.NormalizedPeptide,
                    new List<int>(families),
                    new List<string>(mapped),
                    new List<string>(unknown)));
            }

            return assignments;
        }

        /// <summary>
        /// Counts the DISTINCT peptides each family was reached by, most peptides first.
        ///
        /// TARGET hits only: a decoy family reached by a decoy-only peptide is the control, not the
        /// biology. A peptide that reaches two families is counted under both, so the counts do not
        /// add up to the peptides searched and are not meant to.
        ///
        /// The family is <see cref="FastaItemExtended.UserID"/>, for the same reason as
        /// <see cref="MapToFamilies"/>. The description is the family's name over its TARGET members
        /// (<see cref="FamilyNaming"/>: the User Annotation, else the most frequent protein name), so a
        /// row names the biology rather than a reversed sequence; a family whose members are all decoys
        /// carries an empty description rather than a decoy's.
        ///
        /// One home for this aggregation on purpose. The screen used to hold its own copy and the
        /// suite a second one, so the census the suite pins proved only that the two copies agreed.
        /// </summary>
        /// <param name="decoyLabel">The decoy prefix, compared Ordinal, as everywhere else here.</param>
        public static List<DeNovoFamilyRow> CountByFamily(IEnumerable<HomologyResult> results,
            List<FastaItemExtended> database, string decoyLabel)
        {
            if (results == null)
            {
                throw new ArgumentNullException(nameof(results));
            }

            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            string prefix = decoyLabel ?? string.Empty;

            Dictionary<string, FastaItemExtended> byIdentifier =
                new Dictionary<string, FastaItemExtended>(StringComparer.Ordinal);

            foreach (FastaItemExtended item in database)
            {
                // First wins, as in MapToFamilies: a repeated identifier is refused at import.
                if (item != null && !string.IsNullOrEmpty(item.SequenceIdentifier)
                    && !byIdentifier.ContainsKey(item.SequenceIdentifier))
                {
                    byIdentifier.Add(item.SequenceIdentifier, item);
                }
            }

            Dictionary<int, int> peptidesByFamily = new Dictionary<int, int>();

            foreach (HomologyResult result in results)
            {
                // Per RESULT, and each family at most once: one peptide reaching a family through
                // three of its proteins is one peptide, not three.
                SortedSet<int> families = new SortedSet<int>();

                foreach (HomologyHit hit in result.Hits)
                {
                    if (!hit.IsDecoy && byIdentifier.TryGetValue(hit.ProteinId, out FastaItemExtended? item))
                    {
                        families.Add(item.UserID);
                    }
                }

                foreach (int family in families)
                {
                    peptidesByFamily[family] =
                        peptidesByFamily.TryGetValue(family, out int n) ? n + 1 : 1;
                }
            }

            // The family's name over its TARGET members, by the rule every report uses (FamilyNaming).
            Dictionary<int, string> names = FamilyNaming.Names(database.Where(item =>
                item != null && !string.IsNullOrEmpty(item.SequenceIdentifier)
                && !item.SequenceIdentifier.StartsWith(prefix, StringComparison.Ordinal)));

            return peptidesByFamily
                .OrderByDescending(kv => kv.Value)
                .ThenBy(kv => kv.Key)
                .Select(kv => new DeNovoFamilyRow
                {
                    FamilyId = kv.Key,
                    PeptideCount = kv.Value,
                    Description = names.TryGetValue(kv.Key, out string? name) ? name : string.Empty,
                })
                .ToList();
        }

        // The index belongs to this Search, not the caller's long-lived attribution database.
        private static PositionalIndex GetIndex(HomologyDatabase database, OperationContext? operation)
            => new PositionalIndex(database, operation);

        private sealed partial class PositionalIndex
        {
            private readonly PostingBucket[] postings = new PostingBucket[1 << 15];
            private readonly record struct PostingBucket(uint[]? Compact, ulong[]? Wide)
            {
                internal int Length => Compact?.Length ?? Wide!.Length;
                internal ulong Read(int index)
                {
                    if (Compact == null) return Wide![index];
                    uint packed = Compact[index];
                    return ((ulong)(packed >> 16) << 32) | (packed & 65535u);
                }
                internal void Store(int index, int protein, int position)
                {
                    if (Compact != null) Compact[index] = ((uint)protein << 16) | (uint)position;
                    else Wide![index] = ((ulong)(uint)protein << 32) | (uint)position;
                }
            }
            private static readonly byte[] Codes = BuildCodes();
            private static readonly byte UnknownCode = (byte)PamMatrix.ScoringIndexOf(PamMatrix.UnknownSymbol);

            internal PositionalIndex(HomologyDatabase database, OperationContext? operation)
            {
                bool compact = database.Proteins.Count <= 65536
                    && database.Proteins.All(p => p.Sequence.Length <= 65536);
                int[] counts = new int[postings.Length];
                foreach (HomologyProtein protein in database.Proteins)
                {
                    operation?.ThrowIfCancellationRequested();
                    for (int offset = 0; offset <= protein.Sequence.Length - 3; offset++)
                    {
                        if ((offset & 4095) == 0) operation?.ThrowIfCancellationRequested();
                        counts[Pack(protein.Sequence, offset)]++;
                    }
                }
                for (int key = 0; key < counts.Length; key++)
                    postings[key] = compact
                        ? new PostingBucket(counts[key] == 0 ? Array.Empty<uint>() : new uint[counts[key]], null)
                        : new PostingBucket(null, counts[key] == 0 ? Array.Empty<ulong>() : new ulong[counts[key]]);
                Array.Clear(counts);
                for (int protein = 0; protein < database.Proteins.Count; protein++)
                {
                    operation?.ThrowIfCancellationRequested();
                    string sequence = database.Proteins[protein].Sequence;
                    for (int offset = 0; offset <= sequence.Length - 3; offset++)
                    {
                        if ((offset & 4095) == 0) operation?.ThrowIfCancellationRequested();
                        uint key = Pack(sequence, offset);
                        postings[key].Store(counts[key]++, protein, offset);
                    }
                }
            }

            internal void Release()
            {
                Array.Clear(postings);
                ReleaseWeightedSeeds();
            }

            private readonly record struct PostingCursor(int QueryOffset, int NextPosting);

            internal List<GateHit> PassingProteins(string query, char[] foldedQuery, char[] fold,
                HomologyDatabase database, int threshold, int required, int budget, OperationContext? operation,
                out int candidatesExamined)
            {
                // Each posting list is ordered by protein and position. Subtracting a fixed query
                // offset preserves that order for valid windows. Merge the L-2 lists, counting equal
                // (protein,start) keys consecutively. Scratch is O(L), independent of database size;
                // no allocating diagonal dictionary, dense position array or all-window list.
                int grams = query.Length - 2;
                var buckets = new PostingBucket[grams];
                var merge = new PriorityQueue<PostingCursor, ulong>(grams);
                int visited = 0;
                for (int offset = 0; offset < grams; offset++)
                {
                    buckets[offset] = postings[Pack(query, offset)];
                    EnqueueNext(offset, 0);
                }
                var passed = new List<GateHit>();
                int currentProtein = -1, best = -1, exactOffset = -1;
                candidatesExamined = 0;
                while (merge.TryDequeue(out PostingCursor cursor, out ulong diagonal))
                {
                    int votes = 1;
                    EnqueueNext(cursor.QueryOffset, cursor.NextPosting);
                    while (merge.TryPeek(out _, out ulong next) && next == diagonal)
                    {
                        merge.TryDequeue(out cursor, out _);
                        votes++;
                        EnqueueNext(cursor.QueryOffset, cursor.NextPosting);
                    }
                    if (votes < threshold) continue;
                    int protein = (int)(diagonal >> 32);
                    if (protein != currentProtein)
                    {
                        CompleteProtein();
                        currentProtein = protein;
                        best = -1;
                        exactOffset = -1;
                        candidatesExamined++;
                    }
                    if (best == query.Length) continue; // Exact maximum and its first offset known.
                    int start = (int)(uint)diagonal;
                    int identity = IdentityWithinBudget(foldedQuery, database.Proteins[protein].Sequence, start, fold, budget);
                    if (identity > best) best = identity;
                    if (identity == query.Length) exactOffset = start;
                }
                CompleteProtein();
                Array.Clear(buckets); // Do not leave posting references in worker-local closure state.
                return passed;

                void CompleteProtein()
                {
                    if (currentProtein >= 0 && best >= required)
                        passed.Add(new GateHit(currentProtein, best, exactOffset));
                }
                void EnqueueNext(int queryOffset, int index)
                {
                    PostingBucket bucket = buckets[queryOffset];
                    while (index < bucket.Length)
                    {
                        if ((++visited & 4095) == 0) operation?.ThrowIfCancellationRequested();
                        ulong occurrence = bucket.Read(index++);
                        int protein = (int)(occurrence >> 32);
                        int start = (int)(uint)occurrence - queryOffset;
                        if (start < 0 || start > database.Proteins[protein].Sequence.Length - query.Length) continue;
                        ulong diagonal = ((ulong)(uint)protein << 32) | (uint)start;
                        merge.Enqueue(new PostingCursor(queryOffset, index), diagonal);
                        return;
                    }
                }
            }

            private static byte[] BuildCodes()
            {
                var codes = new byte[128];
                for (int i = 0; i < codes.Length; i++)
                    codes[i] = (byte)PamMatrix.ScoringIndexOf(i == 'I' ? 'L' : (char)i);
                return codes;
            }

            private static uint Pack(string sequence, int offset)
            {
                uint code = 0;
                for (int i = 0; i < 3; i++)
                {
                    char c = sequence[offset + i];
                    code = (code << 5) | (c < Codes.Length ? Codes[c] : UnknownCode);
                }
                return code;
            }
        }

        /// <summary>The whole database as candidate indices, without materialising a list of them.
        /// The brute force path examines 0..Count-1 for every peptide, and on a real venom database
        /// that allocation would be the largest thing the search does.</summary>
        private sealed class RangeList : IReadOnlyList<int>
        {
            private readonly int count;

            internal RangeList(int count)
            {
                this.count = count;
            }

            public int Count
            {
                get { return count; }
            }

            public int this[int index]
            {
                get
                {
                    if (index < 0 || index >= count)
                    {
                        throw new ArgumentOutOfRangeException(nameof(index));
                    }

                    return index;
                }
            }

            public IEnumerator<int> GetEnumerator()
            {
                for (int i = 0; i < count; i++)
                {
                    yield return i;
                }
            }

            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()
            {
                return GetEnumerator();
            }
        }
    }
}
