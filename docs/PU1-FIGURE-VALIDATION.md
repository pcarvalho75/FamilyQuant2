# PU1 manuscript figure revision, M3

The later M4 presentation revision supersedes these images; see [PU1-FIGURE2-VALIDATION.md](PU1-FIGURE2-VALIDATION.md). M5's independent numeric corrections are recorded separately in [PU1-FIX-VALIDATION.md](PU1-FIX-VALIDATION.md).

Base: `a8626686`, whose numeric study is under review. This revision changes the drawing, its export helper and documentation. The quantitation engine, stored model and report-table projection are unchanged.

Panel A contains one 100% bar per rule. The protein-unique part is solid, the additional family-unique part is unfilled for protein-unique and tinted for family-unique, and residuals use the fixed shared/unattributed/contaminant greys. Whole-percent direct readings show 42% versus 97% on the same PSM-only base. Six compact lines give means and sample SD to one decimal. Family-only uncertainty comes from paired run differences, including their covariance, rather than subtracting SDs.

Panel B follows `FamilyReportThreshold` and the current report composition unit. The stored complete headline ranking supplies canonical membership when a legacy project has no separate headline bundle. Only listed families and Others are drawn, sorted by PSM-only family-unique share. At 85 mm, the top eight remain named and the rest join Others; source shares are conserved. Excluded/conflicting report groups are not silently relabelled. Panel keys supply abbreviations when available. IDs distinguish duplicate labels only. Nested bars share a family's stored colour and its tint; the right readings are protein-unique / family-unique (% of base) and the ratio of those two means. Below 0.05%, a bound replaces a spurious rounded zero. There is no printed E notation or title/subtitle. `caption.txt` supplies definitions, base, n, SD convention and the full-table reference.

The figure uses only `FamilyColours` and the approved shared `PublicationFigureWriter`. Regular Arial has tabular numeric advance widths; all type is at least 7 pt. Native vector SVG, 300-DPI PNG and PDF are produced at both widths. No independent palette or file renderer was added.

Validation:

- Release build: 0 warnings, 0 errors.
- `--test-peptide-sharing`: 93 passed, 0 failed, including native nested-bar proportions, canonical threshold/Others membership, top-eight conservation, duplicate labels, panel abbreviations, covariance-aware sample SD, caption conventions and read-only export.
- `--test-family-colour-publication`: 15 passed, 0 failed.
- `--test-suite-command-coverage`: 16 passed, 0 failed. The figure-only command is explicitly inventoried; its helper is covered by the default synthetic suite.
- The numeric model and quantitation source files have no diff from `a8626686`.

Reproduction without recomputing the reviewed numbers:

```text
FamilyQuant.Tests/bin/Release/net10.0-windows7.0/FamilyQuant.Tests.exe --peptide-sharing-figure C:/Users/paulo/AppData/Local/Temp/fq2/FQUniq/PU1-final/peptide_sharing.fqproj C:/Users/paulo/AppData/Local/Temp/fq2/FQUniq/PU1-fig-M3
```

This reads the same saved test project, verifies its study/colour provenance, and checks source SHA-256 equality after exporting. It writes `peptide_sharing_175mm.{svg,png,pdf}`, `peptide_sharing_85mm.{svg,png,pdf}` and `caption.txt`. No RAW data is accessed, and the source project and its numeric study are not saved or recomputed.

Build/test/render logs: `M3-final-build.log`, `M3-final-test-*.log`, `M3-final-render.log` under `C:/Users/paulo/AppData/Local/Temp/fq2/FQUniq`. Both actual-project sizes were visually inspected. The 175 mm version has 15 ranked families plus Others; the 85 mm version has eight plus Others. Both PDFs are one page, with no out-of-page text and no printed scientific notation. Measured PDF sizes are 175.01 x 183.81 mm and 85.01 x 158.75 mm, including renderer page rounding. The reviewed source project's unchanged SHA-256 is `30D21D48BAC66229AC9F3FC1A17C8C1099106E7435DA63546C5434D5C96BA9F8`.
