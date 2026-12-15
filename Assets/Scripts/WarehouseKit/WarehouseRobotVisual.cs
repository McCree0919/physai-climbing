using System.Collections.Generic;
using PhysicalAI.Climber;
using UnityEngine;

namespace PhysicalAI.WarehouseKit
{
    [System.Serializable] public struct WarehouseRobotLook
    {
        public Material Shell,Dark,Joint,Accent,Visor,LedFree,LedGrip;
    }

    // Visual only (docs/WAREHOUSE_KIT.md): draws the climber as a robot with a chassis, a sensor head, two-segment arms (two-link IK every
    // frame) and grippers whose indicator light turns green while the hand grips. The physical body is unchanged: a torso and two hands.
    // The rig is a separate hierarchy (never a child of a rigidbody), has no colliders, rigidbodies or joints, and only reads the body's
    // public state (ClimberBody.GetBodyState / GetHandState) in LateUpdate, after physics.
    public sealed class WarehouseRobotVisual : MonoBehaviour
    {
        public const float UpperArm=.45f,Forearm=.45f; // upper + fore = ClimberBody.ArmLength (0.9 m)
        public static readonly Vector3[] Shoulders={new Vector3(-.3f,.28f,0),new Vector3(.3f,.28f,0)}; // ClimberBody's shoulder offsets (preview poses)

        [SerializeField] ClimberBody body;                         // live source (Play mode)
        [SerializeField] Transform torsoPose,leftPose,rightPose;   // static source (preview scene)
        public bool PreviewLeftGrabbed,PreviewRightGrabbed;
        [SerializeField] Renderer[] hidden=new Renderer[0];        // the physical body's own renderers, hidden while the rig is shown
        [SerializeField] Transform chassis;
        [SerializeField] Transform[] upper=new Transform[2],fore=new Transform[2],elbow=new Transform[2],gripper=new Transform[2];
        [SerializeField] Renderer[] led=new Renderer[2];
        [SerializeField] Material ledFree,ledGrip;
        readonly Vector3[] elbows=new Vector3[2];
        public Vector3 ElbowPosition(int arm)=>elbows[arm];
        public Transform Chassis=>chassis;

        public void Follow(ClimberBody climber,params Renderer[] hideRenderers){body=climber;torsoPose=leftPose=rightPose=null;hidden=hideRenderers??new Renderer[0];SetHidden(isActiveAndEnabled);Apply();}
        public void Pose(Transform torso,Transform left,Transform right,bool leftGrabbed,bool rightGrabbed)
        {body=null;torsoPose=torso;leftPose=left;rightPose=right;PreviewLeftGrabbed=leftGrabbed;PreviewRightGrabbed=rightGrabbed;Apply();}

        void OnEnable()=>SetHidden(true);
        void OnDisable()=>SetHidden(false);
        void SetHidden(bool hide){foreach(var r in hidden)if(r!=null)r.enabled=!hide;}
        void LateUpdate()=>Apply();

        bool Read(out Vector3 torso,out Quaternion rotation,Vector3[] shoulder,Vector3[] hand,bool[] grabbed)
        {
            if(body!=null)
            {
                var t=body.transform;var s=body.GetBodyState();torso=t.TransformPoint(s.Position);rotation=t.rotation*s.Rotation;
                for(int i=0;i<2;i++){var h=body.GetHandState((HandId)i);hand[i]=t.TransformPoint(h.Position);shoulder[i]=t.TransformPoint(h.ShoulderPosition);grabbed[i]=h.Grabbed;}
                return true;
            }
            if(torsoPose==null||leftPose==null||rightPose==null){torso=default;rotation=Quaternion.identity;return false;}
            torso=torsoPose.position;rotation=torsoPose.rotation;hand[0]=leftPose.position;hand[1]=rightPose.position;
            grabbed[0]=PreviewLeftGrabbed;grabbed[1]=PreviewRightGrabbed;
            for(int i=0;i<2;i++)shoulder[i]=torso+rotation*Shoulders[i];
            return true;
        }

        readonly Vector3[] shoulderBuf=new Vector3[2],handBuf=new Vector3[2];readonly bool[] grabBuf=new bool[2];
        public void Apply()
        {
            if(chassis==null||!Read(out var torso,out var rotation,shoulderBuf,handBuf,grabBuf))return;
            chassis.SetPositionAndRotation(torso,rotation);
            for(int i=0;i<2;i++)
            {
                float side=i==0?-1:1;Vector3 s=shoulderBuf[i],h=handBuf[i];
                Vector3 e=TwoLinkIK.Elbow(s,h,UpperArm,Forearm,rotation*new Vector3(side*.3f,-1,-.6f));elbows[i]=e;
                Segment(upper[i],s,e);Segment(fore[i],e,h);elbow[i].position=e;
                Vector3 forward=h-e;if(forward.sqrMagnitude<1e-8f)forward=rotation*Vector3.forward;
                Vector3 up=Vector3.ProjectOnPlane(rotation*Vector3.up,forward);if(up.sqrMagnitude<1e-8f)up=Vector3.ProjectOnPlane(rotation*Vector3.back,forward);
                gripper[i].SetPositionAndRotation(h,Quaternion.LookRotation(forward,up));
                var m=grabBuf[i]?ledGrip:ledFree;if(led[i]!=null&&led[i].sharedMaterial!=m)led[i].sharedMaterial=m;
            }
        }
        // A unit cylinder (height 2 along y, diameter 1) stretched between two points; x/z scale keeps the diameter set at creation.
        static void Segment(Transform t,Vector3 a,Vector3 b)
        {
            Vector3 d=b-a;float len=d.magnitude;t.position=(a+b)*.5f;
            t.rotation=len>1e-6f?Quaternion.FromToRotation(Vector3.up,d/len):Quaternion.identity;
            var s=t.localScale;t.localScale=new Vector3(s.x,Mathf.Max(len,1e-4f)*.5f,s.z);
        }

        // ---------------- construction (editor builder and tests) ----------------
        static readonly Dictionary<PrimitiveType,Mesh> meshes=new Dictionary<PrimitiveType,Mesh>();
        public static Mesh PrimitiveMesh(PrimitiveType type)
        {
            if(meshes.TryGetValue(type,out var m)&&m!=null)return m;
            var g=GameObject.CreatePrimitive(type);m=g.GetComponent<MeshFilter>().sharedMesh;DestroyImmediate(g);return meshes[type]=m; // only the shared mesh is kept
        }
        // A renderer-only part (no collider).
        public static Transform Part(Transform parent,string name,PrimitiveType type,Vector3 position,Vector3 scale,Material material,Quaternion? rotation=null)
        {
            var g=new GameObject(name);g.transform.SetParent(parent,false);g.transform.localPosition=position;g.transform.localRotation=rotation??Quaternion.identity;g.transform.localScale=scale;
            g.AddComponent<MeshFilter>().sharedMesh=PrimitiveMesh(type);g.AddComponent<MeshRenderer>().sharedMaterial=material;return g.transform;
        }

        public static WarehouseRobotVisual Create(string name,WarehouseRobotLook look,Transform parent=null)
        {
            var root=new GameObject(name);if(parent!=null)root.transform.SetParent(parent,false);
            var v=root.AddComponent<WarehouseRobotVisual>();v.ledFree=look.LedFree;v.ledGrip=look.LedGrip;
            var c=new GameObject("Chassis").transform;c.SetParent(root.transform,false);v.chassis=c;
            var x90=Quaternion.Euler(0,0,90);var z90=Quaternion.Euler(90,0,0);
            // The whole chassis (head included) stays inside the physical torso box: 0.60 x 0.80 x 0.35 m, centre at the chassis origin,
            // i.e. x +-0.30, y +-0.40, z +-0.175 (decision 2026-12-12; checked by WarehouseKitTests).
            // torso: chest, abdomen, pelvis, base plate
            Part(c,"Chest",PrimitiveType.Cube,new Vector3(0,.09f,0),new Vector3(.54f,.42f,.31f),look.Shell);
            Part(c,"Abdomen",PrimitiveType.Cube,new Vector3(0,-.20f,0),new Vector3(.42f,.16f,.26f),look.Dark);
            Part(c,"Pelvis",PrimitiveType.Cube,new Vector3(0,-.33f,0),new Vector3(.52f,.10f,.30f),look.Shell);
            Part(c,"Base plate",PrimitiveType.Cube,new Vector3(0,-.385f,0),new Vector3(.58f,.03f,.33f),look.Joint);
            Part(c,"Chest panel",PrimitiveType.Cube,new Vector3(0,.07f,.158f),new Vector3(.34f,.18f,.01f),look.Visor);
            Part(c,"Chest light",PrimitiveType.Cube,new Vector3(0,.21f,.159f),new Vector3(.26f,.03f,.012f),look.Accent);
            for(int s=-1;s<=1;s+=2)Part(c,"Side vent",PrimitiveType.Cube,new Vector3(s*.272f,.07f,0),new Vector3(.01f,.26f,.18f),look.Dark);
            Part(c,"Battery pack",PrimitiveType.Cube,new Vector3(0,.07f,-.163f),new Vector3(.36f,.32f,.02f),look.Dark);
            Part(c,"Battery light",PrimitiveType.Cube,new Vector3(0,.18f,-.1735f),new Vector3(.2f,.02f,.002f),look.Accent);
            for(int i=0;i<2;i++)
            {
                float sx=i==0?-1:1;var sh=Shoulders[i];
                Part(c,i==0?"Left shoulder":"Right shoulder",PrimitiveType.Cylinder,new Vector3(sx*.265f,sh.y,sh.z),new Vector3(.14f,.035f,.14f),look.Shell,x90);
                Part(c,i==0?"Left shoulder cap":"Right shoulder cap",PrimitiveType.Cylinder,new Vector3(sx*.297f,sh.y,sh.z),new Vector3(.10f,.003f,.10f),look.Joint,x90);
            }
            // sensor head (compact, between the shoulders): visor band with two eyes, ear sensors, lidar cap on top
            Part(c,"Neck",PrimitiveType.Cylinder,new Vector3(0,.3025f,0),new Vector3(.08f,.0025f,.08f),look.Joint);
            Part(c,"Head",PrimitiveType.Cube,new Vector3(0,.35f,0),new Vector3(.20f,.09f,.16f),look.Shell);
            Part(c,"Visor",PrimitiveType.Cube,new Vector3(0,.352f,.035f),new Vector3(.21f,.045f,.10f),look.Visor);
            for(int s=-1;s<=1;s+=2)
            {
                Part(c,s<0?"Left eye":"Right eye",PrimitiveType.Cylinder,new Vector3(s*.05f,.352f,.087f),new Vector3(.03f,.003f,.03f),look.Accent,z90);
                Part(c,s<0?"Left ear":"Right ear",PrimitiveType.Cylinder,new Vector3(s*.106f,.35f,-.02f),new Vector3(.05f,.006f,.05f),look.Dark,x90);
            }
            Part(c,"Lidar",PrimitiveType.Cylinder,new Vector3(0,.395f,-.01f),new Vector3(.10f,.005f,.10f),look.Dark);
            Part(c,"Lidar ring",PrimitiveType.Cylinder,new Vector3(0,.395f,-.01f),new Vector3(.104f,.002f,.104f),look.Accent);
            for(int i=0;i<2;i++)
            {
                string side=i==0?"Left":"Right";
                v.upper[i]=Part(root.transform,side+" upper arm",PrimitiveType.Cylinder,Vector3.zero,new Vector3(.08f,.2f,.08f),look.Shell);
                v.fore[i]=Part(root.transform,side+" forearm",PrimitiveType.Cylinder,Vector3.zero,new Vector3(.07f,.2f,.07f),look.Shell);
                v.elbow[i]=Part(root.transform,side+" elbow",PrimitiveType.Sphere,Vector3.zero,Vector3.one*.1f,look.Joint);
                var g=new GameObject(side+" gripper").transform;g.SetParent(root.transform,false);v.gripper[i]=g;
                Part(g,"Wrist",PrimitiveType.Cylinder,new Vector3(0,0,-.075f),new Vector3(.07f,.025f,.07f),look.Joint,z90);
                Part(g,"Palm",PrimitiveType.Cube,new Vector3(0,0,-.025f),new Vector3(.13f,.07f,.07f),look.Dark);
                for(int s=-1;s<=1;s+=2)
                {
                    Part(g,s<0?"Finger L":"Finger R",PrimitiveType.Cube,new Vector3(s*.045f,0,.045f),new Vector3(.025f,.05f,.09f),look.Joint);
                    Part(g,s<0?"Pad L":"Pad R",PrimitiveType.Cube,new Vector3(s*.031f,0,.07f),new Vector3(.006f,.04f,.04f),look.Dark);
                }
                v.led[i]=Part(g,"Indicator",PrimitiveType.Sphere,new Vector3(0,.04f,-.03f),Vector3.one*.028f,look.LedFree).GetComponent<Renderer>();
            }
            return v;
        }
    }
}
