# Rule B identity sensitivity (D177)

The study varies parameters on retained evidence. It never changes
`HomologyShortWindowEvidenceDefaults.Minimum` (0.89), the stored general identity
gate, or a source project's settings or measurements.

Run the public panel offline, without refetching:

```text
FamilyQuant.Tests.exe --calibrate-short-window-evidence docs/calibration/LX1-B/public-input.json.gz fresh-public-output --sensitivity --reference-record docs/calibration/LX1-B/provenance.json
```

This is a mode of the existing calibration pipeline. It reuses the same known
answers, genus removal, source-genus means per distinct I/L peptide, hit acceptance
and target-decoy competition. Both All and Homology needed populations are retained.
Homology needed remains the selection basis; exact survivors cannot dilute it.

The grid contains every identity actually observed in qualifying short candidate
windows from 0.50 through 0.95, the reference floors 0.50, 0.55, 0.60, 0.65, 0.70,
0.75, 0.80, 0.81, 0.85, 0.86, 0.88, 0.89, 0.90, 0.91, 0.95, and 1, plus OFF and
the separate exact-only control. The latter uses the existing PAM100 control;
identity 1 alone still leaves windows longer than ten residues unaffected.

`stored_gate` keeps the general gate from the input (0.80 in the frozen public
input). `lowered_gate` uses `min(stored gate, cut)` and therefore changes a second
parameter below 0.80. Above that value the two parameter sets coincide. OFF and
the exact-only control use the stored gate in both series.

The general gate asks whether **any** window in the protein has enough identities.
Rule B reads the window selected by PAM scoring, whose identity can be lower.
The program reports whether the fixed-gate outcome curve actually equals OFF
below the general gate; it does not assume flatness. `identity_windows.csv` records
candidate counts and how many candidates also pass the stored general gate.
These are candidate counts before competition, distinct from outcome weights.

Identity is the integer count of identical I/L-folded residues divided by the full
aligned window length. In particular 8/9 is 0.8888888888888888: it passes 0.88 and
fails 0.89. For comparison 7/8 is 0.875 and 9/10 is 0.9. `method.txt` describes the
window audit and the actual below-gate result. The whole curve, including undefined
accepted denominators, remains in `curve.csv` and `calibration.json`.

Each row reports same-family, wrong-family, shared and unattributed peptide weight,
distinct peptide and peptide/genus counts, accepted error `wrong/(same+wrong)`,
recovery `same/all`, and leakage `wrong/all`. The optional reference record requires
the same canonical input and exact counts/weights in both populations at 0.86,
0.88 and 0.89 before a successful packet is written. `reference_agreement.csv`
records those checks; the rates follow from those exact denominators.

The selected 0.89 is shown as frozen, without selecting a new value from this
sensitivity study. Public calibration is measured on all routes; the frozen
production rule is applied to identified peptides only. Error measured on this
public panel is not a project-specific error guarantee.

## Computed project and figure

Run against a computed project and a completed public sensitivity packet:

```text
FamilyQuant.Tests.exe --short-window-project-sensitivity computed.fqproj SAMPLE_TAXON_ID public-output fresh-project-output --no-fetch
FamilyQuant.Tests.exe --short-window-sensitivity-figure public-output fresh-project-output fresh-figure-output
```

Replace `SAMPLE_TAXON_ID` with the sample's positive taxonomy ID. With `--no-fetch`,
the native ladder uses a complete stored lineage cache or records unavailable
support. Without it, missing lineages may be fetched through the existing UniProt
client and saved separately in the study output; they never rewrite the project.
The project and its `input_copy.fqproj` remain byte-identical. A computed native
family-unique composition and recorded mapping options are required.

The project study uses the same public grid, including both parameter series and
controls. `--series stored_gate` executes only the saved-gate series, including its
OFF/exact-only controls; `--series lowered_gate` selects only that alternative.
The default is `--series both`. Selection happens before per-cut work. A figure
from stored-gate-only project results retains both public series on A/B, draws
only the program's stored gate on C/D, and states that scope in its caption and
legend. The stored general gate, Rule A selection, other science options and
Rule B application scope are preserved. If the saved B rule was OFF, the explicit
counterfactual uses the frozen application's identified-only scope. Per-cut
rules carry their own values without attaching a calibration receipt that claims
those values were the frozen choice.

The native full-database search feeds both the ladder and the run-share builder.
Where the composition table merges source UserIDs into an effective panel key,
complete candidates collapse before family-unique credit; existing UserID means
are not summed. Family mean and per-run CSVs retain those exact composition keys,
assigned-share and measured-envelope bases, sample SD, stored means and deltas.
Missing denominators remain NA. The maximum is the absolute change of a family
assigned-share run mean from stored, in percentage points; contaminants and
assignment conflicts are reported separately and excluded from that maximum.

Genus same-family recovery and wrong-family signal use native `ladder_summary`
arithmetic: source-family signals pool within each run, divided by full-database
family-unique signal, followed by the mean over positive-base runs. These are
source UserID families even when the composition table uses effective panel keys.
They are not the public panel's accepted-error ratio. Each cut retains the native
tables used for `ladder_summary.csv` under `cuts/SERIES/CUT/`. Unsupported genus
values remain unavailable, with the planning reason and a notice.

The figure command reads completed studies and performs no new attribution. The
manuscript legend carries "Choosing the minimum identity for short homology
matches"; the image has no figure title. It
refuses public, project or family-mean CSVs that disagree with the study JSON and
retains every measured point with its source/run support. A missing series is
named even when another series remains. It
uses the shared publication writer, full source data, label-key sidecars and
geometry/contrast checks at both print widths. Equal-width cells, with matched
plot heights and content-sized rows, form three rows:
A public accepted error / B public recovery, C project genus wrong-family share
(log) / D project genus same-family recovery, E public 1% decision detail / F
largest family mean change. C covers positive rates in log decades; true zeros
occupy a labelled rail without pseudocounts. D uses a data/control-fitted range.
F says "0 at every cut" only when the drawn cuts/controls establish zero change;
the note sits above the upper grid line, clear of vertical cut guides.
Filled 0.89 marks the frozen selection, open 0.85 the proposed alternative.
Primary fitted guides are light solid lines; public lowered-gate what-if traces
are dashed with open-square measurements and direct labels. Recovery is ink,
wrong-family error is the shared leak-red token, and
only the homology-needed selection basis is drawn in A/B; All remains in the
copied source curves and study snapshots. Measured cuts use small dots, while the
lowered-gate what-if uses open squares. Marks inseparable
at print scale combine, prioritizing the selected/question markers; each original
cut/value remains in source data, including its overlap reason. Existing exact-only
and OFF conditions appear after an axis break, labelled "exact only" and "off";
public control marks use the homology-needed population. Undefined accepted error
uses the model's "none accepted" label in A and its full reason in the caption.
Numeric identity 1 retains its genuine short-window-only meaning.
The caption explains measured below-gate behavior and the pre-outcome selection
rule. Complete controls and both populations remain in the copied source CSVs.
Panel E retains only measured steps/dots and labelled derived identities from
0.875, padding beyond the final drawn cut near 0.91 by a marker clearance. It has
no fitted curves/breaks, no clipped left-edge
jump and no repeated 1% label. The 0.88/0.89 labels use their measured percentages,
when defined within the displayed rate range. The legend states the stored gate,
what-if change, filled/open markers and recovery/error colours in plain words.
The main project panels draw the program's stored-gate series; all completed
study series remain in source. A's bounds include every shown measurement, so
the public what-if maximum above 11% requires a derived upper bound above 10%.

Public subtitles say "Public known-answer panel". Supply the project subtitle
explicitly; the default is "Project", with no inferred organism or study type:

```text
FamilyQuant.Tests.exe --short-window-sensitivity-figure public-output project-output fresh-figure-output --project-label "Benchmark sample"
```

The chosen label and six panel coordinates are retained in provenance/source.
The what-if label band is reserved only when the corresponding label is present
(normally A/B), and title/subtitle spacing follows one text line plus clearance.
Row heights follow their actual header/footer content; panels without that band
do not inherit empty space from A/B. Plot dimensions, fonts and values stay fixed.

The synthetic project proves that the 0.89 row equals the stored result, including
merged panel-family credit. This does not assert that an arbitrary older project
was computed at 0.89. The result explicitly reports whether reattribution at a
recorded frozen rule reproduces the stored means, per-run values and sample SD,
and flags disagreement for review. The frozen constants, source project and source
public evidence are never edited by these study commands.

## Fitted guides (SB3d)

The Fig. 5 command fits a four-parameter logistic to each drawn public accepted
error/recovery series and project genus recovery/wrong-rate series. Only defined
measured identity cuts enter the fit; OFF and exact-only controls remain separate.
Panel F retains measured points. The primary fitted guides are thin, light and solid,
under measured point marks; selected 0.89 and open 0.85 keep their measured values.

Achievable identities are derived as every k/n from the public input's recorded
minimum homology length and the project's applied minimum, respectively, through
the rule's maximum window length. The near-threshold zone spans the highest
nonexact identity (n-1)/n of those lengths: 6/7 through 9/10 for lengths 7 through
10. Faint vertical guides show achievable identities; fraction labels fan along
the top of A/C. The logistic is interrupted across this zone, with endpoint break
marks. Inside it, measured plateaus and jumps replace the fitted guide. Equality
passes the rule, so each jump is immediately after its achievable identity;
unsampled intervals remain gaps. All boundaries and rendered segments are sourced.
An older public packet obtains its minimum from its retained, hash-checked input;
its original science CSV/JSON files are copied byte for byte.

The equation is `D + (A-D)/(1+exp(B*(cut-C)))`. Fits use equal cut weights and
deterministic multiple-start damped least squares. Error series additionally try
the same logistic on `ln(rate percent)` when every rate is positive. No zero is
discarded and no pseudocount is inserted. Scale choice compares residual sums of
squares **after back-transformation to the same original percent-rate scale**;
within each scale, the best converged start minimizes that scale's own objective.
R squared and signed measured-minus-fitted residuals use the original rate scale. A/D are
reported in the selected fit scale, B per identity fraction and C as an identity
fraction. The method snapshot records optimizer bounds and refusal rules.

For a logarithmic drawing axis, the log-rate candidate is required regardless of
which candidate has the lower original-rate SSE. If it is unavailable or does not
converge, no guide is drawn. A converged log fit must also stay within 1.5-fold of
every retained measured value; otherwise its guide is rejected. Parameters and
residuals remain available for a rejected candidate, with the reason, axis,
maximum fold discrepancy and allowed limit in JSON and `fit_parameters.csv`.
Zeros retain their separate rail and make a log fit unavailable; no measurement
is discarded or replaced. Linear axes retain the original-rate-SSE selection.

Fewer than five distinct cuts, constant/nonidentifiable data and nonconvergence
produce no curve, with the reason retained. Guide sampling resolves the fitted
transition more densely. `fit_parameters.csv`, `fit_residuals.csv`,
`fit_curve_points.csv`, `public_fitted_crossings.csv` and `fit_study.json` retain
the results, failures and complete numerical evidence. Native figure source
CSVs/study snapshots source every rendered curve segment, including its sampled
cut and rate, and replay its exact geometry.

The accepted-error 1% crossing is explicitly a **fitted value** in the source
files only and is never printed in the figure. No in-range crossing remains
unavailable with its reason. It is not a replacement for the
measured choice: short-window identity takes discrete residue ratios and the
pre-outcome rule selects 0.89 as the loosest measured cut with accepted error at
or below 1%. Fits are descriptive visual guides, without inference that they
change the discrete acceptance function or guarantee error on another project.
