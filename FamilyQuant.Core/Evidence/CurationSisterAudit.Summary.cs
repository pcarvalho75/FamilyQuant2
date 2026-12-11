using FamilyQuant.Report;
using Microsoft.VisualBasic.FileIO;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace FamilyQuant.Evidence;

public static partial class CurationSisterAudit
{
    private const string UniProtJoinVerdict = "every member with a UniProt family carries the row's";
    private const string DomainJoinVerdict = "no member carries a UniProt family";
    private const string DomainJoinSupport = "; every member with a listed domain supports the row alone, with no domain another row owns";

    public static StudySummaryRow DomainOnlyJoinSummary(SisterResolution resolution)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        return DomainOnlyJoinSummary(resolution.Families.Select(f => (f.Family, f.Row, f.Reason)));
    }

    private static StudySummaryRow DomainOnlyJoinSummary(IEnumerable<(int Family, string Row, string Reason)> values, string? problem = null)
    {
        int count = 0;
        var seen = new HashSet<int>();
        foreach (var value in values)
        {
            if (!seen.Add(value.Family) || value.Family < 0 || string.IsNullOrWhiteSpace(value.Row))
                problem ??= "a moved family ID is duplicate, invalid or has no list row.";
            if (value.Reason == DomainJoinVerdict + DomainJoinSupport) count++;
            else if (value.Reason != UniProtJoinVerdict && value.Reason != UniProtJoinVerdict + DomainJoinSupport
                && value.Reason != UniProtJoinVerdict + "; no member carries a listed domain")
                problem ??= "a stored reason is not a recognized completed native same-type join verdict.";
        }
        const string definition = "Count of moved-family records accepted solely by listed-domain support with no member carrying a UniProt family; includes holders that stay in place, counts families rather than proteins, and does not rerun grouping.";
        return new("domain_only_joined_families", "Stored sister-family joins", "all",
            problem == null ? count.ToString(CultureInfo.InvariantCulture) : "NA", "families", "sister_families_moved.csv.reason",
            definition + (problem == null ? "" : " Unavailable: " + problem));
    }

    public static StudySummaryRow ReadDomainOnlyJoinSummary(string movedFamiliesCsv)
    {
        using var csv = new TextFieldParser(movedFamiliesCsv) { HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = false };
        csv.SetDelimiters(",");
        var values = new List<(int Family, string Row, string Reason)>();
        string? problem = null;
        try
        {
            string[]? headers = csv.ReadFields();
            string[] required = { "family_user_id", "row", "members", "reason" };
            if (headers == null || headers.Distinct(StringComparer.Ordinal).Count() != headers.Length || required.Any(h => !headers.Contains(h, StringComparer.Ordinal)))
                problem = "the native moved-family CSV header is absent, duplicate or lacks a required column.";
            else
            {
                int id = Array.IndexOf(headers, "family_user_id"), row = Array.IndexOf(headers, "row"), reason = Array.IndexOf(headers, "reason"), members = Array.IndexOf(headers, "members");
                while (!csv.EndOfData)
                {
                    string[]? fields = csv.ReadFields();
                    if (fields == null || fields.Length != headers.Length
                        || !int.TryParse(fields[id], NumberStyles.None, CultureInfo.InvariantCulture, out int family)
                        || !int.TryParse(fields[members], NumberStyles.None, CultureInfo.InvariantCulture, out int proteins) || proteins <= 0)
                    {
                        problem = "a moved-family CSV row has an invalid width, ID or member count.";
                        break;
                    }
                    values.Add((family, fields[row], fields[reason]));
                }
            }
        }
        catch (MalformedLineException)
        {
            problem = "the moved-family CSV contains malformed quoted fields.";
        }
        return DomainOnlyJoinSummary(values, problem);
    }
}
