using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> CompositionExportCommands() =>
    [new("--composition-figure", 10, TestCommandPhase.Raw,
        args => args.Length > 0 && args[0] == "--composition-figure", (args, _) =>
        { CompositionFigureExport(args); return 0; })];

    private static void CompositionFigureExport(string[] args)
    {
        const string usage = "Usage: --composition-figure <computed.fqproj> <fresh-outdir> [--pu1 <PU1-output-folder>] [--cf1-moves <moves.csv>] [--decoys <decoy-check-summary>] [--top <N>] [--title <panel A title>]";
        if (args.Length < 3) throw new ArgumentException(usage);
        string input = Path.GetFullPath(args[1]), output = Path.GetFullPath(args[2]);
        if (!string.Equals(Path.GetExtension(input), ".fqproj", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException(usage);
        string? pu1 = null, moves = null, decoys = null, title = null; int topN = 10;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 3; i < args.Length; i += 2)
        {
            if (i + 1 >= args.Length || !seen.Add(args[i])) throw new ArgumentException(usage);
            switch (args[i])
            {
                case "--pu1": pu1 = args[i + 1]; break;
                case "--cf1-moves": moves = args[i + 1]; break;
                case "--decoys": decoys = args[i + 1]; break;
                case "--title": title = args[i + 1]; break;
                case "--top":
                    if (!int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out topN) || topN < 1 || topN > 100)
                        throw new ArgumentException("Top N must be 1 to 100. " + usage);
                    break;
                default: throw new ArgumentException(usage);
            }
        }
        if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any()) throw new IOException("Choose a fresh composition output directory.");
        string before = FileFingerprint.Sha256(input);
        var (project, rows, manifest) = ProjectStore.ReadFqproj(input);
        if (rows.Count == 0) throw new InvalidDataException("The project has no stored computed quantitation.");
        var sources = CompositionFigureInputs.Read(project, rows, manifest, pu1, moves, decoys,
            new CompositionInputReceipt("Project", input, before, "Read"));
        var packet = CompositionFigureData.Build(project, manifest, topN, sources);
        var figures = CompositionPublicationExport.Write(packet, output, title);
        if (FileFingerprint.Sha256(input) != before) throw new InvalidOperationException("Composition export changed its input project.");
        Console.WriteLine("Composition tables: closure.csv, cv.csv, composition_tables.xlsx");
        Console.WriteLine("Input hashes and availability: input_sources.csv; ownership exclusions: ownership_counts.csv");
        foreach (var figure in figures) Console.WriteLine("Composition figure: " + figure.Svg + "; " + figure.Png + "; " + figure.Pdf);
        foreach (var notice in packet.Notices) Console.WriteLine(notice);
    }
}
