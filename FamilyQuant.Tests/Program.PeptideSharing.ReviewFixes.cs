using FamilyQuant.DeNovo;
using FamilyQuant.Evidence;
using FamilyQuant.Homology;
using FamilyQuant.Panels;
using FamilyQuant.Report;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    private static void PeptideSharingReviewFixTests()
    {
        foreach (bool collapsed in new[] { false, true })
        {
            var project = new FamilyClusterFile { FamilyPanel = new() { Families = new()
            {
                new() { Key = "alpha", DisplayName = "Alpha" }, new() { Key = "beta", DisplayName = "Beta" },
            } }, MyExtendedFastaItems = new()
            {
                new() { SequenceIdentifier = "conflict-a", UserID = 1, Sequence = "AAAAAAAKDDDDDDDK" },
                new() { SequenceIdentifier = "conflict-b", UserID = 1, Sequence = "CCCCCCCK" },
                new() { SequenceIdentifier = "normal-d", UserID = 2, Sequence = "DDDDDDDK" },
                new() { SequenceIdentifier = "normal-e", UserID = collapsed ? 3 : 2, Sequence = "EEEEEEEK" },
            } };
            project.PanelProteinAssignments = project.MyExtendedFastaItems.Select((p, i) => new PanelProteinAssignment
            { ProteinIndex = i, Identifier = p.SequenceIdentifier, FamilyUserId = p.UserID, IsApplied = true, PanelFamilyKey = i == 1 ? "beta" : "alpha" }).ToList();
            MakePanelAssignmentsCurrent(project, new EvidenceClassificationOptions());
            var rows = new[] { Qr("identified", "r1", 1, 2, "AAAAAAAK", 20, 20), Qr("identified", "r1", 2, 2, "CCCCCCCK", 10, 10),
                Qr("identified", "r1", 3, 2, "DDDDDDDK", 50, 50), Qr("identified", "r1", 4, 2, "EEEEEEEK", 20, 20) };
            var attribution = FamilyEnvelopeQuant.BuildAttributionFromCuration(rows, project);
            var assigned = FamilyEnvelopeQuant.AttributePeptides(FamilyEnvelopeQuant.PreparePeptides(rows), attribution);
            var manifest = new QuantManifest { FamilyRunShares = FamilyCompositionStudy.BuildRunShares(assigned) };
            var study = PeptideSharingStudy.Build(rows, manifest, project);
            double? Overall(string basis, string rule) => study.Series.Single(s => s.Basis == basis && s.Population == "Ion current"
                && s.FamilyUserId == null && s.Metric == rule).Mean;
            Check("PU1 conflict classification follows headline in " + (collapsed ? "collapsed" : "identity") + " panel units",
                study.UsesPanelFamilies == collapsed && study.AssignmentConflictFamilyIds.Count == 1
                && FamilyReportThreshold.Build(manifest.FamilyRunShares!, project).ConflictFamilies.Single().Family.PooledSignal == 30);
            foreach (string basis in new[] { "PSM only", "PSM and de novo" })
            {
                Check("PU1 known conflict partition " + basis + " collapsed=" + collapsed,
                    Overall(basis, "Protein-unique") == .2 && Overall(basis, "Family-unique") == .2
                    && Overall(basis, "Shared between families") == .5 && Overall(basis, PeptideSharingStudy.AssignmentConflicts) == .3);
                Check("PU1 conflicted candidates never create ordinary family kept rows " + basis + " collapsed=" + collapsed,
                    study.Series.Where(s => s.FamilyUserId.HasValue).All(s => !study.AssignmentConflictFamilyIds.Contains(s.FamilyUserId!.Value))
                    && study.Series.Single(s => s.Basis == basis && s.Population == "Family table" && s.Metric == PeptideSharingStudy.AssignmentConflicts).Mean == .3);
            }
            string csv = PeptideSharingReport.Csv(study, PeptideSharingReport.Labels(study, project));
            var table = ReportCsvTable.Build("conflict-check", "Conflict check", csv, "", "basis", "scope", "rule", "statistic", "run", "value");
            string[] closure = { "Family-unique", "Shared between families", "Unattributed", "Contaminants", PeptideSharingStudy.AssignmentConflicts };
            Check("PU1 five printed conflict buckets close exactly to 100 collapsed=" + collapsed, table.Rows
                .Where(r => r[1] == "Overall ion current" && closure.Contains(r[2])).GroupBy(r => (r[0], r[3], r[4]))
                .All(group => group.Sum(r => decimal.Parse(r[5], CultureInfo.InvariantCulture)) == 100));
            Check("PU1 conflict table row and method/caption are explicit collapsed=" + collapsed,
                PeptideSharingReport.Summary(csv).Rows.Any(r => r[1] == PeptideSharingStudy.AssignmentConflicts)
                && study.Method.Contains("never as a family or Others", StringComparison.Ordinal)
                && PeptideSharingPublication.Caption(study, project).Contains("never as an ordinary family or Others", StringComparison.Ordinal));
            var plotted = PeptideSharingPublication.SelectRows(study, project, PublicationSize.DoubleColumn);
            Check("PU1 assignment conflicts never enter figure families or Others collapsed=" + collapsed,
                plotted.SelectMany(r => r.FamilyIds).All(id => !study.AssignmentConflictFamilyIds.Contains(id)));
            var legacy = JsonSerializer.Deserialize<PeptideSharingResult>(JsonSerializer.Serialize(study))!; legacy.FormatVersion = 1;
            Check("PU1 older unverified conflict studies refuse silent reporting collapsed=" + collapsed,
                Throws<InvalidDataException>(() => PeptideSharingStudy.RequireCurrent(legacy, rows, project))
                && Throws<InvalidDataException>(() => PeptideSharingReport.Csv(legacy, new System.Collections.Generic.Dictionary<int, string>())));
        }
        var proteins = new FamilyClusterFile { MyExtendedFastaItems = new()
        {
            new() { SequenceIdentifier = "exact", UserID = 1, Sequence = "ACDEFGHK" },
            new() { SequenceIdentifier = "homolog", UserID = 2, Sequence = "ACDEFGHR" },
        } };
        var tags = new[] { Qr("denovo", "r1", 1, 2, "ACDEFGHK", 10, 10) };
        FamilyPeptideAttribution Mapped(double identity) => FamilyEnvelopeQuant.AttributePeptides(FamilyEnvelopeQuant.PreparePeptides(tags),
            FamilyEnvelopeQuant.BuildAttributionFromCuration(tags, proteins, new HomologyOptions { MinIdentity = identity }));
        var strict = new QuantManifest { FamilyRunShares = FamilyCompositionStudy.BuildRunShares(Mapped(1)) };
        string before = JsonSerializer.Serialize(strict), message = "";
        try { PeptideSharingStudy.Store(strict, tags, proteins); }
        catch (InvalidDataException error) { message = error.Message; }
        Check("PU1 legacy attribution with different options refuses with quantified discrepancy",
            message.Contains("Largest absolute difference: 10", StringComparison.Ordinal) && message.Contains("Affected families: 1", StringComparison.Ordinal)
            && message.Contains("fresh Quantify", StringComparison.Ordinal) && JsonSerializer.Serialize(strict) == before);
        var matching = new QuantManifest { FamilyRunShares = FamilyCompositionStudy.BuildRunShares(Mapped(.8)) };
        var verified = PeptideSharingStudy.Build(tags, matching, proteins);
        Check("PU1 fallback matching the family table records verified signal parity without claiming reuse",
            verified.FamilyAttributionSource.Contains("agrees with the stored family-unique signal", StringComparison.Ordinal)
            && verified.Method.Contains("recomputed peptide-to-family", StringComparison.Ordinal)
            && !verified.Method.Contains("Family counts reuse", StringComparison.Ordinal));
        var rounding = new QuantManifest { FamilyRunShares = FamilyCompositionStudy.BuildRunShares(Mapped(1)),
            FamilyMapping = FamilyEnvelopeQuant.ProvenanceFor(proteins, 1) };
        rounding.FamilyRunShares.Families[0].Runs[0].Signal += 1e-10;
        Check("PU1 fallback permits only numerical rounding noise", PeptideSharingStudy.Build(tags, rounding, proteins).FormatVersion == PeptideSharingStudy.CurrentFormatVersion);
        var tinyRows = new[] { Qr("denovo", "r1", 1, 2, "ACDEFGHK", 1e-12, 1e-12) };
        var tinyAssigned = FamilyEnvelopeQuant.AttributePeptides(FamilyEnvelopeQuant.PreparePeptides(tinyRows),
            FamilyEnvelopeQuant.BuildAttributionFromCuration(tinyRows, proteins, new HomologyOptions { MinIdentity = 1 }));
        var tiny = new QuantManifest { FamilyRunShares = FamilyCompositionStudy.BuildRunShares(tinyAssigned) };
        Check("PU1 fallback mismatch detection is invariant to ion-current scale", Throws<InvalidDataException>(() => PeptideSharingStudy.Build(tinyRows, tiny, proteins)));
        var subnormalProject = new FamilyClusterFile { MyExtendedFastaItems = new()
            { new() { SequenceIdentifier = "subnormal", UserID = 1, Sequence = "AAAAAAAK" } } };
        PeptideSharingResult Subnormal(double stored, double computed)
        {
            var subnormalRows = new[] { Qr("identified", "r1", 1, 2, "AAAAAAAK", computed, computed) };
            var mapped = FamilyEnvelopeQuant.AttributePeptides(FamilyEnvelopeQuant.PreparePeptides(subnormalRows),
                FamilyEnvelopeQuant.BuildAttributionFromCuration(subnormalRows, subnormalProject));
            var history = new QuantManifest { FamilyRunShares = FamilyCompositionStudy.BuildRunShares(mapped) };
            history.FamilyRunShares.Families.Single().Runs.Single().Signal = stored;
            return PeptideSharingStudy.Build(subnormalRows, history, subnormalProject);
        }
        Check("PU1 fallback refuses stored zero against recomputed Epsilon", Throws<InvalidDataException>(() => Subnormal(0, double.Epsilon)));
        Check("PU1 fallback refuses Epsilon against two Epsilon", Throws<InvalidDataException>(() => Subnormal(double.Epsilon, 2 * double.Epsilon)));
        Check("PU1 fallback accepts equal tiny values", Subnormal(double.Epsilon, double.Epsilon).FamilyAttributionSource.Contains("agrees", StringComparison.Ordinal)
            && Subnormal(2 * double.Epsilon, 2 * double.Epsilon).FamilyAttributionSource.Contains("agrees", StringComparison.Ordinal));
    }
}
