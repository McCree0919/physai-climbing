# G1-15A / E independent layout registration

English translation of the original registration. Selection and deduplication read only crate geometry. Historical success rates, trajectories, controller outputs and logs were excluded. Layouts were generated programmatically with selection blind to physics outcomes. This was not a human double-blind study.

## Roster

Use seed 150417 and one centered start per case. Keep all 120 IDs from u000 through u119 in this order.

| Group | Count | Geometry |
|---|---:|---|
| single | 20 | Cycle starting distances near 275, 331, 387 and 443 mm. Target a large ground-level crate. |
| offset | 32 | Several common midpoints work on both levels. |
| turn | 40 | Opposite lateral offsets of 261 to 294 mm from center force a side change. |
| detour | 16 | A small ground-level crate near the first crate appears feasible in a relaxed graph. The 1 m rise to the target prevents continuation. |
| blocked | 12 | Four each with excessive starting distance, lower offset or upper offset. |

Treat the first 108 as geometric candidates. Determine physical solvability separately. Expect the final 12 to be classified as unsupported. No substitutions after failures. Extra crates remain real geometry and do not supply hidden paths.

## Layout constraints

Use `layout13.parse` with 2 to 6 crates, arbitrary names and editing order. Large route crates measure 0.75 m deep, 1 m wide and 0.75 m high. Vary center and yaw only. Test midpoints at plus or minus 20, 40, 60, 80, 100 and 120 mm with palms 490 mm apart. Each rim defines its own allowable midpoints.

Two-level starts range from 265 to 390 mm. The front edges differ by 540 to 560 mm along X. Base front edges range from 750 to 910 mm with vertical support. One in four two-level cases has a 130 to 160 mm base gap. Track the four challenge types by geometry. A base gap alone does not establish an unsupported arm crossing.

## Candidate selection

Propose 192 core geometries per ID in fixed ranges. Retain coordinates and distances for all candidates. Compare front X and center Y relative to the start for corresponding lower and upper crates using the maximum absolute difference. Include reflections. Ignore bases, distractors, names and input order.

Compare against 220 historical geometries used in G1-14, its 24 nominal layouts, four additional development cases and earlier selections in this batch. Record historical layouts outside one or two 0.75 m levels as incomparable. Allow historical and development starts to shift laterally by up to 50 mm in either direction. Maximize the minimum distance under those shifts, then the nominal minimum distance, then retain generation order. Cancel registration and investigate any exact duplicate. Report nominal and perturbed nearest distances by group without assuming 50 mm separation.

Pass only the layout to the controller. Exclude dev-high, dev-turn, dev-far and dev-gap from the 120 formal cases.
