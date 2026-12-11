# PU1 manuscript figure revision, M4

The later M8 layout revision supersedes these images; see [PU1-FIGURE3-VALIDATION.md](PU1-FIGURE3-VALIDATION.md). M6/M7's separate tolerance correction is recorded in [PU1-FIX-VALIDATION.md](PU1-FIX-VALIDATION.md).

Parent: isolated M5 review-fix commit `07ce3481`. M4's interrupted drawing patch was restored and reconciled with the corrected assignment-conflict bucket. No quantitation engine, stored model or native table code changes in this revision.

All eight requested changes:

1. The protein-unique bar's discarded family-only increment is filled light grey with diagonal hatching. On the test project it reads `55% discarded: shared among proteins`; the other rule reads `+55% family-only`.
2. The shared, unattributed and contaminant parts have direct leader labels above the top bar, using computed one-decimal values. An additional conflict label is retained when such signal exists. The legend is removed.
3. Means/sample SD are in `caption.txt` and the tables, not a block under A. SD below 0.05 percentage points is bounded as `± <0.1`, including exact zero, rather than printed `± 0.0`.
4. A and B bars have exactly the same left origin; geometry tests check this at both sizes.
5. Right-hand column headers name `protein-unique / family-unique (%)` and `kept by protein-unique`, wrapped to fit 85 mm.
6. The x-axis title is `% of identified peptide ion current`.
7. Named rows are canonical report headline families whose unrounded PSM-only family-unique mean exceeds 1%. Others retains the remaining eligible signal. The 85 mm version is capped at eight, or fewer when fewer qualify. The stored report threshold and all numeric tables remain unchanged. Both sizes show eight named families plus Others on the supplied dataset.
8. Ratios for named families use primary ink; only the Others aggregate stays neutral.

The caption's base, uniqueness definitions, n and sample-SD convention remain, including M5's explicit assignment-conflict treatment. The additional family-only SD is still computed from paired run differences and covariance. Source colours and their tints use FamilyColours; both vector formats and 300-DPI PNG use the approved shared writer. All fonts remain regular Arial at 7 pt or larger with tabular numerals. No title/subtitle, bold type or printed E notation was introduced.

Validation: `--test-peptide-sharing` **128 passed, 0 failed**; `--test-family-colour-publication` **15 passed**; `--test-suite-command-coverage` **16 passed**. Release build: **0 warnings, 0 errors**. M5's 21 regression commands remain recorded separately as 616 passing assertions. New figure tests cover hatching, direct increment/residual labels, origin alignment, headers/axis, primary ink, display cutoff/conservation and caption SD bounds, as well as all existing numeric review-fix cases.

Data source: `C:/Users/paulo/AppData/Local/Temp/fq2/FQUniq/PU1-M5-fixed/peptide_sharing.fqproj`, the refreshed copy of the same test project used in the previous figure rounds. Its 1,674 original numeric CSV rows match the original project; M5 added explicit zero-conflict rows and provenance. The read-only command verifies source SHA-256 equality and does not recompute or save the study.

Reproduction, using a new output directory:

```text
FamilyQuant.Tests/bin/Release/net10.0-windows7.0/FamilyQuant.Tests.exe --peptide-sharing-figure C:/Users/paulo/AppData/Local/Temp/fq2/FQUniq/PU1-M5-fixed/peptide_sharing.fqproj C:/Users/paulo/AppData/Local/Temp/fq2/FQUniq/PU1-fig2
```

Outputs are `peptide_sharing_{175,85}mm.{svg,png,pdf}` and `caption.txt`. Both sizes were visually inspected. The final SVGs are byte-identical to the inspected drafts. Both PDFs have one page, no out-of-page text and no printed scientific notation; measured dimensions are 175.01 x 137.92 mm and 85.01 x 154.18 mm, including renderer rounding. The caption contains no `± 0.0` SD readings. The source project's unchanged SHA-256 is `668188016437F987E0A013814F9D93FB50F09EA4CA025AF32ABAC77A7FDA33D5`. Logs under the worker TEMP root use the `M4-` prefix.
