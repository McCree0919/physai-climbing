using UnityEngine;

namespace PhysicalAI.WarehouseKit
{
    // Preview camera: left or right drag rotates around the target, wheel zooms, middle drag pans, F resets.
    public sealed class WarehouseOrbitCamera : MonoBehaviour
    {
        public Vector3 Target=new Vector3(0,1,2);public float Yaw=-25,Pitch=22,Distance=16;
        public float MinDistance=1.5f,MaxDistance=40;
        Vector3 startTarget;float startYaw,startPitch,startDistance;
        void Awake(){startTarget=Target;startYaw=Yaw;startPitch=Pitch;startDistance=Distance;Place();}
        void LateUpdate()
        {
            if(Input.GetMouseButton(0)||Input.GetMouseButton(1)){Yaw+=Input.GetAxis("Mouse X")*4;Pitch=Mathf.Clamp(Pitch-Input.GetAxis("Mouse Y")*4,-5,85);}
            if(Input.GetMouseButton(2)){Target-=transform.right*Input.GetAxis("Mouse X")*Distance*.02f+transform.up*Input.GetAxis("Mouse Y")*Distance*.02f;}
            float wheel=Input.mouseScrollDelta.y;if(wheel!=0)Distance=Mathf.Clamp(Distance*Mathf.Pow(.9f,wheel),MinDistance,MaxDistance);
            if(Input.GetKeyDown(KeyCode.F)){Target=startTarget;Yaw=startYaw;Pitch=startPitch;Distance=startDistance;}
            Place();
        }
        public void Place()
        {
            var r=Quaternion.Euler(Pitch,Yaw,0);transform.SetPositionAndRotation(Target-r*Vector3.forward*Distance,r);
        }
    }

}
