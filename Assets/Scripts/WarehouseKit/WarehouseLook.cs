using UnityEngine;

namespace PhysicalAI.WarehouseKit
{
    // Materials of the warehouse look used at runtime (Assets/WarehouseKit/WarehouseLook.asset, written by WarehouseKitBuilder):
    // the box visuals of the Step / Tall / Wide presets (WarehouseBoxLook) and the robot (WarehouseRobotVisual).
    [CreateAssetMenu(menuName="Physical AI/Warehouse Look")]
    public sealed class WarehouseLook : ScriptableObject
    {
        public const string AssetPath="Assets/WarehouseKit/WarehouseLook.asset";
        public Material CrateWood,FrameWood,PalletWood,Plywood,Steel,Strap,Shadow,Tape; // Tape: graspable-edge safety tape (WarehouseEdgeTape)
        public WarehouseRobotLook Robot;
    }
}
