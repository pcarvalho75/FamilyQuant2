using FamilyQuant.DeNovo;
using FamilyQuant.Report;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    private static void PeptideSharingBoundaryTests(FamilyClusterFile project, System.Collections.Generic.List<QuantRow> rows,
        QuantManifest manifest, FamilyPeptideAttribution native, PeptideFamilyAttribution attribution)
    {
        FamilyCompositionStudy.StoreRunShares(manifest, native);
        manifest.FamilyMapping = FamilyEnvelopeQuant.ProvenanceFor(project, attribution.IdentityThreshold);
        manifest.SpectrumComparisonRows = SpectrumComparisonTable.Build(rows);
        SpectrumComparisonTable.RefreshFamilyAssignments(manifest.SpectrumComparisonRows, attribution);
        var reused = PeptideSharingStudy.Build(rows, manifest, project);
        Check("PU1 verified stored family attribution reused", reused.FamilyAttributionSource.StartsWith("Stored spectrum-table", StringComparison.Ordinal));
        string serial = JsonSerializer.Serialize(manifest.FamilyRunShares);
        PeptideSharingStudy.Store(manifest, rows, project);
        Check("PU1 existing family study is unchanged", JsonSerializer.Serialize(manifest.FamilyRunShares) == serial);
        var extras = rows.Concat(new[]
        {
            Qr("identified", "r1", 100, 2, "AAAAAAAK", 1, 999),
            Qr("identified", "r1", 101, 3, "AAAAAAAK", 5, 5),
            Qr("identified", "r1", 102, 2, "A(+15.99)AAAAAAK", 7, 7),
            Qr("denovo", "r1", 1, 2, "AAAAAAAK", 10, 10),
        }).ToList();
        var grain = PeptideSharingStudy.Build(extras, new QuantManifest { PerRunTic = manifest.PerRunTic,
            FamilyMapping = manifest.FamilyMapping, PeptideSharing = manifest.PeptideSharing }, project);
        Check("PU1 max-M0 grain preserves charge and peptidoform", grain.Representatives.Count == 9
            && grain.Representatives.Single(p => p.Side == "identified" && p.Sequence == "AAAAAAAK" && p.Charge == 2 && !p.Peptidoform.Contains('+')).Envelope == 10);
        Check("PU1 identified-equivalent de novo is suppressed", grain.Representatives.All(p => !(p.Side == "denovo" && p.Sequence == "AAAAAAAK")));
        var ilProject = new FamilyClusterFile { MyExtendedFastaItems = new() { new() { SequenceIdentifier = "IL", UserID = 1, Sequence = "ALLALLAK" } } };
        var il = PeptideSharingStudy.Build(new[] { Qr("identified", "run", 1, 2, "AIIAIIAK", 10, 10) }, new(), ilProject);
        Check("PU1 exact containment folds I/L", il.Representatives.Single().ProteinCount == 1 && il.Representatives.Single().Families.SequenceEqual(new[] { 1 }));
        ilProject.MyExtendedFastaItems[0].Description = "Known family OS=Fixture OX=1";
        Check("PU1 new report names remove only the organism header tail", PeptideSharingReport.Labels(il, ilProject)[1] == "Known family"
            && ilProject.MyExtendedFastaItems[0].Description == "Known family OS=Fixture OX=1");
        var legacyProject = new FamilyClusterFile { MyExtendedFastaItems = new()
        {
            new() { SequenceIdentifier = "best", UserID = 1, Sequence = "ACDEFGHK" },
            new() { SequenceIdentifier = "lower", UserID = 2, Sequence = "ACDEFGHR" },
        } };
        var legacy = PeptideSharingStudy.Build(new[] { Qr("denovo", "r1", 1, 2, "ACDEFGHK", 10, 10) }, new(), legacyProject);
        Check("PU1 one best-score protein with wider legacy family mapping stays shared", legacy.Representatives.Single().ProteinCount == 1
            && legacy.Representatives.Single().Families.Count == 2 && legacy.Series.Single(s => s.Basis == "PSM and de novo" && s.Metric == "Protein-unique" && !s.FamilyUserId.HasValue).Mean == 0
            && legacy.Series.Single(s => s.Basis == "PSM and de novo" && s.Metric == "Shared between families").Mean == 1);
        var fixture = EffectivePanelFixture();
        var panel = PeptideSharingStudy.Build(fixture.Rows, fixture.Manifest, fixture.File);
        Check("PU1 effective panel keys collapse before uniqueness", panel.UsesPanelFamilies
            && panel.Representatives.Where(p => p.Sequence == "AAAAAAAK").All(p => p.ProteinCount == 2 && p.Families.Count == 1));
        EffectivePanelFamilyStudy.Store(fixture.Manifest, fixture.Assigned, fixture.Hits, fixture.File);
        var composition = ReportCompositionBasis.Select(fixture.File, fixture.Manifest);
        Check("PU1 colours use the same complete headline ranking as RC1a", panel.ColourRanking.OrderBy(r => r.Key, StringComparer.Ordinal)
            .SequenceEqual(FamilyColours.Headline(fixture.File, fixture.Manifest).OrderBy(r => r.Key, StringComparer.Ordinal)));
        Check("PU1 effective family IDs and names match report ranking", panel.Series.Where(s => s.FamilyUserId.HasValue).All(s => composition.Labels.ContainsKey(s.FamilyUserId!.Value))
            && PeptideSharingReport.Labels(panel, fixture.File).OrderBy(p => p.Key).SequenceEqual(composition.Labels.OrderBy(p => p.Key)));
        var one = EffectivePanelFixture();
        one.File.FamilyPanel!.Families.Single(f => f.Key == "alias").Decision = FamilyQuant.Panels.FamilyPanelDecision.Quantify;
        one.File.FamilyPanel.Families.Single(f => f.Key == "alias").MergeTargetFamilyKey = "";
        one = PrepareEffectivePanelFixture(one.File, one.Rows);
        var oneStudy = PeptideSharingStudy.Build(one.Rows, one.Manifest, one.File);
        Check("PU1 one-to-one panel names match report", !oneStudy.UsesPanelFamilies
            && PeptideSharingReport.Labels(oneStudy, one.File).OrderBy(p => p.Key).SequenceEqual(ReportCompositionBasis.Select(one.File, one.Manifest).Labels.OrderBy(p => p.Key)));
        var excluded = new ReportDocument { Sections = new[] { new ReportSection(ReportSectionIds.Results, "Results", new ReportBlock[] { PeptideSharingReport.Summary(PeptideSharingReport.Csv(panel, composition.Labels)) }) } };
        var csv = PeptideSharingReport.Csv(panel, composition.Labels);
        var layout = ReportSupplementLayout.Apply(excluded, new System.Collections.Generic.Dictionary<string, string> { [PeptideSharingReport.CsvFile] = csv });
        var html = HtmlReportPayloadBuilder.Build(layout.Document, layout.Sheets, new ReportSelection { ExcludedIds = new[] { PeptideSharingReport.Id } });
        Check("PU1 HTML table follows report selection", html.PeptideSharing == null);
        var fractional = rows.Select((p, i) => Qr(p.Side, p.Run, p.Scan, p.Charge, p.Sequence, p.AreaM0 + .12345 * i, p.EnvelopeSum + .54321 * i)).ToList();
        var fractionalStudy = PeptideSharingStudy.Build(fractional, manifest, project);
        string exactBefore = JsonSerializer.Serialize(fractionalStudy);
        var display = ReportCsvTable.Build("display-check", "Display closure", PeptideSharingReport.Csv(fractionalStudy, PeptideSharingReport.Labels(fractionalStudy, project)), "",
            "basis", "scope", "rule", "statistic", "run", "value");
        var partitions = display.Rows.Where(r => r[1] == "Overall ion current" && r[2] is "Family-unique" or "Shared between families" or "Unattributed" or "Contaminants")
            .GroupBy(r => (r[0], r[3], r[4]));
        Check("PU1 printed closure is exactly 100.000000 on both bases and each run", partitions.All(g => g.Sum(r => decimal.Parse(r[5], CultureInfo.InvariantCulture)) == 100m));
        Check("PU1 closure display rounding changes no stored number", JsonSerializer.Serialize(fractionalStudy) == exactBefore);
        Check("PU1 equivalent shared-ion-current readings have identical printed values", display.Rows.Where(r => r[0] == "PSM only" && r[1] == "Overall ion current" && r[2] == "Multiple families")
            .All(row => display.Rows.Single(r => r[0] == row[0] && r[1] == row[1] && r[2] == "Shared between families" && r[3] == row[3] && r[4] == row[4])[5] == row[5]));
        fixture.File.MyExtendedFastaItems[0].UserID = 999;
        Check("PU1 stale membership refused", Throws<InvalidDataException>(() => PeptideSharingStudy.RequireCurrent(panel, fixture.Rows, fixture.File)));
    }
}
