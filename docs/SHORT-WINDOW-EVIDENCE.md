# Homology hit evidence (LX1-B, D154)

`HomologyOptions.ShortWindowEvidence` is one nullable rule object. Null means OFF,
including a project reopened without that recorded field. `Form` selects either
`Pam30MsPerResidue` (reported full-window PAM30MS score divided by aligned length)
or `ShortWindowIdentity` (reported window identity, only for lengths at most ten).
`Minimum` is a finite configured floor. The identity floor must lie in [0, 1].
Exact I/L-folded containment is exempt from either form.

Acceptance happens before target-decoy competition, best-score selection and hit
cuts in `HomologySearch`. The identified and de novo `SearchCuration` paths, and
the withholding ladder's direct search after source targets are removed, use that
engine. HR1's minimum homology length is separate and still applies. Candidate
rejection can empty either side of competition without causing an invalid Max
operation. A rejected high-scoring decoy cannot suppress an eligible target.

Options cloning, family mapping provenance, method checks, spectrum-family
rejoins, study fingerprints and the hits cache carry the rule. Cache keys append
the rule only when configured, preserving OFF keys. Calibration evidence can be
stored with the rule: source/release/query/date, family and route sizes, input
hash, criterion, full curve and the selected form/value. Its copied record cannot
silently disagree with the numeric rule. Legacy reopening does not activate the
new default on old mappings.

## Known-answer command

```
FamilyQuant.Tests.exe --calibrate-short-window-evidence input.json fresh-outdir
```

The JSON input is `ShortWindowCalibrationInput`: labelled target proteins
(`Id`, `Family`, `TaxonId`, `Sequence`), `TaxonLineageCache` lineages, and known
peptides (`Sequence`, `SourceProtein`). Every known answer must be contained in
its source, I/L folded, and its source must have the selected rank in its stored
lineage. Evaluation deduplicates I/L peptide/source-rank cases, averages source
ranks within each distinct peptide, and then averages distinct peptides (M16). Targets with ambiguous residues or without a chosen-rank lineage remain
targets; they do not create invented known-answer source peptides. Duplicate
source/sequence pairs and malformed data fail rather than supplying new truth.

The supported rank is species, genus (default), or subfamily, matching the
program's existing ladder. `WithholdingLadder.Plan` chooses each fold and removes
the source's entire recorded rank. The harness does not fetch or infer taxonomy.
It uses the ladder's lost-target route: identity gate 0.8 by default, every
accepted target after conservative target-decoy competition, no score tier,
family-unique credit. HR1's minimum is 7 by default. These settings and the grids
are input fields and are kept with the result.

Target and reversed-decoy candidate windows are each scored once, separately so
neither side is prematurely suppressed. Per-fold masking removes source-rank
targets and corresponding decoys, then invokes the same acceptance/competition
function as production. It does not filter an already competed or truncated hit
list. The synthetic fixture checks known answers against the direct ladder route.

Output: `input.json`, `calibration.json`, `curve.csv`, `selection.json`,
`folds.json`, and `method.txt`. Both curves include OFF: all distinct peptides, and the homology-needed
subset with no exact target match after withholding. Each gives distinct-peptide
and peptide/rank-pair counts, wrong/all-peptides leakage, accepted-credit error,
recovery and weighted outcome counts. M17 selection uses ONLY the homology-needed
subset: wrong/(same+wrong) accepted family-unique credits <= 1%, maximizing
same-family recovery. Shared/unattributed are not accepted credits. Zero accepted
credit or zero recovery is infeasible. Ties use minimum wrong credit, form order
and ascending minimum. OFF is context, not a candidate. No feasible value writes a null selection
and returns exit 2. Successful selection returns 0. These outputs do not edit a
project, change the defaults, or freeze a value by themselves.

## Approved public source preparation

```
FamilyQuant.Tests.exe --prepare-short-window-calibration request.json fresh-outdir
```

The approval request supplies an exact reviewed union query, its two component
queries, and an excluded genus identifier/name. The loader reuses
`ReferencePanelFetcher`, its evidence parser/UniProt transport, and the ladder's
taxonomy client. It verifies the excluded genus, consistent releases, complete
query counts, and exact union membership. Query membership supplies keyword-only,
tissue-only and both-route sizes. No second biological text matcher assigns the
routes or families.

Family labels come only from UniProt annotations. Entries without a single
family label are excluded and counted. Other labelled targets remain in the
search set. Known-answer sources require recorded genus lineages. Trypsin cuts
after K/R except before P; both termini are included; peptides are 7-25 residues
with at most one missed cleavage. Ambiguous digest sequences are counted and
cannot become known answers. Full-protein exact I/L containment in another family
disqualifies a peptide, even when that other copy is not itself tryptic.

The fixed D154 request, grid, retained source, full curves and embedded
provenance are in `calibration/LX1-B/`. The frozen new-Compute default is an
identity floor of **0.89 for windows of at most ten residues**. At lengths 7-9
this admits only exact identity; at length 10 it permits 9 of 10 identities.
Longer windows are unaffected by this form. Exact I/L containment is exempt.
Legacy stored mappings without the field stay OFF. See the calibration README
for the independent 2026_04 public source, accepted-error criterion and results.

## Stored-project comparison

```
FamilyQuant.Tests.exe --short-window-share-change computed.fqproj fresh-outdir
```

After a value is frozen, this reads the project without changing its bytes. It
compares HR1 (stored de novo minimum length, else 7) with HR1 plus the frozen rule,
keeping stored science options and the measured peptide base identical. It writes
family per-run and mean percentage-point changes plus changed candidate-family
sets and family-unique credit classifications. It reports both the largest mean
change excluding contaminant-only families and the largest per-run change.

Synthetic coverage: `--test-short-window-evidence`, enrolled in `DefaultSuite`
and the command inventory, covers both forms, exact containment, target-decoy
ordering, empty accepted sets, replay/cache isolation, known-answer withholding,
output closure/selection, irreducible exact leak, stub source responses, tryptic
digestion, target retention, share comparison and `EvidenceRuleGuard`.

## Verification of the mechanism

Red-first at HR1 base: the new focused test failed (0 passed, 1 failed) before the
optional member existed. Final focused tests: 36 passed, 0 failed, 0 skipped.
This includes the K/Q-equivalent containment-shortcut edge: a nonliteral gate hit
cannot bypass evidence acceptance or suppress literal containment. The shortcut
remains unchanged when the rule is OFF.

Adjacent checks all pass with zero skips: HR1 12, default migration 17, existing
hits-cache checks 29, search equivalence 172, score tier 20, decoy gate 10, tag gate
70, panel evidence and name guard 99, native Compute 44, withholding ladder 51,
and command coverage 16. Release build: zero warnings and zero errors. These are
mechanism checks; they do not establish a frozen public calibration result.

The stored-project producer can omit an unrelated unusable legacy concordance audit
ONLY from a diagnostic analysis copy. It preserves the normal reader refusal,
verifies every non-manifest payload hash, never uses or reports concordance values,
and checks the original project hash unchanged. This does not recompute RAW data
or change the stored quantitative envelopes.


## Applied scope

The applied default is the one named `HomologyShortWindowEvidenceDefaults.DefaultScope` constant, currently IdentifiedOnly. AllRoutes remains an explicitly recorded alternative. IdentifiedOnly applies B to identified homology rescue and leaves de novo under its own gates. Project mapping stores `ShortWindowEvidence.Scope`; its calibration receipt retains measured `Scope` separately from `AppliedScope`. A scope override does not recalibrate the frozen minimum or alter the measured curve. Historical B without a scope means AllRoutes; an absent B remains OFF.

The Quantify screen command accepts optional `"ShortWindowEvidenceScope": "AllRoutes"` or `"IdentifiedOnly"` in compute.json. The ladder accepts `--short-window-evidence-scope AllRoutes|IdentifiedOnly` and emits all seven named controls. Its source/curve/detail sheets preserve the complete calibration without exceeding Excel cell limits.
