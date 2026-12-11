using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FamilyQuant.DeNovo;
using FamilyQuant.Evidence;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    /// <summary>KO1-leak known answers. Species 1001 is withheld. Family 1 (P1) holds twelve peptides whose only homologs,
    /// 9 of 10, are in family 2 (P2), and the two families share PF00001: a leak resting on more than ten sequences, so
    /// the table gives counts. Family 3 (P3) holds one identified peptide with an 8 of 10 homolog and one de novo peptide
    /// with a 9 of 10 homolog, both in family 4 (P4), with no Pfam domain in common: each sequence is listed.</summary>
    private static void LeakDetailTests()
    {
        var random = new Random(20261210);
        const string Residues = "ACDEFGHMNPSTVWY";
        string Peptide() => new(Enumerable.Range(0, 10).Select(_ => Residues[random.Next(Residues.Length)]).ToArray());
        static string Homolog(string peptide, params int[] changed) => new(peptide.Select((c, i) => changed.Contains(i) ? (c == 'W' ? 'Y' : 'W') : c).ToArray());
        var many = new List<string>();
        while (many.Count < 12) { string p = Peptide(); if (!many.Contains(p)) many.Add(p); }
        string identified = Peptide(), deNovo = Peptide();
        static FastaItemExtended Protein(string id, int ox, string genus, int family, string pfam, IEnumerable<string> windows) => new()
        {
            SequenceIdentifier = id,
            Description = "Leak toxin OS=" + genus + " species OX=" + ox.ToString(CultureInfo.InvariantCulture),
            Sequence = "MA" + string.Concat(windows.Select(w => w + "PPPPP")),
            UserID = family,
            Evidence = new ProteinEvidence { Accession = id.Split('|')[1], Pfam = pfam.Split(' ').Select(a => new EvidenceDomain { Accession = a }).ToList() },
        };
        var targets = new List<FastaItemExtended>
        {
            Protein("sp|Q0LK01|P1", 1001, "Genusa", 1, "PF00001", many),
            Protein("sp|Q0LK02|P2", 3001, "Genusb", 2, "PF00001 PF00002", many.Select(p => Homolog(p, 9))),
            Protein("sp|Q0LK03|P3", 1001, "Genusa", 3, "PF00003", new[] { identified, deNovo }),
            Protein("sp|Q0LK04|P4", 3001, "Genusb", 4, "PF00004", new[] { Homolog(identified, 8, 9), Homolog(deNovo, 9) }),
        };
        var curation = new FamilyClusterFile
        {
            MyExtendedFastaItems = targets.Concat(targets.Select(t => new FastaItemExtended
            {
                SequenceIdentifier = SequenceLabels.DecoyPrefix + t.SequenceIdentifier, Description = t.Description,
                Sequence = new string(t.Sequence.Reverse().ToArray()), UserID = t.UserID,
            })).ToList(),
        };
        var rows = new List<QuantRow>();
        int scan = 0;
        void Add(string side, string sequence, double signal)
        {
            foreach (string run in new[] { "leak_run_01.raw", "leak_run_02.raw" })
                rows.Add(new QuantRow { Side = side, Run = run, Scan = ++scan, Charge = 2, PrecursorMz = 700 + scan, Sequence = sequence,
                    IsotopeAreas = new[] { signal }, EnvelopeSum = signal });
        }
        foreach (string p in many) Add(NativeQuantFractions.SideIdentified, p, 10);
        Add(NativeQuantFractions.SideIdentified, identified, 50);
        Add(NativeQuantFractions.SideDeNovo, deNovo, 30);

        WithholdingLadderPlan plan = WithholdingLadder.Plan(curation, 1001, null, "offline");
        // The recorded score tier of a current Quantify: a de novo peptide keeps only its best-scoring proteins, so it is
        // family-unique while its exact protein remains and leaks once that protein is withheld.
        var manifest = new QuantManifest { FamilyMapping = new FamilyMappingProvenance { MinIdentity = Homology.HomologyOptions.DefaultMinIdentity,
            Science = new Homology.HomologyScienceOptions { QueryRole = Homology.HomologyQueryRole.DeNovo,
                ScoreTier = new Homology.HomologyScoreTierOptions { Enabled = true, MaximumPamScoreDrop = 0 } } } };
        WithholdingLadderResult result = WithholdingLadder.Run(rows, manifest, curation, plan);
        var table = WithholdingLadder.Tables(result).Single(t => t.FileName == "leak_detail.csv");
        int Column(string name) => Array.IndexOf(table.Columns.ToArray(), name);
        IReadOnlyList<string>[] Rows(string kind, int step, string rule, int source, int? destination = null) => table.Rows.Where(r => r[Column("row")] == kind
            && r[Column("step")] == step.ToString(CultureInfo.InvariantCulture) && r[Column("rule")] == rule
            && r[Column("source_family_user_id")] == source.ToString(CultureInfo.InvariantCulture)
            && (destination == null || r[Column("destination_family_user_id")] == destination.Value.ToString(CultureInfo.InvariantCulture))).ToArray();
        const string With = "minimum 7 residues", Without = "no minimum";
        Check("KO1-leak the table names every family leaking 1% or more to other families, and only those",
            WithholdingLadder.LeakDetailSources(result).OrderBy(f => f).SequenceEqual(new[] { 1, 3 }),
            string.Join(",", WithholdingLadder.LeakDetailSources(result)));
        var source = Rows("source", 1, With, 1).SingleOrDefault();
        Check("KO1-leak a source row gives the family's full-database share of the measured signal and its leak to other families, under both rules",
            source != null && source[Column("leak_to_other_families_mean")] == "1" && Math.Abs(double.Parse(source[Column("source_full_share_mean")], CultureInfo.InvariantCulture) - .6) < 1e-12
            && Rows("source", 1, Without, 1).Length == 1 && Rows("source", 2, With, 3).Length == 1,
            source == null ? "no source row" : string.Join(",", source));
        var shared = Rows("destination", 1, With, 1, 2).SingleOrDefault();
        Check("KO1-leak a leak to a family with a Pfam domain in common names it; above ten sequences the table gives counts, not a list",
            shared != null && shared[Column("shared_pfam")] == "yes" && shared[Column("shared_pfam_ids")] == "PF00001"
            && shared[Column("distinct_sequences")] == "12" && shared[Column("identified_representatives")] == "24" && shared[Column("de_novo_representatives")] == "0"
            && shared[Column("destination_share_mean")] == "1" && Rows("sequence", 1, With, 1, 2).Length == 0,
            shared == null ? "no destination row" : string.Join(",", shared));
        var apart = Rows("destination", 1, With, 3, 4).SingleOrDefault();
        var listed = Rows("sequence", 1, With, 3, 4);
        string Line(IReadOnlyList<string> r) => r[Column("sequence")] + " " + r[Column("window_length")] + " " + r[Column("identities")] + " " + r[Column("route")] + " "
            + r[Column("destination_accessions")] + " " + r[Column("destination_window")];
        Check("KO1-leak a leak to a family with no domain in common says no; ten sequences or fewer are each listed with window, identities, route and accession",
            apart != null && apart[Column("shared_pfam")] == "no" && apart[Column("shared_pfam_ids")] == "" && apart[Column("distinct_sequences")] == "2"
            && apart[Column("identified_representatives")] == "2" && apart[Column("de_novo_representatives")] == "2"
            && listed.Length == 2
            && listed.Any(r => Line(r) == identified + " 10 8 of 10 identified homology Q0LK04 " + Homolog(identified, 8, 9))
            && listed.Any(r => Line(r) == deNovo + " 10 9 of 10 de novo Q0LK04 " + Homolog(deNovo, 9)),
            string.Join(" | ", listed.Select(Line)));
        Check("KO1-leak the workbook carries the Leak detail sheet and the leak caption points to the table",
            System.Text.Encoding.UTF8.GetString(UnzipEntry(WithholdingLadder.Workbook(result), "xl/workbook.xml")).Contains("name=\"Leak detail\"", StringComparison.Ordinal)
            && WithholdingLadder.LeakCaption(result, new WithholdingFigureUnits(Array.Empty<WithholdingFigureUnit>(), new HashSet<int> { 1, 2, 3, 4 }, "test"),
                _ => new[] { 0, 1, 2, 3 }, f => "F" + f).Contains("detailed in leak_detail.csv", StringComparison.Ordinal));
    }

    private static byte[] UnzipEntry(byte[] zip, string name)
    {
        using var archive = new System.IO.Compression.ZipArchive(new System.IO.MemoryStream(zip));
        using var stream = archive.GetEntry(name)!.Open();
        using var copy = new System.IO.MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
