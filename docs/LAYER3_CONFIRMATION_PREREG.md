# Layer 3 one-shot confirmation protocol

English translation of the preregistration dated 2026-11-12. The development repository recorded this plan before any policy ran on the confirmation set. Thresholds, models, procedures and reporting rules were frozen at that time. Section numbers outside this file refer to the original Layer 3 design.

## 0. Why a new test set?

The original plan applied Section 16 to v2. Repeated evaluation on v2, including use of C0+C1 results to design C2, turned it into development data. On November 12 the project adopted option (b), a fresh one-shot test.

## 1. Frozen set

### 1.1 Files

The [manifest](../structures/box-stacks-v3-confirm/manifest.json) has SHA-256 `57d1d8775ef20ff3b7be6f86838f31e8ec3280c464bbfa9fc183ba15201c5c06`. An independent check matched every file to its manifest hash.

### 1.2 Generation

[ClimbConfirmSet](../Assets/Editor/ClimbConfirmSet.cs) uses the v2 generator and settlement procedure (`BoxStackGeneratorV2` and `BoxStackSettlement`). Use consecutive seeds beginning at 300000. For Easy, retain all independent structures from 50,000 seeds. For Standard and Hard, take the first 60 per difficulty within 5,000 seeds each.

### 1.3 Exclusions

Discard single boxes and any layout linked to the training stairs, any v2 evaluation or training layout, or any already retained confirmation layout across all difficulties. The v2 training set contains all C0, C1 and C2 pools. Two layouts are linked if their support graphs match and every box boundary differs by at most one grid unit (0.05 m), including reflections. Neither scripted nor learned outcomes enter selection.

### 1.4 Counts

| Difficulty | Kept | Rejected | Breakdown |
|---|---:|---:|---|
| Easy | 41 | 49,959 | 25,001 single boxes, 20,107 linked to v2 evaluation, 4,613 to v2 training, 203 to confirmation, 35 to stairs |
| Standard | 60 | 209 | 113 settlement failures, 56 linked to v2 evaluation, 37 to v2 training, 3 to confirmation |
| Hard | 60 | 597 | 596 settlement failures, 1 linked to v2 training |

### 1.5 Independent separation check

`python scripts/check_eval_separation.py --confirm` found zero links to the stairs, C2 pool (604), C0/C1 pool (266), v2 training (893) or v2 evaluation (180). There were no linked pairs within or across confirmation difficulties. Minimum distances were two grid units to v2 evaluation (three for Hard), two to training and two within confirmation. IDs were unique, all hashes matched and no single boxes remained. See the [separation record](data/confirm/separation.json).

### 1.6 Descriptive checks

[Audit data](data/confirm/audit.csv) were copied from `results/confirm-audit/audit.csv`. These checks did not select layouts.

| Difficulty | Geometry passed | Script completed | Script on v2 |
|---|---:|---:|---:|
| Easy | 41/41 | 13/41 (32%) | 41/60 (68%) |
| Standard | 59/60 | 45/60 | 49/60 |
| Hard | 60/60 | 40/60 | 40/60 |

One Standard layout failed with `OutOfReach:island`. Under Section 16 addendum 1, score 59 and report the exclusion and scripted outcome separately.

Only 2% of Easy layouts had a maximum vertical face of at least 0.9 m, versus 22% on v2. Mean `maxRise` was 0.51 versus 0.61 and mean `exposedTopEdges` was 5.3 versus 5.7. The lower scripted completion rate suggests a distribution shift after v2 consumed much of the Easy space. This observation predates testing and does not change any thresholds.

## 2. Deviations and limits recorded in advance

Section 7.2 called for at least 50 independent layouts per difficulty and prohibited reducing sample size to pass. On November 12 the project accepted an explicit deviation of 41 Easy layouts with unchanged separation rules and thresholds. A smaller sample may widen bootstrap intervals and make the 70% lower bound harder to meet.

Easy yielded 14, 22, 32, 40 and 41 layouts after 5,000, 10,000, 20,000, 40,000 and 50,000 seeds respectively. Given this saturation, Standard and Hard carry most of the evidence for generalization.

## 3. Fixed checkpoints

Only the two final C2 checkpoints qualify. Their steps match `training_status.json` (`final_checkpoint`) and their ONNX hashes match `results/curriculum-c2-eval/*/report.json`. Training paths follow `results/climb_curriculum_c2_s<seed>/Climb/Climb-<step>`.

| Label | Step | ONNX SHA-256 | Matching .pt SHA-256 |
|---|---:|---|---|
| c2_s2026 | 8000057 | `bb08ab192e15bb80e01344672b408ac7b5590cc194064d7a21a2e73cc21f0134` | `4f8a35d8d899ebc597e1d01f76d49866752905277b0b975a04c84f3c11401703` |
| c2_s2027 | 8000027 | `32e71adee65e4d90acdf718911394204d3c5b46ec87ccf9c05ba1987718955d2` | `b856e588a943a14cc295fe77bd56de09d03655af229768137f9c59a0a0d428a8` |

## 4. Evaluation and acceptance

### 4.1 Procedure

[Run confirmation](../scripts/run_confirm_eval.py) uses `run_curriculum_eval.run` as in C2. Verify every file of `Builds/ClimbCurriculumC2/Climb.exe` and its build against `results/climb-curriculum-c2/player-sha256.txt` (manifest hash `3a89f14b...ff56f`), satisfying addendum 3. Retain `target_mode 0`, `height_reward_scale 0.2`, `height_reward_cap 0.2` and `spawn_seed 0`.

Use 16 arenas, ground starts and deterministic ONNX actions. Take the first 20 episodes by start order per layout and the first 200 on the training stairs. The frozen pools under `results/confirm-eval/pools/` are `confirm-easy.json` (41, `755bd2e7...74b4b`), `confirm-standard.json` (60, `5d00c2da...c697`) and `confirm-hard.json` (60, `7beb59f3...1dc6`).

[Analysis](../scripts/analyze_confirm_eval.py) averages the 20-episode rates with equal weight per feasible layout. Each layout is its own cluster. Use 10,000 cluster bootstrap samples with seed 1 for 95% intervals. Save [summary.json](data/confirm/summary.json).

### 4.2 Thresholds for each seed

| Metric | Required rate | Minimum lower 95% bound |
|---|---:|---:|
| Easy | 80% | 70% |
| Standard | 60% | 50% |
| Hard | 30% | 20% |
| Training stairs (200 episodes) | 90% | None |

Fall plus OutOfBounds must stay at or below 5% for each difficulty. The C2 report already verified player consistency and ancestry of the ResetBody fix.

### 4.3 One attempt

Create `results/confirm-eval/started.json` before running and refuse a second start. Preserve partial results on crashes or timeouts, report failures and await a decision. No automatic retries or reruns for low scores.

### 4.4 Reporting

If both seeds pass all criteria, report each item in the [acceptance report](LAYER3_FINAL_ACCEPTANCE.md), including v2 reuse, its 22 near-duplicate pairs, the Easy deviation and Sections 5 and 6. Merge and tag only after approval. Otherwise leave Layer 3 open, label v2 results as development results and discuss next steps without changing thresholds or repeating confirmation.

## 5. ONNX consistency before confirmation

[Check consistency](../scripts/check_onnx_consistency.py) using the guarded player and ONNX actions. Record up to 4,000 observations per model per set from the training stairs and v2 Standard only.

Use ML-Agents 1.1.0 `SimpleActor` with C2 settings, `conditional_sigma=False`, `tanh_squash=False` and `deterministic=True`. Strictly load `Policy` from the matching .pt file. Through `get_action_and_stats`, use the continuous mean followed by `clamp(-3,3)/3` and discrete argmax. Compare with CPU ONNX Runtime on both recorded inputs and those inputs plus N(0,1) noise to check normalization.

Require maximum absolute continuous error at most 1e-4, no discrete disagreement for trainer logit gaps of at least 1e-4, and bitwise identical repeated ONNX inference. Stop and report any failure before confirmation.

## 6. Checkpoint curves on v2 only

After confirmation, [evaluate](../scripts/run_c2_curve.py) and [analyze](../scripts/analyze_c2_curve.py) the saved checkpoints nearest 1M through 7M C2 steps per seed. C2 starts from the 8M C0+C1 checkpoint with its step counter reset. Reuse the existing final 8M results. Apply Section 4.1 to v2 Easy, Standard and Hard only.

The original Section 7.4 specified five points from 1M through 5M. Extending to eight points matched the longer run and was recorded before inspecting intermediate results. Curves are descriptive only and cannot select checkpoints or affect confirmation.
