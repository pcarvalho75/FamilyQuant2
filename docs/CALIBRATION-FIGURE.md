# Rule B calibration figure (SUPP1 S3)

```
FamilyQuant.Tests.exe --calibration-figure docs/calibration/LX1-B <new-output-directory>
FamilyQuant.Tests.exe --test-calibration-figure
```

The input is a calibration directory containing provenance.json, or that record's explicit file path. The program reads the retained known-answer curve and recorded selected form/minimum. It neither fetches data nor recalibrates a threshold.

The shared publication writer produces calibration_175mm and calibration_85mm as SVG, PNG and PDF. Four panels cover both forms and both populations. Each panel separates same-family recovery (same / known-answer peptides) from accepted error (other / (same + other)); shared and unattributed outcomes are outside the accepted denominator. A zero accepted denominator remains unavailable, never measured zero. Recovery can be measured zero. The frozen selected point and criterion are marked. OFF rows remain in the complete source_data.csv.

Both print widths use a 2x2 grid: forms are columns and populations are rows. The 85 mm figure is about 148 mm tall rather than the former 277 mm stack; 175 mm is about 144 mm tall. Text retains the shared 6/7 point print minima. The x axes name PAM30MS score per aligned residue and identity fraction, with round ticks. Recovery axes share a range, and all four accepted-error axes share one range across both forms and populations.

Accepted-error points with accepted peptide weight below 10 are omitted from the display only. The unit is the calibration's stored same-family plus other-family weight, not an invented count of independent observations. Missing/filtered error points break lines; recovery and full numeric records remain intact. The inclusive display floor is stated in captions and provenance. Full source_data.csv adds accepted_weight and accepted_error_displayed after its existing columns. Extreme prespecified threshold sentinels remain plotted with an explicit axis break when their rate is available for display.

Each width has a complete calibration_85mm.caption.txt or calibration_175mm.caption.txt, under 1,200 characters. These are also embedded in the native source-study/scene exports rather than being title-only sidecars. Detailed source, release, units and selection criteria remain in the complete retained record. Outputs also include the legacy caption.txt, byte-identical calibration_record.json and provenance.json with source/binary hashes, input calibration hash, selected form/minimum, measured scope, production default and display settings. Existing output directories are refused. Both widths use the unchanged shared geometry and measured text-contrast gate.

The DefaultSuite fixture exercises both forms/populations, explicit source rates, unavailable denominators, full data/sentinels, recorded selection, input preservation, native exports, missing populations, infeasible selection and overwrite refusal. The inventory records both commands.
