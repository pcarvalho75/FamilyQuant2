using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace FamilyQuant.Report;

/// <summary>Counts read from the stored summary, including every stored tag-length alternative.</summary>
public static class FamilyWorldKnownAnswersCsv
{
    public static string Build(FamilyWorldSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var text = new StringBuilder("minimum_tag_length,right,landed,total,right_of_landed_percent,world_release,world_sha256,definition\n");
        foreach (var row in new[] { summary }.Concat(summary.Lengths ?? new()).GroupBy(s => s.MinimumTagLength)
            .Select(g => g.First()).OrderBy(s => s.MinimumTagLength))
        {
            bool valid = row.KnownRight >= 0 && row.KnownLanded >= row.KnownRight && row.KnownPairs >= row.KnownLanded;
            string Count(int value) => valid ? value.ToString(CultureInfo.InvariantCulture) : "NA";
            text.AppendJoin(',', new[] { row.MinimumTagLength.ToString(CultureInfo.InvariantCulture), Count(row.KnownRight), Count(row.KnownLanded), Count(row.KnownPairs),
                valid && row.KnownLanded > 0 ? (100d * row.KnownRight / row.KnownLanded).ToString("R", CultureInfo.InvariantCulture) : "NA",
                row.WorldRelease, row.WorldFingerprint, valid ? "Stored known-answer tag/identified-sequence pairs; total includes pairs that did not land; rate unavailable when none landed."
                    : "Unavailable: stored known-answer counts are inconsistent." }.Select(CsvFormatting.AlwaysQuoted)).Append('\n');
        }
        return text.ToString();
    }
}
