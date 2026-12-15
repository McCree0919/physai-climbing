using System;
using System.Collections.Generic;
using PhysicalAI.Climber;
using UnityEngine;

namespace PhysicalAI.WarehouseKit
{
    // Yellow-and-black safety tape on the graspable top edges (visual only; docs/FINAL_LOOK.md). A hand may grip a point of a box's top
    // face when the box is a graspable static box (ClimberSurface, grabbable layer) and nothing but the robot is in the clearance capsule
    // above the point (ClimberBody.CheckCandidate, GripClearance.IsClear). The tape covers the parts of the four top edges where that
    // holds, sampled every Sample metres:
    //   in an arena   the rule itself, GripClearance.IsClear on the arena's colliders (ArenaClear);
    //   in the build view (boxes without colliders) the same capsule test by geometry on upright boxes (GeometricClear), which the
    //                 FinalLook tests compare with the physics rule.
    // The tape wraps the edge: a strip on the top and one down the outer side, lying on the box look's edge battens (Tall, Wide: Proud)
    // or on the pallet deck (Step); at most Proud + Thickness (0.015 m) out of the box. Renderers only, no collider, no shadows.
    public static class WarehouseEdgeTape
    {
        public const float Width=.035f,Thickness=.003f,Sample=.025f;
        public const string RootName="Edge tape";

        public struct Box {public Vector3 Center;public Quaternion Rotation;public Vector3 Size;} // size before rotation, upright (yaw only)
        public struct Run {public int Edge;public float From,To;} // edge 0: -z, 1: +z (along x); 2: -x, 3: +x (along z); metres from the edge start

        public static bool Upright(Quaternion r)=>Vector3.Dot(r*Vector3.up,Vector3.up)>.999f;
        static float Length(Box b,int edge)=>edge<2?b.Size.x:b.Size.z;
        // A point of a top edge, in the frame the box is given in.
        public static Vector3 EdgePoint(Box b,int edge,float u)
        {
            Vector3 h=b.Size*.5f;
            var local=edge<2?new Vector3(-h.x+u,h.y,edge==0?-h.z:h.z):new Vector3(edge==2?-h.x:h.x,h.y,-h.z+u);
            return b.Center+b.Rotation*local;
        }
        // Clear stretches of the four top edges: consecutive clear samples, each run widened by half a sample (within the edge).
        public static List<Run> ClearRuns(Box b,Func<Vector3,bool> clear)
        {
            var runs=new List<Run>();
            for(int edge=0;edge<4;edge++)
            {
                float length=Length(b,edge);int n=Mathf.Max(1,Mathf.CeilToInt(length/Sample-1e-4f));float step=length/n;
                int start=-1;
                for(int i=0;i<=n+1;i++)
                {
                    bool ok=i<=n&&clear(EdgePoint(b,edge,i*step));
                    if(ok&&start<0)start=i;
                    if(!ok&&start>=0)
                    {
                        runs.Add(new Run {Edge=edge,From=Mathf.Max(0,(start-.5f)*step),To=Mathf.Min(length,(i-.5f)*step)});start=-1;
                    }
                }
            }
            return runs;
        }

        // The grip rule in an arena: GripClearance.IsClear with the arena's own body parts (torso and hands) not counting as occluders.
        public static Func<Vector3,bool> ArenaClear(BoxCollider support,ClimberBody arena)
        {
            var parts=arena.GetComponentsInChildren<Rigidbody>(true);
            Rigidbody Part(int i)=>i<parts.Length?parts[i]:null;
            if(parts.Length>3)throw new InvalidOperationException(arena.name+": more than torso and two hands");
            return p=>GripClearance.IsClear(support,p,arena.transform,Part(0),Part(1),Part(2));
        }
        // The same clearance capsule by geometry (vertical capsule against upright boxes; world up), for boxes without colliders.
        public static bool GeometricClear(Vector3 point,int support,IList<Box> boxes)
        {
            float r=GripClearance.Radius,y0=point.y+GripClearance.SurfaceGap+r,y1=point.y+GripClearance.SurfaceGap+GripClearance.Height-r;
            for(int i=0;i<boxes.Count;i++)
            {
                if(i==support)continue;var b=boxes[i];Vector3 h=b.Size*.5f;
                Vector3 local=Quaternion.Inverse(b.Rotation)*(point-b.Center);
                float dx=Mathf.Max(0,Mathf.Abs(local.x)-h.x),dz=Mathf.Max(0,Mathf.Abs(local.z)-h.z);
                float bottom=b.Center.y-h.y,top=b.Center.y+h.y,dy=Mathf.Max(0,Mathf.Max(bottom-y1,y0-top));
                if(dx*dx+dy*dy+dz*dz<r*r)return false;
            }
            return true;
        }

        // How far the box look's top-edge detail stands out: edge battens on Tall and Wide crates, the flush pallet deck on Step.
        public static float Offset(string preset)=>preset==WarehouseBoxLook.Step?0:WarehouseBoxLook.Proud;

        // Tape pieces of one box, under parent (the frame the box is given in); returns the box's tape root (null if no run).
        public static Transform Build(Transform parent,string name,Box b,IList<Run> runs,float offset,Material material)
        {
            if(runs.Count==0)return null;
            var root=new GameObject(name).transform;root.SetParent(parent,false);root.localPosition=b.Center;root.localRotation=b.Rotation;
            Vector3 h=b.Size*.5f;float t=Thickness,w=Width,o=offset;
            foreach(var run in runs)
            {
                float len=run.To-run.From;if(len<=1e-4f)continue;
                bool alongX=run.Edge<2;int sign=run.Edge==0||run.Edge==2?-1:1;
                float mid=(alongX?-h.x:-h.z)+(run.From+run.To)*.5f;
                float lift=alongX?0:.0005f; // where an x edge and a z edge tape meet at a corner, the z edge tape lies on top
                float across=alongX?h.z:h.x;
                // top strip: from the outer side of the edge detail inward; side strip: from the top down, a thickness higher to close the corner
                var top=new Vector3(0,h.y+o+t/2+lift,sign*(across+o-w/2));
                var side=new Vector3(0,h.y+o+t-(w+t)/2,sign*(across+o+t/2+lift));
                var topSize=new Vector3(len,t,w);var sideSize=new Vector3(len,w+t,t);
                var yaw=alongX?Quaternion.identity:Quaternion.Euler(0,-90,0); // local x along the edge, local z across (outward = sign)
                Vector3 Place(Vector3 v)=>alongX?new Vector3(mid,v.y,v.z):new Vector3(v.z,v.y,mid);
                Piece(root,"Tape top",Place(top),yaw,topSize,material);
                Piece(root,"Tape side",Place(side),yaw,sideSize,material);
            }
            return root;
        }
        static void Piece(Transform p,string name,Vector3 center,Quaternion rotation,Vector3 size,Material m)
        {
            var g=new GameObject(name);g.transform.SetParent(p,false);g.transform.localPosition=center;g.transform.localRotation=rotation;
            g.AddComponent<MeshFilter>().sharedMesh=WarehouseMeshes.Box(size,.1f);
            var r=g.AddComponent<MeshRenderer>();r.sharedMaterial=m;r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}
