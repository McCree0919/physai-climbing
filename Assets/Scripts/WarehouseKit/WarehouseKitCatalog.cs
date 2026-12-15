using System;
using System.Linq;
using UnityEngine;

namespace PhysicalAI.WarehouseKit
{
    // Warehouse building kit (Assets/WarehouseKit/warehouse_kit.json, docs/WAREHOUSE_KIT.md): the components that generators and players
    // will build with. Size = width (x) x height (y) x depth (z); origin = centre of the bounding box; collider boxes are relative to it.
    [Serializable] public sealed class WarehouseKitCatalog
    {
        public const string Path="Assets/WarehouseKit/warehouse_kit.json";
        public int version;public string name;public float module;public string materialId;
        public string[] moduleAxes; // axes on the module: x and z (footprint); the height is free
        public WarehouseComponent[] components;

        public static WarehouseKitCatalog Parse(string json)
        {
            var c=JsonUtility.FromJson<WarehouseKitCatalog>(json);
            if(c==null||c.components==null||c.components.Length==0)throw new FormatException("warehouse kit: no components");
            if(!(c.module>0)||c.moduleAxes==null||!c.moduleAxes.SequenceEqual(new[] {"x","z"}))throw new FormatException("warehouse kit: module > 0 on the axes x and z required");
            foreach(var k in c.components)
            {
                k.Check();
                // Decision 2026-12-12: only the footprint (width, depth) is on the module; the height is free (pallet 0.15 m, plank 0.05 m).
                if(!c.OnModule(k.size[0])||!c.OnModule(k.size[2]))throw new FormatException($"warehouse kit {k.id}: width and depth must be on the {c.module} m module");
            }
            if(c.components.Select(k=>k.id).Distinct().Count()!=c.components.Length)throw new FormatException("warehouse kit: duplicate component id");
            return c;
        }
        public bool OnModule(float v)=>Mathf.Abs(v/module-Mathf.Round(v/module))<1e-4f;
        public WarehouseComponent Find(string id)=>components.FirstOrDefault(k=>k.id==id)??throw new ArgumentException("unknown warehouse component "+id);
    }

    [Serializable] public sealed class WarehouseComponent
    {
        public string id,name,label,prefab,visual;
        public float[] size;public float massKg;
        public float[] massRangeKg; // allowed mass [min, max] for this component (per component, not the global 10..30 kg)
        public WarehouseCollider[] colliders;
        public Vector3 Size=>V(size);
        public Bounds Bounds=>new Bounds(Vector3.zero,Size);
        // Union of the collider boxes (equals the bounding box for every component in warehouse-v1).
        public Bounds ColliderBounds
        {
            get {var b=colliders[0].Bounds;foreach(var c in colliders.Skip(1))b.Encapsulate(c.Bounds);return b;}
        }
        internal void Check()
        {
            if(string.IsNullOrWhiteSpace(id)||size==null||size.Length!=3||size.Any(v=>!(v>0)))throw new FormatException($"warehouse kit {id}: size required");
            if(!(massKg>0))throw new FormatException($"warehouse kit {id}: positive mass required");
            if(massRangeKg==null||massRangeKg.Length!=2||!(massRangeKg[0]>0)||massRangeKg[0]>massRangeKg[1]||massKg<massRangeKg[0]||massKg>massRangeKg[1])
                throw new FormatException($"warehouse kit {id}: massRangeKg [min, max] containing massKg required");
            if(colliders==null||colliders.Length==0)throw new FormatException($"warehouse kit {id}: at least one collider box required");
            foreach(var c in colliders)if(c.center==null||c.center.Length!=3||c.size==null||c.size.Length!=3||c.size.Any(v=>!(v>0)))throw new FormatException($"warehouse kit {id}: bad collider box");
        }
        internal static Vector3 V(float[] v)=>new Vector3(v[0],v[1],v[2]);
    }

    [Serializable] public sealed class WarehouseCollider
    {
        public float[] center,size;
        public Vector3 Center=>WarehouseComponent.V(center);
        public Vector3 Size=>WarehouseComponent.V(size);
        public Bounds Bounds=>new Bounds(Center,Size);
    }

}
