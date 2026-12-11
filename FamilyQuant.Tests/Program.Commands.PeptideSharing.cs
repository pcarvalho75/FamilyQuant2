using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FamilyQuant.Report;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> PeptideSharingExportCommands() =>
    [
        new("--peptide-sharing", 10, TestCommandPhase.Raw,
            args => args.Length > 0 && args[0] == "--peptide-sharing", (args, _) =>
            {
                if (args.Length != 3) throw new ArgumentException("Usage: --peptide-sharing <computed-project.fqproj> <outdir>");
                PeptideSharingExport(args[1], args[2]);
                return 0;
            }),
        new("--peptide-sharing-figure", 10, TestCommandPhase.Raw,
            args => args.Length > 0 && args[0] == "--peptide-sharing-figure", (args, _) =>
            {
                if (args.Length != 3) throw new ArgumentException("Usage: --peptide-sharing-figure <project-with-stored-study.fqproj> <new-outdir>");
                PeptideSharingFigureExport(args[1], args[2]);
                return 0;
            }),
    ];

    private static void PeptideSharingFigureExport(string input, string outputDirectory)
    {
        input = Path.GetFullPath(input); outputDirectory = Path.GetFullPath(outputDirectory);
        string before = FileFingerprint.Sha256(input);
        var (curation, rows, manifest) = ProjectStore.ReadFqproj(input);
        var study = manifest.PeptideSharing ?? throw new InvalidDataException("Compute and save the peptide-sharing study before drawing its publication figure.");
        PeptideSharingStudy.RequireCurrent(study, rows, curation);
        if (curation.FamilyColours == null || study.ColourRanking.Any(rank => !curation.FamilyColours.ByFamily.ContainsKey(rank.Key)))
            throw new InvalidDataException("Save the peptide-sharing project copy with its complete family colours before drawing the figure.");
        var publication = PeptideSharingPublication.Write(study, curation, outputDirectory, manifest);
        if (FileFingerprint.Sha256(input) != before) throw new InvalidOperationException("The publication figure export changed its source project.");
        foreach (var figure in publication) Console.WriteLine("Publication figure: " + figure.Svg + "; " + figure.Png + "; " + figure.Pdf);
        if (publication.Count > 0) Console.WriteLine("Caption: " + Path.Combine(outputDirectory, "caption.txt"));
        else Console.WriteLine("Publication figure unavailable: the PSM-only measured envelope base is zero.");
    }

    private static void PeptideSharingExport(string input, string outputDirectory)
    {
        input = Path.GetFullPath(input); outputDirectory = Path.GetFullPath(outputDirectory);
        string copy = Path.Combine(outputDirectory, "peptide_sharing.fqproj");
        if (!string.Equals(Path.GetExtension(input), ".fqproj", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Peptide sharing needs a computed .fqproj project.");
        if (string.Equals(input, copy, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("The study copy must differ from the input project.");
        string before = FileFingerprint.Sha256(input);
        Directory.CreateDirectory(outputDirectory);
        File.Copy(input, copy, overwrite: true);
        var (curation, rows, manifest) = ProjectStore.ReadFqproj(copy);
        if (rows.Count == 0) throw new InvalidDataException("The project has no stored computed quantitation.");
        PeptideSharingStudy.Store(manifest, rows, curation);
        ProjectStore.WriteFqproj(copy, curation, rows, manifest);
        PeptideSharingReport.Write(manifest.PeptideSharing!, curation, outputDirectory);
        string figures = Path.Combine(outputDirectory, "publication_figures");
        for (int suffix = 2; Directory.Exists(figures); suffix++) figures = Path.Combine(outputDirectory, "publication_figures_" + suffix);
        var publication = PeptideSharingPublication.Write(manifest.PeptideSharing!, curation, figures, manifest);
        if (FileFingerprint.Sha256(input) != before) throw new InvalidOperationException("Peptide sharing changed the input project.");
        Console.WriteLine("Study copy: " + copy);
        Console.WriteLine(manifest.PeptideSharing!.Method);
        Console.WriteLine(manifest.PeptideSharing.DeNovoHitSource);
        Console.WriteLine(manifest.PeptideSharing.FamilyAttributionSource);
        Console.WriteLine("Outputs: peptide_sharing.csv, peptide_sharing_provenance.csv, peptide_sharing.docx, peptide_sharing_supplement.xlsx, peptide_sharing.html");
        foreach (var figure in publication) Console.WriteLine("Publication figure: " + figure.Svg + "; " + figure.Png + "; " + figure.Pdf);
        if (publication.Count == 0) Console.WriteLine("Publication figure unavailable: the PSM-only measured envelope base is zero.");
    }
}
