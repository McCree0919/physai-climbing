using System;
using System.Collections.Generic;
using PhysicalAI.Climber;
using UnityEngine;

namespace PhysicalAI.WarehouseKit
{
    // Warehouse look of one climbing arena (visual only; docs/FINAL_LOOK.md). Every static box of the arena except the ground gets a
    // WarehouseBoxLook visual under a separate root, and the box's own renderer is switched off (Renderer.enabled only: its collider,
    // layer, physics material and transform are untouched). The visuals are rebuilt whenever the arena's static boxes change (StructureSwap
    // replaces them at episode start). The charging station follows the goal; the robot visual (WarehouseRobotVisual) replaces the
    // renderers of the torso and hands. Reads the arena, never writes physics state.
    [DefaultExecutionOrder(500)] // after the scene controllers' LateUpdate, before rendering
    public sealed class WarehouseArenaDresser : MonoBehaviour
    {
        [SerializeField] ClimberBody body;
        [SerializeField] WarehouseLook look;
        [SerializeField] Transform visuals;
        [SerializeField] WarehouseCharger charger;
        [SerializeField] WarehouseRobotVisual robot;
        public Func<string,string> PresetOf; // box id -> Step / Tall / Wide from the structure document; null or unknown: WarehouseBoxLook.Classify
        readonly List<Transform> boxes=new List<Transform>();readonly List<int> signature=new List<int>();readonly List<Transform> scratch=new List<Transform>();
        public bool Visible=>visuals!=null&&visuals.gameObject.activeSelf; // from the scene state (a plain field would not survive saving)
        public int DressedBoxes=>boxes.Count;
        public int TapedBoxes {get;private set;} // graspable boxes with at least one clear top-edge stretch (WarehouseEdgeTape)
        public Transform Visuals=>visuals;
        public WarehouseCharger Charger=>charger;
        public WarehouseRobotVisual Robot=>robot;
        public ClimberBody Body=>body;

        public void Configure(ClimberBody arena,WarehouseLook warehouseLook,Transform visualRoot,WarehouseCharger station,WarehouseRobotVisual robotVisual)
        {body=arena;look=warehouseLook;visuals=visualRoot;charger=station;robot=robotVisual;}

        public static bool IsGround(Transform t)=>t.name=="ground"||t.name=="Ground";
        public static bool IsStaticBox(Transform t)=>t.gameObject.activeSelf&&t.GetComponent<Rigidbody>()==null&&t.GetComponent<BoxCollider>()!=null&&!IsGround(t);
        // Renderers the look replaces: the arena's static boxes, its ground slab (the warehouse floor shows instead, as the scenes hid it
        // before the look) and, when a robot visual is set, the torso and hands.
        public bool Hides(Renderer r)
        {
            if(body==null||r.transform.parent!=body.transform)return false;
            return r.GetComponent<Rigidbody>()!=null?robot!=null:IsGround(r.transform)||IsStaticBox(r.transform);
        }
        public void SetVisible(bool on)
        {
            if(visuals!=null)visuals.gameObject.SetActive(on);if(charger!=null)charger.gameObject.SetActive(on);if(robot!=null)robot.gameObject.SetActive(on);
        }

        void LateUpdate(){if(body!=null&&look!=null&&visuals!=null)Refresh();}
        public void Refresh()
        {
            scratch.Clear();foreach(Transform t in body.transform)if(IsStaticBox(t))scratch.Add(t);
            bool same=scratch.Count==signature.Count;
            for(int i=0;same&&i<scratch.Count;i++)same=scratch[i].GetInstanceID()==signature[i];
            if(!same)Rebuild();
            foreach(var t in boxes){if(t==null)continue;var r=t.GetComponent<Renderer>();if(r!=null&&r.enabled)r.enabled=false;}
            foreach(Transform t in body.transform)if(IsGround(t)){var r=t.GetComponent<Renderer>();if(r!=null&&r.enabled)r.enabled=false;} // swapped in each episode
            PlaceCharger();
        }
        void Rebuild()
        {
            for(int i=visuals.childCount-1;i>=0;i--)Destroy(visuals.GetChild(i).gameObject);
            visuals.SetPositionAndRotation(body.transform.position,body.transform.rotation);
            boxes.Clear();signature.Clear();
            foreach(var t in scratch)
            {
                var size=Vector3.Scale(t.localScale,t.GetComponent<BoxCollider>().size);
                string preset=PresetOf?.Invoke(t.name);
                if(preset!=WarehouseBoxLook.Step&&preset!=WarehouseBoxLook.Tall&&preset!=WarehouseBoxLook.Wide)preset=WarehouseBoxLook.Classify(size);
                var v=WarehouseBoxLook.Build(visuals,t.name,preset,size,look);v.localPosition=t.localPosition;v.localRotation=t.localRotation;
                boxes.Add(t);signature.Add(t.GetInstanceID());
                presets.Add(preset);
            }
            // safety tape where a hand may grip (the grip rule on this arena's colliders; StructureSwap has synced the new boxes)
            TapedBoxes=0;
            for(int i=0;i<boxes.Count;i++)
            {
                var t=boxes[i];var collider=t.GetComponent<BoxCollider>();
                if(look.Tape==null||t.GetComponent<ClimberSurface>()==null||(body.GrabbableMask.value&(1<<t.gameObject.layer))==0||!WarehouseEdgeTape.Upright(t.localRotation))continue;
                var box=new WarehouseEdgeTape.Box {Center=t.localPosition,Rotation=t.localRotation,Size=Vector3.Scale(t.localScale,collider.size)};
                var clear=WarehouseEdgeTape.ArenaClear(collider,body);
                var runs=WarehouseEdgeTape.ClearRuns(box,p=>clear(body.transform.TransformPoint(p)));
                if(WarehouseEdgeTape.Build(visuals,WarehouseEdgeTape.RootName+" "+t.name,box,runs,WarehouseEdgeTape.Offset(presets[i]),look.Tape)!=null)TapedBoxes++;
            }
            presets.Clear();
        }
        readonly List<string> presets=new List<string>();
        // The charger stands on the highest box top under the goal centre (the goal rule puts the goal 0.6 m above that top).
        void PlaceCharger()
        {
            var goal=body.GetComponent<ClimberGoal>();if(charger==null||goal==null)return;
            Vector3 g=goal.Center;float top=g.y-.6f,best=float.NegativeInfinity,behind=WarehouseCharger.PostBehind+.07f,smallest=WarehouseCharger.PadSize+.04f;
            foreach(var t in boxes)
            {
                if(t==null)continue;var s=Vector3.Scale(t.localScale,t.GetComponent<BoxCollider>().size);var p=t.localPosition;float y=p.y+s.y/2;
                if(Mathf.Abs(g.x-p.x)<=s.x/2&&Mathf.Abs(g.z-p.z)<=s.z/2&&y<=g.y&&y>best){best=y;behind=p.z+s.z/2-g.z;smallest=Mathf.Min(s.x,s.z);}
            }
            if(best>float.NegativeInfinity)top=best;
            charger.transform.SetPositionAndRotation(body.transform.TransformPoint(new Vector3(g.x,top,g.z)),body.transform.rotation);
            charger.Fit(behind,smallest);
        }
    }
}
