# Composition publication figure (COMP1)

```text
FamilyQuant.Tests.exe --composition-figure <computed.fqproj> <fresh-outdir>
    [--pu1 <PU1-output-folder>]
    [--cf1-moves <resolve-output/moves.csv>]
    [--decoys <decoy-check-summary.txt>]
    [--top <N>]
    [--title <panel A title>]
```

The command reads a computed project and completed outputs from the same canonical
run. It does not read RAW, rerun attribution, refit quantitation or write a project.
The output directory must be new or empty. Top N defaults to 10 and accepts 1 to
100. Stored native family-unique run shares and current family membership are required.

Panel A uses the report's native database or effective panel-family basis and its
selected project display labels. ENL labels therefore use the existing other-language
name setting; no external label table is joined by the figure. Every row uses one label
style (PF2-FIG3): the full English label with its abbreviation at 175 mm when all of them
fit within 45% of the width, otherwise abbreviations; abbreviations at 85 mm. The shared
writer keeps the full label in the key. Panel A's title is the caller's `--title` (the
paper passes "Venom composition by protein family"); without it the neutral default
"Composition by protein family" is used, because product text names no organism or
venom. The caption's first sentence repeats the title. Project colours are reused from the complete native headline ranking.

Families with mean share strictly above 1% are ranked; up to N are shown. Remaining
eligible families form Others. Others statistics come from the native per-run aggregate,
never from adding SDs. Contaminants stay on the native assigned denominator, without
rebasing, in the data and tables; the figure leaves them out of panel A and shows them in
panel B, and the caption states their share. Positive assignment-conflict credit has its own row and
never enters a family or Others. Positive credit in an excluded family-list row refuses
the claimed 100% composition until resolved.

Bars retain the stored mean, sample SD and CV (SD/mean, printed as a percentage). The
mean and SD are printed after each whisker and run dot ("39.5 ± 0.6"); the axis has a
tick every 10.
Identified and de novo side shares are averaged per run on the same assigned base.
Missing side signal leaves an unsplit total bar and an explicit notice. Dots retain
every available run value; their vertical offsets distinguish runs without changing x.
Sample SD needs at least two available runs. Zero bases and undefined CV remain NA.

Panel B and TABLE 1 use the exact `PSM and de novo` PU1 series. The reader streams
`peptide_sharing.csv`, retaining `value_fraction`, `sample_sd_fraction`, numerators,
bases and the native six-decimal display cells. Run sets, measured bases, closure and
credited totals must agree with the stored composition. The family part of panel B is
split by family in panel A's order and colours, each part the family's stored mean share
of the same measured base (`MeanShareOfMeasuredSignal`, Others from its native per-run
aggregate), when the parts close on PU1's family-unique bucket within 1e-9; otherwise it
is drawn whole and the caption says so. Names are drawn inside a part only where they fit
and reach 4.5:1 contrast. When a current PU1 study is
available, every ordinary family's per-run credited current must also agree, so equal
global totals cannot hide outputs from different rule variants. Assignment conflicts appear in
`closure.csv` even when zero. A current stored PU1 study, from the input project or
`peptide_sharing.fqproj` in the PU1 folder, also verifies the CSV when available.

CF1 moves use the full `Protein` identifier from `PanelConflictResolver.MovesCsv`.
The overlay is a subset, not an allocation of every moved protein's amount. An identified
representative needs stored protein count one and one exact localization identifier;
a de novo representative needs count one and one stored best-score protein ID. The
identifier must name one current target. Localization's allocated display signal is
never used as protein current. As PU1 defines it, a de novo peptide counts as protein-unique only if all its best-score homology hits fall in one protein.

`ownership_counts.csv` reports all credited family representatives whose protein
ownership is ambiguous or unavailable, plus the subset with several recorded candidates
including a moved protein. Those representatives contribute no CF1 overlay current;
their current is never divided. Without current stored PU1 ownership or its base the
overlay and its exclusion count stay NA. Unmatched move identifiers are disclosed. When
the moved proteins own no signal exactly (the subset is zero), the strip and its two text
lines are not drawn and the caption says so.

The decoy reader consumes the text written by `bm1_checks.py`'s `decoys()` function:
global decoy-only/mixed PSM counts, ReversedSpectra agreement and zero decoy-only PSMs
reaching a family. A failed or malformed check refuses export. The summary provides no
per-run ion current, mean or SD: those table cells stay NA. Its global decoy-only count
has unit PSMs, not percent ion current. Mixed target/decoy calls retain separate status;
the unattributed statement concerns decoy-only credited representatives.

The data packet still reads one explicit stored snaclec / true lectin / not resolved
partition (finite nonnegative parts, complete closure, the native pooled parent signal)
into `composition_data.json`; no subclass is inferred from a family name. The figure has
no panel C (PF2-FIG3); an unavailable partition's reason is kept in the method notes.

Every consumed input file is recorded by SHA-256 in `input_sources.csv`. An absent
optional input gives NA and its reason. The native producer formats are read from
`PeptideSharingReport.Csv`, `PanelConflictResolver.MovesCsv` and `bm1_checks.py`.

Outputs include `closure.csv`, `cv.csv` (every stored family), `ownership_counts.csv`,
`input_sources.csv`, `composition_data.json`, `composition_tables.xlsx`, `caption.txt` and
`composition_method_notes.txt`. The caption is the short legend (under about 1,200
characters, naming the base as percentages of the signal credited to families, mean over
runs); the method notes keep the full method text and every stored notice.
Both `composition_85mm` and `composition_175mm` have SVG, PNG, PDF, geometry report,
shared FIGD source-data CSV, study snapshot, caption and full-label key. Every numerical
mark is registered through FIGD; CSV-only replay reconstructs the same native scene.
The shared geometry and text-contrast gates run before publication of each figure.

`--test-composition-figure` runs synthetic known answers, native command exports,
input immutability, both widths, source replay and workbook parity. It is in
DefaultSuite and the command inventory. Canonical data rendering belongs to the
runner; the implementation's retained examples are synthetic.
