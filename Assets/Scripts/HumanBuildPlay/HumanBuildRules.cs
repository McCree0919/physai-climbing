using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using PhysicalAI.Structures;
using UnityEngine;

namespace PhysicalAI.HumanBuildPlay
{
    // One box of a hand-built structure, independent of how it was placed: the editor tool (HumanBox in the builder scene) and the in-game
    // builder (HumanBuildPlay scene) both describe their boxes this way and hand them to the same document builder and checks.
    [Serializable] public struct HumanBoxSpec
    {
        public string Name,Preset;public Vector3 Position;public bool Rotated;
        public Vector3 Size; // free size before rotation (width x, height y, depth z); zero = the preset's size (standard boxes)
        public HumanBoxSpec(string name,string preset,Vector3 position,bool rotated){Name=name;Preset=preset;Position=position;Rotated=rotated;Size=Vector3.zero;}
        public HumanBoxSpec(string name,string preset,Vector3 position,bool rotated,Vector3 size):this(name,preset,position,rotated){Size=size;}
        public bool Free=>Size!=Vector3.zero;
    }

    // Free box size of the in-game builder's free-size mode, in 0.05 m steps per axis (2..40 = 0.10..2.00 m); the float of a size is
    // steps * 0.05f, the same value BoxStackGenerator's grid gives the preset sizes, so an unchanged preset keeps its exact size.
    [Serializable] public struct HumanFreeSize
    {
        public const int MinSteps=2,MaxSteps=40;
        public Vector3Int Steps;
        public static HumanFreeSize Of(string preset){var s=BoxPresets.Size(preset);return new HumanFreeSize {Steps=new Vector3Int(Mathf.RoundToInt(s.x/HumanBuildRules.Grid),Mathf.RoundToInt(s.y/HumanBuildRules.Grid),Mathf.RoundToInt(s.z/HumanBuildRules.Grid))};}
        // steps / 20 (not steps * 0.05f): the division rounds once, so 36 steps give exactly 1.8f like the preset sizes and the JSON.
        public Vector3 Size=>new Vector3(Steps.x/20f,Steps.y/20f,Steps.z/20f);
        // axis 0 = width (x), 1 = height (y), 2 = depth (z); returns false when the limit stops the change
        public bool Adjust(int axis,int delta)
        {
            int v=Steps[axis],next=Mathf.Clamp(v+delta,MinSteps,MaxSteps);var s=Steps;s[axis]=next;Steps=s;return next!=v;
        }
    }

    public enum HumanPlacementProblem {OutsideArena,StartZone,Floating,Interpenetration}

    // Placement rules shared by Tools/Human Structures (Assets/Editor/HumanStructureTool.cs) and the in-game builder: 0.05 m grid, preset
    // sizes, arena bounds, start keep-out zone, support and interpenetration tests, the structure document and file naming.
    // Every value here was moved unchanged from HumanStructureTool, so both tools snap and save the same structure identically.
    public static class HumanBuildRules
    {
        public const float Grid=.05f,ArenaMinX=-6,ArenaMaxX=6,ArenaMinZ=-4,ArenaMaxZ=8,StartMargin=.05f;
        public const int MaxBoxes=31;
        public static readonly string[] Presets=BoxPresets.Ids; // Step, Tall, Wide

        public static float Snap(float v)=>Mathf.Round(v/Grid)*Grid;
        public static Vector3 PresetSize(string preset)=>BoxPresets.Size(preset);
        public static Vector3 Footprint(string preset,bool rotated){var s=PresetSize(preset);return rotated?new Vector3(s.z,s.y,s.x):s;}
        public static Vector3 FootprintOf(HumanBoxSpec b){if(!b.Free)return Footprint(b.Preset,b.Rotated);var s=b.Size;return b.Rotated?new Vector3(s.z,s.y,s.x):s;}
        public static Bounds BoundsOf(HumanBoxSpec b)=>new Bounds(b.Position,FootprintOf(b));
        public static float MassOf(HumanBoxSpec b){var f=FootprintOf(b);return b.Free?BoxPresets.FreeformMass(b.Preset,new[] {f.x,f.y,f.z}):BoxPresets.Mass(b.Preset);}
        public static bool Overlap2D(Bounds a,Bounds b)=>a.min.x<b.max.x-1e-3f&&b.min.x<a.max.x-1e-3f&&a.min.z<b.max.z-1e-3f&&b.min.z<a.max.z-1e-3f;
        public static bool Overlap3D(Bounds a,Bounds b)=>Overlap2D(a,b)&&a.min.y<b.max.y-1e-3f&&b.min.y<a.max.y-1e-3f;

        // Highest top under a footprint (0 = ground): where a dropped box comes to rest.
        public static float SupportHeight(Bounds footprint,IEnumerable<Bounds> others)
        {float support=0;foreach(var b in others)if(Overlap2D(footprint,b))support=Mathf.Max(support,b.max.y);return support;}

        // Snapped centre of a box of this footprint whose centre is wanted at (x, z), resting on the highest top under it.
        public static Vector3 DropPosition(float x,float z,Vector3 footprint,IEnumerable<Bounds> others)
        {
            var pos=new Vector3(Snap(x),0,Snap(z));float support=SupportHeight(new Bounds(new Vector3(pos.x,0,pos.z),footprint),others);
            pos.y=support+footprint.y*.5f;return pos;
        }

        // Free sizes: the box edges (not its centre) lie on the grid, so boxes of odd size multiples still sit flush against each other.
        public static Vector3 AlignedDropPosition(float x,float z,Vector3 footprint,IEnumerable<Bounds> others)
        {
            var pos=new Vector3(Snap(x-footprint.x*.5f)+footprint.x*.5f,0,Snap(z-footprint.z*.5f)+footprint.z*.5f);
            pos.y=SupportHeight(new Bounds(new Vector3(pos.x,0,pos.z),footprint),others)+footprint.y*.5f;return pos;
        }

        static Bounds[] keepOut;
        // The torso and both hands of the shared start pose (the same start the generator writes), as boxes.
        public static Bounds[] KeepOut()
        {
            if(keepOut!=null)return keepOut;var start=BoxStackGenerator.Empty("start").start;
            return keepOut=new[] {new Bounds(start.torso.Position,new Vector3(.6f,.8f,.35f)),new Bounds(start.leftHand.Position,Vector3.one*.2f),new Bounds(start.rightHand.Position,Vector3.one*.2f)};
        }
        public static bool OutsideArena(Bounds b)=>b.min.x<ArenaMinX-1e-3f||b.max.x>ArenaMaxX+1e-3f||b.min.z<ArenaMinZ-1e-3f||b.max.z>ArenaMaxZ+1e-3f;
        public static bool InStartZone(Bounds b){foreach(var k in KeepOut()){var e=k;e.Expand(2*StartMargin);if(Overlap3D(e,b))return true;}return false;}
        public static bool Grounded(Bounds b)=>Mathf.Abs(b.min.y)<.005f;
        public static bool RestsOn(Bounds upper,Bounds lower)=>Overlap2D(upper,lower)&&Mathf.Abs(lower.max.y-upper.min.y)<.005f;

        // Problems of a whole structure, in the order the editor tool reports them: per box (arena, start zone, support), then each pair.
        public static List<(HumanPlacementProblem kind,int box,int other)> Problems(IReadOnlyList<HumanBoxSpec> boxes)
        {
            var list=new List<(HumanPlacementProblem,int,int)>();var bounds=boxes.Select(BoundsOf).ToArray();
            for(int i=0;i<bounds.Length;i++)
            {
                var B=bounds[i];
                if(OutsideArena(B))list.Add((HumanPlacementProblem.OutsideArena,i,-1));
                if(InStartZone(B))list.Add((HumanPlacementProblem.StartZone,i,-1));
                bool onBox=false;for(int j=0;j<bounds.Length;j++)if(j!=i&&RestsOn(B,bounds[j])){onBox=true;break;}
                if(!Grounded(B)&&!onBox)list.Add((HumanPlacementProblem.Floating,i,-1));
            }
            for(int i=0;i<bounds.Length;i++)for(int j=i+1;j<bounds.Length;j++)if(Overlap3D(bounds[i],bounds[j]))list.Add((HumanPlacementProblem.Interpenetration,i,j));
            return list;
        }

        // The structure document: generator start, materials, masses and goal rule; boxes ordered bottom-up, then by z, then by x.
        // freeform: marked "freeform": true; every box keeps its actual size and FreeformMass (also when all sizes equal the presets).
        public static StructureDocument BuildDocument(IReadOnlyList<HumanBoxSpec> boxes,string id,Dictionary<string,string> names=null,bool freeform=false)
        {
            var doc=BoxStackGenerator.Empty(id);doc.generator.difficulty="Human";doc.freeform=freeform;
            var list=new List<ObjectSpec>(doc.objects);int n=0;
            foreach(var b in boxes.OrderBy(b=>BoundsOf(b).min.y).ThenBy(b=>b.Position.z).ThenBy(b=>b.Position.x))
            {
                string oid=$"box{n++:D2}";names?.Add(oid,b.Name);
                if(!freeform)
                {
                    if(b.Free)throw new ArgumentException(b.Name+": a free-size box can only be saved in a freeform structure");
                    list.Add(BoxStackGenerator.Box(oid,b.Preset,b.Position,1,b.Rotated));
                    continue;
                }
                var f=FootprintOf(b);var o=StaticWallGenerator.Box(oid,b.Position,f,true);
                o.presetId=b.Preset;o.settleAsDynamic=true;o.massKg=BoxPresets.FreeformMass(b.Preset,new[] {f.x,f.y,f.z});list.Add(o);
            }
            doc.objects=list.ToArray();BoxStackGenerator.SetGoal(doc);doc.generator.features=BoxStackGeometry.Measure(doc);return doc;
        }

        // Saved files: <folder>/human-<author>-NN.json, author reduced to lower-case letters and digits.
        public static string Sanitize(string author)=>Regex.Replace((author??"").Trim().ToLowerInvariant(),"[^a-z0-9]","");
        public static string NextId(string folder,string author)
        {
            int next=1;
            if(Directory.Exists(folder))foreach(var f in Directory.GetFiles(folder,$"human-{author}-*.json"))
            {var m=Regex.Match(Path.GetFileNameWithoutExtension(f),$"^human-{author}-(\\d+)$");if(m.Success)next=Math.Max(next,int.Parse(m.Groups[1].Value)+1);}
            return $"human-{author}-{next:D2}";
        }
    }

    // Outcome of a check or save requested by the in-game builder.
    public sealed class HumanSaveOutcome
    {
        public bool CheckPassed,Feasible,Saved,NeedsInfeasibleConfirm;
        public string Id,Path,Title,Text;
        public StructureDocument Settled; // settled document when the check passed (used for the AI try-out)
    }

    // The checks and the JSON writer live in the editor tool (they use the editor-only distance to the generated sets). The editor registers
    // them here at load (Assets/Editor/HumanBuildPlayBridge.cs), so the in-game builder works in editor Play mode only; a player build has
    // no saver and says so.
    public static class HumanBuildServices
    {
        public const string DefaultFolder="structures/human-v1",FreeformFolder="structures/human-v1-freeform";
        // (boxes, id, freeform) -> check result without saving.
        public static Func<IReadOnlyList<HumanBoxSpec>,string,bool,HumanSaveOutcome> Check;
        // (boxes, author, folder, allowInfeasible, freeform) -> check, then write the JSON when it passes.
        public static Func<IReadOnlyList<HumanBoxSpec>,string,string,bool,bool,HumanSaveOutcome> Save;
        public static bool Available=>Check!=null&&Save!=null;
    }
}
