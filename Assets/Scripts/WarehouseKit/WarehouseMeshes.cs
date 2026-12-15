using System.Collections.Generic;
using UnityEngine;

namespace PhysicalAI.WarehouseKit
{
    // Box meshes with metric UVs (a texture keeps its real-world scale on every box size). The editor builder stores them in a mesh asset
    // for prefabs and scenes; Play-mode visuals (WarehouseBoxLook) use the same meshes created at runtime and cached per size.
    public static class WarehouseMeshes
    {
        static readonly Dictionary<string,Mesh> cache=new Dictionary<string,Mesh>();
        public static string Key(Vector3 s,float metresPerTile)=>$"box {s.x:0.###}x{s.y:0.###}x{s.z:0.###} uv{metresPerTile:0.##}";

        public static Mesh Create(Vector3 s,float metresPerTile)
        {
            var v=new List<Vector3>();var n=new List<Vector3>();var uv=new List<Vector2>();var tri=new List<int>();Vector3 h=s*.5f;
            void Face(Vector3 normal,Vector3 right,Vector3 up,float w,float hgt)
            {
                int b=v.Count;Vector3 c=Vector3.Scale(normal,h);
                foreach(var (i,j) in new[] {(-1,-1),(1,-1),(1,1),(-1,1)})
                {
                    Vector3 p=c+right*(i*w*.5f)+up*(j*hgt*.5f);v.Add(p);n.Add(normal);
                    uv.Add(new Vector2(Vector3.Dot(p,right),Vector3.Dot(p,up))/metresPerTile);
                }
                tri.AddRange(new[] {b,b+2,b+1,b,b+3,b+2});
            }
            Face(Vector3.forward,Vector3.left,Vector3.up,s.x,s.y);Face(Vector3.back,Vector3.right,Vector3.up,s.x,s.y);
            Face(Vector3.right,Vector3.forward,Vector3.up,s.z,s.y);Face(Vector3.left,Vector3.back,Vector3.up,s.z,s.y);
            Face(Vector3.up,Vector3.right,Vector3.forward,s.x,s.z);Face(Vector3.down,Vector3.right,Vector3.back,s.x,s.z);
            var m=new Mesh {name=Key(s,metresPerTile)};m.SetVertices(v);m.SetNormals(n);m.SetUVs(0,uv);m.SetTriangles(tri,0);m.RecalculateBounds();m.RecalculateTangents();
            return m;
        }
        // Runtime (Play mode) cache: never saved, shared by every visual of the same size.
        public static Mesh Box(Vector3 s,float metresPerTile)
        {
            string key=Key(s,metresPerTile);if(cache.TryGetValue(key,out var m)&&m!=null)return m;
            m=Create(s,metresPerTile);m.hideFlags=HideFlags.DontSave;return cache[key]=m;
        }
    }
}
