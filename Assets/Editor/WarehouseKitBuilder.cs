using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PhysicalAI.WarehouseKit;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Warehouse kit (docs/WAREHOUSE_KIT.md): procedural textures, materials, one prefab per catalog component
// (Assets/WarehouseKit/warehouse_kit.json), the preview scene Assets/Scenes/WarehouseKitPreview.unity and its screenshots
// (docs/images/warehouse_kit/). Everything is generated here; no external assets. Visual only: no training or evaluation code is touched.
//   scripts/warehouse_kit.ps1 -Method BatchBuild     textures, materials, prefabs, scene
//   scripts/warehouse_kit.ps1 -Method Screenshots    renders the PNGs (needs a graphics device: no -nographics)
public static class WarehouseKitBuilder
{
    public const string Root="Assets/WarehouseKit",TextureDir=Root+"/Textures",MaterialDir=Root+"/Materials",PrefabDir=Root+"/Prefabs",
        MeshPath=Root+"/Meshes/WarehouseMeshes.asset",PhysicsPath=Root+"/Physics/WarehouseLowFriction.physicMaterial",
        ScenePath="Assets/Scenes/WarehouseKitPreview.unity",ImageDir="docs/images/warehouse_kit";
    public const float Proud=.012f; // decoration standing out of a collider box (limit 0.02 m, checked by the tests)

    // ---------------- entry points ----------------
    [MenuItem("Tools/Warehouse Kit/Build Prefabs And Preview Scene")]
    public static void Build(){BuildAll();}
    public static void BatchBuild(){try{BuildAll();}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
    [MenuItem("Tools/Warehouse Kit/Export Screenshots")]
    public static void Screenshots(){ExportScreenshots();}
    public static void BatchScreenshots(){try{ExportScreenshots();}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}

    public static WarehouseKitCatalog Catalog()=>WarehouseKitCatalog.Parse(File.ReadAllText(WarehouseKitCatalog.Path));

    static void BuildAll()
    {
        foreach(var d in new[] {TextureDir,MaterialDir,PrefabDir,Root+"/Meshes",Root+"/Physics"})Directory.CreateDirectory(d);
        var catalog=Catalog();
        Textures();Materials();PhysicsMat();
        UseMeshAsset(MeshPath);
        foreach(var c in catalog.components)BuildPrefab(c);
        Directory.CreateDirectory(DecorDir);foreach(var id in new[] {"pallet","smallCrate","largeCrate"})BuildDecorPrefab(catalog.Find(id));
        BuildScene(catalog);
        AssetDatabase.SaveAssets();
        Debug.Log($"WAREHOUSE_KIT_BUILD components={catalog.components.Length} meshes={meshCache.Count} scene={ScenePath}");
    }

    // ---------------- procedural textures (deterministic: Perlin noise and an integer hash) ----------------
    static float Hash(int x,int y,int seed){unchecked{uint h=(uint)(x*374761393+y*668265263+seed*1442695041);h=(h^(h>>13))*1274126177u;return ((h^(h>>16))&0xffffff)/16777215f;}}
    static float Fbm(float x,float y,int oct,float seed){float s=0,a=.5f,f=1;for(int i=0;i<oct;i++){s+=a*Mathf.PerlinNoise(x*f+seed*17.3f,y*f+seed*7.1f);a*=.5f;f*=2;}return s;}
    static void Tex(string name,int size,Func<int,int,float,float,Color> f)
    {
        string path=$"{TextureDir}/{name}.png";var t=new Texture2D(size,size,TextureFormat.RGBA32,false);var px=new Color[size*size];
        for(int y=0;y<size;y++)for(int x=0;x<size;x++)px[y*size+x]=f(x,y,(float)x/size,(float)y/size);
        t.SetPixels(px);t.Apply();File.WriteAllBytes(path,t.EncodeToPNG());UnityEngine.Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceUpdate);
        var imp=(TextureImporter)AssetImporter.GetAtPath(path);imp.wrapMode=TextureWrapMode.Repeat;imp.filterMode=FilterMode.Trilinear;imp.anisoLevel=4;imp.mipmapEnabled=true;imp.maxTextureSize=1024;imp.SaveAndReimport();
    }
    static Color Lerp(Color a,Color b,float t)=>Color.Lerp(a,b,Mathf.Clamp01(t));
    static void Textures()
    {
        // Crate boards: 8 boards per metre (u along the board), grain streaks, dark seams between boards and a few knots.
        Tex("CrateWood",512,(x,y,u,v)=>{
            float board=v*8,fb=board-Mathf.Floor(board);int id=(int)Mathf.Floor(board);
            float grain=Mathf.Sin((v*8*14+Fbm(u*3,v*24,3,id)*6)*Mathf.PI)*.5f+.5f;float n=Fbm(u*6,v*40,4,id+3);
            var c=Lerp(new Color(.66f,.47f,.28f),new Color(.50f,.34f,.19f),grain*.55f+n*.35f+(Hash(id,0,1)-.5f)*.4f);
            float knot=Mathf.Exp(-(Mathf.Pow((u-Hash(id,1,2))*9,2)+Mathf.Pow((fb-.5f)*5,2)));c=Lerp(c,new Color(.33f,.21f,.11f),knot*.8f*(Hash(id,2,3)>.6f?1:0));
            float seam=Mathf.Min(fb,1-fb);if(seam<.035f)c*=.45f+seam*10;return c;});
        Tex("FrameWood",256,(x,y,u,v)=>{float g=Mathf.Sin((v*30+Fbm(u*2,v*10,3,5)*5)*Mathf.PI)*.5f+.5f;return Lerp(new Color(.47f,.32f,.18f),new Color(.36f,.24f,.13f),g*.6f+Fbm(u*8,v*30,3,6)*.4f);});
        Tex("LightWood",512,(x,y,u,v)=>{float g=Mathf.Sin((v*22+Fbm(u*2.5f,v*12,4,8)*7)*Mathf.PI)*.5f+.5f;return Lerp(new Color(.86f,.73f,.53f),new Color(.74f,.59f,.40f),g*.6f+Fbm(u*10,v*40,3,9)*.4f);});
        Tex("PalletWood",512,(x,y,u,v)=>{float g=Mathf.Sin((v*18+Fbm(u*3,v*9,4,11)*8)*Mathf.PI)*.5f+.5f;float rough=Hash(x,y,12);
            return Lerp(new Color(.80f,.68f,.50f),new Color(.64f,.52f,.36f),g*.5f+Fbm(u*14,v*30,3,13)*.35f+rough*.15f);});
        // Cinder block: grey grains, dark pores and light aggregate.
        Tex("Concrete",512,(x,y,u,v)=>{float n=Fbm(u*8,v*8,5,21);float g=Hash(x,y,22);float pore=Hash(x/3,y/3,23)>.965f?.45f:1;
            float agg=Hash(x/2,y/2,24)>.93f?1.18f:1;float k=(.50f+n*.18f+(g-.5f)*.16f)*pore*agg;return new Color(k*1.02f,k,k*.97f);});
        // Floor: smooth concrete with large faint stains and fine speckle (4 m per tile, one saw-cut joint).
        Tex("Floor",1024,(x,y,u,v)=>{float big=Fbm(u*3,v*3,4,31),fine=Hash(x,y,32);float k=.47f+big*.12f+(fine-.5f)*.05f;
            float joint=Mathf.Min(Mathf.Abs(u-.5f),Mathf.Abs(v-.5f));if(joint<.0015f)k*=.75f;return new Color(k,k*1.01f,k*1.03f);});
        // Walls: corrugated cladding (vertical ribs every 0.2 m, 4 m per tile) with a blue dado band.
        Tex("Wall",512,(x,y,u,v)=>{float rib=Mathf.Cos(u*20*2*Mathf.PI)*.5f+.5f;float k=.64f+rib*.12f+Fbm(u*4,v*4,3,41)*.06f;var c=new Color(k*.93f,k*.97f,k);
            if(v<.18f)c=new Color(.22f,.33f,.45f)*(.85f+rib*.2f);return c;});
        // Painted steel and perforated uprights.
        Tex("Metal",256,(x,y,u,v)=>{float k=.27f+Fbm(u*12,v*12,3,51)*.05f+(Hash(x,y,52)-.5f)*.02f;return new Color(k*.9f,k,k*1.12f);});
        Tex("Perforated",256,(x,y,u,v)=>{float k=.27f+Fbm(u*12,v*12,3,53)*.05f;var c=new Color(k*.9f,k,k*1.12f);
            float hy=v*20-Mathf.Floor(v*20),hx=u*4-Mathf.Floor(u*4);if(Mathf.Abs(hx-.5f)<.12f&&Mathf.Abs(hy-.5f)<.22f)c*=.25f;return c;});
        // Safety tape: 45 degree yellow and black stripes, two pairs per tile (0.1 m on the tape meshes: a 5 cm period), 1.5 px soft
        // stripe edges (a period is 128 px), light wear.
        Tex("Hazard",256,(x,y,u,v)=>{float d=(u+v)*2;float f=d-Mathf.Floor(d);float px=Mathf.Min(Mathf.Abs(f-.5f),Mathf.Min(f,1-f))*128;
            float k=Mathf.Clamp01(px/1.5f);bool yellow=f<.5f;float wear=.93f+Fbm(u*6,v*6,3,61)*.1f;
            var c=yellow?new Color(.98f,.78f,.05f):new Color(.07f,.07f,.08f);return Lerp(new Color(.5f,.42f,.08f),c,k)*wear;});
    }

    // ---------------- materials ----------------
    static readonly Dictionary<string,Material> mats=new Dictionary<string,Material>();
    static Material M(string name,Color color,string tex=null,float smooth=.2f,float metal=0,Color? emission=null)
    {
        string path=$"{MaterialDir}/{name}.mat";var m=AssetDatabase.LoadAssetAtPath<Material>(path);bool create=m==null;if(create)m=new Material(Shader.Find("Standard"));
        m.color=color;m.mainTexture=tex==null?null:AssetDatabase.LoadAssetAtPath<Texture2D>($"{TextureDir}/{tex}.png");m.SetFloat("_Glossiness",smooth);m.SetFloat("_Metallic",metal);
        if(emission.HasValue){m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",emission.Value);m.globalIlluminationFlags=MaterialGlobalIlluminationFlags.RealtimeEmissive;}
        else{m.DisableKeyword("_EMISSION");m.SetColor("_EmissionColor",Color.black);}
        if(create)AssetDatabase.CreateAsset(m,path);else EditorUtility.SetDirty(m);return mats[name]=m;
    }
    public static Material Mat(string name){if(!mats.TryGetValue(name,out var m)||m==null)m=mats[name]=AssetDatabase.LoadAssetAtPath<Material>($"{MaterialDir}/{name}.mat");return m;}
    static void Materials()
    {
        M("CrateWood",Color.white,"CrateWood",.12f);M("FrameWood",Color.white,"FrameWood",.15f);M("LightWood",Color.white,"LightWood",.22f);
        M("PalletWood",Color.white,"PalletWood",.08f);M("Concrete",Color.white,"Concrete",.05f);M("Floor",Color.white,"Floor",.38f);M("Wall",Color.white,"Wall",.3f,.2f);
        M("Steel",Color.white,"Metal",.45f,.55f);M("Upright",Color.white,"Perforated",.45f,.55f);M("Nail",new Color(.35f,.35f,.37f),null,.6f,.8f);
        M("RackBlue",new Color(.12f,.30f,.62f),"Metal",.4f,.3f);M("RackOrange",new Color(.95f,.45f,.08f),null,.35f,.2f);
        M("FloorLine",new Color(.98f,.80f,.08f),null,.3f);M("Lamp",new Color(1,.97f,.9f),null,.5f,0,new Color(1.6f,1.55f,1.4f));
        M("ChargerBody",new Color(.92f,.93f,.95f),null,.55f,.1f);M("ChargerDark",new Color(.12f,.13f,.15f),null,.6f,.3f);
        M("ChargerGlow",new Color(.2f,1f,.55f),null,.6f,0,new Color(.5f,2.5f,1.3f));
        M("RobotShell",new Color(.90f,.91f,.93f),null,.62f,.05f);M("RobotDark",new Color(.16f,.17f,.19f),null,.45f,.2f);M("RobotJoint",new Color(.42f,.44f,.47f),null,.6f,.8f);
        M("RobotAccent",new Color(.2f,.85f,1f),null,.6f,0,new Color(.25f,1.3f,1.8f));M("RobotVisor",new Color(.03f,.04f,.05f),null,.93f,.2f);
        M("LedFree",new Color(1f,.55f,.1f),null,.6f,0,new Color(2.2f,.9f,.1f));M("LedGrip",new Color(.2f,1f,.3f),null,.6f,0,new Color(.3f,2.6f,.5f));
        M("Strap",new Color(.10f,.36f,.78f),null,.55f);M("CrateShadow",new Color(.07f,.05f,.035f),null,.05f);
        M("SpawnZone",new Color(.10f,.10f,.11f),null,.25f);M("HazardTape",Color.white,"Hazard",.35f);
        // Background (decor) versions: same textures, darker, so the climbing structures stay the visual focus.
        foreach(var n in new[] {"CrateWood","FrameWood","PalletWood","RackBlue","RackOrange"})Dim(n);
        // Label backing plate: unlit, semi-transparent dark (Sprites/Default blends with alpha and ignores lights).
        var plate=AssetDatabase.LoadAssetAtPath<Material>($"{MaterialDir}/LabelPlate.mat");bool newPlate=plate==null;if(newPlate)plate=new Material(Shader.Find("Sprites/Default"));
        plate.color=new Color(.05f,.06f,.08f,.72f);plate.renderQueue=2990; // before the text (GUI/Text Shader, queue 3000)
        if(newPlate)AssetDatabase.CreateAsset(plate,$"{MaterialDir}/LabelPlate.mat");else EditorUtility.SetDirty(plate);mats["LabelPlate"]=plate;
        LookAsset();
    }
    // Runtime materials of the warehouse look (Step / Tall / Wide box visuals and the robot), Assets/WarehouseKit/WarehouseLook.asset.
    public static WarehouseLook LookAsset()
    {
        var look=AssetDatabase.LoadAssetAtPath<WarehouseLook>(WarehouseLook.AssetPath);bool create=look==null;if(create)look=ScriptableObject.CreateInstance<WarehouseLook>();
        look.CrateWood=Mat("CrateWood");look.FrameWood=Mat("FrameWood");look.PalletWood=Mat("PalletWood");look.Plywood=Mat("LightWood");
        look.Steel=Mat("Steel");look.Strap=Mat("Strap");look.Shadow=Mat("CrateShadow");look.Tape=Mat("HazardTape");look.Robot=RobotLook();
        if(create)AssetDatabase.CreateAsset(look,WarehouseLook.AssetPath);else EditorUtility.SetDirty(look);
        return look;
    }
    public const float DimFactor=.55f;
    static Material Dim(string name)
    {
        var src=Mat(name);var c=src.color*DimFactor;c.a=1;
        return M(name+"Dim",c,src.mainTexture==null?null:src.mainTexture.name,src.GetFloat("_Glossiness")*.6f,src.GetFloat("_Metallic"));
    }
    public static WarehouseRobotLook RobotLook()=>new WarehouseRobotLook {Shell=Mat("RobotShell"),Dark=Mat("RobotDark"),Joint=Mat("RobotJoint"),Accent=Mat("RobotAccent"),
        Visor=Mat("RobotVisor"),LedFree=Mat("LedFree"),LedGrip=Mat("LedGrip")};

    static PhysicsMaterial physics;
    static void PhysicsMat()
    {
        physics=AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(PhysicsPath);bool create=physics==null;if(create)physics=new PhysicsMaterial("WarehouseLowFriction");
        physics.staticFriction=.15f;physics.dynamicFriction=.15f;physics.bounciness=0;physics.frictionCombine=PhysicsMaterialCombine.Average;physics.bounceCombine=PhysicsMaterialCombine.Average;
        if(create)AssetDatabase.CreateAsset(physics,PhysicsPath);else EditorUtility.SetDirty(physics);
    }
    static PhysicsMaterial Physics=>physics!=null?physics:physics=AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(PhysicsPath);

    // ---------------- box meshes with metric UVs (textures keep their real-world scale on every size) ----------------
    static readonly Dictionary<string,Mesh> meshCache=new Dictionary<string,Mesh>();
    // Pieces go into one mesh asset per generated scene, so rebuilding the kit (which recreates MeshPath) never breaks another scene.
    static string meshPath=MeshPath;
    public static void ResetMeshAsset(){meshCache.Clear();meshPath=MeshPath;}
    public static void UseMeshAsset(string path)
    {
        meshCache.Clear();meshPath=path;Directory.CreateDirectory(Path.GetDirectoryName(path));AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(new Mesh {name=Path.GetFileNameWithoutExtension(path)},path);
    }
    static Mesh BoxMesh(Vector3 s,float metresPerTile)
    {
        string key=WarehouseMeshes.Key(s,metresPerTile);if(meshCache.TryGetValue(key,out var cached)&&cached!=null)return cached;
        if(AssetDatabase.LoadMainAssetAtPath(meshPath)==null)UseMeshAsset(meshPath);
        var m=WarehouseMeshes.Create(s,metresPerTile); // same geometry as the Play-mode box visuals (WarehouseBoxLook)
        AssetDatabase.AddObjectToAsset(m,meshPath);return meshCache[key]=m;
    }
    // A renderer-only piece (no collider) with a metric-UV box mesh.
    public static Transform Piece(Transform parent,string name,Vector3 center,Vector3 size,string material,Quaternion? rotation=null,float tile=1)
    {
        var g=new GameObject(name);g.transform.SetParent(parent,false);g.transform.localPosition=center;g.transform.localRotation=rotation??Quaternion.identity;
        g.AddComponent<MeshFilter>().sharedMesh=BoxMesh(size,tile);g.AddComponent<MeshRenderer>().sharedMaterial=Mat(material);return g.transform;
    }

    // ---------------- component visuals ----------------
    public static void BuildVisual(WarehouseComponent c,Transform parent)
    {
        var s=c.Size;
        switch(c.id)
        {
            case "smallCrate":case "largeCrate":Crate(parent,s);break;
            case "pallet":Pallet(parent,s);break;
            case "cinderBlock":Block(parent,s);break;
            case "plank":Plank(parent,s);break;
            case "workbench":Workbench(parent,c);break;
            case "shelf":Shelf(parent,c);break;
            default:throw new ArgumentException("no visual for "+c.id);
        }
    }
    static void Crate(Transform p,Vector3 s)
    {
        float b=.06f,q=Proud;Vector3 h=s*.5f;
        Piece(p,"Boards",Vector3.zero,s,"CrateWood");
        // Edge battens: 6 cm square, standing 12 mm out of both adjacent faces.
        float ox=h.x+q-b/2,oy=h.y+q-b/2,oz=h.z+q-b/2;
        foreach(int a in new[] {-1,1})foreach(int c in new[] {-1,1})
        {
            Piece(p,"Batten x",new Vector3(0,a*oy,c*oz),new Vector3(s.x+2*q,b,b),"FrameWood");
            Piece(p,"Batten y",new Vector3(a*ox,0,c*oz),new Vector3(b,s.y,b),"FrameWood");
            Piece(p,"Batten z",new Vector3(a*ox,c*oy,0),new Vector3(b,b,s.z),"FrameWood");
        }
        // Diagonal braces on the four side faces, between the battens.
        foreach(int side in new[] {-1,1})
        {
            Brace(p,"Brace z",s.x-2*b+2*q,s.y-2*b+2*q,b,q,new Vector3(0,0,side*(h.z+q/2)),true,side);
            Brace(p,"Brace x",s.z-2*b+2*q,s.y-2*b+2*q,b,q,new Vector3(side*(h.x+q/2),0,0),false,side);
        }
    }
    static void Brace(Transform p,string name,float wi,float hi,float b,float q,Vector3 at,bool zFace,int sign)
    {
        float a=Mathf.Atan2(hi,wi);float len=Mathf.Min((wi-b*Mathf.Sin(a))/Mathf.Cos(a),(hi-b*Mathf.Cos(a))/Mathf.Sin(a));
        var rot=zFace?Quaternion.Euler(0,0,sign*a*Mathf.Rad2Deg):Quaternion.Euler(sign*a*Mathf.Rad2Deg,0,0)*Quaternion.Euler(0,90,0);
        Piece(p,name,at,new Vector3(len,b,q),"FrameWood",rot);
    }
    static void Pallet(Transform p,Vector3 s)
    {
        Vector3 h=s*.5f;float t=.022f;
        // Layers from the bottom: bottom boards, blocks, stringers, top deck (7 boards with 5 cm gaps).
        float y0=-h.y;float[] xs={-h.x+.07f,0,h.x-.07f};float[] zs={-h.z+.06f,0,h.z-.06f};
        foreach(var z in zs)Piece(p,"Bottom board",new Vector3(0,y0+t/2,z),new Vector3(s.x,t,.12f),"PalletWood");
        float blockH=s.y-3*t;foreach(var x in xs)foreach(var z in zs)Piece(p,"Block",new Vector3(x,y0+t+blockH/2,z),new Vector3(.14f,blockH,.12f),"PalletWood",null,.5f);
        foreach(var x in xs)Piece(p,"Stringer",new Vector3(x,y0+t+blockH+t/2,0),new Vector3(.14f,t,s.z),"PalletWood");
        int boards=7;float bw=.1f,gap=(s.z-boards*bw)/(boards-1);
        for(int i=0;i<boards;i++)Piece(p,"Deck board",new Vector3(0,h.y-t/2,-h.z+bw/2+i*(bw+gap)),new Vector3(s.x,t,bw),"PalletWood");
    }
    static void Block(Transform p,Vector3 s)
    {
        Vector3 h=s*.5f;float w=.035f;
        foreach(int sz in new[] {-1,1})Piece(p,"Face shell",new Vector3(0,0,sz*(h.z-w/2)),new Vector3(s.x,s.y,w),"Concrete",null,.5f);
        foreach(int sx in new[] {-1,1})Piece(p,"End web",new Vector3(sx*(h.x-w/2),0,0),new Vector3(w,s.y,s.z-2*w),"Concrete",null,.5f);
        Piece(p,"Centre web",Vector3.zero,new Vector3(w,s.y,s.z-2*w),"Concrete",null,.5f);
    }
    static void Plank(Transform p,Vector3 s)
    {
        Vector3 h=s*.5f;Piece(p,"Board",Vector3.zero,s,"LightWood",null,2);
        foreach(int sx in new[] {-1,1})foreach(int sz in new[] {-1,1})
            WarehouseRobotVisual.Part(p,"Nail",PrimitiveType.Cylinder,new Vector3(sx*(h.x-.06f),h.y+.002f,sz*.07f),new Vector3(.012f,.002f,.012f),Mat("Nail"));
    }
    static void Workbench(Transform p,WarehouseComponent c)
    {
        var top=c.colliders[0];Vector3 tc=top.Center,ts=top.Size;float wood=.035f,frame=ts.y-wood;
        Piece(p,"Top",tc+Vector3.up*(ts.y/2-wood/2),new Vector3(ts.x,wood,ts.z),"LightWood");
        Piece(p,"Top frame",tc+Vector3.down*(ts.y/2-frame/2),new Vector3(ts.x,frame,ts.z),"Steel");
        foreach(int sz in new[] {-1,1})Piece(p,"Edge trim",tc+new Vector3(0,0,sz*(ts.z/2+.004f)),new Vector3(ts.x,ts.y,.008f),"Steel");
        foreach(var leg in c.colliders.Skip(1))
        {
            Piece(p,"Leg",leg.Center,leg.Size,"Steel",null,.5f);
            Piece(p,"Foot",leg.Center+Vector3.down*(leg.Size.y/2-.006f),new Vector3(leg.Size.x+.02f,.012f,leg.Size.z+.02f),"RobotDark");
        }
    }
    static void Shelf(Transform p,WarehouseComponent c)
    {
        foreach(var col in c.colliders)
        {
            if(col.Size.y>.5f){Piece(p,"Upright",col.Center,col.Size,"Upright",null,.5f);continue;}
            float wood=.028f,frame=col.Size.y-wood;
            Piece(p,"Shelf board",col.Center+Vector3.up*(col.Size.y/2-wood/2),new Vector3(col.Size.x-.004f,wood,col.Size.z-.004f),"LightWood");
            Piece(p,"Shelf frame",col.Center+Vector3.down*(col.Size.y/2-frame/2),new Vector3(col.Size.x,frame,col.Size.z),"Steel");
            foreach(int sz in new[] {-1,1})Piece(p,"Shelf lip",col.Center+new Vector3(0,0,sz*(col.Size.z/2+.004f)),new Vector3(col.Size.x,col.Size.y,.008f),"Steel");
        }
    }

    // Prefab: root with the WarehouseKitPart marker and the catalog's collider boxes (lowFriction); renderer-only children.
    public static GameObject Instance(WarehouseComponent c,bool colliders)
    {
        var root=new GameObject(c.label);root.AddComponent<WarehouseKitPart>().Id=c.id;
        if(colliders)foreach(var b in c.colliders){var bc=root.AddComponent<BoxCollider>();bc.center=b.Center;bc.size=b.Size;bc.sharedMaterial=Physics;}
        var visual=new GameObject("Visual").transform;visual.SetParent(root.transform,false);BuildVisual(c,visual);return root;
    }
    static void BuildPrefab(WarehouseComponent c)
    {
        var root=Instance(c,true);PrefabUtility.SaveAsPrefabAsset(root,c.prefab);UnityEngine.Object.DestroyImmediate(root);
    }
    // Background-only look-alikes (no colliders, no WarehouseKitPart marker), instanced in the background racks so the scene
    // stores prefab instances instead of every slat and batten.
    const string DecorDir=PrefabDir+"/Decor";
    static string DecorPath(string id)=>$"{DecorDir}/{id}_decor.prefab";
    static void BuildDecorPrefab(WarehouseComponent c)
    {
        var root=Instance(c,false);root.name=c.label+" (decor)";UnityEngine.Object.DestroyImmediate(root.GetComponent<WarehouseKitPart>());
        foreach(var r in root.GetComponentsInChildren<Renderer>()){var dim=Mat(r.sharedMaterial.name+"Dim");if(dim!=null)r.sharedMaterial=dim;}
        PrefabUtility.SaveAsPrefabAsset(root,DecorPath(c.id));UnityEngine.Object.DestroyImmediate(root);
    }
    static Transform Decor(string id,Transform parent)
    {
        var g=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(DecorPath(id)));g.transform.SetParent(parent,false);return g.transform;
    }

    // ---------------- preview scene ----------------
    public const float RowZ=-2.5f;
    public static readonly float[] StructureX={-5,0,5};
    static void BuildScene(WarehouseKitCatalog catalog)
    {
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        RenderSettings.skybox=null;RenderSettings.ambientMode=AmbientMode.Trilight;RenderSettings.ambientSkyColor=new Color(.58f,.60f,.64f);
        RenderSettings.ambientEquatorColor=new Color(.40f,.40f,.40f);RenderSettings.ambientGroundColor=new Color(.22f,.21f,.20f);
        RenderSettings.fog=true;RenderSettings.fogMode=FogMode.Linear;RenderSettings.fogColor=new Color(.16f,.17f,.19f);RenderSettings.fogStartDistance=24;RenderSettings.fogEndDistance=62;
        Warehouse(catalog);
        var row=new GameObject("Component row (catalog order)").transform;
        float gap=2.0f,total=catalog.components.Sum(c=>c.Size.x)+gap*(catalog.components.Length-1),x=-total/2;
        // Each label 0.3 m above its component (2.0 m gaps keep neighbouring labels apart); ArrangeLabels checks there is no overlap.
        var labels=new List<Transform>();
        foreach(var c in catalog.components)
        {
            var g=PlaceComponent(c,row,new Vector3(x+c.Size.x/2,c.Size.y/2,RowZ));x+=c.Size.x+gap;
            labels.Add(Label(g.transform,$"{c.label}\n{c.Size.x:0.00} × {c.Size.y:0.00} × {c.Size.z:0.00} m\n{c.massKg:0} kg",c.Size.y/2+.3f));
        }
        ArrangeLabels(labels,OverviewView,OrbitView);
        CrateStairs(catalog);Pyramid(catalog);BenchRoute(catalog);
        var cam=new GameObject("Main Camera");cam.tag="MainCamera";var camera=cam.AddComponent<Camera>();camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=RenderSettings.fogColor;
        camera.fieldOfView=45;camera.nearClipPlane=.05f;camera.farClipPlane=120;cam.AddComponent<AudioListener>();
        var orbit=cam.AddComponent<WarehouseOrbitCamera>();orbit.Target=OrbitTarget;orbit.Yaw=OrbitYaw;orbit.Pitch=OrbitPitch;orbit.Distance=OrbitDistance;orbit.Place();
        EditorSceneManager.SaveScene(scene,ScenePath);
    }
    static GameObject PlaceComponent(WarehouseComponent c,Transform parent,Vector3 center)
    {
        var g=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(c.prefab));g.transform.SetParent(parent,false);g.transform.position=center;return g;
    }
    // Default views of the preview scene: the overview screenshot and the orbit camera's start (labels are laid out for both).
    public static readonly Vector3 OrbitTarget=new Vector3(0,1.1f,1.5f);public const float OrbitYaw=-12,OrbitPitch=25,OrbitDistance=19,OrbitFov=45;
    public static (Vector3 from,Vector3 target,float fov) OverviewView=>(new Vector3(-4.0f,7.6f,-15.5f),new Vector3(0,1.0f,2.0f),50);
    public static (Vector3 from,Vector3 target,float fov) OrbitView=>(OrbitTarget-Quaternion.Euler(OrbitPitch,OrbitYaw,0)*Vector3.forward*OrbitDistance,OrbitTarget,OrbitFov);

    // Name label: camera-facing text (WarehouseLabel) on a semi-transparent dark plate sized to the text. bottom = height of the plate's
    // lower edge above the parent's origin.
    public const int LabelFontSize=96;public const float LabelCharacterSize=.022f,LabelPad=.08f,LabelLineSpacing=1.15f;
    public static Transform Label(Transform parent,string text,float bottom)
    {
        var g=new GameObject("Label");g.transform.SetParent(parent,false);g.AddComponent<WarehouseLabel>();
        var t=g.AddComponent<TextMesh>();t.text=text;t.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");t.fontSize=LabelFontSize;t.characterSize=LabelCharacterSize;
        t.anchor=TextAnchor.MiddleCenter;t.alignment=TextAlignment.Center;t.color=new Color(.97f,.96f,.92f);t.richText=false;g.GetComponent<MeshRenderer>().sharedMaterial=t.font.material;
        var size=TextSize(t)+Vector2.one*2*LabelPad;
        var plate=WarehouseRobotVisual.Part(g.transform,"Plate",PrimitiveType.Quad,new Vector3(0,0,.01f),new Vector3(size.x,size.y,1),Mat("LabelPlate"));
        var pr=plate.GetComponent<Renderer>();pr.shadowCastingMode=ShadowCastingMode.Off;pr.receiveShadows=false;
        g.transform.localPosition=new Vector3(0,bottom+size.y/2,0);
        return g.transform;
    }
    // Text extent from the font's glyph advances: TextMesh draws one font pixel as characterSize/10 world units.
    static Vector2 TextSize(TextMesh t)
    {
        var f=t.font;f.RequestCharactersInTexture(t.text,t.fontSize,t.fontStyle);float unit=t.characterSize*.1f,width=0;var lines=t.text.Split('\n');
        foreach(var line in lines){float w=0;foreach(var ch in line)if(f.GetCharacterInfo(ch,out var ci,t.fontSize,t.fontStyle))w+=ci.advance;width=Mathf.Max(width,w);}
        return new Vector2(width*unit,lines.Length*t.fontSize*LabelLineSpacing*unit);
    }
    public static Vector2 PlateSize(Transform label)=>label.Find("Plate").localScale;
    // Screen rectangle (pixels of a 1600 x 900 frame) of a label's plate seen from a view, with the label turned to face it.
    public static Rect ScreenRect(Transform label,Camera cam)
    {
        label.rotation=cam.transform.rotation;var plate=label.Find("Plate");
        float x0=float.MaxValue,y0=float.MaxValue,x1=float.MinValue,y1=float.MinValue;
        foreach(var (i,j) in new[] {(-1,-1),(1,-1),(1,1),(-1,1)})
        {
            var v=cam.WorldToViewportPoint(plate.TransformPoint(new Vector3(i*.5f,j*.5f,0)));
            x0=Mathf.Min(x0,v.x*1600);x1=Mathf.Max(x1,v.x*1600);y0=Mathf.Min(y0,v.y*900);y1=Mathf.Max(y1,v.y*900);
        }
        return Rect.MinMaxRect(x0,y0,x1,y1);
    }
    // Labels must not overlap in the default views: left to right, a label that would overlap an earlier one is raised by one plate.
    static void ArrangeLabels(List<Transform> labels,params (Vector3 from,Vector3 target,float fov)[] views)
    {
        var cam=new GameObject("label layout").AddComponent<Camera>();cam.aspect=16f/9;var placed=new List<Transform>();int raised=0;
        try
        {
            foreach(var l in labels.OrderBy(l=>l.position.x))
            {
                for(int k=0;k<8;k++)
                {
                    bool overlap=false;
                    foreach(var (from,target,fov) in views)
                    {
                        cam.fieldOfView=fov;cam.transform.SetPositionAndRotation(from,Quaternion.LookRotation(target-from,Vector3.up));
                        var r=ScreenRect(l,cam);r.xMin-=8;r.xMax+=8;r.yMin-=6;r.yMax+=6;
                        foreach(var p in placed)if(r.Overlaps(ScreenRect(p,cam)))overlap=true;
                    }
                    if(!overlap)break;l.position+=Vector3.up*(PlateSize(l).y+.08f);raised++;
                }
                placed.Add(l);
            }
            foreach(var l in labels)l.rotation=Quaternion.identity;
            var m=labels[0].GetComponent<MeshRenderer>().bounds.size;
            Debug.Log($"WAREHOUSE_LABELS {labels.Count} raised={raised} plate0={PlateSize(labels[0])} textBounds0={m}");
        }
        finally{UnityEngine.Object.DestroyImmediate(cam.gameObject);}
    }
    // Warehouse shell: concrete floor with yellow markings, back and side walls, background racks (no colliders), lamps and lights.
    static void Warehouse(WarehouseKitCatalog cat)
    {
        var env=new GameObject("Warehouse (decoration; only the floor and walls have colliders)").transform;
        var floor=Piece(env,"Floor",new Vector3(0,-.25f,4),new Vector3(48,.5f,40),"Floor",null,4);
        floor.gameObject.AddComponent<BoxCollider>().sharedMaterial=Physics;
        var back=Piece(env,"Back wall",new Vector3(0,5,20),new Vector3(48,10,.3f),"Wall",null,4);back.gameObject.AddComponent<BoxCollider>().sharedMaterial=Physics;
        foreach(int sx in new[] {-1,1}){var w=Piece(env,"Side wall",new Vector3(sx*24,5,4),new Vector3(.3f,10,40),"Wall",null,4);w.gameObject.AddComponent<BoxCollider>().sharedMaterial=Physics;}
        var lines=new GameObject("Floor markings (4 mm, no collider)").transform;lines.SetParent(env,false);
        void Line(Vector3 a,Vector3 b){Vector3 d=b-a;var size=new Vector3(Mathf.Abs(d.x)+.1f,.004f,Mathf.Abs(d.z)+.1f);Piece(lines,"Yellow line",(a+b)/2+Vector3.up*.002f,size,"FloorLine");}
        // Building area (x -10.5..10.5, z -4..8), walkways in front of the racks and a hatched loading bay.
        Line(new Vector3(-10.5f,0,-4),new Vector3(10.5f,0,-4));Line(new Vector3(-10.5f,0,8),new Vector3(10.5f,0,8));
        Line(new Vector3(-10.5f,0,-4),new Vector3(-10.5f,0,8));Line(new Vector3(10.5f,0,-4),new Vector3(10.5f,0,8));
        Line(new Vector3(-21,0,13.2f),new Vector3(21,0,13.2f));Line(new Vector3(-21,0,-6),new Vector3(21,0,-6));
        for(int i=0;i<6;i++)Piece(lines,"Hatch",new Vector3(-17+i*.9f,.002f,-1.5f),new Vector3(.1f,.004f,3.2f),"FloorLine",Quaternion.Euler(0,35,0));
        // Background pallet racks: rows behind and beside the building area, decoration only (no colliders).
        var racks=new GameObject("Background racks (decoration, no colliders)").transform;racks.SetParent(env,false);
        // Moved back (2026-12-12 review): rows 4 m further from the building area, side rows 2 m further out; darker materials (DimFactor).
        Rack(racks,new Vector3(-17,0,15.2f),12,cat);Rack(racks,new Vector3(3.5f,0,15.2f),12,cat);Rack(racks,new Vector3(-17,0,17.9f),12,cat);Rack(racks,new Vector3(3.5f,0,17.9f),12,cat);
        Rack(racks,new Vector3(19.5f,0,8),10,cat,true);Rack(racks,new Vector3(-20.6f,0,8),10,cat,true);
        // Lamps: emissive fittings high up and point lights; a soft key light.
        var lights=new GameObject("Lights").transform;lights.SetParent(env,false);
        foreach(var lx in new[] {-10f,0,10f})foreach(var lz in new[] {-2f,6f,16f})
        {
            Piece(lights,"Lamp",new Vector3(lx,8.5f,lz),new Vector3(2.4f,.08f,.35f),"Lamp");
            var l=new GameObject("Lamp light").AddComponent<Light>();l.transform.SetParent(lights,false);l.transform.position=new Vector3(lx,8.2f,lz);
            l.type=LightType.Point;l.range=16;l.intensity=lz>10?.55f:1.25f;l.color=new Color(1,.96f,.88f);l.shadows=LightShadows.None; // dimmer over the racks
        }
        var sun=new GameObject("Key light").AddComponent<Light>();sun.transform.SetParent(lights,false);sun.type=LightType.Directional;sun.intensity=.45f;sun.color=new Color(1,.97f,.92f);
        sun.shadows=LightShadows.Soft;sun.shadowStrength=.55f;sun.transform.rotation=Quaternion.Euler(58,-35,0);
        // Spot light over the climbing structures (the building area), so they are the brightest part of the frame.
        var spot=new GameObject("Spot light (climbing area)").AddComponent<Light>();spot.transform.SetParent(lights,false);spot.type=LightType.Spot;
        spot.transform.position=new Vector3(0,11,0);spot.transform.rotation=Quaternion.LookRotation(new Vector3(0,1.2f,3.6f)-spot.transform.position);
        spot.spotAngle=74;spot.innerSpotAngle=50;spot.range=26;spot.intensity=2.6f;spot.color=new Color(1,.97f,.9f);spot.shadows=LightShadows.Soft;spot.shadowStrength=.5f;
    }
    public static void Rack(Transform parent,Vector3 start,float length,WarehouseKitCatalog cat,bool alongZ=false)
    {
        var r=new GameObject("Rack").transform;r.SetParent(parent,false);r.localPosition=start;r.localRotation=alongZ?Quaternion.Euler(0,-90,0):Quaternion.identity;
        int bays=Mathf.RoundToInt(length/2.7f);float bay=length/bays;float depth=1.1f;float[] levels={0,1.7f,3.25f,4.8f};
        for(int i=0;i<=bays;i++)foreach(var z in new[] {0f,depth})Piece(r,"Upright",new Vector3(i*bay,2.6f,z),new Vector3(.08f,5.2f,.08f),"RackBlueDim",null,.5f);
        for(int i=0;i<bays;i++)
        {
            foreach(var y in levels.Skip(1))foreach(var z in new[] {0f,depth})Piece(r,"Beam",new Vector3(i*bay+bay/2,y-.06f,z),new Vector3(bay-.08f,.12f,.07f),"RackOrangeDim");
            for(int k=0;k<levels.Length;k++)
            {
                float y=levels[k];int pick=(i*7+k*3)%5;if(pick==4)continue;
                for(int j=0;j<2;j++)
                {
                    float x=i*bay+bay*(.27f+.46f*j);
                    var pal=Decor("pallet",r);pal.localPosition=new Vector3(x,y+.075f,depth/2);
                    string load=((i+j+k)%3)==0?"smallCrate":"largeCrate";var crate=cat.Find(load);
                    var g=Decor(load,r);g.localPosition=new Vector3(x,y+.15f+crate.Size.y/2,depth/2);
                    if(load=="smallCrate"){var g2=Decor(load,r);g2.localPosition=new Vector3(x+.1f,y+.15f+crate.Size.y*1.5f,depth/2);}
                }
            }
        }
    }

    // ---------------- example structures ----------------
    static Transform Group(string name)=>new GameObject(name).transform;
    static void Put(Transform g,WarehouseKitCatalog cat,string id,Vector3 center){PlaceComponent(cat.Find(id),g,center);}
    // A tidy staircase: three steps of large crates, two crates wide, every crate flush with its neighbours (rise 0.75 m, tread 0.75 m).
    public const int StairSteps=3,StairWidth=2;
    static void CrateStairs(WarehouseKitCatalog cat)
    {
        float x=StructureX[0];var g=Group("Example 1: crate staircase");var L=cat.Find("largeCrate").Size;
        for(int step=0;step<StairSteps;step++)for(int level=0;level<=step;level++)for(int col=0;col<StairWidth;col++)
            Put(g,cat,"largeCrate",new Vector3(x+(col-(StairWidth-1)*.5f)*L.x,L.y*(level+.5f),3+step*L.z));
        Charger(g,new Vector3(x,L.y*StairSteps,3+(StairSteps-1)*L.z),new Vector2(L.x*StairWidth,L.z));
    }
    static void Pyramid(WarehouseKitCatalog cat)
    {
        float x=StructureX[1],z=4;var g=Group("Example 2: pallet and crate pyramid");var L=cat.Find("largeCrate").Size;
        Put(g,cat,"pallet",new Vector3(x-.65f,.075f,z));Put(g,cat,"pallet",new Vector3(x+.65f,.075f,z));
        Put(g,cat,"largeCrate",new Vector3(x-.55f,.15f+L.y/2,z));Put(g,cat,"largeCrate",new Vector3(x+.55f,.15f+L.y/2,z));
        float y2=.15f+L.y;Put(g,cat,"pallet",new Vector3(x,y2+.075f,z));Put(g,cat,"smallCrate",new Vector3(x,y2+.15f+.25f,z));
        Put(g,cat,"cinderBlock",new Vector3(x-.3f,.125f,z-.5f-.125f-.02f));Put(g,cat,"cinderBlock",new Vector3(x+.3f,.125f,z-.5f-.125f-.02f));
        Put(g,cat,"plank",new Vector3(x,.025f,z-1.25f));
        Charger(g,new Vector3(x,y2+.15f+.5f,z),new Vector2(.5f,.5f));
    }
    public static Vector3 RobotTorso=>new Vector3(StructureX[2],.75f+.40f+.002f,3.08f);
    static void BenchRoute(WarehouseKitCatalog cat)
    {
        float x=StructureX[2];var g=Group("Example 3: workbench and shelf climbing route");var B=cat.Find("workbench").Size;var S=cat.Find("shelf").Size;
        Put(g,cat,"cinderBlock",new Vector3(x-.3f,.125f,3-B.z/2-.125f-.02f));Put(g,cat,"cinderBlock",new Vector3(x+.3f,.125f,3-B.z/2-.125f-.02f));
        Put(g,cat,"workbench",new Vector3(x,B.y/2,3));
        float sz=3+B.z/2+S.z/2;Put(g,cat,"shelf",new Vector3(x,S.y/2,sz));
        Put(g,cat,"smallCrate",new Vector3(x-.95f,.25f,3));
        Charger(g,new Vector3(x,S.y,sz),new Vector2(S.x,S.z));
        // Robot in a climbing pose: standing on the workbench, left hand gripping the shelf top, right hand reaching up.
        var pose=new GameObject("Robot pose (preview; no physics)").transform;pose.SetParent(g,false);
        var torso=new GameObject("Torso pose").transform;torso.SetParent(pose,false);torso.position=RobotTorso;
        var left=new GameObject("Left hand pose").transform;left.SetParent(pose,false);left.position=new Vector3(x-.27f,S.y+.10f,sz-S.z/2+.12f);
        var right=new GameObject("Right hand pose").transform;right.SetParent(pose,false);right.position=new Vector3(x+.33f,S.y+.33f,sz-S.z/2+.02f);
        var robot=WarehouseRobotVisual.Create("Robot (visual)",RobotLook(),g);robot.Pose(torso,left,right,true,false);
    }
    // Charging station at the goal: glowing pad on the top surface, a post with a screen at the back of the goal volume and an outline of
    // the goal volume (0.6 x 0.4 x 0.6 m, centred 0.6 m above the top). Visual only, no colliders.
    public static WarehouseCharger Charger(Transform parent,Vector3 topCenter,Vector2 topSize)
    {
        var c=new GameObject("Charging station (goal, visual only)").transform;c.SetParent(parent,false);c.position=topCenter;
        float pad=WarehouseCharger.PadSize;
        var padGroup=new GameObject("Pad").transform;padGroup.SetParent(c,false);var postGroup=new GameObject("Post").transform;postGroup.SetParent(c,false);
        Piece(padGroup,"Pad base",new Vector3(0,.006f,0),new Vector3(pad,.012f,pad),"ChargerDark");
        var glowPad=Piece(padGroup,"Pad light",new Vector3(0,.013f,0),new Vector3(pad*.7f,.004f,pad*.7f),"ChargerGlow");
        Piece(postGroup,"Post body",new Vector3(0,.45f,0),new Vector3(.16f,.9f,.1f),"ChargerBody");
        Piece(postGroup,"Post cap",new Vector3(0,.91f,0),new Vector3(.18f,.03f,.12f),"ChargerDark");
        var screen=Piece(postGroup,"Screen",new Vector3(0,.62f,-.052f),new Vector3(.11f,.18f,.006f),"ChargerGlow");
        Piece(postGroup,"Connector",new Vector3(0,.36f,-.06f),new Vector3(.06f,.06f,.03f),"ChargerDark");
        var glow=new List<Renderer> {glowPad.GetComponent<Renderer>(),screen.GetComponent<Renderer>()};
        Vector3 g=new Vector3(0,.6f,0),gs=new Vector3(.6f,.4f,.6f);float t=.012f;
        foreach(int a in new[] {-1,1})foreach(int b in new[] {-1,1})
        {
            glow.Add(Piece(c,"Goal edge",g+new Vector3(0,a*gs.y/2,b*gs.z/2),new Vector3(gs.x,t,t),"ChargerGlow").GetComponent<Renderer>());
            glow.Add(Piece(c,"Goal edge",g+new Vector3(a*gs.x/2,b*gs.y/2,0),new Vector3(t,t,gs.z),"ChargerGlow").GetComponent<Renderer>());
            glow.Add(Piece(c,"Goal edge",g+new Vector3(a*gs.x/2,0,b*gs.z/2),new Vector3(t,gs.y,t),"ChargerGlow").GetComponent<Renderer>());
        }
        var l=new GameObject("Charger light").AddComponent<Light>();l.transform.SetParent(c,false);l.transform.localPosition=g;l.type=LightType.Point;l.range=2.2f;l.intensity=1.6f;l.color=new Color(.3f,1,.6f);
        var charger=c.gameObject.AddComponent<WarehouseCharger>();charger.Configure(l,glow.ToArray(),new Color(.2f,1,.52f),padGroup,postGroup);
        charger.Fit(topSize.y/2,Mathf.Min(topSize.x,topSize.y));
        return charger;
    }

    // ---------------- screenshots ----------------
    const int ShotWidth=1600,ShotHeight=900,ShotQuality=86;
    static void ExportScreenshots()
    {
        EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);var catalog=Catalog();Directory.CreateDirectory(ImageDir);
        foreach(var r in UnityEngine.Object.FindObjectsByType<WarehouseRobotVisual>(FindObjectsSortMode.None))r.Apply();
        var camGo=new GameObject("Screenshot camera");var cam=camGo.AddComponent<Camera>();
        cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=RenderSettings.fogColor;cam.nearClipPlane=.03f;cam.farClipPlane=120;cam.allowMSAA=true;
        // Decision 2026-12-12: JPG, about 3 MB for all 13 shots; earlier PNG exports are removed.
        foreach(var old in Directory.GetFiles(ImageDir,"*.png"))File.Delete(old);
        var written=new List<string>();
        var labels=UnityEngine.Object.FindObjectsByType<WarehouseLabel>(FindObjectsSortMode.None);
        // only: null = every label, otherwise only the labels under that transform (none for the robot shots)
        void Shot(string name,Vector3 target,Vector3 from,float fov,Transform only=null,bool noLabels=false)
        {
            cam.fieldOfView=fov;cam.transform.position=from;cam.transform.rotation=Quaternion.LookRotation(target-from,Vector3.up);
            foreach(var lab in labels)
            {
                lab.gameObject.SetActive(!noLabels&&(only==null||lab.transform.IsChildOf(only)));
                lab.transform.rotation=cam.transform.rotation; // parallel to the image plane, as WarehouseLabel does in Play mode
            }
            var rt=new RenderTexture(ShotWidth,ShotHeight,24,RenderTextureFormat.ARGB32) {antiAliasing=8};cam.targetTexture=rt;cam.Render();
            var prev=RenderTexture.active;RenderTexture.active=rt;var tex=new Texture2D(ShotWidth,ShotHeight,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,ShotWidth,ShotHeight),0,0);tex.Apply();
            RenderTexture.active=prev;cam.targetTexture=null;string path=$"{ImageDir}/{name}.jpg";File.WriteAllBytes(path,tex.EncodeToJPG(ShotQuality));
            UnityEngine.Object.DestroyImmediate(tex);rt.Release();UnityEngine.Object.DestroyImmediate(rt);written.Add(path);
        }
        Shot("overview",OverviewView.target,OverviewView.from,OverviewView.fov);
        foreach(var part in UnityEngine.Object.FindObjectsByType<WarehouseKitPart>(FindObjectsSortMode.None).Where(p=>p.transform.parent!=null&&p.transform.parent.name.StartsWith("Component row")))
        {
            // frame the component and its label (label top about 0.45 m above the component)
            var c=catalog.Find(part.Id);var bottom=part.transform.position-Vector3.up*c.Size.y/2;var lab=part.transform.Find("Label");var ps=PlateSize(lab);
            var raisedAt=lab.localPosition;lab.localPosition=new Vector3(0,c.Size.y/2+.3f+ps.y/2,0); // close-up: label right above the component
            float h=lab.position.y+ps.y/2-bottom.y+.1f,w=Mathf.Max(Mathf.Max(c.Size.x,ps.x),1.6f);
            var t=bottom+Vector3.up*h*.5f;float dist=Mathf.Max(h/(2*Mathf.Tan(17*Mathf.Deg2Rad)),w*.5f/(Mathf.Tan(17*Mathf.Deg2Rad)*1.6f))*1.35f+.4f;
            Shot("component_"+c.id,t,t+new Vector3(-.55f,.42f,-1).normalized*dist,38,part.transform);lab.localPosition=raisedAt;
        }
        string[] names={"structure_1_crate_stairs","structure_2_pallet_pyramid","structure_3_bench_shelf_route"};
        float[] ty={1.45f,1.05f,1.05f},td={7.6f,6.6f,6.6f};
        for(int i=0;i<3;i++){var t=new Vector3(StructureX[i],ty[i],3.9f);Shot(names[i],t,t+new Vector3(-.78f,.5f,-1).normalized*td[i],42,null,true);}
        var torso=RobotTorso;Shot("robot",torso+new Vector3(0,.2f,.1f),torso+new Vector3(-1.6f,1.15f,1.2f),42,null,true);
        Shot("robot_back",torso+new Vector3(0,.15f,.1f),torso+new Vector3(-1.55f,.6f,-1.1f),40,null,true);
        UnityEngine.Object.DestroyImmediate(camGo);
        Debug.Log("WAREHOUSE_KIT_SCREENSHOTS "+written.Count+$" totalBytes={written.Sum(p=>new FileInfo(p).Length)} "+string.Join(", ",written));
    }
}
