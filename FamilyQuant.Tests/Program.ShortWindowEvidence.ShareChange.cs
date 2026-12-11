using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using FamilyQuant.Homology;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    private static object ShortWindowShareChange(string project, string output, HomologyShortWindowEvidenceOptions rule)
    {
        if (Directory.Exists(output)) throw new IOException("Choose a fresh share-comparison folder.");
        string beforeHash = TestFileHash.Upper(project);
        string analysisInput = project;
        string? omittedAudit = null;
        (FamilyClusterFile file, List<QuantRow> rows, QuantManifest manifest) loaded;
        try { loaded = ProjectStore.ReadFqproj(project); }
        catch (InvalidDataException error) when (error.Message.Contains("legacy database-search concordance audit", StringComparison.Ordinal))
        {
            // This comparison uses only stored quantitation and curation, never the unrelated
            // concordance audit. Keep the product reader's refusal and omit that unavailable audit
            // ONLY in an analysis copy; do not turn its missing denominator into measured zero.
            using var original = ZipFile.OpenRead(project);
            using var reader = new StreamReader(original.GetEntry(ProjectStore.ManifestEntryName)!.Open());
            var root = JsonNode.Parse(reader.ReadToEnd())!.AsObject();
            var audit = root["IdentificationConcordance"]!.AsObject();
            long Number(string key) => audit[key]?.GetValue<long>() ?? 0;
            if (Number("SharedDatabaseSearchScanKeys") <= 0 || new[] { "PrecursorQualifiedDatabaseSearchScanKeys",
                "PrecursorQualifiedDatabaseSearchPairs", "PatternLabPrecursorHypothesesInSharedScans", "PeaksDatabasePrecursorHypothesesInSharedScans" }.Any(k => Number(k) != 0)) throw;
            string copyFolder = Path.Combine(Path.GetTempPath(), "FamilyQuant.Tests", "share-analysis-copy-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(copyFolder); analysisInput = Path.Combine(copyFolder, "analysis.fqproj");
            File.Copy(project, analysisInput);
            root.Remove("IdentificationConcordance");
            using (var copy = ZipFile.Open(analysisInput, ZipArchiveMode.Update))
            {
                copy.GetEntry(ProjectStore.ManifestEntryName)!.Delete();
                using var writer = new StreamWriter(copy.CreateEntry(ProjectStore.ManifestEntryName).Open());
                writer.Write(root.ToJsonString());
            }
            Dictionary<string, string> Payloads(string path)
            {
                using var zip = ZipFile.OpenRead(path);
                return zip.Entries.Where(e => e.FullName != ProjectStore.ManifestEntryName).ToDictionary(e => e.FullName,
                    e => { using var stream = e.Open(); return Convert.ToHexString(SHA256.HashData(stream)); }, StringComparer.Ordinal);
            }
            if (!Payloads(project).OrderBy(p => p.Key, StringComparer.Ordinal).SequenceEqual(Payloads(analysisInput).OrderBy(p => p.Key, StringComparer.Ordinal)))
                throw new IOException("The analysis copy changed a non-manifest payload.");
            omittedAudit = "Unavailable legacy identification-concordance audit omitted only from the analysis copy; no concordance values are used or reported. All other archive payload hashes match.";
            loaded = ProjectStore.ReadFqproj(analysisInput);
        }
        var (file, rows, manifest) = loaded;
        var oldOptions = HomologyDefaults.ForStoredMapping(manifest.FamilyMapping);
        oldOptions.MinimumHomologyLength ??= HomologyDefaults.StoredDeNovoMinimumLength(manifest) ?? 7;
        oldOptions.ShortWindowEvidence = null;
        var newOptions = oldOptions.Clone(); newOptions.ShortWindowEvidence = rule.Clone();
        var peptides = FamilyEnvelopeQuant.PreparePeptides(rows);
        Console.WriteLine("Full-database comparison: " + peptides.Count + " stored representatives; mapping HR1 baseline");
        var oldAttribution = FamilyEnvelopeQuant.AttributePeptides(peptides,
            FamilyEnvelopeQuant.AttributeHits(FamilyEnvelopeQuant.SearchCuration(rows, file, oldOptions), file));
        Console.WriteLine("Mapping the identical stored representatives with Rule B");
        var newAttribution = FamilyEnvelopeQuant.AttributePeptides(peptides,
            FamilyEnvelopeQuant.AttributeHits(FamilyEnvelopeQuant.SearchCuration(rows, file, newOptions), file));
        var oldShares = FamilyCompositionStudy.BuildRunShares(oldAttribution, manifest.PerRunTic.Keys, SharedPeptidePolicy.FamilyUnique, manifest.PerRunTic);
        var newShares = FamilyCompositionStudy.BuildRunShares(newAttribution, manifest.PerRunTic.Keys, SharedPeptidePolicy.FamilyUnique, manifest.PerRunTic);
        var contaminants = FamilyContaminants.OnlyIds(file);
        var ids = file.MyExtendedFastaItems.Select(p => p.UserID).Concat(oldShares.Families.Select(f => f.FamilyUserId))
            .Concat(newShares.Families.Select(f => f.FamilyUserId)).Distinct().OrderBy(i => i).ToArray();
        var changes = new List<(int Family, string Run, double Before, double After, double Delta)>();
        foreach (var run in oldShares.Runs)
        {
            if (run.MeasuredSignal != newShares.Runs.Single(r => r.Run == run.Run).MeasuredSignal)
                throw new InvalidDataException("The share comparison changed its measured denominator.");
            if (run.MeasuredSignal <= 0) continue;
            foreach (int id in ids)
            {
                double Signal(FamilyRunSharesResult shares) => shares.Families.SingleOrDefault(f => f.FamilyUserId == id)?.Runs.Single(r => r.Run == run.Run).Signal ?? 0;
                double before = Signal(oldShares) / run.MeasuredSignal * 100, after = Signal(newShares) / run.MeasuredSignal * 100;
                changes.Add((id, run.Run, before, after, after - before));
            }
        }
        var means = changes.GroupBy(c => c.Family).Select(g => new { Family = g.Key, Contaminant = contaminants.Contains(g.Key),
            Before = g.Average(c => c.Before), After = g.Average(c => c.After), Delta = g.Average(c => c.Delta) }).ToArray();
        int changedSets = 0, changedCredits = 0;
        var bySide = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < oldAttribution.Peptides.Count; i++)
        {
            var old = oldAttribution.Peptides[i]; var current = newAttribution.Peptides[i];
            if (!old.FamilyUserIds.OrderBy(v => v).SequenceEqual(current.FamilyUserIds.OrderBy(v => v)))
            { changedSets++; bySide[old.Peptide.Side] = bySide.GetValueOrDefault(old.Peptide.Side) + 1; }
            string Credit(IReadOnlyList<int> reached) => reached.Count == 0 ? "unattributed" : reached.Count > 1 ? "shared" : reached[0].ToString(CultureInfo.InvariantCulture);
            if (Credit(old.FamilyUserIds) != Credit(current.FamilyUserIds)) changedCredits++;
        }
        if (beforeHash != TestFileHash.Upper(project)) throw new IOException("The input project changed during a read-only comparison.");
        Directory.CreateDirectory(output);
        var summary = new
        {
            ProjectSha256 = beforeHash, InputUnchanged = true, oldOptions.MinimumHomologyLength, Rule = rule,
            AnalysisInput = analysisInput, OmittedUnrelatedAudit = omittedAudit,
            Basis = "FamilyUnique; percent of the identical stored measured peptide-envelope base; arithmetic mean of per-run percentages",
            Representatives = peptides.Count, ChangedCandidateFamilySets = changedSets, ChangedFamilyUniqueCredits = changedCredits, ChangedSetsBySide = bySide,
            LargestMeanChange = means.Where(g => !g.Contaminant).OrderByDescending(g => Math.Abs(g.Delta)).FirstOrDefault(),
            LargestRunChange = changes.OrderByDescending(c => Math.Abs(c.Delta)).Select(c => new { c.Family, c.Run, c.Before, c.After, c.Delta }).FirstOrDefault(),
        };
        File.WriteAllText(Path.Combine(output, "summary.json"), JsonSerializer.Serialize(summary, ShortWindowCalibration.JsonOptions));
        string N(double value) => value.ToString("R", CultureInfo.InvariantCulture);
        File.WriteAllLines(Path.Combine(output, "family_run_changes.csv"), new[] { "family,run,before_percent,after_percent,change_pp" }
            .Concat(changes.Select(c => c.Family.ToString(CultureInfo.InvariantCulture) + ",\"" + c.Run.Replace("\"", "\"\"") + "\"," + N(c.Before) + "," + N(c.After) + "," + N(c.Delta))));
        File.WriteAllLines(Path.Combine(output, "family_mean_changes.csv"), new[] { "family,contaminant,before_percent,after_percent,change_pp" }
            .Concat(means.Select(c => string.Join(",", c.Family, c.Contaminant, N(c.Before), N(c.After), N(c.Delta)))));
        Console.WriteLine(JsonSerializer.Serialize(summary));
        return summary;
    }
}
