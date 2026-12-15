# Physical AI climbing

Layer 0 introduces ReachAgent, a reproducible 16-arena training scene and PPO configuration.

## Environment

| Component | Version |
| --- | --- |
| Operating system | Windows x64 |
| Unity Editor | 6000.3.24f1 |
| Unity ML-Agents | com.unity.ml-agents 4.0.0 |
| Python | 3.10.12 |
| Conda environment | mlagents |
| Python packages | mlagents 1.1.0 and mlagents-envs 1.1.0 |
| Windows PyTorch | 2.7.1, CUDA 12.8 wheel (RTX 5080) |

Default local Unity executable: `C:\Program Files\Unity\Hub\Editor\6000.3.24f1\Editor\Unity.exe`.

## Install Conda and ML-Agents

Install Miniforge, Miniconda or Anaconda. Open PowerShell with Conda initialized.

```powershell
conda create -n mlagents python=3.10.12 -y
conda activate mlagents
python -m pip install --upgrade pip
```

On Windows install CUDA PyTorch before ML-Agents. The reference RTX 5080 used the CUDA 12.8 wheel with a compatible NVIDIA driver. For DLL loading errors, check the Microsoft Visual C++ x64 Redistributable.

```powershell
python -m pip install torch==2.7.1 --index-url https://download.pytorch.org/whl/cu128
python -m pip install setuptools==80.9.0 huggingface-hub==0.23.5
python -m pip install mlagents-envs==1.1.0 mlagents==1.1.0
python -m pip check
python -c "import torch; print(torch.__version__); print('CUDA available:', torch.cuda.is_available())"
mlagents-learn --help
```

Check for `CUDA available: True` before GPU training. If grpcio fails to build, run `conda install grpcio=1.48.2 -c conda-forge` and retry.

The reference setup uses `%USERPROFILE%\miniforge3\envs\mlagents` and leaves system Python 3.14 unchanged. Reopen PowerShell and run `conda activate mlagents`. If Conda is unavailable in the current session, initialize it as follows.

```powershell
(& "$env:USERPROFILE\miniforge3\Scripts\conda.exe" shell.powershell hook) | Out-String | Invoke-Expression
conda activate mlagents
```

ML-Agents 1.1.0 uses `pkg_resources`, so keep setuptools 80.9.0. The deprecation warning did not affect training. Pin huggingface-hub to 0.23.5 for API compatibility. The RTX 5080 requires a Blackwell-compatible build. The older PyTorch 2.2.2 and CUDA 12.1 pairing is unsuitable. See [PyTorch 2.7](https://pytorch.org/blog/pytorch-2-7/).

See [ML-Agents 4.0 installation](https://docs.unity.cn/Packages/com.unity.ml-agents@4.0/manual/Installation.html).

## Project layout

| Directory | Contents |
| --- | --- |
| Assets/Scripts/ | Runtime C# |
| Assets/Editor/ | Scene generators and build tools |
| Assets/Prefabs/ | Generated ReachArena.prefab |
| Assets/Scenes/ | Generated ReachTraining.unity |
| Assets/Materials/ | Arena materials |
| Packages/ | Manifest and dependency lock |
| ProjectSettings/ | Project settings and editor version |
| config/ | Trainer YAML |
| scripts/ | Training, compilation and build tools |
| structures/ | Layout JSON |
| results/ | Training outputs and acceptance logs, ignored by Git |
| Builds/ | Player builds, ignored by Git |

Create ignored output directories as needed. Track Unity `.meta` files and `Packages/packages-lock.json`. Empty folders can use `.gitkeep`.

## Batch validation

Close the project in Unity and run from the repository root.

```powershell
New-Item -ItemType Directory -Force results, Builds | Out-Null
$unity = 'C:\Program Files\Unity\Hub\Editor\6000.3.24f1\Editor\Unity.exe'
$process = Start-Process -FilePath $unity -ArgumentList '-batchmode -nographics -quit -projectPath . -logFile results/task1-unity.log' -NoNewWindow -Wait -PassThru
$process.ExitCode
Select-String -Path results/task1-unity.log -Pattern 'com.unity.ml-agents|error CS|compilation failed|Exiting batchmode'
```

First import requires Unity Package Registry access. Expect exit code 0, no C# compiler errors, `com.unity.ml-agents@4.0.0` in the import log and `Library/ScriptAssemblies/Unity.ML-Agents.dll`.

In **Window > Package Manager**, confirm ML Agents 4.0.0 and check the Console for compiler errors. Scenes and prefabs are generated automatically. Leave physics settings unchanged.

On 2026-11-09 the first import passed all checks. The local log `results/task1-unity.log` recorded a shutdown message `Curl error 42: Callback aborted` without affecting compilation or exit status.

## Generate the training scene

Outside Play mode choose **Tools > Build Reach Arena**. This opens `Assets/Scenes/ReachTraining.unity` and writes `Assets/Prefabs/ReachArena.prefab` and materials. Regeneration replaces those files. Keep manual work elsewhere.

The 4 by 4 grid uses 10 by 10 platforms spaced 20 units apart. Crossing the arena boundary ends the episode. Each Reach agent has five observations, two continuous actions, Decision Period 5, force repeated each physics step and MaxStep 1000. The target is a trigger and the ball has a Rigidbody. The scene includes an overhead camera and light.

Alternatively, close Unity and generate the scene in batch mode.

```powershell
$unity = 'C:\Program Files\Unity\Hub\Editor\6000.3.24f1\Editor\Unity.exe'
$process = Start-Process -FilePath $unity -ArgumentList '-batchmode -nographics -quit -projectPath . -executeMethod ReachArenaBuilder.Build -logFile results/task3-unity.log' -NoNewWindow -Wait -PassThru
$process.ExitCode
```

## Train in the editor

1. Activate the `mlagents` environment.
2. Choose **Tools > Build Reach Arena** or open `Assets/Scenes/ReachTraining.unity`. Keep Play off and Behavior Type at **Default**.
3. In a terminal at the repository root run the following.

   ```powershell
   conda activate mlagents
   mlagents-learn config/reach.yaml --run-id=reach_v0
   ```

4. Wait for the trainer to request the environment, then press **Play**. All 16 agents share the Reach policy. PPO counts samples across the behavior with `max_steps: 500000` and `summary_freq: 10000`.
5. Press Ctrl+C to stop and save. Use `--resume` for an existing run or choose a fresh ID. Only use `--force` to deliberately overwrite results.

Start TensorBoard in a second terminal.

```powershell
conda activate mlagents
tensorboard --logdir results --port 6006
```

Open `http://localhost:6006` for cumulative reward, episode length and `Reach/Success` after the first summary. Keep `results/reach_v0/` outside Git.

For manual control stop training, temporarily set **Heuristic Only**, press Play and focus the Game view. WASD or arrows control all 16 agents together. Discard temporary scene changes.

## Windows command-line scripts

Run PowerShell from the root or call the scripts by absolute path. Generate and save the scene first, then close Unity for compilation and builds.

```powershell
# Compile in batch mode and raise an error on failure
.\scripts\compile_check.ps1

# Build the existing ReachTraining scene
.\scripts\build.ps1
```

The tools read `ProjectSettings/ProjectVersion.txt` and look under Unity Hub. For a custom location add `-UnityPath 'D:\Unity\Editor\Unity.exe'`. If local script policy requires it, the original process-only invocation was `powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1`.

The scripts check exit codes and `results/compile_check.log` or `results/build.log`. They ignore Hub token refresh notices but fail on licensing errors. A successful build requires `REACH_BUILD_SUCCEEDED` and the executable.

`-executeMethod BuildScript.Build` targets only `Assets/Scenes/ReachTraining.unity` independently of the Build Settings list. Install desktop Build Support for the host platform. Keep `Builds/Reach/Reach.exe` together with Reach_Data, UnityPlayer.dll and the other build files. Generate a missing scene with **Tools > Build Reach Arena**.

Train with the built environment while Unity is closed.

```powershell
conda activate mlagents
.\scripts\train.ps1 -RunId reach_v0

# Resume an interrupted run
.\scripts\train.ps1 -RunId reach_v0 -Resume
```

Equivalent trainer command

```powershell
mlagents-learn config/reach.yaml --env=Builds/Reach/Reach.exe --num-envs=4 --no-graphics --run-id=reach_v0
```

The script supplies the absolute executable path to `--env` and runs at the project root. Four headless processes with 16 arenas each share one Reach policy across 64 agents. Supply a run ID. Use `-Resume` to continue a run or choose a new ID to preserve earlier results.

Expect connection messages, the Reach behavior and PPO settings followed by increasing step counts and mean rewards every 10,000 steps. Initialization can take time. No game window or Play prompt is expected. Stop stale training processes if the port is occupied.

In a second activated terminal run `tensorboard --logdir results --port 6006` and open `http://localhost:6006`. Inspect `Environment/Cumulative Reward`, `Environment/Episode Length` and `Reach/Success` after the first summary. Look for overall improvement despite fluctuations. Outputs go to `results/<run-id>/`. Ctrl+C requests a save and shutdown.

See [executable environments](https://unity-technologies.github.io/ml-agents/Learning-Environment-Executable/) and [parallel training](https://unity-technologies.github.io/ml-agents/Training-ML-Agents/).

On 2026-11-09 both scripts exited successfully and produced a roughly 122 MB build. The headless smoke test loaded assemblies and PhysX before manual shutdown. Trainer connectivity awaited Python installation. The local logs include `results/player-smoke.log`.

## End-to-end validation

Subsequent Python installation and training completed the connectivity checks.

`reach_v0` finished 500,000 steps with four environments on the RTX 5080 and exported `results/reach_v0/Reach.onnx` and checkpoints. Compilation, builds, dependency checks, GPU execution, communication and TensorBoard reads passed.

The final training window reached 10.17% success, the last ten averaged 5.54% and deterministic ONNX evaluation scored 0/112. This policy remained unsuitable for the reaching task.

Preserve `reach_v0`. Use `.\scripts\train.ps1 -RunId reach_v1` for the next run. Reward, training configuration and project physics stayed unchanged.

## Low-friction comparison and debugging

**Tools > Build Reach Arena** now assigns `Assets/Materials/ReachLowFriction.physicMaterial` to both ball and platform. Static and dynamic friction are 0.1, bounce is 0 and both combine modes are Average. ProjectSettings, ReachAgent, the five observations, reward, mass, damping and trainer configuration stayed unchanged.

`scripts/reach_debug.py` drives the built environment through ML-Agents independently of training.

```powershell
conda activate mlagents
# Check whether the velocity feedback controller succeeds at least once for every agent
python scripts/reach_debug.py controller --output results/reach_v1-controller.json
# Measure small actions, sustained maximum force and a maximum pulse with braking over ten decisions per agent
python scripts/reach_debug.py probes --output results/reach_v1-probes.json
# Evaluate exactly 112 deterministic ONNX episodes with seed 2026
python scripts/reach_debug.py evaluate --model results/reach_v1/Reach.onnx --episodes 112 --output results/reach_v1-evaluation.json
```

Install `onnxruntime==1.19.2` for model evaluation. Use `--env` for older builds, `--seed` for randomness and `--worker-id` for communication. The controller uses the original five observations without adding position. Probe speeds average only uninterrupted original episodes. Successes and failures are separate. The pulse applies (1,1) for one decision, (-1,-1) for one and zero thereafter.

Lower friction reduced the small-action dead zone. Sustained maximum force could still cause falls, recorded as failures without damping or speed adjustments. The 500,000-step v1 run retained `config/reach.yaml`. Previous outputs were preserved under `Builds/Reach_v0/` and `results/reach_v0/`.

Deterministic evaluation improved from 0/112 for v0 to 112/112 for v1. Mean success over the last ten windows rose from 5.54% to 99.86%. Mean episode length fell from 178.92 to 9.32 decisions. The maximum-force stress test still crossed the boundary.

## Layer 1. Body and static grips

The body and manual and scripted controllers in `Assets/Scripts/Climber/` are independent of Reach. This stage predates reinforcement learning integration.

Choose **Tools > Build Layer 1 Climber Arenas** to open `Assets/Scenes/ClimberTraining.unity`. Press Play and focus the Game view for manual control of arena 0. F1 resets and toggles the 16-arena scripted demonstration. Inspect the arena root for reach, targets, grip, active force ratio and peak constraint load. Enable **Log Diagnostics** for one-second reports. Grip uses layer index 8 through a component LayerMask without changing the layer definitions or collision matrix.

Select left, right or both hands with 1, 2 or 3. WASD moves the target relative to the shoulder. Q/E lowers or raises it. The wheel adjusts effort by 0.05 from 0.70. Space toggles grip and R resets. While gripping, Q lifts the torso and S moves it onto the platform. The HUD shows grip requests, contacts, cooldown, effort, active force, targets, torso height and rejection reasons. The camera follows the climber.

Close Unity before running PlayMode tests.

```powershell
.\scripts\test_layer1.ps1
# For a custom Unity path add -UnityPath 'D:\Unity\Editor\Unity.exe'
```

The script rebuilds the scene, runs Test Runner without `-quit`, checks exit status, compiler output and NUnit XML, then restores automatically changed editor settings. See `results/layer1-tests.xml`, `results/layer1-tests.log` and `results/layer1-generate.log`.

## Layer 2. Static JSON structures and generation

The original static implementation omitted authoring UI and moving boxes.

The generator uses the script only as a smoke test. It never filters by scripted success. The object limit is 32. Proposed 10 to 30 kg dynamic boxes were outside this stage.

Box stacks settle dynamically before freezing. Rung walls remain regression examples. Dynamic gripping at runtime was outside scope. Generate 20 candidates per difficulty with `.\scripts\generate_box_stacks.ps1` and test with `.\scripts\test_layer2.ps1`. Use **Tools > Structures > Build Box Smoke Scenes** and play `Assets/Scenes/BoxSingleSmoke.unity` or `Assets/Scenes/BoxStepsSmoke.unity`.

## Layer 3. Climb agent and PPO calibration

The agent uses 327 local observations, six hand-target increments and two binary grip requests. Effort is 1.0 for free hands and 0.7 while gripping. There is no recurrent memory. The earlier body and scenes remain unchanged.

Close Unity before running the following commands.

```powershell
.\scripts\build_climb.ps1
.\scripts\test_climb.ps1
conda activate mlagents
python scripts/climb_preflight.py
$runId = 'climb_pilot_repeat_s2026'
python scripts/climb_pilot.py --pilot-seconds 660 --pilot-profile "results/$runId-profile" config/climb_pilot.yaml --env Builds/Climb/Climb.exe --run-id $runId --seed 2026 --num-envs 1 --no-graphics --torch-device cuda:0 --env-args "--climb-output=results/$runId-runtime"
```

Use a fresh run ID. The wrapper saves at 660 seconds with 60 seconds of warmup and about 600 seconds of throughput measurement. The configured step limit prevents premature termination. Timing instrumentation stays in memory and leaves trainer files and optimization unchanged. JSONL logs PPO updates, steps and GPU usage by PyTorch and the entire device. CSV logs completed episodes and terminations. Run `tensorboard --logdir results`.

**Tools > Climb > Build Two-Step Training Scene** generates `Assets/Scenes/ClimbTraining.unity` with 16 ground-start arenas. Connect the trainer and press Play. Disconnected heuristic actions are zero. This calibration preceded demonstration starts, behavioral cloning and a frozen 50-layout-per-difficulty set. It cannot establish generalization.

**Tools > Structures > Generate Static Examples** writes four verified layouts under `structures/`. **Tools > Structures > Build Static JSON Demo** opens `Assets/Scenes/StaticStructureDemo.unity`. Play the scripted three grip transfers and mantle. The manual scene is separate.

Close Unity before testing.

```powershell
.\scripts\test_layer2.ps1
```

The script generates examples and scenes, runs Layer 1 and static PlayMode tests, checks compilation and XML, and restores automatic editor changes. See `results/layer2-static-tests.xml`. Runtime APIs in `PhysicalAI.Structures` include `StaticWallGenerator.Generate(difficulty, seed)`, `StaticStabilityValidator.SaveVerified(path, document)` and `StaticStructureLoader.LoadFile(path, position, rotation, scripted)`. Saving and loading repeat validation. Boxes are fixed supports. The loader accepts custom layouts while the automatic controller handles the standard four-rung route only.
