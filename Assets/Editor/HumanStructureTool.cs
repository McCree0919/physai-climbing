using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using PhysicalAI.HumanBuild;
using PhysicalAI.Structures;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Human structure builder (docs/HUMAN_STRUCTURES_GUIDE.md). Boxes are placed by hand in Assets/Scenes/HumanStructureBuilder.unity with the
// three generator presets (Step, Tall, Wide), snapped to the 0.05 m grid and 90 degree yaw. "Save as Structure JSON" builds the document
// with the generator's own helpers (BoxStackGenerator.Empty/Box/SetGoal: same start, goal rule, materials and masses), then requires
// StructureJson.Validate, a start identical to the training two-step (the comparison ClimbCurriculum.Load makes), dynamic settlement
// (BoxStackSettlement) and reports the geometry feasibility check (BoxStackFeasibility) and the distance to the generated sets.
// Files go to structures/human-v1/human-<author>-NN.json; "Rebuild Manifest" re-checks every file and writes manifest.json.
public static class HumanStructureTool
{
    public const string Folder="structures/human-v1",ScenePath="Assets/Scenes/HumanStructureBuilder.unity",MaterialFolder="Assets/Materials/HumanBuild";
    public const float Grid=.05f;
    const string Menu="Tools/Human Structures/";
    const float ArenaMinX=-6,ArenaMaxX=6,ArenaMinZ=-4,ArenaMaxZ=8,StartMargin=.05f;

    // ---------- geometry helpers ----------
    public static Vector3 PresetSize(HumanBoxPreset p)=>BoxPresets.Size(p.ToString());
    public static bool Rotated(Transform t)=>Mathf.RoundToInt(t.eulerAngles.y/90f)%2!=0;
    public static Vector3 Footprint(HumanBox b){var s=PresetSize(b.Preset);return Rotated(b.transform)?new Vector3(s.z,s.y,s.x):s;}
    public static Bounds BoundsOf(HumanBox b)=>new Bounds(b.transform.position,Footprint(b));
    static float Snap(float v)=>Mathf.Round(v/Grid)*Grid;
    static bool Overlap2D(Bounds a,Bounds b)=>a.min.x<b.max.x-1e-3f&&b.min.x<a.max.x-1e-3f&&a.min.z<b.max.z-1e-3f&&b.min.z<a.max.z-1e-3f;
    static bool Overlap3D(Bounds a,Bounds b)=>Overlap2D(a,b)&&a.min.y<b.max.y-1e-3f&&b.min.y<a.max.y-1e-3f;
    public static HumanStructure Root()=>UnityEngine.Object.FindAnyObjectByType<HumanStructure>();
    public static HumanBox[] Boxes(HumanStructure root)=>root==null?new HumanBox[0]:root.GetComponentsInChildren<HumanBox>();

    // Grid-snap one box (position 0.05 m, yaw 90 degrees, preset size); with drop, rest it on the highest box or the ground under its footprint.
    public static void SnapBox(HumanBox box,bool drop)
    {
        var t=box.transform;float yaw=Mathf.Round(t.eulerAngles.y/90f)*90f%360f;
        var rotation=Quaternion.Euler(0,yaw,0);if(t.rotation!=rotation)t.rotation=rotation;
        var size=PresetSize(box.Preset);if(t.localScale!=size)t.localScale=size;
        var f=Footprint(box);var p=t.position;
        var pos=new Vector3(Snap(p.x),Mathf.Max(0,Snap(p.y-f.y*.5f))+f.y*.5f,Snap(p.z));
        if(drop)
        {
            var me=new Bounds(pos,f);float support=0;
            foreach(var o in Boxes(box.GetComponentInParent<HumanStructure>()))if(o!=box){var b=BoundsOf(o);if(Overlap2D(me,b))support=Mathf.Max(support,b.max.y);}
            pos.y=support+f.y*.5f;
        }
        if((t.position-pos).sqrMagnitude>1e-10f)t.position=pos;
    }

    // Re-stack every box bottom-up: each rests on the highest already-placed box (or the ground) under its footprint.
    public static void DropAll(HumanStructure root)
    {
        var placed=new List<HumanBox>();
        foreach(var b in Boxes(root).OrderBy(b=>BoundsOf(b).min.y).ThenBy(b=>b.transform.position.z))
        {
            SnapBox(b,false);var me=BoundsOf(b);float support=0;
            foreach(var o in placed){var ob=BoundsOf(o);if(Overlap2D(me,ob))support=Mathf.Max(support,ob.max.y);}
            b.transform.position=new Vector3(me.center.x,support+me.size.y*.5f,me.center.z);placed.Add(b);
        }
    }

    public static HumanBox AddBox(HumanStructure root,HumanBoxPreset preset,Vector3 position,bool rotated=false)
    {
        var go=GameObject.CreatePrimitive(PrimitiveType.Cube);UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        go.name=$"Box {Boxes(root).Length+1} ({preset})";go.transform.SetParent(root.transform,false);
        var mat=AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/{preset}.mat");if(mat!=null)go.GetComponent<Renderer>().sharedMaterial=mat;
        var box=go.AddComponent<HumanBox>();box.Preset=preset;go.transform.position=position;go.transform.rotation=Quaternion.Euler(0,rotated?90:0,0);
        SnapBox(box,root.AutoDrop);go.transform.hasChanged=false;return box;
    }

    // ---------- document and checks ----------
    public static StructureDocument BuildDocument(HumanStructure root,string id,Dictionary<string,string> names=null)
    {
        var doc=BoxStackGenerator.Empty(id);doc.generator.difficulty="Human";
        var list=new List<ObjectSpec>(doc.objects);int n=0;
        foreach(var b in Boxes(root).OrderBy(b=>BoundsOf(b).min.y).ThenBy(b=>b.transform.position.z).ThenBy(b=>b.transform.position.x))
        {
            string oid=$"box{n++:D2}";names?.Add(oid,b.name);
            list.Add(BoxStackGenerator.Box(oid,b.Preset.ToString(),b.transform.position,1,Rotated(b.transform)));
        }
        doc.objects=list.ToArray();BoxStackGenerator.SetGoal(doc);doc.generator.features=BoxStackGeometry.Measure(doc);return doc;
    }

    // Same string ClimbCurriculum.Load compares: torso and both hands, position and rotation, round-trip formatted.
    static string StartKey(StructureDocument d)=>string.Join("|",new[] {d.start.torso,d.start.leftHand,d.start.rightHand}.Select(p=>p.Position.ToString("R")+p.Rotation.ToString("R")));
    static StructureDocument trainingTwoStep;
    static StructureDocument TwoStep()=>trainingTwoStep??=StructureJson.Parse(File.ReadAllText(ClimbCurriculumSets.Root+"/two-step.json"));

    public sealed class CheckResult
    {
        public bool ok,startMatches;public readonly List<string> errors=new List<string>(),warnings=new List<string>(),info=new List<string>();
        public StructureDocument settled;public StabilityReport settlement;public FeasibilityReport feasibility;public Nearest nearest;public string text;
    }

    public static CheckResult Check(HumanStructure root,string id)
    {
        var r=new CheckResult();var boxes=Boxes(root);
        if(boxes.Length==0){r.errors.Add("没有箱子：用 Tools/Human Structures/Add ... Box 添加。");return Finish(root,r);}
        if(boxes.Length>31)r.errors.Add($"箱子太多（{boxes.Length} 个），最多 31 个。");
        if(boxes.Length==1)r.warnings.Add("只有一个箱子：评估集不收单箱结构，建议至少两个。");
        var start=BoxStackGenerator.Empty("start").start;
        var keepOut=new[] {new Bounds(start.torso.Position,new Vector3(.6f,.8f,.35f)),new Bounds(start.leftHand.Position,Vector3.one*.2f),new Bounds(start.rightHand.Position,Vector3.one*.2f)};
        foreach(var b in boxes)
        {
            var B=BoundsOf(b);
            if(B.min.x<ArenaMinX-1e-3f||B.max.x>ArenaMaxX+1e-3f||B.min.z<ArenaMinZ-1e-3f||B.max.z>ArenaMaxZ+1e-3f)r.errors.Add($"{b.name} 超出场地（x -6..6 m，z -4..8 m，场景中的白色方框）。");
            foreach(var k in keepOut){var e=k;e.Expand(2*StartMargin);if(Overlap3D(e,B)){r.errors.Add($"{b.name} 与起始姿态（橙色身体和双手）重叠或距离小于 5 cm。");break;}}
            bool grounded=Mathf.Abs(B.min.y)<.005f;
            bool onBox=boxes.Any(o=>o!=b&&Overlap2D(B,BoundsOf(o))&&Mathf.Abs(BoundsOf(o).max.y-B.min.y)<.005f);
            if(!grounded&&!onBox)r.errors.Add($"{b.name} 悬空：下面没有支撑（菜单 Drop All，或打开 Structure 上的 Auto Drop）。");
        }
        for(int i=0;i<boxes.Length;i++)for(int j=i+1;j<boxes.Length;j++)
            if(Overlap3D(BoundsOf(boxes[i]),BoundsOf(boxes[j])))r.errors.Add($"{boxes[i].name} 与 {boxes[j].name} 相互穿插。");
        if(r.errors.Count>0)return Finish(root,r);
        var names=new Dictionary<string,string>();StructureDocument doc;
        try{doc=BuildDocument(root,id,names);StructureJson.Validate(doc);}
        catch(Exception ex){r.errors.Add("结构格式校验失败："+ex.Message);return Finish(root,r);}
        r.startMatches=StartKey(doc)==StartKey(TwoStep());
        if(r.startMatches)r.info.Add("起始位置：与训练两级台阶（structures/curriculum-v1/two-step.json）完全一致。");
        else r.errors.Add("起始位置与训练两级台阶不一致（ClimbCurriculum 会拒绝加载）。");
        var rep=BoxStackSettlement.Settle(doc,out var settled);r.settlement=rep;
        if(!rep.passed){r.errors.Add("落定稳定性检查未通过："+Explain(rep.reason,names));return Finish(root,r);}
        r.info.Add($"落定稳定性：通过（{rep.simulatedSeconds:F1} s 模拟，最大位移 {rep.boxes.Max(m=>m.displacement)*100:F1} cm，最大转角 {rep.boxes.Max(m=>m.angle):F1}°）。");
        settled.validation=rep;settled.validation.inputHash=StructureJson.Hash(settled);r.settled=settled;
        var fe=BoxStackFeasibility.Check(settled);r.feasibility=fe;
        if(fe.passed)r.info.Add("几何可行性：通过，路线 "+string.Join(" > ",fe.route.Select(x=>names.TryGetValue(x,out var n)?n:x)));
        else r.warnings.Add("几何可行性：未通过（"+Explain(fe.reason,names)+"）。可以保存，但这个结构不计入成功率。");
        r.nearest=NearestOf(settled);
        r.info.Add(r.nearest.trainUnits<0?"与生成的训练结构：没有相同支撑关系的结构（拓扑上是新的）。":$"与最近的生成训练结构 {r.nearest.train} 相差 {r.nearest.trainUnits} 格（{r.nearest.trainUnits*5} cm）。");
        if(r.nearest.linkedToTraining)r.warnings.Add($"与生成的训练结构 {r.nearest.train} 几乎相同（≤5 cm），作为人类新结构意义不大，建议改一改。");
        if(r.nearest.linkedToEval)r.warnings.Add($"与评估结构 {r.nearest.eval} 几乎相同（≤5 cm）。");
        r.ok=true;return Finish(root,r);
    }

    static string Explain(string reason,Dictionary<string,string> names)
    {
        string Name(string id)=>names!=null&&names.TryGetValue(id,out var n)?n:id;
        var m=Regex.Match(reason??"",@"^(\w+):(.*)$");string head=m.Success?m.Groups[1].Value:reason,arg=m.Success?m.Groups[2].Value:"";
        switch(head)
        {
            case "InitialPenetration":return "初始穿插："+string.Join(" / ",arg.Split('/').Select(Name));
            case "UnsettledAfter10Seconds":return "10 秒内没有静止，结构不稳";
            case "CollapsedOrRearranged":return "有箱子移动超过 5 cm 或转动超过 5°（悬挑太多或重心在支撑外）";
            case "OutOfBounds":return "箱子掉出场地";
            case "CoarseReachability":return "粗略可达性：有表面从下面一层够不到";
            case "OutOfReach":return $"{Name(arg)} 够不到（比下面能站的表面高太多或太远；手臂最大够到站立面以上约 1.48 m）";
            case "NoStandingSpot":return $"{Name(arg)} 上没有站立空间（需深 ≥0.45 m、宽 ≥0.68 m，上方净空 ≥0.85 m）";
            case "GoalUnreachable":return "到不了最高的箱子";
            case "SettledGeometry":return "落定后的几何检查："+arg;
            default:return reason;
        }
    }

    static CheckResult Finish(HumanStructure root,CheckResult r)
    {
        var sb=new StringBuilder();
        foreach(var e in r.errors)sb.AppendLine("✗ "+e);foreach(var w in r.warnings)sb.AppendLine("! "+w);foreach(var i in r.info)sb.AppendLine("✓ "+i);
        r.text=sb.ToString().TrimEnd();if(root!=null)root.LastCheck=(r.ok?"OK":"FAILED")+"\n"+r.text;
        if(r.ok)Debug.Log("HUMAN_CHECK OK\n"+r.text);else Debug.LogWarning("HUMAN_CHECK FAILED\n"+r.text);
        return r;
    }

    // ---------- distance to the generated sets (same canonical key and support graph as the freeze tools) ----------
    public sealed class Nearest {public int trainUnits=-1,evalUnits=-1;public string train,eval;public bool linkedToTraining,linkedToEval;}
    static List<(string id,ClimbGeneratorV2Sets.Canon[] canon)> trainRefs,evalRefs;
    static void LoadRefs()
    {
        if(trainRefs!=null)return;
        IEnumerable<(string,ClimbGeneratorV2Sets.Canon[])> Read(string path,string prefix)=>File.Exists(path)
            ?JsonUtility.FromJson<ClimbGeneratorV2Sets.Manifest>(File.ReadAllText(path)).structures.Select(e=>(prefix+e.id,ClimbGeneratorV2Sets.Variants(e.geometryKey)))
            :Enumerable.Empty<(string,ClimbGeneratorV2Sets.Canon[])>();
        trainRefs=Read(ClimbGeneratorV2Sets.Root+"/train/manifest.json","v2-train:").ToList();
        trainRefs.Add(("training-two-step",ClimbGeneratorV2Sets.Variants(ClimbZeroShot.GeometryKey(BoxStackGenerator.Smoke(true)))));
        evalRefs=Read(ClimbGeneratorV2Sets.Root+"/eval/manifest.json","v2-eval:").Concat(Read("structures/box-stacks-v3-confirm/manifest.json","confirm:")).ToList();
    }
    public static Nearest NearestOf(StructureDocument doc)
    {
        LoadRefs();var c=ClimbGeneratorV2Sets.Variants(ClimbZeroShot.GeometryKey(doc));var n=new Nearest();
        foreach(var (id,r) in trainRefs){int d=ClimbGeneratorV2Sets.Distance(c,r);if(d>=0&&(n.trainUnits<0||d<n.trainUnits)){n.trainUnits=d;n.train=id;}}
        foreach(var (id,r) in evalRefs){int d=ClimbGeneratorV2Sets.Distance(c,r);if(d>=0&&(n.evalUnits<0||d<n.evalUnits)){n.evalUnits=d;n.eval=id;}}
        n.linkedToTraining=n.trainUnits>=0&&n.trainUnits<=1;n.linkedToEval=n.evalUnits>=0&&n.evalUnits<=1;return n;
    }

    // ---------- save / load ----------
    static string Sanitize(string author)=>Regex.Replace((author??"").Trim().ToLowerInvariant(),"[^a-z0-9]","");
    static string NextId(string folder,string author)
    {
        int next=1;
        if(Directory.Exists(folder))foreach(var f in Directory.GetFiles(folder,$"human-{author}-*.json"))
        {var m=Regex.Match(Path.GetFileNameWithoutExtension(f),$"^human-{author}-(\\d+)$");if(m.Success)next=Math.Max(next,int.Parse(m.Groups[1].Value)+1);}
        return $"human-{author}-{next:D2}";
    }

    // Returns the written path, or null. interactive=false: no dialogs; an infeasible structure is saved only with allowInfeasible.
    public static string Save(HumanStructure root,string folder,bool interactive,bool allowInfeasible=false)
    {
        string author=Sanitize(root.Author);
        if(author.Length==0){Tell(interactive,"请先填写作者","在 Hierarchy 里选中 Structure，在 Inspector 的 Author 填写名字（小写字母或数字，例如 cai）。");return null;}
        string id=null;
        if(!string.IsNullOrEmpty(root.LoadedId)&&File.Exists(Path.Combine(folder,root.LoadedId+".json")))
        {
            int choice=interactive?EditorUtility.DisplayDialogComplex("保存",$"这个结构是从 {root.LoadedId} 载入的。","覆盖 "+root.LoadedId,"取消","另存为新结构"):0;
            if(choice==1)return null;if(choice==0)id=root.LoadedId;
        }
        id??=NextId(folder,author);
        var r=Check(root,id);
        if(!r.ok){Tell(interactive,"未保存：检查没有通过",r.text);return null;}
        if(!r.feasibility.passed&&!(interactive?EditorUtility.DisplayDialog("几何可行性未通过",r.text+"\n\n仍然保存？（会记为不可行，不计入成功率）","仍然保存","取消"):allowInfeasible))return null;
        Directory.CreateDirectory(folder);string path=Path.Combine(folder,id+".json").Replace('\\','/');
        File.WriteAllText(path,StructureJson.Serialize(r.settled));root.LoadedId=id;
        Debug.Log($"HUMAN_SAVED {path}\n{r.text}");
        Tell(interactive,"已保存 "+id,path+"\n\n"+r.text);return path;
    }
    static void Tell(bool interactive,string title,string text){if(interactive)EditorUtility.DisplayDialog(title,text,"OK");else Debug.Log(title+"\n"+text);}

    public static void Clear(HumanStructure root)
    {
        foreach(var b in Boxes(root))UnityEngine.Object.DestroyImmediate(b.gameObject);
        root.LoadedId="";root.LastCheck="";
    }

    public static void LoadInto(HumanStructure root,string path)
    {
        var doc=StructureJson.Parse(File.ReadAllText(path));Clear(root);bool drop=root.AutoDrop;root.AutoDrop=false;
        try
        {
            foreach(var o in doc.objects.Where(o=>o.settleAsDynamic))
            {
                var preset=(HumanBoxPreset)Enum.Parse(typeof(HumanBoxPreset),o.presetId);var size=PresetSize(preset);
                bool rotated=Mathf.Abs(o.size[0]-size.x)>.01f&&Mathf.Abs(o.size[0]-size.z)<.01f;
                AddBox(root,preset,o.pose.Position,rotated);
            }
        }
        finally{root.AutoDrop=drop;}
        root.LoadedId=doc.id;var m=Regex.Match(doc.id,"^human-([a-z0-9]+)-\\d+$");if(m.Success&&string.IsNullOrEmpty(root.Author))root.Author=m.Groups[1].Value;
    }

    // ---------- manifest ----------
    [Serializable] public sealed class ManifestEntry
    {
        public string id,author,path,sha256,geometryKey,resettleReason;public bool startMatchesTwoStep,resettlePassed,feasible;
        public BoxStackFeatures features;public FeasibilityReport feasibility;
        public int nearestTrainUnits=-1,nearestEvalUnits=-1;public string nearestTrain,nearestEval;public bool linkedToTraining,linkedToEval;
    }
    [Serializable] public sealed class Manifest {public string set,rule,unityVersion;public ManifestEntry[] structures;public string[] linkedPairs;public string[] problems;}

    public static Manifest RebuildManifest(string folder)
    {
        var entries=new List<ManifestEntry>();var problems=new List<string>();var canon=new List<(string id,ClimbGeneratorV2Sets.Canon[] c)>();
        foreach(var f in Directory.Exists(folder)?Directory.GetFiles(folder,"*.json").Where(f=>Path.GetFileName(f)!="manifest.json").OrderBy(f=>f,StringComparer.Ordinal):Enumerable.Empty<string>())
        {
            string json=File.ReadAllText(f),name=Path.GetFileNameWithoutExtension(f);StructureDocument doc;
            try{doc=StructureJson.Parse(json);StructureJson.Validate(doc);}catch(Exception ex){problems.Add($"{name}: invalid ({ex.Message})");continue;}
            if(doc.id!=name)problems.Add($"{name}: id {doc.id} differs from the file name");
            var rep=BoxStackSettlement.Settle(doc,out var settled);var fe=BoxStackFeasibility.Check(rep.passed?settled:doc);var n=NearestOf(doc);
            var e=new ManifestEntry {id=doc.id,path=(folder+"/"+Path.GetFileName(f)).Replace('\\','/'),sha256=ClimbGeneratorV2Sets.Sha256(json),geometryKey=ClimbZeroShot.GeometryKey(doc),
                startMatchesTwoStep=StartKey(doc)==StartKey(TwoStep()),resettlePassed=rep.passed,resettleReason=rep.reason,feasible=fe.passed,features=doc.generator?.features,feasibility=fe,
                nearestTrainUnits=n.trainUnits,nearestTrain=n.train,nearestEvalUnits=n.evalUnits,nearestEval=n.eval,linkedToTraining=n.linkedToTraining,linkedToEval=n.linkedToEval};
            var m=Regex.Match(doc.id,"^human-([a-z0-9]+)-\\d+$");e.author=m.Success?m.Groups[1].Value:"";
            if(!e.startMatchesTwoStep)problems.Add($"{doc.id}: start differs from the training two-step");if(!rep.passed)problems.Add($"{doc.id}: settlement {rep.reason}");
            entries.Add(e);canon.Add((doc.id,ClimbGeneratorV2Sets.Variants(e.geometryKey)));
        }
        var pairs=new List<string>();
        for(int i=0;i<canon.Count;i++)for(int j=i+1;j<canon.Count;j++)
        {int d=ClimbGeneratorV2Sets.Distance(canon[i].c,canon[j].c);if(d>=0&&d<=1)pairs.Add($"{canon[i].id} ~ {canon[j].id} ({d} units)");}
        var manifest=new Manifest {set=Path.GetFileName(folder),unityVersion=Application.unityVersion,structures=entries.ToArray(),linkedPairs=pairs.ToArray(),problems=problems.ToArray(),
            rule="hand-built with Tools/Human Structures (presets Step/Tall/Wide, 0.05 m grid, 90 degree yaw); each file re-validated, re-settled (BoxStackSettlement) and geometry-checked (BoxStackFeasibility); "+
                 "nearest* = max box-bound difference in 0.05 m units to the closest same-support-graph structure (mirrors included) in v2 train + two-step / v2 eval + v3 confirm, -1 = none; linked = within 1 unit"};
        Directory.CreateDirectory(folder);File.WriteAllText(folder+"/manifest.json",JsonUtility.ToJson(manifest,true));
        Debug.Log($"HUMAN_MANIFEST {folder}: {entries.Count} structures, settled {entries.Count(e=>e.resettlePassed)}, feasible {entries.Count(e=>e.feasible)}, linked to training {entries.Count(e=>e.linkedToTraining)}, "+
                  $"linked pairs {pairs.Count}, problems {problems.Count}"+(problems.Count>0?"\n"+string.Join("\n",problems):""));
        return manifest;
    }

    // ---------- scene ----------
    static Material MakeMaterial(string name,Color color,bool transparent=false)
    {
        Directory.CreateDirectory(MaterialFolder);string path=$"{MaterialFolder}/{name}.mat";
        var m=AssetDatabase.LoadAssetAtPath<Material>(path);bool create=m==null;if(create)m=new Material(Shader.Find("Standard"));
        m.color=color;m.SetFloat("_Glossiness",.1f);
        if(transparent)
        {
            m.SetFloat("_Mode",2);m.SetInt("_SrcBlend",(int)UnityEngine.Rendering.BlendMode.SrcAlpha);m.SetInt("_DstBlend",(int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite",0);m.DisableKeyword("_ALPHATEST_ON");m.EnableKeyword("_ALPHABLEND_ON");m.DisableKeyword("_ALPHAPREMULTIPLY_ON");m.renderQueue=3000;
        }
        if(create)AssetDatabase.CreateAsset(m,path);else EditorUtility.SetDirty(m);
        return m;
    }
    static GameObject Visual(PrimitiveType type,string name,Transform parent,Vector3 position,Vector3 scale,Material material)
    {
        var go=GameObject.CreatePrimitive(type);UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());go.name=name;go.transform.SetParent(parent,false);
        go.transform.position=position;go.transform.localScale=scale;go.GetComponent<Renderer>().sharedMaterial=material;return go;
    }

    [MenuItem("Tools/Human Structures/Regenerate Builder Scene (developer)",priority=200)]
    public static void CreateScene()
    {
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        MakeMaterial("Step",new Color(.72f,.74f,.78f));MakeMaterial("Tall",new Color(.55f,.63f,.78f));MakeMaterial("Wide",new Color(.80f,.74f,.60f));
        var ground=MakeMaterial("Ground",new Color(.32f,.33f,.35f));var body=MakeMaterial("StartPose",new Color(.95f,.5f,.15f,.55f),true);var goal=MakeMaterial("Goal",new Color(.2f,.8f,.35f,.35f),true);
        var light=new GameObject("Light").AddComponent<Light>();light.type=LightType.Directional;light.transform.rotation=Quaternion.Euler(45,-35,0);light.shadows=LightShadows.Soft;
        var camera=new GameObject("Camera").AddComponent<Camera>();camera.tag="MainCamera";camera.transform.position=new Vector3(5.5f,3.4f,-4.5f);camera.transform.LookAt(new Vector3(0,.7f,1.6f));
        var doc=BoxStackGenerator.Empty("layout");var g=doc.objects[0];
        var fixedRoot=new GameObject("Arena (fixed, not editable)").transform;
        Visual(PrimitiveType.Cube,"Ground",fixedRoot,g.pose.Position,StructureJson.Vector(g.size),ground);
        Visual(PrimitiveType.Cube,"Start torso",fixedRoot,doc.start.torso.Position,new Vector3(.6f,.8f,.35f),body);
        Visual(PrimitiveType.Sphere,"Start left hand",fixedRoot,doc.start.leftHand.Position,Vector3.one*.2f,body);
        Visual(PrimitiveType.Sphere,"Start right hand",fixedRoot,doc.start.rightHand.Position,Vector3.one*.2f,body);
        Visual(PrimitiveType.Cube,"GoalPreview",fixedRoot,new Vector3(0,1.6f,1.2f),new Vector3(.6f,.4f,.6f),goal).SetActive(false);
        new GameObject("Structure").AddComponent<HumanStructure>();
        EditorSceneManager.SaveScene(scene,ScenePath);AssetDatabase.SaveAssets();Debug.Log("HUMAN_SCENE_OK "+ScenePath);
    }

    public static void LockPicking()
    {
        var fixedRoot=GameObject.Find("Arena (fixed, not editable)");if(fixedRoot!=null)SceneVisibilityManager.instance.DisablePicking(fixedRoot,true);
    }

    public static void UpdateGoalPreview(HumanStructure root)
    {
        var preview=GameObject.Find("Arena (fixed, not editable)")?.transform.Find("GoalPreview");if(preview==null)return;
        var boxes=Boxes(root);preview.gameObject.SetActive(boxes.Length>0);if(boxes.Length==0)return;
        var top=boxes.Select(BoundsOf).OrderByDescending(b=>b.max.y).First();preview.position=new Vector3(top.center.x,top.max.y+.6f,top.center.z);
    }

    static HumanStructure RootOrOpen(){var root=Root();if(root==null){OpenBuilderScene();root=Root();}return root;}
    static Vector3 PlacementPoint()
    {
        var view=SceneView.lastActiveSceneView;var p=view!=null?view.pivot:new Vector3(0,0,1.5f);
        return new Vector3(Mathf.Clamp(p.x,-5,5),3,Mathf.Clamp(p.z,0.3f,7));
    }

    // ---------- menus ----------
    [MenuItem(Menu+"Open Builder Scene",priority=0)]
    public static void OpenBuilderScene()
    {
        if(!File.Exists(ScenePath))CreateScene();else if(EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())EditorSceneManager.OpenScene(ScenePath);
        LockPicking();
    }
    [MenuItem(Menu+"Add Step Box (1.2 x 0.5 x 1.2)",priority=20)] static void AddStep()=>AddMenu(HumanBoxPreset.Step);
    [MenuItem(Menu+"Add Tall Box (1.2 x 1.0 x 1.2)",priority=21)] static void AddTall()=>AddMenu(HumanBoxPreset.Tall);
    [MenuItem(Menu+"Add Wide Box (1.8 x 0.5 x 1.2)",priority=22)] static void AddWide()=>AddMenu(HumanBoxPreset.Wide);
    static void AddMenu(HumanBoxPreset preset)
    {
        var root=RootOrOpen();var box=AddBox(root,preset,PlacementPoint());
        Undo.RegisterCreatedObjectUndo(box.gameObject,"Add "+preset+" box");Selection.activeGameObject=box.gameObject;UpdateGoalPreview(root);EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
    }
    [MenuItem(Menu+"Rotate Selected 90° %#r",priority=40)]
    static void RotateSelected()
    {
        var root=Root();
        foreach(var b in Selection.gameObjects.Select(g=>g.GetComponent<HumanBox>()).Where(b=>b!=null))
        {Undo.RecordObject(b.transform,"Rotate box");b.transform.rotation=Quaternion.Euler(0,b.transform.eulerAngles.y+90,0);SnapBox(b,root!=null&&root.AutoDrop);b.transform.hasChanged=false;}
        if(root!=null)UpdateGoalPreview(root);
    }
    [MenuItem(Menu+"Drop All (re-stack bottom-up)",priority=41)]
    static void DropAllMenu(){var root=Root();if(root==null)return;foreach(var b in Boxes(root))Undo.RecordObject(b.transform,"Drop all");DropAll(root);UpdateGoalPreview(root);}
    [MenuItem(Menu+"Check Structure (no save)",priority=60)]
    static void CheckMenu(){var root=Root();if(root==null)return;var r=Check(root,"human-check");EditorUtility.DisplayDialog(r.ok?"检查通过":"检查未通过",r.text,"OK");}
    [MenuItem(Menu+"Save as Structure JSON",priority=61)]
    static void SaveMenu(){var root=Root();if(root==null){EditorUtility.DisplayDialog("没有结构","先用 Open Builder Scene 打开搭建场景。","OK");return;}Save(root,Folder,true);}
    [MenuItem(Menu+"Load Structure JSON...",priority=80)]
    static void LoadMenu()
    {
        var root=RootOrOpen();string path=EditorUtility.OpenFilePanel("Load structure",Path.GetFullPath(Folder),"json");if(string.IsNullOrEmpty(path))return;
        LoadInto(root,path);UpdateGoalPreview(root);EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
    }
    [MenuItem(Menu+"New Structure (clear boxes)",priority=81)]
    static void NewMenu()
    {
        var root=Root();if(root==null)return;
        if(Boxes(root).Length>0&&!EditorUtility.DisplayDialog("新结构","删除场景里所有箱子？（已保存的 JSON 不受影响）","删除","取消"))return;
        Clear(root);UpdateGoalPreview(root);EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
    }
    [MenuItem(Menu+"Rebuild Manifest (all saved structures)",priority=100)]
    static void ManifestMenu(){var m=RebuildManifest(Folder);EditorUtility.DisplayDialog("Manifest",$"{m.structures.Length} 个结构，落定通过 {m.structures.Count(e=>e.resettlePassed)}，可行 {m.structures.Count(e=>e.feasible)}。\n问题 {m.problems.Length} 个，近似重复对 {m.linkedPairs.Length} 个。详见 Console 和 {Folder}/manifest.json。","OK");}

    // ---------- batchmode ----------
    public static void BatchCreateScene(){CreateScene();}
    // HUMAN_STRUCTURES_FOLDER (optional) re-checks another folder, e.g. temporary test structures of scripts/run_human_eval.py.
    public static void BatchRebuildManifest(){string f=Environment.GetEnvironmentVariable("HUMAN_STRUCTURES_FOLDER");RebuildManifest(string.IsNullOrEmpty(f)?Folder:f.Replace('\\','/').TrimEnd('/'));}

    // Self-test of snapping, checks, save/load and manifest, in a scratch scene and Temp/ (no repository file is written).
    public static void SelfTest()
    {
        const string tmp="Temp/human-selftest";if(Directory.Exists(tmp))Directory.Delete(tmp,true);
        void Expect(bool ok,string what){if(!ok)throw new Exception("HUMAN_SELFTEST failed: "+what);Debug.Log("HUMAN_SELFTEST ok: "+what);}
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var root=new GameObject("Structure").AddComponent<HumanStructure>();root.Author="Self Test";
        // 1. The training two-step built by hand: rotated Wide below, Step dropped onto it.
        var lower=AddBox(root,HumanBoxPreset.Wide,new Vector3(.01f,2.3f,.92f),true);var upper=AddBox(root,HumanBoxPreset.Step,new Vector3(0,3,1.21f));
        Expect(Mathf.Abs(lower.transform.position.y-.25f)<1e-4f&&Mathf.Abs(lower.transform.position.x)<1e-4f&&Mathf.Abs(lower.transform.position.z-.9f)<1e-4f,"grid snap and drop to ground");
        Expect(Mathf.Abs(upper.transform.position.y-.75f)<1e-4f&&Mathf.Abs(upper.transform.position.z-1.2f)<1e-4f,"drop onto the box below");
        var r=Check(root,"human-selftest-01");
        Expect(r.ok&&r.startMatches&&r.feasibility.passed,"two-step passes validation, start, settlement and feasibility");
        Expect(r.nearest.trainUnits==0&&r.nearest.linkedToTraining&&r.warnings.Any(w=>w.Contains("几乎相同")),"two-step is reported as identical to a training structure");
        string path=Save(root,tmp,false);Expect(path!=null&&File.Exists(path)&&Path.GetFileName(path)=="human-selftest-01.json","saved as human-selftest-01.json");
        var saved=StructureJson.Parse(File.ReadAllText(path));
        Expect(saved.objects.Count(o=>o.settleAsDynamic)==2&&saved.validation.passed&&saved.generator.difficulty=="Human"&&StartKey(saved)==StartKey(TwoStep()),"saved document: 2 boxes, settled, same start");
        Expect(ClimbZeroShot.GeometryKey(saved)==ClimbZeroShot.GeometryKey(BoxStackGenerator.Smoke(true)),"saved geometry equals the generator's two-step");
        root.LoadedId="";Expect(Path.GetFileName(Save(root,tmp,false))=="human-selftest-02.json","next save numbers -02");
        // 2. Load back.
        var other=new GameObject("Structure2").AddComponent<HumanStructure>();LoadInto(other,path);
        Expect(Boxes(other).Length==2&&Boxes(other).Any(b=>b.Preset==HumanBoxPreset.Wide&&Rotated(b.transform))&&other.LoadedId=="human-selftest-01"&&other.Author=="selftest","load restores presets, rotation, id, author");
        UnityEngine.Object.DestroyImmediate(other.gameObject);
        // 3. Rotation snaps to 90 degrees and swaps the footprint.
        upper.transform.rotation=Quaternion.Euler(0,80,0);SnapBox(upper,true);Expect(Rotated(upper.transform)&&Mathf.Abs(upper.transform.eulerAngles.y-90)<.01f,"yaw 80 snaps to 90");
        upper.transform.rotation=Quaternion.identity;SnapBox(upper,true);
        // 4. Failures with clear reasons.
        root.AutoDrop=false;
        var floating=AddBox(root,HumanBoxPreset.Step,new Vector3(3,1.25f,3));Expect(Check(root,"x").errors.Any(e=>e.Contains("悬空")),"floating box rejected");UnityEngine.Object.DestroyImmediate(floating.gameObject);
        var start=AddBox(root,HumanBoxPreset.Step,new Vector3(0,.25f,-.6f));Expect(Check(root,"x").errors.Any(e=>e.Contains("起始姿态")),"box over the start pose rejected");UnityEngine.Object.DestroyImmediate(start.gameObject);
        var through=AddBox(root,HumanBoxPreset.Step,new Vector3(.3f,.25f,1.0f));Expect(Check(root,"x").errors.Any(e=>e.Contains("穿插")),"interpenetrating boxes rejected");UnityEngine.Object.DestroyImmediate(through.gameObject);
        var outside=AddBox(root,HumanBoxPreset.Step,new Vector3(5.8f,.25f,3));Expect(Check(root,"x").errors.Any(e=>e.Contains("超出场地")),"box outside the arena rejected");UnityEngine.Object.DestroyImmediate(outside.gameObject);
        root.AutoDrop=true;
        // 5. Overhang that cannot stand: Step on the far edge of a Step, 0.9 m out.
        Clear(root);AddBox(root,HumanBoxPreset.Step,new Vector3(0,0,1.5f));var over=AddBox(root,HumanBoxPreset.Step,new Vector3(0,3,2.4f));
        var r5=Check(root,"x");Expect(!r5.ok&&r5.errors.Any(e=>e.Contains("落定")),"unstable overhang rejected by settlement: "+r5.errors.FirstOrDefault());
        // 6. Stable but infeasible: a Tall box with a Tall box on top (2.0 m wall) is out of reach from the ground.
        Clear(root);AddBox(root,HumanBoxPreset.Tall,new Vector3(0,0,.9f));AddBox(root,HumanBoxPreset.Tall,new Vector3(0,3,.9f));
        var r6=Check(root,"x");
        Expect((r6.ok&&!r6.feasibility.passed)||(!r6.ok&&r6.errors.Any(e=>e.Contains("可达"))),"2.0 m wall is reported unreachable: "+(r6.ok?r6.feasibility.reason:r6.errors.First()));
        Expect(Save(root,tmp,false,false)==null,"infeasible structure not saved without allowInfeasible");
        // 7. Manifest over the saved files.
        var m=RebuildManifest(tmp);Expect(m.structures.Length==2&&m.structures.All(e=>e.resettlePassed&&e.feasible&&e.startMatchesTwoStep)&&m.linkedPairs.Length==1,"manifest: 2 entries re-checked, 1 linked pair");
        Debug.Log("HUMAN_SELFTEST_PASS");
    }
}

// Live grid snapping in the builder scene: every moved box snaps (0.05 m, 90 degree yaw, preset size) and, with Auto Drop, rests on what is
// under it. Also draws the arena bounds and the start keep-out zone in the Scene view.
[InitializeOnLoad]
static class HumanStructureSnapper
{
    static HumanStructureSnapper()
    {
        EditorApplication.update+=Tick;SceneView.duringSceneGui+=Draw;
        EditorSceneManager.sceneOpened+=(scene,mode)=>{if(scene.path==HumanStructureTool.ScenePath)HumanStructureTool.LockPicking();};
    }
    static void Tick()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode||Application.isBatchMode)return;
        var root=HumanStructureTool.Root();if(root==null)return;
        var t=root.transform;if(t.position!=Vector3.zero||t.rotation!=Quaternion.identity||t.localScale!=Vector3.one){t.position=Vector3.zero;t.rotation=Quaternion.identity;t.localScale=Vector3.one;}
        bool moved=false;
        foreach(var b in HumanStructureTool.Boxes(root))if(b.transform.hasChanged){HumanStructureTool.SnapBox(b,root.AutoDrop);b.transform.hasChanged=false;moved=true;}
        if(moved)HumanStructureTool.UpdateGoalPreview(root);
    }
    static void Draw(SceneView view)
    {
        var root=HumanStructureTool.Root();if(root==null)return;
        Handles.color=new Color(1,1,1,.8f);Handles.DrawWireCube(new Vector3(0,0,2),new Vector3(12,0,12));
        Handles.color=new Color(1,.5f,.1f,.9f);Handles.DrawWireCube(new Vector3(0,.45f,-.4f),new Vector3(.8f,.9f,.55f));
        var boxes=HumanStructureTool.Boxes(root);float top=boxes.Length==0?0:boxes.Max(b=>HumanStructureTool.BoundsOf(b).max.y);
        Handles.BeginGUI();
        GUI.Label(new Rect(10,10,700,22),$"Human structure: {boxes.Length} boxes, top {top:F2} m, Auto Drop {(root.AutoDrop?"on":"off")}"+(string.IsNullOrEmpty(root.LoadedId)?"":$", loaded {root.LoadedId}"),EditorStyles.whiteLargeLabel);
        Handles.EndGUI();
    }
}
