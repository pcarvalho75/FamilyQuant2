# D154 frozen calibration: LX1-B

**Frozen rule: window identity >= 0.89 for aligned windows of at most ten residues.**
Exact I/L-folded containment is exempt; longer windows are unaffected by this form.
Named constant: `HomologyShortWindowEvidenceDefaults.Minimum`. New Compute records
the rule and embedded evidence; legacy mappings without the field remain OFF.

## Approved source

UniProtKB/Swiss-Prot **2026_04**, taxonomy **2026_04**,
retrieved **2026-12-11T04:37:40.7979451+00:00**. Exact fixed query:

```
(reviewed:true) AND ((keyword:KW-0800) OR (cc_tissue_specificity:"venom gland")) AND NOT (taxonomy_id:8721)
```

Paulo approved the scope before outcomes (M14/M15). UniProt taxonomy verified
Bothrops as genus 8721; its descendants are excluded. Component queries and API
URLs are retained in `request.json` and `source-summary.json`.

| Set | Keyword only | Tissue only | Both | Total |
| --- | ---: | ---: | ---: | ---: |
| Reviewed union | 2962 | 1075 | 4746 | 8783 |
| Single-family targets | 2526 | 873 | 4614 | 8013 |

**8,013 targets, 399 case-insensitive family annotations.** Per-family sizes are
in `family-sizes.csv`. Entry exclusions: no family 756, multiple families 14.
Ambiguous-residue proteins remain targets; 265 ambiguous digest source pairs are
not known sequence answers. Six entries without a genus stay targets but cannot
provide genus-withheld source trials.

Family identity is OrdinalIgnoreCase, matching ReferencePanel/FamilyWorld. One
case-only alias across six entries is retained as data in `FamilyLabelAliases`.
The preliminary unnormalized curve is preserved in `audit-pre-family-case/`,
not used as frozen evidence. Same query, targets, grid and criterion were replayed
offline. No sample-based tuning or refetch was used for that correction.

Trypsin cuts after K/R except before P, lengths 7-25, zero or one missed cleavage.
Cross-family full-protein exact I/L containment removed 171 sequences / 537
source pairs. There are 124,302 source pairs before within-genus deduplication.
Targets, lineages and pairs are retained in `public-input.json.gz`; hashes are in
`source-summary.json`.

## Counting and selection

M16: one case is a distinct I/L peptide/source-genus pair. Withhold the entire
source genus through `WithholdingLadder.Plan`, then attribute against remaining
targets and reversed decoys. Each peptide has total weight one, its outcome the
mean over its source genera; entry multiplicity adds no weight. HR1 minimum is 7,
identity gate 0.8, no score tier, FamilyUnique credit.

The homology-needed population has no exact I/L target match after withholding.
Conditional means average qualifying genera within each peptide, then peptides.
In this dataset each such peptide has one qualifying genus. Exact survivors do
not dilute selection.

**M17 selection:** on homology-needed accepted family-unique credits,
wrong/(same+wrong) <= 1%; maximize same-family recovery over that population.
Shared/unattributed are not accepted credits. Undefined/zero accepted credit or
zero recovery is infeasible. Ties: minimum wrong credit, form order, ascending
minimum. Wrong/all-peptides leakage is reported separately.

| Population | Distinct peptides | Peptide/genus cases |
| --- | ---: | ---: |
| All | 75591 | 81300 |
| Homology needed, selection basis | 70951 | 70951 |

There are 456 folds. Full curves: `curve.csv`, `calibration.json`;
four separate form/population CSVs are included. Grid fixed before public outcomes:
202 PAM floors (-4 to 16 by 0.1, plus 100 control), seven identity floors, and OFF,
each evaluated on both populations.

## Best feasible form comparison

| Form | Minimum | Same | Wrong | Accepted error % | Recovery % |
| --- | ---: | ---: | ---: | ---: | ---: |
| PAM30MS/residue | 8.5 | 4 | 0 | 0.000000 | 0.005638 |
| Identity <=10 | 0.89 | 12780 | 120 | 0.930233 | 18.012431 |

Identity wins by recovery: 12,780 true homology credits versus four at the best
feasible PAM floor. Identity 0.88 fails the strict accepted-error target. The
selected 0.89 floor has non-trivial 18.012431% recovery; no target was relaxed.

## Identity curve, both populations

| Floor | All accepted error % | All recovery % | Homology accepted error % | Homology recovery % |
| --- | ---: | ---: | ---: | ---: |
| OFF | 4.102099 | 26.937113 | 5.171288 | 22.511311 |
| 0.8 | 4.097582 | 26.937113 | 5.165657 | 22.511311 |
| 0.81 | 4.068364 | 26.234208 | 5.169976 | 21.741765 |
| 0.86 | 1.283033 | 25.242688 | 1.677262 | 20.490197 |
| 0.88 | 0.762997 | 24.088450 | 1.016186 | 19.220307 |
| 0.89 | 0.686511 | 22.965300 | 0.930233 | 18.012431 |
| 0.91 | 0.663788 | 21.975103 | 0.914860 | 16.944088 |
| 1 | 0.663788 | 21.975103 | 0.914860 | 16.944088 |

Selected homology row: 12,780 same, 120 wrong, 290 shared, 57,761 unattributed,
closing to 70,951. Wrong/all-peptides leakage is 0.169131%, distinct from selection
error 0.930233%. All-population recovery is 22.965300%, accepted error 0.686511%.

## Repository project impact

Read-only comparison: HR1 minimum 7 versus HR1 plus the frozen rule, identical
stored measured-envelope base and science options. Original input hash unchanged.

- Representatives: 38429; changed candidate sets / unique credits: 637, all de novo.
- Largest noncontaminant mean: family 62, 25.126621456% to 24.459593348%, **-0.667028107 percentage points**.
- Largest individual-run change: -0.837474920 percentage points.

The normal reader refuses the original archive's unrelated legacy concordance
audit lacking precursor-qualified denominators. The diagnostic preserves that
guard and uses a marked analysis copy omitting ONLY that unavailable audit.
Every other archive payload hash matches; no concordance values are used or
reported. No RAW extraction or original-file change. Details and hashes are in
`repository-share-change/`.

## Reproduction and verification

Decompress `public-input.json.gz`, then run offline:

```
FamilyQuant.Tests.exe --calibrate-short-window-evidence input.json fresh-outdir
```

`--rebuild-short-window-source` replays source preparation without fetching again.
Commands never edit frozen constants. `provenance.json` is embedded and copied
with the rule into FamilyMappingProvenance; the constant validates release,
canonical input hash, form and value against it.

Focused mechanism 36/0/0, search equivalence 172/0/0, command coverage 16/0/0.
HR1/default/cache/science/Compute/ladder checks pass. Panel evidence 99/0/0 with
a short permitted TEMP path: a 260-character extracted USEARCH path could not
launch in an earlier attempt. No product guard or skip was added. Release build:
zero warnings and errors.

Preparation corrections retained ambiguous-residue and genus-unplaced entries as
targets and unified case-only annotation aliases using existing family identity.
Pre-normalization evidence is retained for audit. No collaborator files were
opened and no benchmark was used to choose the threshold.
