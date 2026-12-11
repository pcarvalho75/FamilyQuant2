using System;
using System.Collections.Generic;
using System.Linq;
using FamilyQuant.DeNovo;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> TerminalMarkerTestCommands() =>
    [
        new("--test-terminal-markers", 100, TestCommandPhase.Raw, args => args is ["--test-terminal-markers"], (_, _) =>
        {
            TerminalMarkerTests();
            Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
            return failed == 0 ? 0 : 1;
        }),
    ];

    /// <summary>NT1: PatternLab writes an N-terminal modification as "n[mass]" before the first residue and a C-terminal
    /// one as "c[mass]" after the last. The sequence normalizer drops these markers and keeps the residues; a real
    /// asparagine or cysteine, and every other annotation, keep their meaning.</summary>
    private static void TerminalMarkerTests()
    {
        Section("NT1 terminal-modification markers in the sequence normalizer");
        Check("NT1 an N-terminal marker is not read as an asparagine",
            DeNovoReconciler.NormalizeSequence("n[42.0106]PEPTIDEK") == "PEPTLDEK"
            && DeNovoReconciler.NormalizeSequence("n[57.0215]HC[57.0215]YQNK") == "HCYQNK",
            DeNovoReconciler.NormalizeSequence("n[42.0106]PEPTIDEK"));
        Check("NT1 a C-terminal marker is not read as a cysteine",
            DeNovoReconciler.NormalizeSequence("PEPTIDEKc[0.9840]") == "PEPTLDEK" && DeNovoReconciler.NormalizeSequence("n(42.0106)PEPKc(-0.9840)") == "PEPK");
        Check("NT1 markers inside SEPro flanking residues are dropped with the flanks' rule unchanged",
            DeNovoReconciler.NormalizeSequence("K.n[42.0106]SIPEK.A") == "SLPEK" && DeNovoReconciler.NormalizeSequence("K.n[42.0106]SIPEK.?") == string.Empty);
        Check("NT1 the PTM-only normalization without I/L folding drops the markers too",
            DeNovoReconciler.NormalizeSequenceIgnoringPtm("n[42.0106]SIPEKc[1]", foldIsoleucineLeucine: false) == "SIPEK");
        Check("NT1 a real asparagine or cysteine, a modified one, and other letters keep their meaning",
            DeNovoReconciler.NormalizeSequence("NPEPTIDE") == "NPEPTLDE" && DeNovoReconciler.NormalizeSequence("N[0.9840]PEP") == "NPEP"
            && DeNovoReconciler.NormalizeSequence("PEPC[57.0215]") == "PEPC" && DeNovoReconciler.NormalizeSequence("nPEP") == "NPEP"
            && DeNovoReconciler.NormalizeSequence("PEPc[57.0215]TIDE") == "PEPCTLDE" && DeNovoReconciler.NormalizeSequence("pepTIDE") == "PEPTLDE");
        Check("NT1 a PEAKS N-terminal modification and the PatternLab marker denote the same peptide",
            DeNovoReconciler.SequencesEquivalent("(+42.01)PEPTIDEK", "n[42.0106]PEPTIDEK")
            && DeNovoReconciler.SequencesEqualIgnoringPtm("(+42.01)SIPEK", "n[42.0106]SIPEK"));
        Check("NT1 the normalizer agrees with the measurement's marker removal on every form",
            new[] { "n[42.0106]PEPTIDEK", "K.n[57.0215]HYQNK.E", "PEPKc[1]", "NPEP", "N[0.98]PEP", "PEPc[1]TIDE", "nPEP", "(+42.01)PEP" }
                .All(s => DeNovoReconciler.NormalizeSequence(s) == DeNovoReconciler.NormalizeSequence(WithoutTerminalMarkers(s))));

        // The family attribution reaches the protein containing the residues, by containment.
        var curation = new FamilyClusterFile
        {
            MyExtendedFastaItems = new List<FastaItemExtended>
            {
                new() { SequenceIdentifier = "sp|NT0001|CONTAIN", Description = "Containing toxin OS=Genusa speciesa OX=1001", Sequence = "MAKWPEPTIDEKGGHHHH", UserID = 1 },
                new() { SequenceIdentifier = "sp|NT0002|HOMOLOG", Description = "Homolog toxin OS=Genusa speciesa OX=1001", Sequence = "MANPEPTIDEKSSWWWW", UserID = 2 },
            },
        };
        var rows = new[] { new QuantRow { Side = NativeQuantFractions.SideIdentified, Run = "nt_01.raw", Scan = 1, Charge = 2,
            PrecursorMz = 500, Sequence = "n[42.0106]PEPTIDEK", IsotopeAreas = new[] { 10.0, 5.0 }, EnvelopeSum = 15 } };
        PeptideFamilyAttribution attribution = FamilyEnvelopeQuant.BuildAttributionFromCuration(rows, curation);
        Check("NT1 an N-terminally modified identified peptide reaches every protein containing its residues",
            attribution.IdentifiedBySequence.TryGetValue("PEPTLDEK", out IReadOnlyList<int>? families) && families.SequenceEqual(new[] { 1, 2 })
            && !attribution.IdentifiedBySequence.ContainsKey("NPEPTLDEK"),
            string.Join(";", attribution.IdentifiedBySequence.Select(p => p.Key + "=" + string.Join(",", p.Value))));
    }
}
