# Ladder summary from completed results

`--withholding-ladder` writes `ladder_summary.csv` beside its existing tables. To summarize an existing output without another ladder run:

```
FamilyQuant.Tests.exe --ladder-summary <ladder-output-folder> <fresh-outdir>
```

The new command writes the same seven-column CSV and a `summary.json` receipt with input and producer-assembly hashes/version. Its columns are statistic, step, rule, family, value, unit and definition. It only reads native tables; there is no search, taxonomy fetch or attribution. It refuses an existing output directory. Inputs are hashed and checked after reading. Native signed numeric cells retain their values when the spreadsheet guard apostrophe is decoded.

| Statistic | Meaning |
|---|---|
| largest_other_family_leak | Largest defined off-diagonal mean leak across withholding steps under the recorded primary rule. The row identifies step, source and destination UserIDs with labels. It uses the native mean of per-run fractions of the source family's full-database family-unique signal. Self and global buckets are excluded. A supported complete native table with no observed off-diagonal credit establishes zero. |
| genus_recovery_identified_homology | Genus same-family recovery credited by identified homology rescue. Families are pooled within each run, then the available positive-base run fractions are averaged. |
| genus_recovery_identified_contained | Genus same-family recovery credited by the retained-target route with exact I/L-folded containment. |
| genus_recovery_de_novo | Genus same-family recovery credited by the de novo route. |
| genus_recovery_identified_not_contained | The separate retained-target identified route without exact containment. It is retained rather than silently added to the exact route or discarded. |
| hr1_max_delta | Largest absolute HR1-minus-old change across paired, defined native destination-fraction rows over ladder steps. Each rule uses its own full-database family-unique base. Destination and signed direction appear in definition. Missing/unpaired rows are not filled with zero. |
| hr1_full_database_max_delta | Separate largest absolute full-database per-run measured-share change, HR1 against old. |
| wrong_family_rate_before / after | Native all-families pooled wrong-family share at genus for HR1 / the recorded primary. The denominator is full-database family-unique signal, not accepted same-plus-wrong signal. Pooling occurs within each run before the mean. |
| full_database_max_delta | Largest absolute full-database per-run measured-share change, primary against HR1. Named family and global-bucket parts are eligible. Definition retains run, part and signed after-minus-before direction. |

The full-database comparisons read `rule_full_database_by_rule.csv`. The complete primary identity comes from `summary.json` or the unique `after_rule` in `rule_full_database.csv`; conflicting identities are refused. Source family IDs are preserved even when display labels happen to match. No panel-family collapse is inferred from names.

The remaining inputs are `ladder_steps.csv`, `leak_matrix.csv`, `leak_matrix_by_run.csv` and `rule_sensitivity.csv`. A genus is selected by its stored rank, never by assuming a step number or substituting another rank. Missing tables, missing controls, unsupported means and zero denominators give `NA` with an explanation. Malformed CSV or contradictory metadata is refused. Unrelated statistics can still be available when one table is missing.

`--ladder-summary <computed.fqproj> <fresh-outdir>` is accepted as a read-only check. Current projects do not persist counterfactual ladder results: the command reports NA and directs the user to the existing ladder-output folder. It reads archive metadata without hydrating quantitation and never reruns the ladder. Stored taxonomy lineages alone are insufficient to reconstruct its results.

`--test-ladder-summary` includes independent numeric known answers, native ladder/table parity, folder replay, input hashes, signed CSV values, missing data, zero bases, primary-metadata conflicts and culture invariance. It is part of DefaultSuite.
