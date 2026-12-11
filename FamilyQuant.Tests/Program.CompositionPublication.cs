using FamilyQuant.DeNovo;
using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> CompositionPublicationCommands() =>
    [new("--test-composition-figure", 10, TestCommandPhase.Raw,
        args => args.Length > 0 && args[0] == "--test-composition-figure", (_, _) =>
        {
            CompositionPublicationTests(Path.Combine(Path.GetTempPath(), "FamilyQuant.Tests"));
            Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
            return failed == 0 ? 0 : 1;
        })];

    private static (FamilyClusterFile Project, QuantManifest Manifest, List<QuantRow> Rows, PeptideFamilyAttribution Mapping) CompositionPublicationFixture()
    {
        var project = new FamilyClusterFile { MyExtendedFastaItems = new() };
        string[] ids = { "ACDEFGHIK", "FGHIKLMNP", "HIKLMNPQR", "KLMNPQRST", "MNPQRSTVW" };
        string[] dn = { "LMNPQRSTV", "QRSTVWYAC", "STVWYACDE", "VWYACDEFG", "YACDEFGHI" };
        string[] names = { "Alpha enzyme (ALP)", "Beta enzyme (BET)", "Gamma enzyme (GAM)", "Delta enzyme (DEL)", "Synthetic contaminant (CON)" };
        for (int id = 1; id <= 5; id++) project.MyExtendedFastaItems.Add(new FastaItemExtended
        { UserID = id, SequenceIdentifier = id == 5 ? SequenceLabels.ContaminantPrefix + "synthetic" : "synthetic-" + id,
            Sequence = ids[id - 1] + "AAA" + dn[id - 1] + (id <= 2 ? "DDEEFFGGK" : ""), Description = names[id - 1] });
        project.MyExtendedFastaItems.Add(new FastaItemExtended { UserID = 99, SequenceIdentifier = SequenceLabels.DecoyPrefix + "synthetic",
            Sequence = "CCHHMMWWK", Description = "Synthetic reversed control" });
        string hash = FamilyStudyMembership.Fingerprint(project);
        double[][] shares = { new[] { .5, .4, .3 }, new[] { .2, .3, .4 }, new[] { .1, .05, 0 }, new[] { .1, .15, .2 }, new[] { .1, .1, .1 } };
        var rows = new List<QuantRow>();
        void Add(int run, string side, string sequence, double signal)
        {
            double mz = 400 + rows.Count * 20;
            rows.Add(new QuantRow { Run = "run" + (run + 1), Side = side, Sequence = sequence, Scan = rows.Count + 1,
                Charge = 2, PrecursorMz = mz, IsotopeAreas = new[] { signal, 0d, 0, 0, 0, 0 }, EnvelopeSum = signal });
        }
        for (int run = 0; run < 3; run++)
        {
            for (int family = 0; family < 5; family++)
            {
                double signal = shares[family][run] * (run + 1) * 100;
                double identified = signal * (.6 - run * .1);
                Add(run, NativeQuantFractions.SideIdentified, ids[family], identified);
                Add(run, NativeQuantFractions.SideDeNovo, dn[family], signal - identified);
            }
            Add(run, NativeQuantFractions.SideIdentified, "DDEEFFGGK", (run + 1) * 40);
            Add(run, NativeQuantFractions.SideIdentified, "CCHHMMWWK", (run + 1) * 60);
        }
        var mapping = FamilyEnvelopeQuant.BuildAttributionFromCuration(rows, project, new Homology.HomologyOptions { MinIdentity = 1, BestScoreOnly = true });
        var attribution = FamilyEnvelopeQuant.AttributePeptides(FamilyEnvelopeQuant.PreparePeptides(rows), mapping);
        var manifest = new QuantManifest { FamilyRunShares = FamilyCompositionStudy.BuildRunShares(attribution) };
        manifest.FamilyRunShares.MembershipSha256 = hash;
        return (project, manifest, rows, mapping);
    }

    private static void CompositionPublicationTests(string workDir)
    {
        string folder = Path.Combine(workDir, "composition-publication"); Directory.CreateDirectory(folder);
        Section("COMP1 stored composition packet known answers");
        var fixture = CompositionPublicationFixture();
        var packet = CompositionFigureData.Build(fixture.Project, fixture.Manifest, 2);
        Check("COMP1 keeps the three stored run names", packet.Runs.SequenceEqual(new[] { "run1", "run2", "run3" }));
        Check("COMP1 top two plus Others plus contaminants", packet.Rows.Count == 4);
        var alpha = packet.Rows.SingleOrDefault(row => row.FamilyIds.SequenceEqual(new[] { 1 }));
        Check("COMP1 arithmetic family mean is40percent rather than pooled36.6667percent", alpha?.Mean is double mean && Math.Abs(mean - .4) < 1e-12);
        Check("COMP1 family sample SD and CV use stored run shares", alpha?.SampleSd is double sd && Math.Abs(sd - .1) < 1e-12
            && alpha.Cv is double cv && Math.Abs(cv - .25) < 1e-12);
        Check("COMP1 identified/de novo split averages the side shares per run", alpha?.IdentifiedMean is double id && Math.Abs(id - (0.3 + .2 + .12) / 3) < 1e-12
            && alpha.DeNovoMean is double dn && Math.Abs(dn - (.2 + .2 + .18) / 3) < 1e-12);
        var others = packet.Rows.SingleOrDefault(row => row.Kind == "Others");
        Check("COMP1 anticorrelated Others members have20percent mean and zero aggregate SD", others?.Mean is double other && Math.Abs(other - .2) < 1e-12
            && others.SampleSd is double otherSd && Math.Abs(otherSd) < 1e-12);
        Check("COMP1 native assigned denominator keeps contaminants as own10percent row", packet.Rows.SingleOrDefault(row => row.Kind == "Contaminants")?.Mean is double contaminant
            && Math.Abs(contaminant - .1) < 1e-12 && packet.Rows.Sum(row => row.Mean ?? 0) is double total && Math.Abs(total - 1) < 1e-12);
        Check("COMP1 CV data includes all five families", packet.AllFamilies.Count == 5);
        Check("COMP1 missing PU1 makes all closure readings unavailable with reasons", packet.Closure.Count >= 5
            && packet.Closure.Take(5).All(row => row.Mean == null && row.Reason.Length > 0));
        Check("COMP1 assignment conflicts stay explicit even when closure input is absent", packet.Closure.Any(row => row.Key == PeptideSharingStudy.AssignmentConflicts));
        string decoy = Path.Combine(folder, "decoy-check.txt");
        string summary = "SEPro AllPSMs naming a decoy: decoy only 3, mixed 1; FDRResult ReversedSpectra 3, TotalSpectra 100\n"
            + "How FamilyQuant handled them (class | spectrum-row family mapping | credited representative | identified quant row):\n"
            + "     3  decoy only | unattributed | credited | quant row\n"
            + "  credited representative signal, decoy only, unattributed: 360.0\n"
            + "decoy-only count equals ReversedSpectra: yes; decoy-only PSMs reaching a family: 0\n";
        File.WriteAllText(decoy, summary, new UTF8Encoding(false));
        var decoded = CompositionFigureInputs.ReadDecoys(decoy);
        Check("COMP1 decoy summary retains global PSM counts without inventing per-run current", decoded.DecoyOnlyPsms == 3 && decoded.MixedPsms == 1 && decoded.TotalSpectra == 100);
        File.WriteAllText(decoy, summary.Replace("reaching a family: 0", "reaching a family: 1"), new UTF8Encoding(false));
        bool refused = false;
        try { CompositionFigureInputs.ReadDecoys(decoy); } catch (InvalidDataException) { refused = true; }
        Check("COMP1 refuses a decoy-check family leak", refused);
        File.WriteAllText(decoy, summary, new UTF8Encoding(false));
        CompositionPublicationExportTests(folder, summary);
    }
}
