# Climbing Box Structures Never Seen in Training

CS 6983 Physical AI, World Models, and Games | Fall 2026

Can a climber trained on a small set of box stacks reach the top of a new one? The Unity agent controls two telescoping arms with PPO. A rule-based grasp attaches each hand to a reachable box top. Training rewards gains in torso height and gradually introduces harder steps.

## Watch or run the demo

[Watch the 63-second video](docs/media/demo_policy_1080p.mp4) or run the included seed 2026 ONNX policy. The video shows four selected successful climbs. The table below covers the full scored set.

1. Clone the repository and open its root in Unity 6000.3.24f1 on Windows. Allow Unity to resolve ML-Agents 4.0.0. Inference requires no Python setup.
2. Choose **Tools > Demo > Build DemoPolicy Scene (C2 s2026 inference)** to verify the model and generate the scene.
3. Open [DemoPolicy.unity](Assets/Scenes/DemoPolicy.unity) and press Play. Use a 16:9 Game view. Stop any training listener on port 5004 first.
4. Press **C** to switch camera modes, **Left/Right** to change arenas, **H** to toggle the HUD and **L** to toggle labels.

To design a stack, open [HumanStructureBuilder.unity](Assets/Scenes/HumanStructureBuilder.unity) and follow the [editor guide](docs/HUMAN_STRUCTURES_GUIDE.md).

## Held-out results

Each policy ran 20 deterministic episodes from the ground per feasible structure. Of 161 structures, 160 passed the geometry check. Each cell is the mean success rate across structures.

| Difficulty | Scored structures | Seed 2026 | Seed 2027 |
| --- | ---: | ---: | ---: |
| Easy | 41 | 100.0% | 100.0% |
| Standard | 59 | 93.7% | 77.7% |
| Hard | 60 | 94.2% | 81.1% |

[Protocol](docs/LAYER3_CONFIRMATION_PREREG.md) · [Evaluation report](docs/LAYER3_FINAL_ACCEPTANCE.md) · [Per-structure results](docs/data/confirm/structures.csv) · [Summary and confidence intervals](docs/data/confirm/summary.json)

## Code and reproduction

- [Body and grasping](Assets/Scripts/Climber/) · [Structure generation](Assets/Scripts/Structures/) · [Learning](Assets/Scripts/Learning/) · [Tests](Assets/Tests/)
- [Training setup](docs/SETUP_LAYER0.md) · [C2 configuration](config/climb_curriculum_c2.yaml) · [Training runner](scripts/run_curriculum_c2.py) · [Evaluation runner](scripts/run_confirm_eval.py)
- [Editor tools](Assets/Editor/) generate scenes and builds. [Structure sets](structures/) contain the frozen inputs. Preserve their line endings for checksum verification.

This course snapshot includes the demo policy and archived confirmation results. Full evaluation requires player builds and both training checkpoints, which are excluded. Historical commit IDs and references to additional experiments in the reports refer to the development repository.

## Additional experiment: G1 humanoid climbing

[Watch a two-level climb and inspect the G1 results](docs/g1/README.md). In a separate MuJoCo experiment, a geometry-based controller changed grip locations between crates. The evidence includes a fixed-grip comparison, all 120 registered layouts and a runnable planner check.

## Use of AI tools
The implementation was written mainly by the AI coding assistants Claude Code and Codex under the direction of the authors, who set the research direction, designed the experiments and acceptance criteria, made the key decisions and reviewed the results. The paper was also written with AI assistance.
