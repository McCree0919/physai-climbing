using System.IO;
using System.Linq;
using PhysicalAI.Climber;
using PhysicalAI.HumanBuildPlay;
using PhysicalAI.WarehouseKit;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Warehouse look of the final scenes (docs/FINAL_LOOK.md), used by HumanBuildPlayBuilder and DemoPolicyBuilder. Visual only: every object
// made here is renderers (and lights) without colliders, rigidbodies or joints; the arenas, bodies, structures and agents are built exactly
// as before. Needs the kit assets (scripts/warehouse_kit.ps1 -Method BatchBuild): materials, decor prefabs and WarehouseLook.asset.
public static class FinalLookBuilder
{
    public static WarehouseLook Look()
    {
        var look=AssetDatabase.LoadAssetAtPath<WarehouseLook>(WarehouseLook.AssetPath);
        if(look==null||look.CrateWood==null||look.Robot.Shell==null)throw new InvalidDataException("Missing "+WarehouseLook.AssetPath+": run scripts/warehouse_kit.ps1 -Method BatchBuild first");
        return look;
    }
    // Start of a scene build: its pieces go into their own mesh asset (see WarehouseKitBuilder.UseMeshAsset).
    public static void Begin(string meshAsset){WarehouseKitBuilder.UseMeshAsset(meshAsset);}
    public static void End(){WarehouseKitBuilder.ResetMeshAsset();}

    public static Color Fog=>new Color(.16f,.17f,.19f);
    public static void RenderSettingsWarehouse()
    {
        RenderSettings.skybox=null;RenderSettings.ambientMode=AmbientMode.Trilight;RenderSettings.ambientSkyColor=new Color(.58f,.60f,.64f);
        RenderSettings.ambientEquatorColor=new Color(.40f,.40f,.40f);RenderSettings.ambientGroundColor=new Color(.22f,.21f,.20f);
        RenderSettings.fog=true;RenderSettings.fogMode=FogMode.Linear;RenderSettings.fogColor=Fog;RenderSettings.fogStartDistance=26;RenderSettings.fogEndDistance=70;
    }

    // Warehouse shell around one or more arenas: concrete floor (top at y = 0, the arena ground level), a back wall behind the cameras'
    // view, dimmed background racks along it, lamps, a soft key light and a spot light on each arena. No colliders anywhere.
    //   floor        xz rectangle of the floor
    //   backWallX    the wall stands at this x (cameras look from +x towards -x); racks run along it
    //   backWallZ    optional second wall at this z (racks along it too), for the builder's oblique default view
    //   spots        arena centres that get a spot light
    public static Transform Environment(string name,Rect floor,float backWallX,float? backWallZ,Vector3[] spots)
    {
        var catalog=WarehouseKitBuilder.Catalog();
        var env=new GameObject(name).transform;
        WarehouseKitBuilder.Piece(env,"Floor",new Vector3(floor.center.x,-.25f,floor.center.y),new Vector3(floor.width,.5f,floor.height),"Floor",null,4);
        var walls=new GameObject("Walls").transform;walls.SetParent(env,false);
        WarehouseKitBuilder.Piece(walls,"Back wall (x)",new Vector3(backWallX-.15f,5,floor.center.y),new Vector3(.3f,10,floor.height),"Wall",null,4);
        var racks=new GameObject("Background racks (decoration, no colliders)").transform;racks.SetParent(env,false);
        var lines=new GameObject("Floor markings (4 mm, no collider)").transform;lines.SetParent(env,false);
        // racks along the x wall, in 15 m runs (rotated -90 degrees: they run along +z, their depth points to -x)
        for(float z=floor.yMin+2;z+6<floor.yMax-2;z+=16)WarehouseKitBuilder.Rack(racks,new Vector3(backWallX+1.4f,0,z),Mathf.Min(15,floor.yMax-2-z),catalog,true);
        Tape(lines,"Walkway",new Vector3(backWallX+2.2f,0,floor.yMin+1),new Vector3(backWallX+2.2f,0,floor.yMax-1),.1f);
        if(backWallZ.HasValue)
        {
            float wz=backWallZ.Value;
            WarehouseKitBuilder.Piece(walls,"Back wall (z)",new Vector3(floor.center.x,5,wz+.15f),new Vector3(floor.width,10,.3f),"Wall",null,4);
            for(float x=backWallX+3;x+6<floor.xMax-2;x+=13)WarehouseKitBuilder.Rack(racks,new Vector3(x,0,wz-1.4f),Mathf.Min(12,floor.xMax-2-x),catalog);
            Tape(lines,"Walkway",new Vector3(backWallX+3,0,wz-2.2f),new Vector3(floor.xMax-1,0,wz-2.2f),.1f);
        }
        var lights=new GameObject("Lights").transform;lights.SetParent(env,false);
        for(float z=floor.yMin+4;z<floor.yMax;z+=8)foreach(var x in new[] {backWallX+3.5f,floor.center.x+2})
        {
            // glowing diffuser under a dark housing (from the high build-view camera a bare diffuser read as a white patch on the floor);
            // neither casts shadows (the arena spot above would throw their shadows across the floor)
            var lamp=WarehouseKitBuilder.Piece(lights,"Lamp",new Vector3(x,8.5f,z),new Vector3(2.4f,.08f,.35f),"Lamp");
            var housing=WarehouseKitBuilder.Piece(lights,"Lamp housing",new Vector3(x,8.58f,z),new Vector3(2.5f,.1f,.45f),"Steel");
            foreach(var piece in new[] {lamp,housing})piece.GetComponent<Renderer>().shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            var l=new GameObject("Lamp light").AddComponent<Light>();l.transform.SetParent(lights,false);l.transform.position=new Vector3(x,8.2f,z);
            l.type=LightType.Point;l.range=16;l.intensity=x<backWallX+5?.6f:1.1f;l.color=new Color(1,.96f,.88f);l.shadows=LightShadows.None; // dimmer over the racks
        }
        var sun=new GameObject("Key light").AddComponent<Light>();sun.transform.SetParent(lights,false);sun.type=LightType.Directional;sun.intensity=.45f;sun.color=new Color(1,.97f,.92f);
        sun.shadows=LightShadows.Soft;sun.shadowStrength=.55f;sun.transform.rotation=Quaternion.Euler(55,-60,0);
        foreach(var c in spots)
        {
            var spot=new GameObject("Spot light (arena)").AddComponent<Light>();spot.transform.SetParent(lights,false);spot.type=LightType.Spot;
            spot.transform.position=c+new Vector3(1.5f,10,-1);spot.transform.rotation=Quaternion.LookRotation(c+Vector3.up*.6f-spot.transform.position);
            spot.spotAngle=70;spot.innerSpotAngle=45;spot.range=24;spot.intensity=2.4f;spot.color=new Color(1,.97f,.9f);spot.shadows=LightShadows.Soft;spot.shadowStrength=.5f;
        }
        return env;
    }
    static void Tape(Transform parent,string name,Vector3 a,Vector3 b,float width)
    {
        Vector3 d=b-a;float len=d.magnitude;
        WarehouseKitBuilder.Piece(parent,name,(a+b)/2+Vector3.up*.002f,new Vector3(width,.004f,len),"FloorLine",Quaternion.LookRotation(d.normalized,Vector3.up));
    }

    // Arena markings around an arena origin: yellow boundary tape on the arena limits (HumanBuildRules: x -6..6, z -4..8, the region a
    // structure may use) and the robot's start area: a dark plate with yellow diagonal stripes and a border covering the start keep-out
    // zone (torso and hands, expanded by the builder's margin), with "START" painted in front of it. All 4 mm floor paint, no colliders.
    public const float BoundaryTape=.08f;
    public static Bounds SpawnArea()
    {
        var k=HumanBuildRules.KeepOut();var b=k[0];foreach(var e in k)b.Encapsulate(e);b.Expand(2*HumanBuildRules.StartMargin);return b;
    }
    public static Transform ArenaMarkings(Vector3 origin,string name)
    {
        var root=new GameObject(name).transform;root.position=origin;
        var edge=new GameObject("Arena boundary").transform;edge.SetParent(root,false);
        float x0=HumanBuildRules.ArenaMinX,x1=HumanBuildRules.ArenaMaxX,z0=HumanBuildRules.ArenaMinZ,z1=HumanBuildRules.ArenaMaxZ,t=BoundaryTape;
        Tape(edge,"Boundary -z",new Vector3(x0-t/2,0,z0),new Vector3(x1+t/2,0,z0),t);Tape(edge,"Boundary +z",new Vector3(x0-t/2,0,z1),new Vector3(x1+t/2,0,z1),t);
        Tape(edge,"Boundary -x",new Vector3(x0,0,z0),new Vector3(x0,0,z1),t);Tape(edge,"Boundary +x",new Vector3(x1,0,z0),new Vector3(x1,0,z1),t);
        // corner marks: short tape pieces outside each corner make the limits readable from a low camera
        foreach(var (cx,cz,sx,sz) in new[] {(x0,z0,-1,-1),(x1,z0,1,-1),(x0,z1,-1,1),(x1,z1,1,1)})
        {
            Tape(edge,"Corner mark",new Vector3(cx,0,cz),new Vector3(cx+sx*.6f,0,cz),t*2);Tape(edge,"Corner mark",new Vector3(cx,0,cz),new Vector3(cx,0,cz+sz*.6f),t*2);
        }
        var start=new GameObject("Start area (robot spawn)").transform;start.SetParent(root,false);
        var a=SpawnArea();float w=a.size.x,d=a.size.z;var c=new Vector3(a.center.x,0,a.center.z);
        WarehouseKitBuilder.Piece(start,"Plate",c+Vector3.up*.0015f,new Vector3(w,.003f,d),"SpawnZone");
        float bt=.035f;
        WarehouseKitBuilder.Piece(start,"Border",c+new Vector3(0,.003f,-d/2+bt/2),new Vector3(w,.004f,bt),"FloorLine");WarehouseKitBuilder.Piece(start,"Border",c+new Vector3(0,.003f,d/2-bt/2),new Vector3(w,.004f,bt),"FloorLine");
        WarehouseKitBuilder.Piece(start,"Border",c+new Vector3(-w/2+bt/2,.003f,0),new Vector3(bt,.004f,d),"FloorLine");WarehouseKitBuilder.Piece(start,"Border",c+new Vector3(w/2-bt/2,.003f,0),new Vector3(bt,.004f,d),"FloorLine");
        // diagonal stripes (45 degrees), clipped to the inside of the border
        float hx=w/2-bt,hz=d/2-bt,step=.16f;
        for(float k=-(hx+hz)+step/2;k<hx+hz;k+=step)
        {
            // line z - x = k inside |x|<=hx, |z|<=hz
            float xa=Mathf.Max(-hx,-hz-k),xb=Mathf.Min(hx,hz-k);if(xb-xa<.03f)continue;
            var p0=new Vector3(xa,0,xa+k);var p1=new Vector3(xb,0,xb+k);var mid=(p0+p1)/2;float len=(p1-p0).magnitude;
            WarehouseKitBuilder.Piece(start,"Stripe",c+mid+Vector3.up*.003f,new Vector3(.05f,.004f,Mathf.Max(.01f,len-.05f)),"FloorLine",Quaternion.LookRotation((p1-p0).normalized,Vector3.up));
        }
        var text=new GameObject("START").transform;text.SetParent(start,false);text.localPosition=c+new Vector3(0,.006f,-d/2-.32f);text.localRotation=Quaternion.Euler(90,0,0);
        var mesh=text.gameObject.AddComponent<TextMesh>();mesh.text="START";mesh.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");mesh.fontSize=96;mesh.characterSize=.028f;
        mesh.fontStyle=FontStyle.Bold;mesh.anchor=TextAnchor.MiddleCenter;mesh.alignment=TextAlignment.Center;mesh.color=new Color(.98f,.80f,.08f);
        text.GetComponent<MeshRenderer>().sharedMaterial=mesh.font.material;
        return root;
    }

    // Dress a climbing arena: box visuals root, charging station at the goal, robot visual following the body (body renderers hidden while
    // it is shown) and the WarehouseArenaDresser that keeps them in step with the arena.
    public static WarehouseArenaDresser DressArena(ClimberBody body,WarehouseLook look,Renderer torso,Renderer left,Renderer right,string name)
    {
        var visuals=new GameObject(name+" box visuals").transform;visuals.SetPositionAndRotation(body.transform.position,body.transform.rotation);
        var goal=body.GetComponent<ClimberGoal>();
        var charger=WarehouseKitBuilder.Charger(null,body.transform.TransformPoint(goal.Center-Vector3.up*.6f),new Vector2(1.2f,1.2f));charger.name=name+" charging station (goal, visual only)";
        var robot=WarehouseRobotVisual.Create(name+" robot (visual)",look.Robot);robot.Follow(body,torso,left,right);
        var dresser=body.gameObject.AddComponent<WarehouseArenaDresser>();dresser.Configure(body,look,visuals,charger,robot);
        return dresser;
    }
    public static (Renderer torso,Renderer left,Renderer right) BodyRenderers(ClimberBody body)
    {
        Renderer R(string n)=>body.transform.Cast<Transform>().Single(t=>t.name==n).GetComponent<Renderer>();
        return (R("Torso"),R("LeftHand"),R("RightHand"));
    }
}
