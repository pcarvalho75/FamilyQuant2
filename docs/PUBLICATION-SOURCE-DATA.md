# Publication source data

Every successful shared publication export writes these companions beside its SVG, PNG and PDF:

- `<figure>.source_data.csv`: the exact drawing data and complete vector scene.
- `<figure>.source_study.json`: native study snapshots, registered field selections, the FamilyQuant version and producing command.
- `<figure>.caption.txt`: the caption and full family-label key.
- `<figure>.label_key.txt`: the same abbreviation-to-full-label key on its own.

Geometry validation still gates the export. A rejected figure publishes its geometry diagnostics, without graphics or source sidecars. Report export checks all reference figures before writing report figures.

The CSV has one row per drawn primitive or label. A map cell's fill and number form one row, with both original element IDs. It records panel, series or family, category, unrounded value, error and its kind, optional lower/upper bounds, n, unit, source study filename and selected source field. Absent values and unavailable uncertainty stay empty; they are not zero. SD and interval bounds use the value's units. A caption-only SD is marked as such. `other_values_json` preserves multiple readings in one label or line, such as a protein/family pair or the preceding line point. `drawn_numbers_json` preserves the literal numbers printed in a label, separately from its underlying unrounded values.

`source_study` names the registered dataset inside the snapshot's `studies` object; structural rows can instead refer to the root `scene` array. `source_field` identifies the member/selector and any display-unit conversion, such as `Mean * 100`. Structural rules, ticks and annotations retain their exact scene provenance. `drawing_svg` and `element_ids` preserve every inert primitive, in original order, including fonts, colours and coordinates. Canvas dimensions, title, caption and the family-label key make the CSV sufficient to redraw without another file. Complete native snapshots remain available for checking the registered readings against the source study.

To reproduce a publication file without reopening a project:

```powershell
& $testExe --replot-publication-figure figure.source_data.csv new-folder/figure 300
```

Choose a new basename. The command runs the same geometry gate and shared renderer and writes all companions again; it reads no project or original scientific inputs and recomputes no statistics. Active SVG content and external image links are refused. The replay snapshot retains the original CSV and source-field provenance. To change the appearance with other plotting software, use the typed values and uncertainty columns; the saved vector primitives also preserve the original layout exactly.

Builders register data, not CSV-writing code. Call `RegisterStudy` with the already computed native study or plotted table, then `Source` around the marks/labels drawn from one datum, or `SourceLast` after a mark. Supply panel, series/category, value, unit, selected field and available error/n. A cell ID groups a map's fill and label. `Image` embeds a PNG as one inert primitive; callers can register the displayed screen readings through the same datum/values fields. Later figure builders use this same API.

Family labels use the project's approved full name and abbreviation through `FamilyLabel`. Tight labels and every 85 mm figure use the abbreviation; a full label is retained at wider size only when it fits. The full-name key is included in the caption, CSV and key file. No fixed family list or organism-specific labels are built into the rule.

`--test-publication-source-data`, enrolled in DefaultSuite, checks known RC1 percentages/overlap, PU1 10/30 percentages and ratio, KO1 before/after 70/30 recoveries with sample SD and n, map cells 70/0/30, workflow settings, IQR bounds, label keys and exact CSV-only vector replay. Existing report and geometry tests remain independent checks.
