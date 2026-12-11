# Withholding ladder (KO1, in-place knockout)

Roadmap 24 row KO1, decisions D139 and D141. Ledger row `FQ2-WITHHOLDING-LADDER`.
Code: `FamilyQuant.Core/Quantitation/WithholdingLadder*.cs`. Command and synthetic check:
`FamilyQuant.Tests/Program.WithholdingLadder.cs` (`--withholding-ladder`, `--test-withholding-ladder`).

## Question

How does family attribution hold when the sample's own sequences are missing from the database?
The faithful test re-searches the spectra against each reduced database; that needs searches outside
FamilyQuant (not approved, D141). The ladder is the version FamilyQuant can run alone: it keeps the
full-database peptide features and withholds taxa from attribution only. Each feature is compared
with itself, so ionization cancels. It does not cover the PSM route under a reduced database.

## Steps

- Step 0 is the full database. Then the sample's UniProt ancestors at rank species, genus and
  subfamily, when its lineage has them. Lineages come from the UniProt taxonomy service in batches,
  with the release, and are stored in the project copy (`QuantManifest.TaxonLineages`).
- A step withholds every target whose OX= taxa all lie inside the step's taxon (a joined entry also
  recorded from an outside taxon stays), and each withheld target's reversed decoy.
- Without lineages: species by OX= equality and genus by the first word of OS=; the output says so.
  A taxon UniProt does not return is placed the same way at species and genus and kept, counted as
  undetermined, at other ranks. Contaminants follow the same rule (counted per step).

## Attribution at each step

- Every peptide representative is unchanged (run, side, peptidoform, charge, measured envelope).
  Families are frozen: remaining proteins keep their full-curation User ID.
- Identified peptides keep the stored identified rule (best-score tie, i.e. the containing proteins)
  while a target that rule reached in the full database remains. When all of them are withheld the
  peptide is searched with the stored de novo homology options (every remaining protein past the
  identity gate, or the stored score tier). For a peptide in the database this is the containment
  rule. An identified sequence no target contains exactly keeps the rule's best-scoring homologs while
  one remains: it stays on the target-kept route, and that uncontained part is measured per step
  (the caption table always has its row, even at 0, and says when it is exactly 0 at every step;
  0 on the desk benchmark copy).
- De novo peptides are mapped again with the stored de novo options against the remaining targets.
- D150 (HR1): a credit by homology needs at least the minimum homology length, the one the project's
  mapping recorded, else its de novo minimum length (7 on the benchmark copy); a shorter peptide is
  credited only by exact containment. Every step is also run without that minimum, the rule before
  D150: `rule_sensitivity.csv`, `rule_full_database.csv` and two workbook sheets give both; the figures show the rule with the minimum.
- Credit is family-unique, as the family table: one family, shared (two or more), unattributed, or
  contaminants (a family whose targets are all contaminants).

## Readouts (ion current, per run, then mean and sample SD)

- Leak matrix L[X to Y]: X is a non-contaminant family credited family-unique signal in the full
  database; Y is X, another family, shared, unattributed or contaminants. Rows add up to 100%.
- Recovery L[X to X], split by route: identified with a target kept (and, within it, the part no protein
  the identified rule reaches at the step contains), identified searched again by homology after every
  target was withheld, and de novo.
- Withheld signal: X's signal whose every full-database target the step withholds, and the part the
  homology route credits back to X.
- Composition of every part on the run's measured signal, full beside step, and the Aitchison
  distance between the full and step subcompositions of the families with signal at both.
- Sums keep identified and de novo apart and add them as the family table does: the full step
  equals the stored per-run family shares to the last digit; a step that withholds nothing is the
  identity.

## Outputs

CSV tables, a workbook (one sheet per readout and step), `summary.json`, and three figures at 175 and
85 mm (SVG, PNG, PDF; RC1a PublicationFigureWriter) with a `.caption.txt` beside each: the figures
carry graphics and a compact key; concise captions hold definitions and point to the values in S7.

- `recovery_by_step` (panels A and C): A, the top seven families the report ranks, in their
  FamilyColours, labelled with the panel abbreviation (or leading words) and the last-step value
  (stacked with leader lines); every other family as one dashed grey line of their pooled recovery
  (the base of B's other-families row and of C), drawn first, with their median and interquartile
  range in other_recovery_summary.csv; the entries each step withholds under its label. C, under the
  same steps and without an axis: all families' pooled signal still credited to its own family,
  split into identified with a target kept (ink), homology (dark gold with a fine diagonal hatch, the
  numbers on a knockout of the fill) and de novo (pale gold): figure route colours, not family colours,
  in ChartPalette.LadderRouteColours (desk M10, option b: the hatch is the redundant cue; the family
  dE floor applies to family colours only). Bars print whole percents (halves away from zero, "< 1"
  below 0.5%), the table one decimal; values are rounded on their own, with no closing rule, and the
  caption says they may not add up to 100. Families the report does not rank because of a panel
  mapping conflict are named in the caption, not drawn.
- `leak_by_step` (panel B): one map per withholding step; rows the same seven families and one
  pooled row of the others; columns same family, other families, unattributed, plus, per map,
  shared and contaminants unless every cell is exactly 0 (the caption says where a column is left
  out). Same family and unattributed on a neutral scale, other families on the
  palette's warm accent; whole percents and "< 1"; a leak of 1% or more to one family is lettered
  and its destinations named in full (a UniProt accession only when a name is shared).
- `leak_rules_before_after` and `leak_rules_before_after_85mm` (panel D): the old rule beside the
  featured rule with plain before/after titles and the same cells and scales at 175 and 85 mm.

- `leak_detail.csv` and the workbook's Leak detail sheet (KO1-leak): every family whose leak to
  other families reaches 1% at a step under either homology rule. Per rule and step a source row
  (full-database share of the measured signal, leak to other families), then each destination family
  (its share of the source's signal, identified and de novo representatives, distinct sequences, and
  the Pfam accessions the two families share in stored evidence, LO1's domain list and intersection),
  then, when the leak rests on ten distinct sequences or fewer, each sequence with its window length,
  identity count, route and destination accessions (searched again with the route's options).

The input project is never written; the copy in the output folder holds the
lineages and any family colours assigned for the figures.
