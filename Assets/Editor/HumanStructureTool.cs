using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using PhysicalAI.HumanBuild;
using PhysicalAI.HumanBuildPlay;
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
// Shared with the in-game builder (Assets/Scenes/HumanBuildPlay.unity, docs/HUMAN_BUILD_PLAY_GUIDE.md): the grid, arena, start-zone, support
// and overlap rules, the document and the file naming are in HumanBuildRules (Assets/Scripts/HumanBuildPlay); the checks (CheckSpecs) and the
// JSON writer (SaveChecked) below are the one implementation both tools call (the in-game builder through HumanBuildPlayBridge).
public static class HumanStructureTool
{
    public const string Folder="structures/human-v1",ScenePath="Assets/Scenes/HumanStructureBuilder.unity",MaterialFolder="Assets/Materials/HumanBuild";
    public const float Grid=HumanBuildRules.Grid;
    const string Menu="Tools/Human Structures/";

    // ---------- geometry helpers ----------
    public static Vector3 PresetSize(HumanBoxPreset p)=>HumanBuildRules.PresetSize(p.ToString());
    public static bool Rotated(Transform t)=>Mathf.RoundToInt(t.eulerAngles.y/90f)%2!=0;
    public static Vector3 Footprint(HumanBox b)=>HumanBuildRules.Footprint(b.Preset.ToString(),Rotated(b.transform));
    public static Bounds BoundsOf(HumanBox b)=>new Bounds(b.transform.position,Footprint(b));
    static float Snap(float v)=>HumanBuildRules.Snap(v);
    static bool Overlap2D(Bounds a,Bounds b)=>HumanBuildRules.Overlap2D(a,b);
    public static HumanBoxSpec Spec(HumanBox b)=>new HumanBoxSpec(b.name,b.Preset.ToString(),b.transform.position,Rotated(b.transform));
    public static HumanBoxSpec[] Specs(HumanStructure root)=>Boxes(root).Select(Spec).ToArray();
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
    public static StructureDocument BuildDocument(HumanStructure root,string id,Dictionary<string,string> names=null)=>HumanBuildRules.BuildDocument(Specs(root),id,names);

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
        var r=CheckSpecs(Specs(root),id);
        if(root!=null)root.LastCheck=(r.ok?"OK":"FAILED")+"\n"+r.text;
        return r;
    }

    // The structure check of both tools: rules, format, start, dynamic settlement, geometry feasibility, distance to the generated sets.
    // freeform: the in-game builder's free-size mode (document marked freeform, actual sizes and masses); the checks are the same.
    public static CheckResult CheckSpecs(IReadOnlyList<HumanBoxSpec> boxes,string id,bool freeform=false)
    {
        var r=new CheckResult();
        if(boxes.Count==0){r.errors.Add("No boxes yet. Add a box to begin.");return Finish(r);}
        if(boxes.Count>HumanBuildRules.MaxBoxes)r.errors.Add($"Too many boxes ({boxes.Count}). The limit is {HumanBuildRules.MaxBoxes}.");
        if(boxes.Count==1)r.warnings.Add("Only one box. Add at least one more to qualify for evaluation.");
        foreach(var (kind,i,j) in HumanBuildRules.Problems(boxes))switch(kind)
        {
            case HumanPlacementProblem.OutsideArena:r.errors.Add($"{boxes[i].Name} is outside the arena (x -6 to 6 m, z -4 to 8 m).");break;
            case HumanPlacementProblem.StartZone:r.errors.Add($"{boxes[i].Name} overlaps the start pose or is less than 5 cm away.");break;
            case HumanPlacementProblem.Floating:r.errors.Add($"{boxes[i].Name} is floating. Place it on a supporting surface.");break;
            case HumanPlacementProblem.Interpenetration:r.errors.Add($"{boxes[i].Name} and {boxes[j].Name} overlap.");break;
        }
        if(r.errors.Count>0)return Finish(r);
        var names=new Dictionary<string,string>();StructureDocument doc;
        try{doc=HumanBuildRules.BuildDocument(boxes,id,names,freeform);StructureJson.Validate(doc);}
        catch(Exception ex){r.errors.Add("Invalid structure format: "+ex.Message);return Finish(r);}
        r.startMatches=StartKey(doc)==StartKey(TwoStep());
        if(r.startMatches)r.info.Add("Start position matches the training stairs (structures/curriculum-v1/two-step.json).");
        else r.errors.Add("Start position differs from the training stairs. ClimbCurriculum will reject this structure.");
        var rep=BoxStackSettlement.Settle(doc,out var settled);r.settlement=rep;
        if(!rep.passed){r.errors.Add("Settlement check failed: "+Explain(rep.reason,names));return Finish(r);}
        r.info.Add($"Settlement passed after {rep.simulatedSeconds:F1} s. Max displacement: {rep.boxes.Max(m=>m.displacement)*100:F1} cm. Max rotation: {rep.boxes.Max(m=>m.angle):F1}°.");
        settled.validation=rep;settled.validation.inputHash=StructureJson.Hash(settled);r.settled=settled;
        var fe=BoxStackFeasibility.Check(settled);r.feasibility=fe;
        if(fe.passed)r.info.Add("Geometry passed. Route: "+string.Join(" > ",fe.route.Select(x=>names.TryGetValue(x,out var n)?n:x)));
        else r.warnings.Add("Geometry failed ("+Explain(fe.reason,names)+"). You can save this layout, but it will be excluded from the success rate.");
        r.nearest=NearestOf(settled);
        r.info.Add(r.nearest.trainUnits<0?"No generated training layout has the same support topology.":$"Closest generated training layout: {r.nearest.train}. Difference: {r.nearest.trainUnits} grid units ({r.nearest.trainUnits*5} cm).");
        if(r.nearest.linkedToTraining)r.warnings.Add($"This layout is nearly identical to training layout {r.nearest.train} (within 5 cm). Try a different arrangement.");
        if(r.nearest.linkedToEval)r.warnings.Add($"This layout is nearly identical to evaluation layout {r.nearest.eval} (within 5 cm).");
        r.ok=true;return Finish(r);
    }

    static string Explain(string reason,Dictionary<string,string> names)
    {
        string Name(string id)=>names!=null&&names.TryGetValue(id,out var n)?n:id;
        var m=Regex.Match(reason??"",@"^(\w+):(.*)$");string head=m.Success?m.Groups[1].Value:reason,arg=m.Success?m.Groups[2].Value:"";
        switch(head)
        {
            case "InitialPenetration":return "Initial overlap: "+string.Join(" / ",arg.Split('/').Select(Name));
            case "UnsettledAfter10Seconds":return "Boxes did not settle within 10 seconds";
            case "CollapsedOrRearranged":return "A box moved over 5 cm or rotated over 5 degrees. Check overhang and center of mass";
            case "OutOfBounds":return "A box fell outside the arena";
            case "CoarseReachability":return "Coarse reachability failed. A surface is unreachable from the level below";
            case "OutOfReach":return $"{Name(arg)} is out of reach. Check the gap and height. Arms reach about 1.48 m above a standing surface";
            case "NoStandingSpot":return $"{Name(arg)} lacks standing space. Allow at least 0.45 m depth, 0.68 m width and 0.85 m overhead clearance";
            case "GoalUnreachable":return "The highest box is unreachable";
            case "SettledGeometry":return "Geometry after settlement: "+arg;
            default:return reason;
        }
    }

    static CheckResult Finish(CheckResult r)
    {
        var sb=new StringBuilder();
        foreach(var e in r.errors)sb.AppendLine("✗ "+e);foreach(var w in r.warnings)sb.AppendLine("! "+w);foreach(var i in r.info)sb.AppendLine("✓ "+i);
        r.text=sb.ToString().TrimEnd();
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
    static string Sanitize(string author)=>HumanBuildRules.Sanitize(author);
    static string NextId(string folder,string author)=>HumanBuildRules.NextId(folder,author);

    // The JSON writer of both tools: check, ask about an infeasible structure, then write the settled document as <folder>/<id>.json.
    public static string SaveChecked(IReadOnlyList<HumanBoxSpec> boxes,string folder,string id,Func<CheckResult,bool> confirmInfeasible,out CheckResult r,bool freeform=false)
    {
        r=CheckSpecs(boxes,id,freeform);
        if(!r.ok||(!r.feasibility.passed&&!confirmInfeasible(r)))return null;
        Directory.CreateDirectory(folder);string path=Path.Combine(folder,id+".json").Replace('\\','/');
        File.WriteAllText(path,StructureJson.Serialize(r.settled));
        Debug.Log($"HUMAN_SAVED {path}\n{r.text}");return path;
    }

    // Returns the written path, or null. interactive=false: no dialogs; an infeasible structure is saved only with allowInfeasible.
    public static string Save(HumanStructure root,string folder,bool interactive,bool allowInfeasible=false)
    {
        string author=Sanitize(root.Author);
        if(author.Length==0){Tell(interactive,"Enter an author","Select Structure in the Hierarchy and enter a name in the Author field in the Inspector. Use lowercase letters or digits, e.g. cai.");return null;}
        string id=null;
        if(!string.IsNullOrEmpty(root.LoadedId)&&File.Exists(Path.Combine(folder,root.LoadedId+".json")))
        {
            int choice=interactive?EditorUtility.DisplayDialogComplex("Save",$"This layout was loaded from {root.LoadedId}.","Overwrite "+root.LoadedId,"Cancel","Save as new"):0;
            if(choice==1)return null;if(choice==0)id=root.LoadedId;
        }
        id??=NextId(folder,author);
        string path=SaveChecked(Specs(root),folder,id,c=>interactive?EditorUtility.DisplayDialog("Geometry check failed",c.text+"\n\nSave anyway? This layout will be marked infeasible and excluded from the success rate.","Save anyway","Cancel"):allowInfeasible,out var r);
        root.LastCheck=(r.ok?"OK":"FAILED")+"\n"+r.text;
        if(!r.ok){Tell(interactive,"Checks failed. Layout was not saved.",r.text);return null;}
        if(path==null)return null;
        root.LoadedId=id;
        Tell(interactive,"Saved "+id,path+"\n\n"+r.text);return path;
    }
    static void Tell(bool interactive,string title,string text){if(interactive)EditorUtility.DisplayDialog(title,text,"OK");else Debug.Log(title+"\n"+text);}

    public static void Clear(HumanStructure root)
    {
        foreach(var b in Boxes(root))UnityEngine.Object.DestroyImmediate(b.gameObject);
        root.LoadedId="";root.LastCheck="";
    }

    public static void LoadInto(HumanStructure root,string path)
    {
        var doc=StructureJson.Parse(File.ReadAllText(path));
        if(doc.freeform)throw new InvalidOperationException(doc.id+" is a free-size structure (structures/human-v1-freeform); it can only be built in the in-game builder (Assets/Scenes/HumanBuildPlay.unity).");
        Clear(root);bool drop=root.AutoDrop;root.AutoDrop=false;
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
        var entries=new List<ManifestEntry>();var problems=new List<string>();var canon=new List<(string id,ClimbGeneratorV2Sets.Canon[] c)>();bool anyFreeform=false;
        foreach(var f in Directory.Exists(folder)?Directory.GetFiles(folder,"*.json").Where(f=>Path.GetFileName(f)!="manifest.json").OrderBy(f=>f,StringComparer.Ordinal):Enumerable.Empty<string>())
        {
            string json=File.ReadAllText(f),name=Path.GetFileNameWithoutExtension(f);StructureDocument doc;
            try{doc=StructureJson.Parse(json);StructureJson.Validate(doc);}catch(Exception ex){problems.Add($"{name}: invalid ({ex.Message})");continue;}
            if(doc.id!=name)problems.Add($"{name}: id {doc.id} differs from the file name");anyFreeform|=doc.freeform;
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
            rule=(anyFreeform?"hand-built with the in-game builder's free-size mode (StructureDocument.freeform: box sizes 0.10..2.00 m on the 0.05 m grid, mass = base preset mass x volume / preset volume, 90 degree yaw)":"hand-built with Tools/Human Structures (presets Step/Tall/Wide, 0.05 m grid, 90 degree yaw)")+
                 "; each file re-validated, re-settled (BoxStackSettlement) and geometry-checked (BoxStackFeasibility); "+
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
    static void CheckMenu(){var root=Root();if(root==null)return;var r=Check(root,"human-check");EditorUtility.DisplayDialog(r.ok?"Checks passed":"Checks failed",r.text,"OK");}
    [MenuItem(Menu+"Save as Structure JSON",priority=61)]
    static void SaveMenu(){var root=Root();if(root==null){EditorUtility.DisplayDialog("No structure","Choose Open Builder Scene first.","OK");return;}Save(root,Folder,true);}
    [MenuItem(Menu+"Load Structure JSON...",priority=80)]
    static void LoadMenu()
    {
        var root=RootOrOpen();string path=EditorUtility.OpenFilePanel("Load structure",Path.GetFullPath(Folder),"json");if(string.IsNullOrEmpty(path))return;
        try{LoadInto(root,path);}
        catch(InvalidOperationException ex){EditorUtility.DisplayDialog("Cannot load layout","Free-size layouts can only be built in Play Mode in Assets/Scenes/HumanBuildPlay.unity.\n\n"+ex.Message,"OK");return;}
        UpdateGoalPreview(root);EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
    }
    [MenuItem(Menu+"New Structure (clear boxes)",priority=81)]
    static void NewMenu()
    {
        var root=Root();if(root==null)return;
        if(Boxes(root).Length>0&&!EditorUtility.DisplayDialog("New structure","Remove all boxes from this scene? Saved JSON files will remain unchanged.","Remove","Cancel"))return;
        Clear(root);UpdateGoalPreview(root);EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
    }
    [MenuItem(Menu+"Rebuild Manifest (all saved structures)",priority=100)]
    static void ManifestMenu(){var m=RebuildManifest(Folder);EditorUtility.DisplayDialog("Manifest",$"Structures: {m.structures.Length}. Settled: {m.structures.Count(e=>e.resettlePassed)}. Feasible: {m.structures.Count(e=>e.feasible)}.\nProblems: {m.problems.Length}. Near-duplicate pairs: {m.linkedPairs.Length}. See the Console and {Folder}/manifest.json.","OK");}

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
        Expect(r.nearest.trainUnits==0&&r.nearest.linkedToTraining&&r.warnings.Any(w=>w.Contains("nearly identical")),"two-step is reported as identical to a training structure");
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
        var floating=AddBox(root,HumanBoxPreset.Step,new Vector3(3,1.25f,3));Expect(Check(root,"x").errors.Any(e=>e.Contains("floating")),"floating box rejected");UnityEngine.Object.DestroyImmediate(floating.gameObject);
        var start=AddBox(root,HumanBoxPreset.Step,new Vector3(0,.25f,-.6f));Expect(Check(root,"x").errors.Any(e=>e.Contains("start pose")),"box over the start pose rejected");UnityEngine.Object.DestroyImmediate(start.gameObject);
        var through=AddBox(root,HumanBoxPreset.Step,new Vector3(.3f,.25f,1.0f));Expect(Check(root,"x").errors.Any(e=>e.Contains("overlap")),"interpenetrating boxes rejected");UnityEngine.Object.DestroyImmediate(through.gameObject);
        var outside=AddBox(root,HumanBoxPreset.Step,new Vector3(5.8f,.25f,3));Expect(Check(root,"x").errors.Any(e=>e.Contains("outside the arena")),"box outside the arena rejected");UnityEngine.Object.DestroyImmediate(outside.gameObject);
        root.AutoDrop=true;
        // 5. Overhang that cannot stand: Step on the far edge of a Step, 0.9 m out.
        Clear(root);AddBox(root,HumanBoxPreset.Step,new Vector3(0,0,1.5f));var over=AddBox(root,HumanBoxPreset.Step,new Vector3(0,3,2.4f));
        var r5=Check(root,"x");Expect(!r5.ok&&r5.errors.Any(e=>e.Contains("Settlement")),"unstable overhang rejected by settlement: "+r5.errors.FirstOrDefault());
        // 6. Stable but infeasible: a Tall box with a Tall box on top (2.0 m wall) is out of reach from the ground.
        Clear(root);AddBox(root,HumanBoxPreset.Tall,new Vector3(0,0,.9f));AddBox(root,HumanBoxPreset.Tall,new Vector3(0,3,.9f));
        var r6=Check(root,"x");
        Expect((r6.ok&&!r6.feasibility.passed)||(!r6.ok&&r6.errors.Any(e=>e.Contains("reach"))),"2.0 m wall is reported unreachable: "+(r6.ok?r6.feasibility.reason:r6.errors.First()));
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
