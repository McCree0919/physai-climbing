using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PhysicalAI.HumanBuildPlay
{
    // The structure being built in the in-game builder, without any rendering or input: candidate placement (grid snap, drop onto the
    // highest top under the footprint, validity with a short reason), place, delete, clear and undo. Grid and rules are HumanBuildRules,
    // the same as the editor tool, so a structure built here saves to the same JSON as the same boxes placed with Tools/Human Structures.
    public sealed class HumanBuildModel
    {
        public struct Candidate {public HumanBoxSpec Box;public bool Ok;public string Reason;}
        enum Kind {Place,Delete,Clear}
        readonly List<HumanBoxSpec> boxes=new List<HumanBoxSpec>();
        readonly Stack<(Kind kind,List<(int index,HumanBoxSpec box)> items)> undo=new Stack<(Kind,List<(int,HumanBoxSpec)>)>();
        int named;
        public IReadOnlyList<HumanBoxSpec> Boxes=>boxes;
        public int Count=>boxes.Count;
        public int Version {get;private set;} // changes whenever the structure changes
        public bool CanUndo=>undo.Count>0;
        public float TopHeight=>boxes.Count==0?0:boxes.Max(b=>HumanBuildRules.BoundsOf(b).max.y);

        // A box of this preset whose centre is wanted at (x, z): snapped to the grid and resting on the highest top under its footprint.
        // With size (free-size mode): a box of that size, started from the preset (its density), edges on the grid.
        public Candidate Evaluate(string preset,bool rotated,float x,float z,Vector3? size=null)
        {
            if(size==null)
            {
                var pos=HumanBuildRules.DropPosition(x,z,HumanBuildRules.Footprint(preset,rotated),boxes.Select(HumanBuildRules.BoundsOf));
                return Validate(new HumanBoxSpec($"Box {named+1} ({preset})",preset,pos,rotated));
            }
            var s=size.Value;var spec=new HumanBoxSpec($"Box {named+1} ({preset} {s.x:0.00}x{s.y:0.00}x{s.z:0.00})",preset,Vector3.zero,rotated,s);
            spec.Position=HumanBuildRules.AlignedDropPosition(x,z,HumanBuildRules.FootprintOf(spec),boxes.Select(HumanBuildRules.BoundsOf));
            return Validate(spec);
        }

        // Whether a box may be added as it is, and if not, a short reason. Arena, start zone, support and interpenetration are the editor
        // tool's rules; the centre-of-mass test is stricter than the save check and only stops boxes that would tip over when saved.
        public Candidate Validate(HumanBoxSpec box)
        {
            var c=new Candidate {Box=box,Ok=false};var B=HumanBuildRules.BoundsOf(box);var others=boxes.Select(HumanBuildRules.BoundsOf).ToList();
            if(boxes.Count>=HumanBuildRules.MaxBoxes)c.Reason=$"Limit of {HumanBuildRules.MaxBoxes} boxes";
            else if(HumanBuildRules.OutsideArena(B))c.Reason="Outside the arena";
            else if(HumanBuildRules.InStartZone(B))c.Reason="Keep the start area clear";
            else if(others.Any(o=>HumanBuildRules.Overlap3D(B,o)))c.Reason="This box overlaps another box";
            else if(!HumanBuildRules.Grounded(B)&&!others.Any(o=>HumanBuildRules.RestsOn(B,o)))c.Reason="Unsupported box. Place it on a surface.";
            else if(!CenterSupported(B,others))c.Reason="Unsupported center of mass. Move the box inward.";
            else c.Ok=true;
            return c;
        }

        // The box centre must lie inside the convex hull of its contact areas (2 cm margin); on the ground it always does.
        public static bool CenterSupported(Bounds B,IEnumerable<Bounds> others)
        {
            if(HumanBuildRules.Grounded(B))return true;
            var points=new List<Vector2>();
            foreach(var o in others)if(HumanBuildRules.RestsOn(B,o))
            {
                float x0=Mathf.Max(B.min.x,o.min.x),x1=Mathf.Min(B.max.x,o.max.x),z0=Mathf.Max(B.min.z,o.min.z),z1=Mathf.Min(B.max.z,o.max.z);
                points.Add(new Vector2(x0,z0));points.Add(new Vector2(x1,z0));points.Add(new Vector2(x1,z1));points.Add(new Vector2(x0,z1));
            }
            var hull=Hull(points);if(hull.Count<3)return false;
            var p=new Vector2(B.center.x,B.center.z);
            for(int i=0;i<hull.Count;i++)
            {
                Vector2 a=hull[i],e=hull[(i+1)%hull.Count]-a;float length=e.magnitude;if(length<1e-6f)continue;
                if((e.x*(p.y-a.y)-e.y*(p.x-a.x))/length<.02f)return false; // counter-clockwise hull: inside is to the left of every edge
            }
            return true;
        }
        static List<Vector2> Hull(List<Vector2> points)
        {
            var p=points.Distinct().OrderBy(v=>v.x).ThenBy(v=>v.y).ToList();if(p.Count<3)return p;
            float Cross(Vector2 o,Vector2 a,Vector2 b)=>(a.x-o.x)*(b.y-o.y)-(a.y-o.y)*(b.x-o.x);
            var h=new List<Vector2>();
            foreach(var v in p){while(h.Count>=2&&Cross(h[h.Count-2],h[h.Count-1],v)<=1e-9f)h.RemoveAt(h.Count-1);h.Add(v);}
            for(int i=p.Count-2,t=h.Count+1;i>=0;i--){var v=p[i];while(h.Count>=t&&Cross(h[h.Count-2],h[h.Count-1],v)<=1e-9f)h.RemoveAt(h.Count-1);h.Add(v);}
            h.RemoveAt(h.Count-1);return h;
        }

        public bool Place(Candidate c)
        {
            if(!c.Ok||!Validate(c.Box).Ok)return false;
            named++;boxes.Add(c.Box);undo.Push((Kind.Place,new List<(int,HumanBoxSpec)> {(boxes.Count-1,c.Box)}));Version++;return true;
        }

        // Index of the box that supports another one (that box would float), or -1.
        public int SupportedBy(int index)
        {
            var B=HumanBuildRules.BoundsOf(boxes[index]);
            for(int i=0;i<boxes.Count;i++)if(i!=index&&HumanBuildRules.RestsOn(HumanBuildRules.BoundsOf(boxes[i]),B))return i;
            return -1;
        }
        // Null when deleted, otherwise why not.
        public string Delete(int index)
        {
            if(index<0||index>=boxes.Count)return "Point at a box first";
            if(SupportedBy(index)>=0)return "Remove the box on top first";
            undo.Push((Kind.Delete,new List<(int,HumanBoxSpec)> {(index,boxes[index])}));boxes.RemoveAt(index);Version++;return null;
        }
        public void Clear()
        {
            if(boxes.Count==0)return;
            undo.Push((Kind.Clear,boxes.Select((b,i)=>(i,b)).ToList()));boxes.Clear();Version++;
        }
        public bool Undo()
        {
            if(undo.Count==0)return false;var (kind,items)=undo.Pop();
            switch(kind)
            {
                case Kind.Place:boxes.RemoveAt(items[0].index);break;
                case Kind.Delete:boxes.Insert(items[0].index,items[0].box);break;
                case Kind.Clear:boxes.Clear();boxes.AddRange(items.OrderBy(t=>t.index).Select(t=>t.box));break;
            }
            Version++;return true;
        }

        // Nearest box hit by a ray (index, distance, hit point and outward face normal), or -1.
        public int Raycast(Ray ray,out float distance,out Vector3 point,out Vector3 normal)
        {
            int best=-1;distance=float.MaxValue;point=normal=Vector3.zero;
            for(int i=0;i<boxes.Count;i++)
            {
                var b=HumanBuildRules.BoundsOf(boxes[i]);
                if(!b.IntersectRay(ray,out float d)||d>=distance)continue;
                best=i;distance=d;point=ray.GetPoint(d);normal=FaceNormal(b,point);
            }
            return best;
        }
        static Vector3 FaceNormal(Bounds b,Vector3 p)
        {
            var local=p-b.center;var e=b.extents;
            float nx=Mathf.Abs(Mathf.Abs(local.x)-e.x),ny=Mathf.Abs(Mathf.Abs(local.y)-e.y),nz=Mathf.Abs(Mathf.Abs(local.z)-e.z);
            if(ny<=nx&&ny<=nz)return local.y>=0?Vector3.up:Vector3.down;
            return nx<=nz?(local.x>=0?Vector3.right:Vector3.left):(local.z>=0?Vector3.forward:Vector3.back);
        }

        // Where a new box should go for the point under the mouse: on a top face or the ground, centred there; on a side face, next to it.
        public bool Target(Ray ray,string preset,bool rotated,out Candidate candidate,Vector3? size=null)
        {
            candidate=default;var f=size==null?HumanBuildRules.Footprint(preset,rotated):HumanBuildRules.FootprintOf(new HumanBoxSpec("",preset,Vector3.zero,rotated,size.Value));
            int hit=Raycast(ray,out float d,out var point,out var normal);
            float groundT=ray.direction.y<-1e-4f?-ray.origin.y/ray.direction.y:float.MaxValue;
            Vector3 at;
            if(hit>=0&&d<=groundT)at=normal.y>.5f?point:normal.y<-.5f?point:point+Vector3.Scale(normal,f*.5f+Vector3.one*.01f);
            else if(groundT<float.MaxValue&&groundT<500)at=ray.GetPoint(groundT);
            else return false;
            candidate=Evaluate(preset,rotated,at.x,at.z,size);return true;
        }
    }
}
