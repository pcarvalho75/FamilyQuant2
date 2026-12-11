# D154 public calibration preparation

Paulo approved Swiss-Prot in desk messages M14/M15. The request was fixed before
the first outcome sweep: reviewed entries with keyword KW-0800 OR tissue
specificity "venom gland", excluding taxonomy 8721. UniProt's own taxonomy client
verified 8721 as genus Bothrops. Both component queries are recorded to measure
route membership exactly rather than infer it with a local text matcher.

Source: UniProtKB/Swiss-Prot, release **2026_04**; taxonomy release **2026_04**.
The exact query, retrieval date, component URLs, per-family sizes, exclusions and
snapshot hashes are in `source-summary.json`; the complete prepared targets,
lineages and source-peptide pairs are retained in `public-input.json.gz`.

| Set | Keyword only | Tissue only | Both | Total |
| --- | ---: | ---: | ---: | ---: |
| Returned reviewed union | 2962 | 1075 | 4746 | 8783 |
| Single-family target set | 2526 | 873 | 4614 | 8013 |

Entry exclusions: 756 have no family annotation; 14 have multiple annotations.
No protein was discarded merely because its sequence has ambiguous residues.
All 8,013 labelled entries remain targets. Six lack a recorded genus and cannot
provide genus-withheld source trials; they remain unplaced targets under the
existing ladder code. Of the theoretical digest source pairs, 265 contain
ambiguous residues and cannot be known sequence answers.

Cross-family exact containment is checked against the full retained protein
sequences with `CompositionPeptideIndex`, I/L folded. It removed 178 distinct
peptide sequences, or 565 source-peptide pairs. The prepared data retains
124,274 source-entry/peptide pairs representing 75,584 distinct I/L sequences;
48,690 pairs repeat a sequence within the same true family.

The fixed protocol digests after K/R except before P, lengths 7-25, zero or one
missed cleavage. It uses no collaborator input. Two initial preparations were
quarantined before any outcome sweep because validation found entry-retention
mistakes; neither was used to select or freeze a value. The retained snapshot
corrects both and is the only current candidate calibration input.

`grid.json` fixes the sweep before outcomes: PAM30MS per aligned residue from
-4 to 16 in 0.1 increments, plus 100 as an exact-only feasibility control;
identity floors 0.8, 0.81, 0.86, 0.88, 0.89, 0.91 and 1 distinguish all acceptance
classes for lengths 7-10 at the 0.8 gate. HR1's minimum is 7. Selection requires
leak <= 1%, then maximum same-family recovery, with tie handling stated in the
grid and harness method. No value is selected from preliminary counts.

## Pending counting-unit decision

The source is approved, but "each peptide once" needs an explicit rule for the
48,690 same-family duplicate source pairs, especially those spanning genera.
Source-entry/peptide pairs give each source its own genus holdout. Global distinct
sequences require either a predefined representative source or aggregation over
source genera. The desk was asked in R15 before any outcome calculation; an
asynchronous clarification was also submitted. No counting policy is inferred
from measured recovery, and no global value is frozen while this is unresolved.

The compressed input retains every source pair so any approved interpretation
can be applied without a new fetch. Its grids match `grid.json`. The mechanism is
usable with explicit configured rules; the production default remains OFF until
the calibrated constant and corresponding evidence record are frozen.
