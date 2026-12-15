# Climbing Box Structures Never Seen in Training

CS 6983 Physical AI, World Models, and Games | Fall 2026

Can a climber trained on a small set of box stacks reach the top of a new one? The Unity agent controls two telescoping arms with PPO. A rule-based grasp attaches each hand to a reachable box top. Training rewards gains in torso height and gradually introduces harder steps.

## Live demo · Build a stack and watch the AI climb

[Download the Unity project](https://github.com/McCree0919/physai-climbing/archive/refs/heads/main.zip) · [Controls and walkthrough](docs/HUMAN_BUILD_PLAY_GUIDE.md) · [Watch the 63-second video](docs/media/demo_policy_1080p.mp4)

1. Extract the ZIP and add the folder containing `Assets`, `Packages` and `ProjectSettings` to Unity Hub. Open it in **Unity 6000.3.24f1** on Windows and let Unity import the packages.
2. Open [Assets/Scenes/HumanBuildPlay.unity](Assets/Scenes/HumanBuildPlay.unity), press **Play** and click the **Game** view.
3. Press **1**, **2** or **3** to select a box. Press **R** to rotate and left-click to place the green preview.
4. Click **Try AI Climb** to run the included policy on your layout. Press **Esc** to return to building.

This scene runs entirely in the Unity Editor. No Python installation, training or manual save is needed.

## Watch the automatic replay

The automatic replay uses the seed 2026 policy on selected layouts. The table below covers the full scored set.

1. Clone the repository and open its root in Unity 6000.3.24f1 on Windows. Allow Unity to resolve ML-Agents 4.0.0. Inference requires no Python setup.
2. Choose **Tools > Demo > Build DemoPolicy Scene (C2 s2026 inference)** to verify the model and generate the scene.
3. Open [DemoPolicy.unity](Assets/Scenes/DemoPolicy.unity) and press Play. Use a 16:9 Game view. Stop any training listener on port 5004 first.
4. Press **C** to switch camera modes, **Left/Right** to change arenas, **H** to toggle the HUD and **L** to toggle labels.

For the separate edit-mode layout tool, open [HumanStructureBuilder.unity](Assets/Scenes/HumanStructureBuilder.unity) and follow the [editor guide](docs/HUMAN_STRUCTURES_GUIDE.md).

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

