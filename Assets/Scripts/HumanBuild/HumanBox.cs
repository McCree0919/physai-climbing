using UnityEngine;

namespace PhysicalAI.HumanBuild
{
    public enum HumanBoxPreset { Step, Tall, Wide }

    // One hand-placed box in the human structure builder scene (Tools/Human Structures). Editor-only data: the editor snaps its
    // transform (0.05 m grid, 90 degree yaw, preset size) and exports it with BoxStackGenerator.Box; it has no runtime behaviour.
    [DisallowMultipleComponent]
    public sealed class HumanBox : MonoBehaviour
    {
        public HumanBoxPreset Preset=HumanBoxPreset.Step;
    }
}
