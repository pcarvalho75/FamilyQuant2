using FamilyQuant.Evidence;
using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> SisterMovesSummaryCommands() =>
    [new("--sister-moves-summary", 100, TestCommandPhase.Raw,
        args => args.Length > 0 && args[0] == "--sister-moves-summary", (args, _) => SisterMovesSummaryCommand(args))];

    private static int SisterMovesSummaryCommand(string[] args)
    {
        if (args.Length != 3) throw new ArgumentException("Use --sister-moves-summary <sister_families_moved.csv> <fresh-outdir>.");
        string input = Path.GetFullPath(args[1]), output = Path.GetFullPath(args[2]);
        if (File.Exists(output) || Directory.Exists(output)) throw new IOException("Choose a fresh output directory.");
        string hash = FileFingerprint.Sha256(input);
        var summary = CurationSisterAudit.ReadDomainOnlyJoinSummary(input);
        if (FileFingerprint.Sha256(input) != hash) throw new IOException("The input move list changed during summary.");
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output, "sister_moves_summary.csv"), StudySummary.BuildCsv(new[] { summary }), new UTF8Encoding(false));
        string text = "Domain-only joined families: " + summary.Value + "\n" + summary.Definition + "\n";
        File.WriteAllText(Path.Combine(output, "summary.txt"), text, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(output, "summary.json"), JsonSerializer.Serialize(new
        {
            Input = input, InputSha256 = hash, Statistic = summary,
            Method = "Read-only arithmetic over native stored move records; no project, grouping or attribution is recomputed.",
            CoreAssemblySha256 = FileFingerprint.Sha256(typeof(CurationSisterAudit).Assembly.Location),
        }, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        if (FileFingerprint.Sha256(input) != hash) throw new IOException("The input move list changed during export.");
        Console.Write(text);
        return 0;
    }

    private static void SisterMovesSummaryTests(string input, string directory)
    {
        string hash = FileFingerprint.Sha256(input), output = Path.Combine(directory, Guid.NewGuid().ToString("N") + "-moves-summary");
        SisterMovesSummaryCommand(new[] { "--sister-moves-summary", input, output });
        Check("STAT2 read-only move summary counts two domain-only families without joining again",
            File.ReadAllText(Path.Combine(output, "summary.txt")).Contains("Domain-only joined families: 2", StringComparison.Ordinal)
            && FileFingerprint.Sha256(input) == hash);
        Check("STAT2 move summary records its exact input hash and refuses overwrite",
            File.ReadAllText(Path.Combine(output, "summary.json")).Contains(hash, StringComparison.Ordinal)
            && Throws<IOException>(() => SisterMovesSummaryCommand(new[] { "--sister-moves-summary", input, output })));
        string edge = Path.Combine(directory, Guid.NewGuid().ToString("N") + "-moves.csv");
        string native = File.ReadAllText(input);
        File.WriteAllText(edge, native + native[(native.LastIndexOf('\n', native.TrimEnd().Length - 1) + 1)..]);
        var duplicate = CurationSisterAudit.ReadDomainOnlyJoinSummary(edge);
        Check("STAT2 duplicate moved-family records are NA rather than double counted", duplicate.Value == "NA"
            && duplicate.Definition.Contains("Unavailable:", StringComparison.Ordinal));
        File.WriteAllText(edge, "family_user_id,row,members,reason\n1,row,3,unrecognized future reason\n");
        Check("STAT2 unknown move reasons are NA rather than zero", CurationSisterAudit.ReadDomainOnlyJoinSummary(edge).Value == "NA");
        File.WriteAllText(edge, "family_user_id,row,members,reason\n");
        Check("STAT2 a complete empty moved-family table establishes real zero", CurationSisterAudit.ReadDomainOnlyJoinSummary(edge).Value == "0");
        File.WriteAllText(edge, "");
        Check("STAT2 an absent move-list header gives NA with a reason", CurationSisterAudit.ReadDomainOnlyJoinSummary(edge) is { Value: "NA" } empty
            && empty.Definition.Contains("Unavailable:", StringComparison.Ordinal));
        File.WriteAllText(edge, "family_user_id,row,members,reason\n1,row,3\n");
        Check("STAT2 truncated moved-family records give NA instead of partial counts", CurationSisterAudit.ReadDomainOnlyJoinSummary(edge).Value == "NA");
        File.WriteAllText(edge, "family_user_id,row,members,reason,reason\n");
        Check("STAT2 duplicate CSV headers cannot imply zero joins", CurationSisterAudit.ReadDomainOnlyJoinSummary(edge).Value == "NA");
    }
}
