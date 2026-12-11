# Release checks

The quick suite is the no-argument `FamilyQuant.Tests` executable, as enrolled by
`DefaultSuite` in `FamilyQuant.Tests/Program.cs` and described in `TEST-COMMANDS.md`.
It does not replace real-data gates or the full feature-ledger release check.

Build from the intended checkout:

```powershell
dotnet build FamilyQuant2.sln -c Release -v q -nologo -nodeReuse:false
```

Require zero warnings and zero errors. Give each suite process its own fresh `TEMP`
and `TMP`, set `DOTNET_PROCESSOR_COUNT=4`, and write logs to an authorized location.
The desk launcher's no-argument entry can be run directly when its log destination
is outside the worker's data scope. This scoped ENV1 invocation explicitly defers
receipt currency:

```powershell
$env:DOTNET_PROCESSOR_COUNT = '4'
$suiteTemp = 'C:/Users/paulo/AppData/Local/Temp/fq2/FQUniq/ENV1/quick-' + [Guid]::NewGuid().ToString('N')
New-Item -ItemType Directory -Path $suiteTemp | Out-Null
$env:TEMP = $suiteTemp
$env:TMP = $suiteTemp
$env:FAMILYQUANT_LEDGER_RECEIPTS = 'release-only'
& ./FamilyQuant.Tests/bin/Release/net10.0-windows7.0/FamilyQuant.Tests.exe
```

For an unrestricted release gate, receipt validation must be enabled by unsetting
`FAMILYQUANT_LEDGER_RECEIPTS`, after arranging authorized evidence access. The ENV1
diagnostic runs below explicitly used the existing
`FAMILYQUANT_LEDGER_RECEIPTS=release-only` mode to obey the mission's data boundary.
This is a disclosed omission, not a receipt waiver or a full release pass.

## ENV1 diagnosis on Windows 11 build 26300

Base: `3fdb0849`. Branch: `fq/v2121-env`. The measured WPF DPI scale is 1.5 in both
axes. Requesting `Left=Top=-30000` DIPs means -45000 physical pixels. Windows clamps
the native top-left to `-32768,-32768`; WPF then reports
`-21845.333333333332,-21845.333333333332`. The native rectangles remain offscreen.
The measured windows have `ShowActivated=False`, `ShowInTaskbar=False`,
`IsActive=False`, and are not the foreground window. This is a test-coordinate
assumption, not a missing Help artifact or an activation defect.

Baseline quick result: `===== 13532 passed, 13 failed, 19 skipped =====` (exit 1).
The log contains 15 FAIL lines because two failures occur inside child fixtures;
their nonzero exits are checked by the parent suite. Seventeen skips are the
ordinary no-real-data omissions; two are the explicit receipt-currency omissions.

| Check and baseline log line | Cause (file:line) | Class | Fix or reason |
| --- | --- | --- | --- |
| Dark nonmodal, Dark modal, Light nonmodal, Light modal proof window stays offscreen without activation or a taskbar entry (15261, 15265, 15269, 15273) | `FamilyQuant.Tests/Program.QuantifyClose.cs:30`; former exact-coordinate comparison after Close | (a) | Capture actual native placement before Close, retain activation and taskbar checks. Focused 16 passed, 0 failed. |
| the proof window neither activates nor enters the taskbar (16007) | `FamilyQuant.Tests/Program.ShellProofWindows.cs:20`; former exact-coordinate comparison after Show | (a) | Before HWND creation require requested coordinates. Afterwards require the actual native right and bottom edges below -10000, plus manual placement and isolation flags. A negative check rejects a window outside that margin while still offscreen. Focused 4 passed, 0 failed. |
| R4c fixture copied inputs unchanged and native window remains offscreen (16117) | `FamilyQuant.Tests/Program.TaskOrderRegression.cs:226` calls the same placement predicate | (a) | Same native-placement fix; input hashes and inactivity requirements retained. Focused 22 passed, 0 failed. |
| Y10 native Help click requests one release and opens owned result (16179) | `FamilyQuant.Tests/Program.UpdateCheck.cs:115` calls the same placement predicate | (a) | The request count was 1 and the owned result contained the fixture release. Same native-placement fix; no product update change. Focused 96 passed, 0 failed. |
| native update fixture propagates its worker exit status (16218) | `FamilyQuant.Tests/Program.cs:689` propagates Y10's child failure | (a) | The corrected Y10 assertion removes the child failure. Exit propagation remains mandatory. |
| prefix literals occur only in SequenceLabels (1360, 10935, child 15989); native feedback fixture propagates its worker exit status (15992) | `FamilyQuant.Core/Quantitation/PeptideSharingStudy.cs:23`, `FamilyQuant.Core/Report/PeptideSharingPublication.cs:290`; prose duplicated the decoy prefix | (b) | Use `SequenceLabels.DecoyPrefix`. Emitted method and caption text is identical. Clustering/prefix command: 44 passed, 0 failed. |
| KO1 an identified peptide the database never contained exactly is routed by its full-database targets, and counted (10681) | `FamilyQuant.Tests/Program.WithholdingLadder.cs:387`; fixture expected 10 exact matches after NT1 made the terminally modified peptide an exact match | (a) | Assert the normalized terminally modified sequence and expect 11 of 12 exact matches. Routing assertions remain. Focused 34 passed, 0 failed. |
| the Results screen offers its Top N selector and shared Export action (10990) | `FamilyQuant.Tests/Program.UiLayout.Explanations.cs:154`; stale count of two controls | (a) | Assert all three named controls, including the published-composition comparison action. Focused 175 passed, 0 failed. |
| UI colors use tokens/palette with protected export-only PresentationFigures.cs as the one listed exception (11144) | `FamilyQuant.Tests/Program.UiColors.cs:83`; new palette declaration was unrecognized and new report/preview code held literals | (a), (b) | Recognize the project-owned `FamilyColours` palette; centralize publication/preview colors in `FamilyQuant.Core/Report/PublicationPalette.cs:6`. Values unchanged; the protected file is untouched. Palette 8 passed, PU1 139 passed, reference comparison 70 passed, all 0 failed. |
| feature ledger receipt currency (explicitly SKIPPED in this diagnosis) | `FamilyQuant.Tests/FeatureLedgerEvidence.cs:91` hashes referenced artifacts; `Program.FeatureLedger.cs:39` discloses explicit deferral | (c) candidate; unverified, approval pending | Repository metadata identifies 265 currently VERIFIED receipt references into mission-restricted evidence. No artifacts, directory listings, or existence checks were accessed. Missing/deleted artifacts are not established. See the boundary below. |

## Receipt boundary and remaining release gates

No automatic environment skip or environment waiver was added. The existing
ordinal mode check in `FamilyQuant.Tests/FeatureLedger.cs:290` skips two ordinary
suite receipt-currency checks only when
`FAMILYQUANT_LEDGER_RECEIPTS` equals `release-only`. Each reports SKIPPED with the
mode and the requirement for full-gate validation. Every other quick ledger guard
still runs. `--feature-ledger-release-check` continues to load and check receipts
regardless of that variable; do not run it against restricted evidence during
this worker mission.

The repository-only audit found 265 of 1,950 current VERIFIED receipt references
whose declared evidence intersects the restricted data boundary. Receipt IDs,
without artifact or run-folder paths, are recorded in
`C:/Users/paulo/AppData/Local/Temp/fq2/FQUniq/ENV1/verified-restricted-receipt-ids.txt`.
This does not prove missing files, obsolete receipts, or an unfixable environment
failure. The desk must arrange authorized current evidence verification; any
category (c) release disposition requires Paulo's explicit approval later. No
pinned ledger row was edited and no receipt was fabricated or reclassified.

The separate, safe `--feature-ledger-release-check --guard-only` reports
`disposition errors=0; D90 entries not OPEN=0`, but fails because the ledger still
contains 3,400 OPEN rows (`VERIFIED=1950`). It explicitly omits receipt currency
and native checks. That existing release-closure gate is not waived by a green
quick suite or by this ENV1 work.

Local diagnostic logs, builds, focused command results, and the before/after quick
logs are under `C:/Users/paulo/AppData/Local/Temp/fq2/FQUniq/ENV1`. These are worker
diagnostics, not new retained release receipts. No private run paths are included
in this report.

## ENV1 final verification

Final quick result at code commit `9866806c`:
`===== 13546 passed, 0 failed, 19 skipped =====` (exit 0). The same CPU limit,
fresh TEMP isolation, and explicit receipt mode were used before and after.
Both native feedback and update child processes exit 0. The existing 13 parent
failures now pass, and the new isolation-margin negative check adds one pass.
The 19 skips remain the 17 ordinary real-data omissions and two disclosed receipt
checks. This is not an unrestricted release-gate pass.

Focused commands all pass with zero skips: `--test-shell-proof-windows` 4,
`--test-quantify-close` 16, `--test-task-order` 22, `--test-update-check` 96,
`--test-clustering-improvements` 44, `--test-withholding-ladder` 34,
`--test-curation-layout` 175, `--test-ui-colors` 8, `--test-peptide-sharing` 139,
`--test-reference-comparison` 70, and `--test-suite-command-coverage` 16.
Release builds report zero warnings and zero errors. No new command was added.

The fixes are separate commits: `eaa80292` native proof assertions, `8c548af6`
canonical prefix text, `412cd831` NT1 fixture expectation, `902909f8` Results
inventory, and `9866806c` publication palette centralization. Scientific
quantitation algorithms, fixed color values, pinned ledger rows, and the protected
`PresentationFigures.cs` remain unchanged.
