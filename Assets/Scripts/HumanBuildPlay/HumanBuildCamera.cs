using PhysicalAI.Climber;
using UnityEngine;

namespace PhysicalAI.HumanBuildPlay
{
    // Camera of the in-game builder. Build: orbit around a pivot (hold right mouse button and drag to rotate, wheel to zoom, hold middle
    // button and drag to pan, F for the default view). AI try-out: side view that follows the climber's torso (wheel still zooms).
    [RequireComponent(typeof(Camera))]
    public sealed class HumanBuildCamera : MonoBehaviour
    {
        public Vector3 DefaultPivot=new Vector3(0,.5f,2f);
        public float DefaultYaw=-35,DefaultPitch=42,DefaultDistance=17;
        public float RotateSpeed=.25f,ZoomStep=.12f,MinDistance=3,MaxDistance=45;
        public Vector3 SideDirection=new Vector3(1,.28f,-.42f);
        public float FollowDistance=3.8f; // try-out follow view (was 6.5 m; closer so the robot is large in the frame)
        [HideInInspector] public bool InputEnabled=true; // false while a dialog is open
        [HideInInspector] public bool KeysEnabled=true;  // false while the author field has the keyboard
        Vector3 pivot;float yaw,pitch,distance;ClimberBody follow;Vector3 smooth;float followDistance;
        public bool Following=>follow!=null;

        void Awake(){ResetView();var c=GetComponent<Camera>();c.fieldOfView=45;c.nearClipPlane=.05f;c.farClipPlane=300;}
        public void ResetView(){pivot=DefaultPivot;yaw=DefaultYaw;pitch=DefaultPitch;distance=DefaultDistance;Apply();}
        public void Follow(ClimberBody body){follow=body;followDistance=FollowDistance;if(body!=null)smooth=body.transform.TransformPoint(body.GetBodyState().Position);}
        public void StopFollowing(){follow=null;Apply();}

        void Update()
        {
            float wheel=Input.mouseScrollDelta.y;
            if(follow!=null){if(wheel!=0)followDistance=Mathf.Clamp(followDistance*Mathf.Exp(-wheel*ZoomStep),MinDistance,MaxDistance);return;}
            if(!InputEnabled)return;
            if(Input.GetMouseButton(1)){yaw+=Input.GetAxisRaw("Mouse X")*RotateSpeed*20;pitch=Mathf.Clamp(pitch-Input.GetAxisRaw("Mouse Y")*RotateSpeed*20,5,88);}
            if(Input.GetMouseButton(2))
            {
                float k=distance*.0025f*20;
                var right=transform.right;var forward=Vector3.ProjectOnPlane(transform.forward,Vector3.up).normalized;
                pivot-=(right*Input.GetAxisRaw("Mouse X")+forward*Input.GetAxisRaw("Mouse Y"))*k;
                pivot.x=Mathf.Clamp(pivot.x,-15,15);pivot.z=Mathf.Clamp(pivot.z,-12,16);
            }
            if(wheel!=0)distance=Mathf.Clamp(distance*Mathf.Exp(-wheel*ZoomStep),MinDistance,MaxDistance);
            if(KeysEnabled&&Input.GetKeyDown(KeyCode.F))ResetView();
        }
        void LateUpdate()
        {
            if(follow==null){Apply();return;}
            var torso=follow.transform.TransformPoint(follow.GetBodyState().Position);
            smooth=Vector3.Lerp(smooth,torso,1-Mathf.Exp(-3*Time.unscaledDeltaTime));
            var center=smooth+Vector3.up*.25f;
            var position=center+SideDirection.normalized*followDistance;var rotation=Quaternion.LookRotation(center-position,Vector3.up);
            float k=1-Mathf.Exp(-4*Time.unscaledDeltaTime);
            transform.position=Vector3.Lerp(transform.position,position,k);transform.rotation=Quaternion.Slerp(transform.rotation,rotation,k);
        }
        void Apply()
        {
            var rotation=Quaternion.Euler(pitch,yaw,0);
            transform.rotation=rotation;transform.position=pivot-rotation*Vector3.forward*distance;
        }
    }
}
