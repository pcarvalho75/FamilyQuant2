# PU1 manuscript figure revision, M8

Parent: the isolated M6/M7 tolerance correction `6f7e7c61`. This revision changes only the figure layout, its tests and documentation. Quantitation, model, attribution-parity and table code are unchanged.

The three residual labels are now one right-aligned stack above A's bar end. Each uses a short horizontal leg and a vertical leg. Rightmost segments are labelled first, avoiding crossed leader legs. The long diagonal fan is gone. Any nonzero assignment-conflict residual remains separately labelled under the same layout.

The family-name column is derived from the longest wrapped label using Arial advance proportions and a bounded wrapping area. It is not a fixed-width column. Panel abbreviations and other short labels shrink the column, moving both A and B left together. Long Latin fallback names wrap at spaces; a word is split only when the word itself exceeds the available width. No font rendering/UI dependency was added to Core.

All prior M4 styling, >1% cutoff, Others conservation, top-eight limit, hatching, direct labels, headers, axis title and caption definitions remain. No data, rule, colour assignment or displayed reading changes.

Checks:

- Release build: **0 warnings, 0 errors**.
- `--test-peptide-sharing`: **139 passed, 0 failed**, including the requested subnormal parity cases and all conflict/tooltip checks, plus stacked anchors, orthogonal leader geometry, label-dependent origin shifts and intact-word wrapping.
- Shared publication command: **15 passed**; suite command coverage: **16 passed**.
- Figure generation is read-only against the same `PU1-M5-fixed/peptide_sharing.fqproj` test project, whose SHA-256 is checked unchanged.

Reproduction:

```text
FamilyQuant.Tests/bin/Release/net10.0-windows7.0/FamilyQuant.Tests.exe --peptide-sharing-figure C:/Users/paulo/AppData/Local/Temp/fq2/FQUniq/PU1-M5-fixed/peptide_sharing.fqproj C:/Users/paulo/AppData/Local/Temp/fq2/FQUniq/PU1-fig3
```

Both 85 and 175 mm outputs include SVG retaining vector text, 300-DPI PNG and PDF from the approved shared writer, plus `caption.txt`. Both sizes were visually checked after preserving intact words. Each PDF has one page, no out-of-page text and no printed E notation; measured dimensions are 175.01 x 147.83 mm and 85.01 x 154.18 mm. The caption is byte-identical to the preceding figure. The source project's unchanged SHA-256 is `668188016437F987E0A013814F9D93FB50F09EA4CA025AF32ABAC77A7FDA33D5`. Logs under the worker TEMP root are `M8-final-build.log`, `M8-final-test.log`, `M8-test-family-colour-publication.log`, `M8-test-suite-command-coverage.log`, and `M8-final-render.log`.
