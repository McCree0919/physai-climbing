using UnityEngine;

namespace PhysicalAI.WarehouseKit
{
    // Two-link inverse kinematics for the visual arms: shoulder -> elbow -> hand with fixed segment lengths. The elbow bends towards the
    // pole direction. If the hand is farther than upper + fore, the arm is drawn straight towards it (the physical arm is a distance limit,
    // not two links, so this only affects the drawing).
    public static class TwoLinkIK
    {
        public static Vector3 Elbow(Vector3 shoulder,Vector3 hand,float upper,float fore,Vector3 pole)
        {
            Vector3 d=hand-shoulder;float dist=d.magnitude;
            if(dist<1e-5f)return shoulder+pole.normalized*upper;
            Vector3 dir=d/dist;
            float reach=upper+fore;
            if(dist>=reach-1e-5f)return shoulder+dir*upper;
            float minReach=Mathf.Abs(upper-fore)+1e-5f;if(dist<minReach){dist=minReach;}
            float a=(upper*upper-fore*fore+dist*dist)/(2*dist);float h=Mathf.Sqrt(Mathf.Max(0,upper*upper-a*a));
            Vector3 bend=Vector3.ProjectOnPlane(pole,dir);
            if(bend.sqrMagnitude<1e-8f)bend=Vector3.ProjectOnPlane(Vector3.down,dir);
            if(bend.sqrMagnitude<1e-8f)bend=Vector3.ProjectOnPlane(Vector3.forward,dir);
            return shoulder+dir*a+bend.normalized*h;
        }
    }
}
