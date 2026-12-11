# Stored study summary

`FamilyQuant.Tests.exe --study-summary <computed.fqproj> <fresh-outdir> [--top-n <positive integer>]`

This offline command writes `study_summary.csv` and a `summary.json` receipt. The input project is read only, and its SHA-256 is checked after export. The output directory must be new. The default ranking size is five and is stated in both outputs. No search, attribution, study computation, calibration, source-file read or network request occurs.

The CSV has seven columns: statistic, basis, scope, value, unit, source_study and definition. Numeric values retain round-trip precision and use invariant decimal notation. `NA` always includes an explanation in definition. An absent study, stale membership, undefined denominator, incomplete run coverage or undefined CV is never replaced by zero. A completed count may establish a real zero.

The command reads these stored records:

| Record | Statistics and basis |
|---|---|
| Current target memberships | Distinct clustered UserID groups, excluding decoys and contaminant-only groups. This is a database group count, not a gene count. |
| Stored reference panel | Distinct accessions explicitly marked reviewed. Unknown reviewed status makes the exact total unavailable. |
| PeptideSharing | Identified/de novo representative counts; one stored per-run, side, peptidoform and charge representative is one unit. Source-family ownership also supplies reached/shared-only lists and counts when available. |
| FamilyRunShares | Reached candidate families, including shared-only families; positive top-N families and their run-mean and pooled shares; the sum of top-N run means; CV extrema; within-family de novo fractions; per-family de novo percentages of the measured base and their largest contributors. |
| EffectivePanelFamilies | The same family summaries on the separately named stored effective-panel basis, when present and current. Source UserIDs and study-local effective-family IDs are not mixed. |
| FamilyRunShares.Runs | Measured signal as a percentage of recorded RAW TIC for each run, the arithmetic run mean and the separately named pooled ratio. |
| FamilySensitivity | Largest absolute SplitEqually minus FamilyUnique share change in percentage points, within each stored cutoff variant and across those completed comparisons. Both policy shares must have the same positive measured-signal denominator. |
| FamilyWorldResult | Credited residual-signal percentage, its separately named measured-base percentage, known right/landed/total counts and the largest new-family measured-base share where composition rows hold it. |

Top families are ranked by stored mean run shares, with recorded family ID as a deterministic tie breaker. The denominator remains all signal credited to families; excluding contaminants from ranking does not silently renormalize shares. The actual included count can be smaller than N. CV extrema require a defined CV for every selected family. The strongest de novo signal family and the greatest within-family de novo fraction are separate statistics.

Outside-list statistics use current recorded list assignments. Their numerator is signal credited under the stored policy to non-contaminant groups outside every list row, and the denominator is each run's complete measured peptide signal. Conflicting inside/outside assignments remain unavailable. The CSV includes every available run, an arithmetic mean over all runs, and sample SD (n-1) in percentage points. A stored effective-panel study uses its own OutsidePanel slots and denominator. No new split of shared signal occurs.

`--family-world-report` additionally writes `family_world_known_answers.csv`. It retains right, landed and total counts for the selected tag length and every stored alternative. The right/landed percentage is NA when no answer landed. Existing error and composition exports are retained.

`--test-study-summary` uses synthetic completed records, exercises the native project command and the shared FamilyWorld CSV writer, and is included in DefaultSuite. The selected-project producer is excluded from automatic suite execution with that synthetic coverage reason.
