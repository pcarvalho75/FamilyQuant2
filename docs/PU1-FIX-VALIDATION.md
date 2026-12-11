# PU1 review fixes, M5

Review: `D:/FamilyQuant-wt/revk/reviews/PU1.md`, FQRevK rejection of `a8626686`. These three fixes are isolated from M4's unfinished figure layout.

1. Assignment conflicts use the canonical headline classifier in both identity and collapsed panel units. Under the existing family-unique allocation, singleton conflict credit is counted once in an explicit `assignment conflicts` overall row and a separate family-table row. Conflict IDs have no ordinary family PU/FU/ratio rows and never enter Others. Multiple-family candidates, including a conflicted candidate, remain in the existing shared bucket. Method, Help, native report caption and publication caption state this treatment. Five display buckets close to 100.000000%.
2. Legacy fallback uses **refusal** on disagreement. Recomputed per-family/run family-unique envelope signal is compared with the stored table, including zero/absent families and all recorded runs. Following the M6/M7 re-review correction, zero against any nonzero value is always a disagreement. Nonzero values use normalized relative difference at `1e-10`, with no absolute floor or underflowing tolerance product. Refusal reports the largest absolute difference, stored/recomputed values, run and affected family IDs, then requests a fresh Quantify. Different membership, incomplete rows, nonfinite data or a legacy allocation policy that cannot verify family-unique parity also refuse. If no stored run-share table exists, the output says so. The method records supplied/reused/recomputed attribution and the actual parity outcome; it does not claim reuse after recomputation.
3. Base and Rows selects, both expanders and every column header now have explanatory hover help. Native browser checks assert nonempty help on all these elements, in desktop/mobile and light/dark captures.

Study format 2 records conflict IDs and prevents old PU1 studies from silently retaining the rejected treatment. Refreshing the study works on a copy as before; it does not alter the source project or read RAW data. Failed fallback verification is atomic with respect to the prior stored study.

Known-answer conflict fixture: four identified representatives, total envelope 100. A conflicted source family owns 20 + 10 singleton signal; a 50-unit peptide reaches that conflict and a normal family; the remaining 20 is normal and protein-unique. Both source and collapsed panel units yield PU 20%, FU 20%, shared 50%, assignment conflicts 30%, unattributed/contaminants zero. The explicit five-way closure and removal of ordinary conflict rows are checked on both PU1 bases, and conflict IDs are absent from figure families/Others.

The changed-options fixture stores a 100%-identity mapping with 10 units of family-unique signal, then forces fallback at the legacy 80% defaults. The recomputed mapping is shared, so the study refuses with a 10-unit discrepancy and family 1 named. The same mismatch at 1e-12 signal scale still refuses. Matching mappings and small relative rounding noise pass with an explicit parity record. Old study formats refuse reporting.

Validation:

- Release build: **0 warnings, 0 errors**.
- `--test-peptide-sharing`: **115 passed, 0 failed, 0 skipped**.
- 21 regression commands: **616 passed, 0 failed, 0 skipped**, including family, effective panel, contaminants, HTML/number trace, Word, workbook, inventory, native quantitation stages/storage, membership, names, publication writer, panel headline, Help and fresh Compute progress.
- Fresh `--test-compute-progress`: **42 passed**, including stored scientific-byte preservation.
- Worker logs: `M5-final-build.log`, `M5-final-test.log`, `M5-test-*.log`, `M5-legacy-refresh.log` under `C:/Users/paulo/AppData/Local/Temp/fq2/FQUniq`.
- Refreshed legacy fixture copy and outputs: `PU1-M5-fixed` under the same TEMP root. The no-table legacy case explicitly records that signal parity could not be compared; this case does not claim reuse.

M4's saved patch is `M4-before-M5.patch` with a full source backup in the worker TEMP root. It is restored only after this isolated fix commit and READY receipt.

M6/M7 subnormal correction: the requested zero/Epsilon and Epsilon/two-Epsilon cases reproduced two failures with the old absolute floor (129 passed, 2 failed). Explicit zero/nonzero disagreement plus normalized nonzero relative difference removes that floor without underflowing the tolerance product. The completed focused run has 131 passed, 0 failed, including equality at Epsilon and twice Epsilon; command coverage has 16 passed. Release build has 0 warnings/errors. Logs are `M6-red-*` and `M6-green-*` under the same worker TEMP root. Conflict, tooltip and drawing code are unchanged by this narrow correction.
