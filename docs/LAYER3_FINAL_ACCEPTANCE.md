# Layer 3 acceptance report

November 12, 2026. English edition of the development report. The [preregistration](LAYER3_CONFIRMATION_PREREG.md) was committed as `7091cc9` before any policy ran on the confirmation set. Historical commit IDs refer to the development repository.

**Both final C2 checkpoints met every Layer 3 criterion in the single confirmation run.** The separate C2 stratum A criterion remained unmet. The checkpoint curves describe development performance only. The original report left the merge and `layer3-done` tag pending approval.

## 1. Experimental path

Paired rates below list seed 2026 first and 2027 second.

| Experiment | Observations | Development references |
|---|---|---|
| PPO pilot | On the training stairs, `climb_pilot_s2026` had zero first-level, second-level or final successes in 1,584 episodes. Of 200 deterministic trials, 124 (62%) never gripped and 76 gripped without gaining the first level. NoContact accounted for 98% of rejections. Contact and grip timing were the likely bottleneck. | `7c4df4c` |
| Incremental vs absolute hand targets | Two representations, three seeds each, 5M steps each. All 18 checkpoints scored zero at every stage over 200 episodes each. Exploration limited the comparison. Incremental remained the default. | `5e7d3c2` |
| Demonstration starts | Two 5M-step runs split starts equally between ground and demonstration states. No ground start reached level one. Neither start type reached level two or finished. The missing transitions were S1b to level one and S3 to level two. | `4eceaf2` |
| New torso height reward | At 0.2 per meter capped at 0.2, 5M ground-start rates for level one, level two and completion reached 95.0%, 88.0%, 87.5% for seed 2026 and 100% throughout for 2027. End-to-end control continued with hierarchical control as a fallback. | `e3083c5` |
| ResetBody fix | Across 600 resets, a stale FixedJoint persisted for one physics step and displaced a gripping hand 0.381 to 0.565 m. Immediate destruction reduced displacement to 0.0039 m. Ground success rose from 84.5% to 99.5% for 2026 and stayed at 100% for 2027. The earlier explanation of 87.5% as rapid learning was withdrawn because reset bias dominated. | `00cc2f8`, `f1592b2`, `74d80c9` |
| Set preparation | Zero-shot Standard and Hard both scored zero. All 60 layouts per v2 difficulty passed geometry, with 60 clusters per difficulty. The script completed 68%, 82% and 67%. Section 16 was confirmed November 10 at 17:58, after v2 freezes at 17:48 and 17:56. | `f22861a`, `13bb16e`, `de27e7e`, `8a06d0c`, `b323699` |
| C0 (3M) and C1 (5M) | Stairs 100% for both, C1 validation 99.8% / 100%. Easy 78.3% (66.7 to 88.3) / 100%, Standard 34.5% / 64.9%, Hard 0.8% / 23.8%. Section 16 failed. Seed 2026 scored 0/20 on each of 13 layouts starting at 0.95 m or higher. | `c190aea` |
| Stairs-only 8M control | C1 validation 71.1% / 42.6%, Easy 63.3% / 43.9%. Paired curriculum advantages were 28.7 / 57.4 and 15.1 / 56.1 percentage points respectively. No layout favored the control. The comparison supports curriculum learning over extra practice on the same stairs. | `fc55d99` |
| C2, another 8M stratified by effective rise | B through D passed at 92.3% to 99.8%. Stairs reached 100%, Easy 100% / 99.0%. A scored 89.7% / 85.7% against 95%, so C2 failed its own criterion. Seven A layouts with vertical faces at least 0.9 m scored 35.0% / 34.3%. Standard reached 94.6% / 87.9% and Hard 97.8% / 88.3% on v2. | `596d35e`, `7cf0223`, `2cfc566` |

## 2. One-shot confirmation

The run took place from 16:45 to 16:54 on November 12. No residual processes were detected before or after. Seeds beginning at 300000 produced 41 Easy, 60 Standard and 60 Hard layouts. The [independent check](data/confirm/separation.json) found zero links across difficulties or to training stairs, C0/C1/C2 pools or v2 training and evaluation sets, including reflections. Minimum separation was two grid units.

All files in `Builds/ClimbCurriculumC2` and both final models (`Climb-8000057.onnx` and `Climb-8000027.onnx`) matched the registered hashes. Sixteen arenas used deterministic ground starts. Take the first 20 episodes per layout and 200 on the stairs. Rates weight each layout equally. Parentheses give 95% intervals from 10,000 cluster bootstrap draws, one cluster per layout.

[Summary](data/confirm/summary.json) and [individual results](data/confirm/structures.csv)

| Section 16 metric | Seed 2026 | Seed 2027 | Required rate and lower bound |
|---|---:|---:|---|
| Easy (41) | 100% (100-100) | 100% (100-100) | 80%, lower bound 70% |
| Standard (59) | 93.7% (88.0-98.2) | 77.7% (68.8-85.8) | 60%, lower bound 50% |
| Hard (60) | 94.2% (89.8-97.6) | 81.1% (73.5-88.0) | 30%, lower bound 20% |
| Training stairs (200 episodes) | 100% | 100% | At least 90% |
| Falls plus out-of-bounds, Easy / Standard / Hard | 0 / 0 / 0.08% | 0 / 0.17% / 0.08% | At most 5% per difficulty |

Geometry excluded `confirm-stack2-standard-300042` for `OutOfReach:island` under addendum 1. The script also failed there.

| Difficulty | Perfect layouts (2026 / 2027) | Zero wins (2026 / 2027) | Timeouts (2026 / 2027) |
|---|---:|---:|---:|
| Easy | 41 / 41 | 0 / 0 | 0 / 0 |
| Standard | 50 / 32 | 2 / 3 | 74 / 261 |
| Hard | 43 / 30 | 0 / 3 | 68 / 226 |

Standard also had two falls for 2027. Hard recorded falls and an UnrecoverableGrip termination. Both policies reached at least 50% on all 28 Easy layouts the script missed. Among scripted successes, 2026 fell below 50% on one Hard layout and 2027 on nine Standard and seven Hard layouts. Seed 2027 trailed by about 16 and 13 percentage points on Standard and Hard, consistent with C2 development results.

## 3. Trainer and ONNX consistency

[Recorded checks](data/confirm/onnx_consistency.json) covered 4,000 observations each from the stairs and v2 Standard plus repeats with N(0,1) noise, totaling 16,000 inputs per model. ML-Agents 1.1.0 SimpleActor strictly loaded the matching Policy weights and followed deterministic `get_action_and_stats` with trainer clipping.

Maximum continuous differences were 2.146e-6 (2026, noisy stairs) and 1.788e-6 (2027), below 1e-4. The December 12 correction replaces the earlier inaccurate bound of 1.8e-6. All discrete actions agreed and repeated ONNX outputs were bitwise identical. This covers the Python ONNX Runtime path used for scoring. Unity Inference Engine remains untested by this comparison.

## 4. Development checkpoint curves

[Curve runner](../scripts/run_c2_curve.py) used the same player and procedure on v2 only. C2 reset steps after C0+C1 at 8M. Checkpoints from 1M to 7M were within 120 steps of each target. The last row reuses final C2 results. An asterisk marks a value below the corresponding Section 16 criterion.

| C2 steps | s2026 Easy | s2026 Standard | s2026 Hard | s2027 Easy | s2027 Standard | s2027 Hard |
|---|---|---|---|---|---|---|
| 1M | 78.3% (67.7–88.0)* | 37.1% (25.9–48.8)* | 12.2% (7.5–17.4)* | 100% | 85.3% (77.1–92.5) | 70.3% (61.5–78.7) |
| 2M | 88.8% (82.2–94.8) | 58.5% (48.2–68.7)* | 47.7% (38.8–56.5) | 100% | 85.8% (78.3–92.3) | 87.2% (80.8–92.5) |
| 3M | 97.8% | 82.2% (74.6–89.0) | 72.3% (63.8–80.6) | 100% | 89.7% (82.5–95.9) | 82.3% (73.8–90.0) |
| 4M | 99.5% | 90.3% (83.3–96.3) | 84.8% (77.5–91.0) | 99.2% | 92.3% (86.2–97.3) | 89.9% (82.8–95.8) |
| 5M | 100% | 92.8% (86.4–97.8) | 89.7% (83.8–94.8) | 100% | 90.8% (84.2–96.4) | 87.9% (80.2–94.5) |
| 6M | 99.8% | 94.0% (88.3–98.6) | 94.1% (89.2–98.0) | 100% | 89.5% (81.9–96.3) | 89.3% (82.3–95.1) |
| 7M | 100% | 94.6% (88.6–99.4) | 97.1% (94.7–99.0) | 99.9% | 90.7% (84.1–96.4) | 89.9% (82.6–96.1) |
| 8M (final) | 100% | 94.6% (88.8–99.3) | 97.8% (95.2–99.6) | 99.0% | 87.9% (81.3–93.8) | 88.3% (81.0–94.5) |

The December 12 rounding correction uses exact counts rounded half up to one decimal (1059/1200 gives 88.3%). Eight cells previously rounded down due to floating point formatting.

Seed 2026 started near the 78.3% Easy baseline, improved substantially by 3M and continued rising. Seed 2027 already exceeded its Standard and Hard baselines of 64.9% and 23.8% at 1M. Its 4M rates of 92.3% and 89.9% exceeded the final 87.9% and 88.3%, with overlapping intervals. Falls plus out-of-bounds stayed at or below 1.2% throughout. Both curves suggest limited gains beyond 5M. Only final checkpoints entered confirmation.

## 5. Limits

- C0+C1 failures on v2 informed C2 stratification. Only confirmation determines acceptance.
- All 22 near-duplicate v2 pairs spanned Easy and Standard, including six identical pairs. There were none within a difficulty or against the 604 C2 and 266 C0/C1 training layouts. Minimum training distance was two units.
- Easy fell below the planned minimum of 50. The preregistered deviation kept thresholds unchanged. Only 14 of 5,000 and 41 of 50,000 candidates survived. Tall faces of at least 0.9 m appeared in 2% versus 22% on v2 Easy, and scripted success was 32% versus 68%. Standard and Hard provide the main generalization evidence.
- Low steps with tall vertical faces remain a weakness. C2 stratum A missed its separate 95% criterion.
- Two seeds fall short of the recommended five. No across-seed variance was estimated.
- The preregistered development curve expanded from 1M-5M to 1M-8M. It does not measure confirmation performance over time.
- This report covers generated v2-style stacks, the default body and ground starts. It predates tests of other bodies and player-built layouts.

## 6. Historical reproduction commands

Full execution requires the original builds and checkpoints. The confirmation runner refuses to start if `started.json` exists.

```powershell
python scripts/check_eval_separation.py --confirm
powershell scripts/audit_confirm_set.ps1
python scripts/check_onnx_consistency.py
python scripts/run_confirm_eval.py
python scripts/analyze_confirm_eval.py
python scripts/run_c2_curve.py
python scripts/analyze_c2_curve.py
```
