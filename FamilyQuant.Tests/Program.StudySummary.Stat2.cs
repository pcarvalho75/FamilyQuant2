using FamilyQuant.Evidence;
using FamilyQuant.Panels.Import;
using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    private static void StudySummaryStat2Tests()
    {
        var fixture = StudySummaryFixture();
        string Snapshot() => JsonSerializer.Serialize(new { fixture.File, fixture.Quant, fixture.Manifest });
        string before = Snapshot();
        var rows = StudySummary.Build(fixture.File, fixture.Quant, fixture.Manifest, 1);
        StudySummaryRow? Find(IEnumerable<StudySummaryRow> source, string key) => source.FirstOrDefault(row => row.Statistic == key);
        bool Value(IEnumerable<StudySummaryRow> source, string key, double expected) => Find(source, key) is { } row
            && double.TryParse(row.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && Math.Abs(value - expected) < 1e-9;
        bool Na(IEnumerable<StudySummaryRow> source, string key) => Find(source, key) is { Value: "NA" } row
            && row.Definition.Contains("Unavailable:", StringComparison.Ordinal);
        Check("STAT2 all-family de novo percentage pools signal rather than family percentages",
            Value(rows, "all_family_de_novo_percent", 100 * 149.5 / 300));
        Check("STAT2 minor CV extrema exclude the positive top N and zero-share families",
            Value(rows, "below_top_n_cv_min", 0) && Value(rows, "below_top_n_cv_max", 100 * Math.Sqrt(.005) / .3));
        Check("STAT2 no below-N families gives NA with a reason", Na(StudySummary.Build(fixture.File, fixture.Quant, fixture.Manifest, 99), "below_top_n_cv_min"));
        fixture.Manifest.FamilyRunShares!.Families[1].CoefficientOfVariation = null;
        Check("STAT2 an undefined minor CV refuses available-only extrema", Na(StudySummary.Build(fixture.File, fixture.Quant, fixture.Manifest, 1), "below_top_n_cv_min"));
        fixture.Manifest.FamilyRunShares.Families[1].CoefficientOfVariation = Math.Sqrt(.005) / .3;
        fixture.Manifest.FamilyRunShares.Families[0].Runs[0].IdentifiedSignal = null;
        Check("STAT2 missing identified parts give NA rather than treating them as de novo", Na(StudySummary.Build(fixture.File, fixture.Quant, fixture.Manifest), "all_family_de_novo_percent"));
        fixture.Manifest.FamilyRunShares.Families[0].Runs[0].IdentifiedSignal = 22;
        Check("STAT2 summary arithmetic leaves the stored project, rows and studies unchanged", before == Snapshot());

        var panel = EffectivePanelFixture();
        panel.File.FamilyPanel!.Import = new() { FamilySheet = "Families", ColumnHeaders = new() { [PanelImportFields.OtherName] = "Other label" } };
        panel.File.FamilyPanel.Families.Single(family => family.Key == "main").Names.Add(new() { Name = "Other label", Text = "Display main" });
        panel = PrepareEffectivePanelFixture(panel.File, panel.Rows);
        panel.File.ReportFamilyNames = ReportFamilyNameChoice.OtherLanguageName;
        var panelRows = StudySummary.Build(panel.File, panel.Rows, panel.Manifest, 1);
        Check("STAT2 current list keys count reached rows without an effective-panel study",
            panel.Manifest.EffectivePanelFamilies == null && Value(panelRows, "list_families_reached_total", 2));
        Check("STAT2 de novo leader reports its canonical display name beside its curation name",
            Find(panelRows, "de_novo_top_family_report_name")?.Value == "F11 Display main"
            && Find(panelRows, "de_novo_top_family")?.Value.Contains("Display main", StringComparison.Ordinal) == false);
        panel.File.ReportFamilyNames = ReportFamilyNameChoice.Name;
        var originalNames = StudySummary.Build(panel.File, panel.Rows, panel.Manifest, 1);
        Check("STAT2 Name choice keeps the original leader name",
            Find(originalNames, "de_novo_top_family_report_name")?.Value == Find(originalNames, "de_novo_top_family")?.Value);
        panel.File.ReportFamilyNames = ReportFamilyNameChoice.OtherLanguageName;
        panel.Manifest.EffectivePanelFamilies = EffectivePanelFamilyStudy.Build(panel.Assigned, panel.Hits, panel.File,
            panel.Manifest.PerRunTic.Keys, panel.Manifest.PerRunTic);
        var effectiveRows = StudySummary.Build(panel.File, panel.Rows, panel.Manifest);
        Check("STAT2 effective study-local leader IDs use canonical panel display names",
            Find(effectiveRows.Where(row => row.Basis.StartsWith("Effective panel", StringComparison.Ordinal)), "de_novo_top_family_report_name")?.Value == "F1 Display main"
            && Value(effectiveRows, "list_families_reached_total", 2));
        panel.Manifest.EffectivePanelFamilies = null;
        panel.File.PanelProteinAssignments![0].PanelFamilyKey = "other";
        Check("STAT2 stale list facts give NA rather than an invented reached-row count",
            Na(StudySummary.Build(panel.File, panel.Rows, panel.Manifest), "list_families_reached_total"));
        var absent = StudySummary.Build(fixture.File, fixture.Quant, new QuantManifest());
        Check("STAT2 absent source studies retain explicit NA reasons", Na(absent, "all_family_de_novo_percent")
            && Na(absent, "below_top_n_cv_min") && Na(absent, "list_families_reached_total"));

        var automatic = StudySummaryFixture();
        Check("STAT2 absent automatic clustering provenance cannot be replaced by curated groups",
            Na(StudySummary.Build(automatic.File, automatic.Quant, automatic.Manifest), "automatic_cluster_total"));
        automatic.File.ClusteringIdentity = 76;
        automatic.File.ClusteringMethod = USearchTools.FastClusteringMethod;
        automatic.File.SourceSha256 = new string('B', 64);
        automatic.File.SourceSequenceCount = automatic.File.MyExtendedFastaItems.Count;
        foreach (var protein in automatic.File.MyExtendedFastaItems)
        {
            protein.USearchID = protein.UserID <= 3 ? 10 : 20;
            protein.Sequence = protein.UserID <= 3 ? "AAAAAAAAAK" : "CCCCCCCCCK";
        }
        var autoRows = StudySummary.Build(automatic.File, automatic.Quant, automatic.Manifest);
        Check("STAT2 automatic clusters and actual stored identity stay separate from curated groups",
            Value(autoRows, "automatic_cluster_total", 2) && Value(autoRows, "automatic_clustering_identity_percent", 76)
            && Value(autoRows, "clustered_family_total", 5));
        WordCluster.SyncUnlockedIds(automatic.File.MyExtendedFastaItems, new HashSet<int>());
        automatic.File.WordSimilarity = .4;
        Check("STAT2 overwritten automatic IDs are unavailable with the regrouping reason",
            Find(StudySummary.Build(automatic.File, automatic.Quant, automatic.Manifest), "automatic_cluster_total") is { Value: "NA" } regrouped
            && regrouped.Definition.Contains("overwrite USearchID", StringComparison.Ordinal));

        var malformed = StudySummaryFixture();
        malformed.Manifest.FamilyRunShares!.Runs[0].AssignedSignal += 1;
        Check("STAT2 aggregate DN refuses parts that do not close on the assigned denominator",
            Na(StudySummary.Build(malformed.File, malformed.Quant, malformed.Manifest), "all_family_de_novo_percent"));
        malformed.Manifest.FamilyRunShares.Runs[0].AssignedSignal -= 1;
        malformed.Manifest.FamilyRunShares.Runs[1].Run = "a";
        Check("STAT2 duplicate run keys cannot establish an all-family DN percentage",
            Na(StudySummary.Build(malformed.File, malformed.Quant, malformed.Manifest), "all_family_de_novo_percent"));
        var tiny = StudySummaryFixture();
        foreach (var run in tiny.Manifest.FamilyRunShares!.Runs) { run.AssignedSignal *= 1e-14; run.MeasuredSignal *= 1e-14; }
        foreach (var family in tiny.Manifest.FamilyRunShares.Families)
            foreach (var run in family.Runs) { run.Signal *= 1e-14; run.IdentifiedSignal *= 1e-14; }
        tiny.Manifest.FamilyRunShares.Runs[0].AssignedSignal += 1e-13;
        Check("STAT2 closure refuses a material relative mismatch even for tiny signals",
            Na(StudySummary.Build(tiny.File, tiny.Quant, tiny.Manifest), "all_family_de_novo_percent"));
        var scaled = StudySummaryFixture();
        foreach (var run in scaled.Manifest.FamilyRunShares!.Runs) { run.AssignedSignal *= 1e305; run.MeasuredSignal *= 1e305; }
        foreach (var family in scaled.Manifest.FamilyRunShares.Families)
            foreach (var run in family.Runs) { run.Signal *= 1e305; run.IdentifiedSignal *= 1e305; }
        Check("STAT2 finite large signal ratios avoid intermediate percentage overflow",
            Value(StudySummary.Build(scaled.File, scaled.Quant, scaled.Manifest), "all_family_de_novo_percent", 100 * 149.5 / 300));
        var complete = StudySummaryFixture();
        complete.File.MyExtendedFastaItems.Add(new() { SequenceIdentifier = "contaminant_fixture", Sequence = "CCCCCCCK", UserID = 6 });
        var completeShares = complete.Manifest.FamilyRunShares!;
        completeShares.MembershipSha256 = FamilyStudyMembership.Fingerprint(complete.File);
        complete.Manifest.FamilyMapping = FamilyEnvelopeQuant.ProvenanceFor(complete.File, .8);
        completeShares.Runs[0].AssignedSignal += 100;
        completeShares.Runs[0].MeasuredSignal += 100;
        completeShares.Families.Add(new() { FamilyUserId = 6, PooledSignal = 100, Runs = new()
        {
            new() { Run = "a", Signal = 100, IdentifiedSignal = 0 }, new() { Run = "b", Signal = 0, IdentifiedSignal = 0 },
        } });
        foreach (var family in completeShares.Families)
        {
            var shares = family.Runs.Select(run => run.Signal / completeShares.Runs.Single(r => r.Run == run.Run).AssignedSignal).ToArray();
            family.MeanShare = shares.Average();
            family.StandardDeviation = Math.Sqrt(shares.Sum(value => Math.Pow(value - family.MeanShare.Value, 2)));
            family.CoefficientOfVariation = family.MeanShare > 0 ? family.StandardDeviation / family.MeanShare : null;
            family.PooledShare = family.PooledSignal / 400;
        }
        Check("STAT2 all-family DN retains contaminant-family signal in both numerator and denominator",
            Value(StudySummary.Build(complete.File, complete.Quant, complete.Manifest), "all_family_de_novo_percent", 62.375));
    }
}
