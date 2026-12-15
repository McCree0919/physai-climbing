# Live climbing demo

Open the project in Unity **6000.3.24f1** on Windows. The first import may need internet access to restore packages. The project includes the C2 seed 2026 ONNX model. Unity runs it locally in the Editor.

## Build and climb in one scene

1. Open [HumanBuildPlay.unity](../Assets/Scenes/HumanBuildPlay.unity). Press **Play**, select the **Game** view, and click inside it. A 16:9 view works well.
2. Select a box with **1** (Step), **2** (Tall) or **3** (Wide). Place it near the striped start area, leaving space for the robot. A green preview means the box can be placed.
3. Place another box on top. Leave part of the lower box exposed so the robot can pull itself up.
4. Click **Try AI Climb**. The scene checks the layout, settles the boxes, and starts the policy from the ground. You can leave **Author** blank and skip **Save**.
5. Use **3x speed** to speed up the trial. Click **Back to build** or press **Esc** or **B** to keep editing the same stack. **Try again** repeats the trial with the same deterministic policy.

A green preview checks placement. The robot can still fail to climb a valid stack. Live attempts are separate from the reported evaluation.

## Controls

| Action | Control |
| --- | --- |
| Place or remove a box | Left-click to place. Right-click to remove a top box. |
| Rotate | R |
| Undo or clear | Ctrl+Z or **Undo**. Press C for **Clear**. |
| Orbit, zoom or pan | Right-drag, scroll or middle-drag |
| Reset the camera | F |
| Change width, height or depth in **Free size** | Q/A, W/S or E/D in 0.05 m steps |
| Restore the selected preset dimensions | **Reset size** |

Choose **Presets** or **Free size** before placing boxes. Switching modes clears the layout after confirmation. Press Enter after typing in the author field to restore keyboard shortcuts.

## Optional saving

Enter an author ID using lowercase letters or digits and click **Save**. The project writes a JSON file under `structures/human-v1/` or `structures/human-v1-freeform/`. Stopping Play clears unsaved edits. The scene uses Editor services for layout checks and saving, so run it in Unity Editor Play mode.

For a hands-off replay, open [DemoPolicy.unity](../Assets/Scenes/DemoPolicy.unity) and press Play. The four arenas cycle through selected successful examples. The [demo video](media/demo_policy_1080p.mp4) shows a recording of that policy.
