# Rule B calibration figure (SUPP1 S3)

```
FamilyQuant.Tests.exe --calibration-figure docs/calibration/LX1-B <new-output-directory>
FamilyQuant.Tests.exe --test-calibration-figure
```

The input is a calibration directory containing provenance.json, or that record's explicit file path. The program reads the retained known-answer curve and recorded selected form/minimum. It neither fetches data nor recalibrates a threshold.

The shared publication writer produces calibration_175mm and calibration_85mm as SVG, PNG and PDF. Four panels cover both forms and both populations. Each panel separates same-family recovery (same / known-answer peptides) from accepted error (other / (same + other)); shared and unattributed outcomes are outside the accepted denominator. A zero accepted denominator remains unavailable, never measured zero. Recovery can be measured zero. The frozen selected point and criterion are marked. OFF rows remain in the complete source_data.csv.

Recovery axes use the same range. Accepted-error axes use a common range across populations within each form. Extreme prespecified threshold sentinels remain plotted with an explicit axis break, rather than squeezing the useful grid or dropping the sentinel. The caption distinguishes the measured calibration scope from the current production default. At 175 mm the forms are columns and populations are rows; at 85 mm the panels stack in A-D order.

Outputs also include caption.txt, a byte-identical calibration_record.json and provenance.json with source/binary hashes, input calibration hash, selected form/minimum, measured scope and production default. Existing output directories are refused. Both widths use the unchanged shared geometry and measured text-contrast gate.

The DefaultSuite fixture exercises both forms/populations, explicit source rates, unavailable denominators, full data/sentinels, recorded selection, input preservation, native exports, missing populations, infeasible selection and overwrite refusal. The inventory records both commands.
