using UnityEngine;

namespace PhysicalAI.WarehouseKit
{
    // Warehouse look of the three climbing box presets (visual only; docs/FINAL_LOOK.md). The box itself (size, mass, collider, physics
    // material) is unchanged; this builds renderer-only pieces around it, in box-local axes (centre at the origin, size before rotation):
    //   Step  a stack of pallets held by two plastic straps (a dark core behind the gaps keeps the box reading as solid)
    //   Tall  an upright wooden crate: plank sides, edge battens, a middle rail and a diagonal brace in each half
    //   Wide  a low plywood shipping crate on its own pallet base, with edge and upright battens and steel corner brackets
    // Nothing stands more than Proud + 5 mm (0.017 m) out of the box; no colliders, rigidbodies or joints.
    public static class WarehouseBoxLook
    {
        public const string Step="Step",Tall="Tall",Wide="Wide";
        public const float Proud=.012f,MaxProud=.02f;

        // Preset from the size when the structure document does not say: 0.75 m or taller is Tall, a long footprint is Wide, else Step.
        public static string Classify(Vector3 size)
        {
            if(size.y>=.75f)return Tall;
            float a=Mathf.Max(size.x,size.z),b=Mathf.Min(size.x,size.z);return a>=1.3f*b?Wide:Step;
        }

        public static Transform Build(Transform parent,string name,string preset,Vector3 size,WarehouseLook look)
        {
            var root=new GameObject(name).transform;root.SetParent(parent,false);
            switch(preset)
            {
                case Tall:TallCrate(root,size,look);break;
                case Wide:WideCrate(root,size,look);break;
                default:PalletStack(root,size,look);break;
            }
            return root;
        }

        static Transform Piece(Transform p,string name,Vector3 center,Vector3 size,Material m,Quaternion? rotation=null,float tile=1)
        {
            var g=new GameObject(name);g.transform.SetParent(p,false);g.transform.localPosition=center;g.transform.localRotation=rotation??Quaternion.identity;
            g.AddComponent<MeshFilter>().sharedMesh=WarehouseMeshes.Box(size,tile);g.AddComponent<MeshRenderer>().sharedMaterial=m;return g.transform;
        }
        static float Batten(Vector3 s)=>Mathf.Min(.06f,Mathf.Min(s.x,Mathf.Min(s.y,s.z))/4);

        // Twelve edge battens of a box region (centre c, size s), each standing Proud out of both adjacent faces.
        static void Battens(Transform p,Vector3 c,Vector3 s,float b,Material m)
        {
            float q=Proud;Vector3 h=s*.5f;float ox=h.x+q-b/2,oy=h.y+q-b/2,oz=h.z+q-b/2;
            foreach(int a in new[] {-1,1})foreach(int k in new[] {-1,1})
            {
                Piece(p,"Batten x",c+new Vector3(0,a*oy,k*oz),new Vector3(s.x+2*q,b,b),m);
                Piece(p,"Batten y",c+new Vector3(a*ox,0,k*oz),new Vector3(b,s.y,b),m);
                Piece(p,"Batten z",c+new Vector3(a*ox,k*oy,0),new Vector3(b,b,s.z),m);
            }
        }
        // A diagonal brace that fits inside a wi x hi opening of a side face (same construction as the kit's crates).
        static void Brace(Transform p,float wi,float hi,float b,Vector3 at,bool zFace,int sign,Material m)
        {
            if(wi<=2*b||hi<=2*b)return;
            float q=Proud,a=Mathf.Atan2(hi,wi);float len=Mathf.Min((wi-b*Mathf.Sin(a))/Mathf.Cos(a),(hi-b*Mathf.Cos(a))/Mathf.Sin(a));
            var rot=zFace?Quaternion.Euler(0,0,sign*a*Mathf.Rad2Deg):Quaternion.Euler(sign*a*Mathf.Rad2Deg,0,0)*Quaternion.Euler(0,90,0);
            Piece(p,"Brace",at,new Vector3(len,b,q),m,rot);
        }

        static void TallCrate(Transform p,Vector3 s,WarehouseLook look)
        {
            float b=Batten(s),q=Proud;Vector3 h=s*.5f;
            Piece(p,"Boards",Vector3.zero,s,look.CrateWood);
            Battens(p,Vector3.zero,s,b,look.FrameWood);
            float wx=s.x+2*q-2*b,wz=s.z+2*q-2*b,open=s.y+2*q-2*b;
            bool split=s.y>=.75f&&open>3*b;
            if(split)
            {
                // middle rail around the four sides, a brace in each half (opposite directions)
                Piece(p,"Middle rail",new Vector3(0,0,-(h.z+q/2)),new Vector3(wx,b,q),look.FrameWood);Piece(p,"Middle rail",new Vector3(0,0,h.z+q/2),new Vector3(wx,b,q),look.FrameWood);
                Piece(p,"Middle rail",new Vector3(-(h.x+q/2),0,0),new Vector3(q,b,wz),look.FrameWood);Piece(p,"Middle rail",new Vector3(h.x+q/2,0,0),new Vector3(q,b,wz),look.FrameWood);
                float half=(open-b)/2,y=b/2+half/2;
                foreach(int side in new[] {-1,1})foreach(int k in new[] {-1,1})
                {
                    Brace(p,wx,half,b,new Vector3(0,k*y,side*(h.z+q/2)),true,side*k,look.FrameWood);
                    Brace(p,wz,half,b,new Vector3(side*(h.x+q/2),k*y,0),false,side*k,look.FrameWood);
                }
            }
            else foreach(int side in new[] {-1,1})
            {
                Brace(p,wx,open,b,new Vector3(0,0,side*(h.z+q/2)),true,side,look.FrameWood);
                Brace(p,wz,open,b,new Vector3(side*(h.x+q/2),0,0),false,side,look.FrameWood);
            }
        }

        // One pallet filling a region (centre c, size s): bottom boards, 3 x 3 blocks, stringers and a slatted deck whose top is the region top.
        static void Pallet(Transform p,Vector3 c,Vector3 s,Material m)
        {
            Vector3 h=s*.5f;float t=Mathf.Min(.022f,s.y/6),y0=c.y-h.y,bx=Mathf.Min(.14f,s.x/5),bz=Mathf.Min(.12f,s.z/5);
            float[] xs={-h.x+bx/2,0,h.x-bx/2};float[] zs={-h.z+bz/2,0,h.z-bz/2};
            foreach(var z in zs)Piece(p,"Bottom board",new Vector3(c.x,y0+t/2,c.z+z),new Vector3(s.x,t,bz),m);
            float blockH=s.y-3*t;
            foreach(var x in xs)foreach(var z in zs)Piece(p,"Block",new Vector3(c.x+x,y0+t+blockH/2,c.z+z),new Vector3(bx,blockH,bz),m,null,.5f);
            foreach(var x in xs)Piece(p,"Stringer",new Vector3(c.x+x,y0+t+blockH+t/2,c.z),new Vector3(bx,t,s.z),m);
            int boards=Mathf.Max(3,Mathf.RoundToInt(s.z/.18f));float bw=Mathf.Min(.1f,s.z/(boards*1.4f)),gap=(s.z-boards*bw)/(boards-1);
            for(int i=0;i<boards;i++)Piece(p,"Deck board",new Vector3(c.x,y0+s.y-t/2,c.z-h.z+bw/2+i*(bw+gap)),new Vector3(s.x,t,bw),m);
        }

        static void PalletStack(Transform p,Vector3 s,WarehouseLook look)
        {
            Vector3 h=s*.5f;int n=Mathf.Clamp(Mathf.RoundToInt(s.y/.125f),1,8);float lh=s.y/n;
            for(int i=0;i<n;i++)Pallet(p,new Vector3(0,-h.y+lh*(i+.5f),0),new Vector3(s.x,lh,s.z),look.PalletWood);
            Piece(p,"Shadow core",Vector3.zero,new Vector3(Mathf.Max(.01f,s.x-.12f),Mathf.Max(.01f,s.y-.012f),Mathf.Max(.01f,s.z-.12f)),look.Shadow);
            const float st=.004f,sw=.035f;
            foreach(int k in new[] {-1,1})
            {
                float z=k*s.z/4;
                Piece(p,"Strap",new Vector3(0,h.y+st/2,z),new Vector3(s.x+2*st,st,sw),look.Strap);
                Piece(p,"Strap",new Vector3(-(h.x+st/2),0,z),new Vector3(st,s.y,sw),look.Strap);Piece(p,"Strap",new Vector3(h.x+st/2,0,z),new Vector3(st,s.y,sw),look.Strap);
            }
        }

        static void WideCrate(Transform p,Vector3 s,WarehouseLook look)
        {
            Vector3 h=s*.5f;float q=Proud,pb=Mathf.Min(.14f,s.y*.3f);
            Pallet(p,new Vector3(0,-h.y+pb/2,0),new Vector3(s.x,pb,s.z),look.PalletWood);
            var cs=new Vector3(s.x,s.y-pb,s.z);var cc=new Vector3(0,-h.y+pb+cs.y/2,0);float b=Batten(cs);
            Piece(p,"Panels",cc,cs,look.Plywood,null,1.2f);
            Battens(p,cc,cs,b,look.FrameWood);
            // upright battens about every 0.6 m on the faces, flush with the edge battens
            void Uprights(float length,bool alongX)
            {
                int k=Mathf.Max(0,Mathf.RoundToInt(length/.6f)-1);
                for(int i=1;i<=k;i++)foreach(int side in new[] {-1,1})
                {
                    float u=-length/2+i*length/(k+1);
                    if(alongX)Piece(p,"Upright batten",cc+new Vector3(u,0,side*(h.z+q/2)),new Vector3(b,cs.y,q),look.FrameWood);
                    else Piece(p,"Upright batten",cc+new Vector3(side*(h.x+q/2),0,u),new Vector3(q,cs.y,b),look.FrameWood);
                }
            }
            Uprights(s.x,true);Uprights(s.z,false);
            // steel brackets over the eight corners of the crate body, 5 mm larger than the battens
            float e=b+.01f,ox=h.x+q-b/2,oy=cs.y/2+q-b/2,oz=h.z+q-b/2;
            foreach(int a in new[] {-1,1})foreach(int k in new[] {-1,1})foreach(int c in new[] {-1,1})
                Piece(p,"Corner bracket",cc+new Vector3(a*ox,k*oy,c*oz),Vector3.one*e,look.Steel);
        }
    }
}
