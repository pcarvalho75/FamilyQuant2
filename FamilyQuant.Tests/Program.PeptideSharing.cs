using FamilyQuant.DeNovo;
using System;
using System.Collections.Generic;
using System.Linq;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> PeptideSharingCommands() =>
    [
        new("--test-peptide-sharing", 10, TestCommandPhase.Raw,
            args => args.Contains("--test-peptide-sharing", StringComparer.Ordinal), (_, _) =>
            {
                PeptideSharingTests();
                Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
                return failed == 0 ? 0 : 1;
            }),
    ];

    private static (FamilyClusterFile Project, List<QuantRow> Rows, QuantManifest Manifest) SharingFixture()
    {
        FastaItemExtended P(string id, int family, string sequence) => new()
        { SequenceIdentifier = id, UserID = family, Sequence = sequence };
        var project = new FamilyClusterFile { MyExtendedFastaItems = new()
        {
            P("p1", 1, "AAAAAAAKACDEFGHK"),
            P("p2", 1, "CCCCCCCK"), P("p3", 1, "CCCCCCCK"), P("p4", 1, "CCCCCCCK"),
            P("p5", 1, "DDDDDDDK"), P("p6", 2, "DDDDDDDK"),
            P("Reverse_only", 3, "EEEEEEEK"), P("contaminant_fixture", 4, "FFFFFFFK"),
            P("p7", 1, "MNPQRSTK"), P("p8", 1, "MNPQRSTK"),
        } };
        string[] sequences = { "AAAAAAAK", "CCCCCCCK", "DDDDDDDK", "EEEEEEEK", "FFFFFFFK", "ACDEFGHR", "MNPQRSTR" };
        double[] signals = { 10, 20, 30, 15, 25, 40, 60 };
        var rows = sequences.Select((s, i) => Qr(i < 5 ? "identified" : "denovo", "r1", i + 1, 2, s, signals[i], signals[i])).ToList();
        return (project, rows, new QuantManifest { PerRunTic = new(StringComparer.OrdinalIgnoreCase) { ["r1"] = 1000 } });
    }

    private static void PeptideSharingTests()
    {
        var (project, rows, manifest) = SharingFixture();
        var study = PeptideSharingStudy.Build(rows, manifest, project);
        Check("PU1 retains seven native representatives", study.Representatives.Count == 7);
        int[] expected = { 1, 3, 2, 0, 1, 1, 2 };
        string[] seq = { "AAAAAAAK", "CCCCCCCK", "DDDDDDDK", "EEEEEEEK", "FFFFFFFK", "ACDEFGHR", "MNPQRSTR" };
        for (int i = 0; i < seq.Length; i++)
            Check("PU1 database protein count " + seq[i], study.Representatives.SingleOrDefault(p => p.Sequence == seq[i])?.ProteinCount == expected[i]);
        double? Value(string basis, string metric, string population = "Ion current", int? family = null) => study.Series
            .SingleOrDefault(s => s.Basis == basis && s.Metric == metric && s.Population == population && s.FamilyUserId == family)?.Runs.Single().Fraction;
        Check("PU1 PSM protein-unique is 10%", Value("PSM only", "Protein-unique") == .1);
        Check("PU1 PSM family-unique is 30%", Value("PSM only", "Family-unique") == .3);
        Check("PU1 PSM shared is 30%", Value("PSM only", "Shared between families") == .3);
        Check("PU1 decoy-only is unattributed 15%", Value("PSM only", "Unattributed") == .15);
        Check("PU1 contaminant-only is separate 25%", Value("PSM only", "Contaminants") == .25);
        Check("PU1 combined protein-unique is 25%", Value("PSM and de novo", "Protein-unique") == .25);
        Check("PU1 combined family-unique is 65%", Value("PSM and de novo", "Family-unique") == .65);
        Check("PU1 sharing representatives are 40% and 20%", Value("PSM only", "Multiple proteins", "Representatives") == .4
            && Value("PSM only", "Multiple families", "Representatives") == .2);
        Check("PU1 sharing ion current is 50% and 30%", Value("PSM only", "Multiple proteins") == .5
            && Value("PSM only", "Multiple families") == .3);
        Check("PU1 distinct sequences pool across runs", study.Series.Count(s => s.Population == "Distinct sequences" && s.AcrossRuns) == 2);
        Check("PU1 exact de novo definition recorded", study.Method.Contains(PeptideSharingStudy.DeNovoDefinition, StringComparison.Ordinal));
        Check("PU1 no sample SD for one run", study.Series.All(s => s.SampleSd == null));
        PeptideSharingReportTests(project, rows, manifest, study);
        PeptideSharingProvenanceTests();
        PeptideSharingReviewFixTests();
    }
}
