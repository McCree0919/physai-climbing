# Build a test layout in Unity

Each builder should create about ten layouts for the unseen test set. Save them under `structures/human-v1/`. Finalize the layouts before viewing any policy results to avoid selection bias.

## Open the builder

1. Open the repository root with Unity 6000.3.24f1 in Unity Hub.
2. Choose **Tools > Human Structures > Open Builder Scene**.
3. Select **Structure** in the Hierarchy. In the Inspector enter an **Author** ID using lowercase letters or digits, such as `cai` or `wang`.

The translucent orange torso and hands mark the fixed start. The white outline marks the arena (x from -6 to 6 m, z from -4 to 8 m). The green goal follows the highest box, as in the generator.

## Arrange boxes

| Action | Control |
|---|---|
| Add a box | **Add Step Box** (1.2 x 0.5 x 1.2 m), **Add Tall Box** (1.2 x 1.0 x 1.2 m) or **Add Wide Box** (1.8 x 0.5 x 1.2 m). These match the generator presets. |
| Move | Press **W** and drag. Positions snap to a 5 cm grid. |
| Stack | With **Auto Drop** enabled by default, drag horizontally over another box. The box settles onto the highest support or the ground. |
| Rotate | **Rotate Selected 90°** (Ctrl+Shift+R). Use quarter turns only. |
| Duplicate or delete | Ctrl+D or Delete |
| Restack | **Drop All** rebuilds from bottom to top to remove floating boxes. |
| Undo | Ctrl+Z |

## Check and save

Choose **Check Structure (no save)** for a preview. **Save as Structure JSON** runs the checks and assigns the next `structures/human-v1/human-<author>-NN.json` filename. To revise a layout, use **Load Structure JSON...**, edit and save. Choose whether to overwrite or save a new copy. **New Structure** clears the scene for the next layout.

| Check | If it fails |
|---|---|
| Arena bounds, 5 cm clearance from the start, support and no overlap | Saving stops and identifies the box. |
| Valid format and a start matching the training stairs exactly | Saving stops. The training and evaluation loaders use the same comparison. |
| Settlement over 3 to 10 seconds, at most 5 cm movement and 5 degrees rotation | Saving stops. |
| A geometric route from the start to the highest box | You can save an infeasible layout. It is excluded from the success rate. |
| Distance to generated training and evaluation layouts | A difference within 5 cm triggers a warning only. |

## Design and handoff

Allow at least 0.45 m depth, 0.68 m width and 0.85 m overhead clearance for standing. The hands reach about 1.48 m above the standing surface. Try two to four levels up to about 2.5 m. Use rotations, offsets, branches, bridges spanning two boxes, uneven heights and side goals. Straight stairs closely resemble training layouts.

Submit only `structures/human-v1/human-*.json`. Choose **Don't Save** for scene edits when closing Unity. Distinct author IDs prevent filename collisions. After combining the files, one person should run **Rebuild Manifest** to repeat checks and list near duplicates in `manifest.json`.

For a full evaluation, close Unity and run `python scripts/run_human_eval.py` from a development worktree with the required player and checkpoints. The pipeline checks inputs, runs evaluation and produces tables and figures.
