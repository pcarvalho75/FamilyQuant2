using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> ReportSupplementExcelCommandTable() =>
    [new("--test-report-supplement-excel", 433, TestCommandPhase.Raw,
        args => args.Length == 2 && args[0] == "--test-report-supplement-excel", (args, _) => ReportSupplementExcel(args[1]))];

    [DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId")]
    private static extern uint ReportExcelProcess(nint window, out uint process);

    private static void ReleaseReportExcel(object? value)
    {
        if (value != null && Marshal.IsComObject(value)) Marshal.FinalReleaseComObject(value);
    }

    private static (object[,]? Cells, bool Literal) ReportExcelCells(object sheetsObject, string name)
    {
        object? sheetObject = null, rangeObject = null;
        try
        {
            sheetObject = (object)((dynamic)sheetsObject).Item[name];
            rangeObject = (object)((dynamic)sheetObject).UsedRange;
            dynamic range = rangeObject;
            return (range.Value2 as object[,], range.HasFormula is bool formula && !formula);
        }
        finally { ReleaseReportExcel(rangeObject); ReleaseReportExcel(sheetObject); }
    }

    private static bool ReportExcelEqual(object[,]? matrix, IReadOnlyList<IReadOnlyList<string>> expected)
    {
        if (matrix == null || matrix.GetLength(0) != expected.Count || matrix.GetLength(1) != expected[0].Count) return false;
        for (int row = 0; row < expected.Count; row++)
            for (int column = 0; column < expected[row].Count; column++)
                if (!string.Equals(Convert.ToString(matrix.GetValue(row + matrix.GetLowerBound(0), column + matrix.GetLowerBound(1)), CultureInfo.InvariantCulture) ?? "",
                    expected[row][column], StringComparison.Ordinal)) return false;
        return true;
    }

    private static int ReportSupplementExcel(string output)
    {
        var type = Type.GetTypeFromProgID("Excel.Application");
        Check("native Excel is available for supplement validation", type != null);
        if (type == null) return 1;
        var fixture = SupplementFixture();
        // J41 (3998ca39) intentionally replaced declared joined lists with count/references and
        // owner-keyed long sheets. The ZIP check adopted that contract; this native validator did not.
        // Keep exact scalar/formula/hash checks and validate every added native list cell as well.
        var listSheets = fixture.Sheets.SelectMany(sheet => ReportListSheets.ForTable(sheet.Table, sheet.OwnerSectionId, sheet.Name)).ToArray();
        var hashes = new Dictionary<string, string>();
        object? applicationObject = null, booksObject = null;
        uint processId = 0;
        bool ownsApplication = false;
        try
        {
            applicationObject = Activator.CreateInstance(type)!;
            dynamic application = applicationObject;
            application.Visible = false; application.DisplayAlerts = false; application.AutomationSecurity = 3;
            booksObject = (object)application.Workbooks;
            dynamic books = booksObject;
            if ((int)books.Count != 0) throw new InvalidOperationException("The Excel validation instance is not empty; existing workbooks were left alone.");
            ownsApplication = true;
            ReportExcelProcess((nint)(int)application.Hwnd, out processId);
            Console.WriteLine("Owned hidden Excel validation process: " + processId.ToString(CultureInfo.InvariantCulture));
            foreach (string culture in new[] { "pt-BR", "en-US" })
            {
                string path = Path.GetFullPath(Path.Combine(output, "synthetic_supplement-" + culture + ".xlsx"));
                hashes[path] = FileFingerprint.Sha256(path);
                object? bookObject = null, sheetsObject = null;
                try
                {
                    bookObject = (object)books.Open(Filename: path, UpdateLinks: 0, ReadOnly: true,
                        IgnoreReadOnlyRecommended: true, AddToMru: false, CorruptLoad: 0);
                    dynamic book = bookObject;
                    Check("Excel opens " + culture + " workbook normally and read-only", (bool)book.ReadOnly && (int)book.FileFormat == 51);
                    sheetsObject = (object)book.Worksheets;
                    dynamic sheets = sheetsObject;
                    Check("Excel sees every expected supplement sheet under " + culture, (int)sheets.Count == fixture.Sheets.Length + listSheets.Length + 1);
                    var contents = ReportExcelCells(sheetsObject, "Contents");
                    string SheetName(string title)
                    {
                        var matrix = contents.Cells ?? throw new InvalidDataException("Excel did not retain the Contents table.");
                        var names = new List<string>();
                        for (int row = matrix.GetLowerBound(0) + 1; row <= matrix.GetUpperBound(0); row++)
                            if (string.Equals(Convert.ToString(matrix.GetValue(row, matrix.GetLowerBound(1) + 2), CultureInfo.InvariantCulture), title, StringComparison.Ordinal))
                                names.Add(Convert.ToString(matrix.GetValue(row, matrix.GetLowerBound(1)), CultureInfo.InvariantCulture) ?? "");
                        return names.Single();
                    }
                    foreach (var expectedSheet in fixture.Sheets)
                    {
                        var expected = new[] { expectedSheet.Table.Columns.ToArray() }.Concat(expectedSheet.Table.Rows.Select(row => row.ToArray())).ToArray();
                        foreach (var column in expectedSheet.Table.ListColumns)
                        {
                            string name = SheetName(expectedSheet.Table.Title + " - " + column.Name + " items");
                            for (int row = 0; row < column.Items.Count; row++)
                                expected[row + 1][column.ColumnIndex] = column.Items[row].Count.ToString(CultureInfo.InvariantCulture) + " items; sheet '" + name + "'";
                        }
                        var actual = ReportExcelCells(sheetsObject, expectedSheet.Name);
                        Check("Excel main cells retain native scalars and declared list references: " + expectedSheet.Name + " / " + culture, ReportExcelEqual(actual.Cells, expected));
                        Check("Excel treats source formula-looking text as literal: " + expectedSheet.Name + " / " + culture, actual.Literal);
                    }
                    foreach (var list in listSheets)
                    {
                        var actual = ReportExcelCells(sheetsObject, SheetName(list.Table.Title));
                        var expected = new[] { list.Table.Columns }.Concat(list.Table.Rows).ToArray();
                        Check("Excel list cells retain exact native items and owners: " + list.Table.Title + " / " + culture, ReportExcelEqual(actual.Cells, expected));
                        Check("Excel treats list items as literal: " + list.Table.Title + " / " + culture, actual.Literal);
                    }
                }
                finally
                {
                    if (bookObject != null) ((dynamic)bookObject).Close(false);
                    ReleaseReportExcel(sheetsObject); ReleaseReportExcel(bookObject);
                }
            }
        }
        finally
        {
            if (applicationObject != null && ownsApplication) ((dynamic)applicationObject).Quit();
            ReleaseReportExcel(booksObject); ReleaseReportExcel(applicationObject);
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); GC.WaitForPendingFinalizers();
            if (ownsApplication && processId != 0)
            {
                try
                {
                    using var process = Process.GetProcessById((int)processId);
                    bool stopped = process.WaitForExit(20000);
                    Check("the owned Excel validation process exits", stopped);
                    if (!stopped) { process.Kill(); process.WaitForExit(); }
                }
                catch (ArgumentException) { Check("the owned Excel validation process exits", true); }
            }
        }
        Check("native Excel validation leaves both generated workbook bytes unchanged", hashes.Count == 2 && hashes.All(pair => FileFingerprint.Sha256(pair.Key) == pair.Value));
        Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
        return failed == 0 ? 0 : 1;
    }
}
