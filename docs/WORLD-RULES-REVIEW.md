# WORLD-RULES reviewer corrections

The shared ten-set `WithholdingLadder.RuleGrid` extraction preserves the former ladder construction, order, primary selection and explicit Off receipt. Each WORLD-RULES run uses those first-pass options directly. The project is read only; the native command writes its output files and verifies the original hash.

Two synthetic regressions failed against cf4d4c61:

- With recorded Science/ScoreTier enabled, the first pass retained it but the world pass used null Science. WORLD-RULES now forwards the same constant Science options that Compute supplies to its world pass. The A/B rules still change only first-pass attribution; the world search options remain constant across the native grid.
- A reversed-tag fixture produced more decoy signal than credited signal. The raw ratio was reported as a rate above one. WORLD-RULES now uses `FamilyWorldDecoyRates.Calculate`, retaining the raw signals while marking the rate unavailable. An appended `decoy_rate_status` CSV column states the product's reason. The existing fourteen-column prefix is retained.

The text receipt records the actual world minimum tag length, identity and Science settings. Earlier WORLD-RULES results that omitted a project's enabled Science need a new run at the reviewed commit; no collaborator-project rerun is part of this review. Known-answer counts remain constant across the native A/B grid by construction, rather than measuring improvement from those first-pass rules.

The focused synthetic regression grew from 9 passed / 2 failed to 12 passed / 0 failed. Source rows, spectra and curation are serialized before and after every named run to check immutability. Independent approval of the reviewer delta remains required.
