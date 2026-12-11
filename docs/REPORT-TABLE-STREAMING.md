# Native report table streaming

OOM2 implements D164 option 1 for 2.1.22. Native report CSV producers return `ReportCsvContent`, a repeatable UTF-8 file owned by the export. `ReportCsvBuilder` writes immediately to a private spool. `ReportCsvTable` reads quoted cells incrementally and stores complete rows in `ReportDiskRows`, with 64-bit disk offsets. Ordering, quoting, line endings, missing values and numerical formatting remain the producer's existing choices.

Production exporters use `WriteTo` or `OpenRead`. The compatibility string helpers reject content above 64 MiB; they cannot rebuild a large table as one managed string. Dispose `ReportProjectExport` after consuming it. The UI disposes prepared exports, including when it rebuilds a changed threshold. Private spools use the current TEMP directory and delete on close.

Workbook worksheets are written directly to temporary XML files. Open XML package parts contain only placeholders because System.IO.Packaging otherwise buffers a whole part even with a file-backed package. The canonical ZIP writer substitutes the complete worksheet files and retains the previous package ordering, compression, relationships and timestamps. `WriteStaged` prepares a workbook without committing the caller's report operation. Existing Excel row and cell limits still produce explicit errors.

Sharing tables above 1,000 rows embed only a native summary preview, up to 500 summary rows. The HTML link opens the full unchanged CSV in the companion `<report>_data` folder. The preview retains its original workbook row and column bindings. Standalone sharing bundles link to their adjacent CSV. UI and command report publication stage the native CSVs with the report and restore previous files on publication failure.

Run with an owned TEMP/TMP directory:

```powershell
dotnet build FamilyQuant2.sln -c Release -v q -nologo -nodeReuse:false
FamilyQuant.Tests/bin/Release/net10.0-windows7.0/FamilyQuant.Tests.exe --test-report-table-streaming
FamilyQuant.Tests/bin/Release/net10.0-windows7.0/FamilyQuant.Tests.exe --test-report-table-streaming --scale
FamilyQuant.Tests/bin/Release/net10.0-windows7.0/FamilyQuant.Tests.exe --test-suite-command-coverage
```

The ordinary fixture is enrolled in DefaultSuite and the command inventory. It checks exact UTF-8 bytes, quoted newlines, split surrogate pairs, disk row replay, cancellation, BOM retention, malformed input, workbook byte parity, source-bound HTML summaries, delivered CSV links and publication rollback. The scale option uses the native analytics producer with 300,000 complete 17-cell rows. An independently specified former-emitter row supplies the expected SHA-256. The test then parses every native row, writes the full workbook and reads every worksheet row and sequence back.

Synthetic scale evidence on this implementation:

| Measurement | Result |
| --- | --- |
| Native CSV bytes / ASCII characters | 2,473,800,197 |
| SHA-256 | `2417015B79CEFB3E274D980BCD98BD85E49502A1718AD02607703689776FAFDB` |
| Parsed row disk bytes | 2,475,300,000 |
| Workbook rows, excluding header | 300,000 |
| Workbook file bytes | 22,012,807 |
| Summary HTML bytes | 310,369 |
| Peak working set | 111,280,128 bytes |
| Complete scale fixture wall time | 68.335 seconds |

Both small and scale fixtures passed 19 checks. A separate synthetic comparison of the prior compiled tree and this branch retained all 34 CSVs and the workbook byte for byte. Existing stored-results, layout, HTML data/export, workbook, table-sheet, sharing and attribution-cache checks retained their counts. The source-census-cache command has the same two cache-mode assertion failures before and after this change, with its native CSV and workbook parity checks passing. Those existing cache assertions were retained.
