# G1 humanoid climbing in MuJoCo

Can the robot change its grip location between two crates? In trial **u052**, the first grip put the midpoint between the palms about 40 mm to one side of the start line. The next rim required a grip about 40 mm on the opposite side. The online planner found a reachable pair using foot positions and loads. The fixed-midpoint controller stopped on the same layout.

[Watch the 34-second replay](G1-15-turn.mp4) (download the MP4 if needed) | [Online verification](online/verify.json) | [Fixed verification](fixed/verify.json)

![Recorded G1 reach toward the second crate](G1-15-turn-reach.png)

## Results across the registered layouts

| Layouts | Registered | Online passes | Fixed passes |
| --- | ---: | ---: | ---: |
| Single level | 20 | 18 | 18 |
| Offset | 32 | 31 | 31 |
| Required side change | 40 | 36 | 0 |
| Detour | 16 | 15 | 15 |
| Outside supported geometry | 12 | 0 | 0 |
| Total | 120 | 100 | 64 |

Both planners rejected the same 12 layouts before simulation. Of 108 attempted layouts, 8 failed with online selection. All 36 extra passes were in the required side-change group. These are generated layouts with fixed crates and idealized palm attachments in MuJoCo 3.17.0. The G1 controller uses geometry and feedback, independently of the Unity PPO experiment. No hardware or human-designed test set was evaluated here.

## Verify the evidence

Run `python -B docs/g1/check.py` from the repository root with Python and NumPy. The script checks file hashes, runs the [planner](planner15.py) on all [registered layouts](layouts.jsonl), reconstructs both u052 decisions from recorded feedback and counts the accepted trials in [exam.csv](exam.csv). Use the primary and control rows for the table. The other rows cover recovery and ablation tests.

[Layout registration](preregistration.md) | [Evaluation protocol](G1_15_PROTOCOL.md) | [Video provenance](G1-15-turn.json)

This selection comes from the G1-15 experiment tree at `b9b1bdd`. The layout reader uses the bundled crate catalog instead of a Unity asset path. The video is a selected replay with slow motion and pauses. Its provenance also lists raw physics archives and frames omitted here. The check reads archived physics verdicts and does not rerun the simulator.

## English edition

The original [snapshot](https://github.com/McCree0919/physai-climbing/tree/41e7cff/docs/g1) retains the source documents and checksums. This edition translates the registration, protocol, catalog labels, planner messages and the reason field of 24 unsupported rows. All 344 trial records retain their original scores. The English replay uses the same recorded trajectory, timing and camera paths. The [visual model license](UNITREE-LICENSE.txt) accompanies the replay.
