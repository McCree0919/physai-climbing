using UnityEngine;

namespace PhysicalAI.WarehouseKit
{
    // Name labels always face the camera: parallel to its image plane, so the text stays level on screen (no perspective roll).
    public sealed class WarehouseLabel : MonoBehaviour
    {
        void LateUpdate(){var c=Camera.main;if(c!=null)transform.rotation=c.transform.rotation;}
    }
}
