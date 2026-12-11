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
