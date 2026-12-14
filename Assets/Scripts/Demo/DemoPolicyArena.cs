using System.Collections.Generic;
using System.IO;
using PhysicalAI.Climber;
using PhysicalAI.Learning;
using PhysicalAI.Structures;
using UnityEngine;
using UnityEngine.Rendering;

namespace PhysicalAI.Demo
{
    // DemoPolicy (final demo, editor Play only): one arena driven by the unchanged ClimberAgent in inference mode. Episodes cycle through
    // the frozen demo pool in order: the agent's own curriculum hook (ApplyCurriculum, at OnEpisodeBegin) swaps the structure; this
    // component only chooses which single-structure curriculum the next episode draws from, and repaints the arena (visual only).
    // Nothing here touches physics, observations, actions, rewards or episode ends.
    [DefaultExecutionOrder(-150)]
    public sealed class DemoPolicyArena : MonoBehaviour,IDemoArenaStatus
    {
        public const string VisualPrefix="DemoVisual_";
        [SerializeField] string poolPath="structures/demo-final/pools.json"; // relative to the project folder
        [SerializeField] int offset;
        [SerializeField] ClimberAgent agent;
        [SerializeField] ClimberBody body;
        [SerializeField] Transform visuals;
        [SerializeField] TextMesh label;
        [SerializeField] Material structure,edge,goal,ground;
        public KeyCode ToggleLabels=KeyCode.L;
        ClimbCurriculum[] sequence;StructureDocument[] docs;ClimberGoal target;
        string dressed;int seenEpisodes,successes,failures;float goalTime;bool lastSuccess,finishedOne;

        public void Configure(ClimberAgent value,ClimberBody arena,Transform visualRoot,TextMesh text,int start,Material structureMaterial,Material edgeMaterial,Material goalMaterial,Material groundMaterial)
        {agent=value;body=arena;visuals=visualRoot;label=text;offset=start;structure=structureMaterial;edge=edgeMaterial;goal=goalMaterial;ground=groundMaterial;}

        public string Title => Current!=null?Current.generator.difficulty:"";
        public string Parameters => Current!=null?Current.id:"";
        public int Completions => successes;
        public int Failures => failures;
        public string Status => Current==null?"starting":$"episode {seenEpisodes+1}, {agent.Elapsed:F1} s"+(finishedOne?(lastSuccess?"   last: reached goal":"   last: failed"):"");
        StructureDocument Current => docs!=null&&agent!=null&&agent.StructureId!=""?System.Array.Find(docs,d=>d.id==agent.StructureId):null;

        void Awake()
        {
            string path=Path.GetFullPath(Path.Combine(Application.dataPath,"..",poolPath));
            var pool=ClimbCurriculum.Load(path); // sha256 of every structure and the shared two-step start are checked here
            var list=new List<StructureDocument>(pool.Stage(0));docs=list.ToArray();sequence=new ClimbCurriculum[docs.Length];
            for(int i=0;i<docs.Length;i++)sequence[i]=new ClimbCurriculum(pool.TwoStep,0,new[] {("demo",new[] {docs[i]})});
            agent.CurriculumStage=0;agent.Curriculum=sequence[Index(0)];target=body.GetComponent<ClimberGoal>();
        }
        int Index(int episode) => ((offset+episode)%docs.Length+docs.Length)%docs.Length;

        void FixedUpdate()
        {
            // Display tally only. A success needs the torso in the goal for 0.3 s, so >= 0.2 s seen here just before the episode ended
            // marks a success; anything else is a failure (fall, out of bounds, grip loss, timeout).
            if(agent.CompletedEpisodes!=seenEpisodes)
            {
                seenEpisodes=agent.CompletedEpisodes;lastSuccess=goalTime>=.2f;finishedOne=true;
                if(lastSuccess)successes++;else failures++;goalTime=0;
            }
            goalTime=target.Contains(body.GetBodyState())?goalTime+Time.fixedDeltaTime:0;
        }
        void Update()
        {
            if(Input.GetKeyDown(ToggleLabels)&&label!=null)label.gameObject.SetActive(!label.gameObject.activeSelf);
            // The episode now running draws structure k; queue k+1 for the next OnEpisodeBegin (EndEpisode starts it synchronously).
            int k=agent.CompletedEpisodes;
            if(agent.StructureId==docs[Index(k)].id)agent.Curriculum=sequence[Index(k+1)];
        }
        void LateUpdate()
        {
            if(agent.StructureId!=dressed&&agent.StructureId!="")Dress();
            if(label!=null&&Current!=null)
                label.text=$"{Current.generator.difficulty}  |  {Current.id}\nreached goal {successes}  |  failed {failures}";
        }

        // Repaint after a swap: StructureSwap replaced every static child, so recolour them and rebuild edge strips and the goal volume
        // under the separate visual root (StructureSwap would delete anything parented to the arena).
        void Dress()
        {
            dressed=agent.StructureId;
            for(int i=visuals.childCount-1;i>=0;i--){var c=visuals.GetChild(i);if(c.name.StartsWith(VisualPrefix))Destroy(c.gameObject);}
            foreach(Transform child in body.transform)
            {
                if(!child.gameObject.activeSelf||child.GetComponent<Rigidbody>()!=null)continue;
                var r=child.GetComponent<Renderer>();if(r==null)continue;
                if(child.name=="ground"||child.name=="Ground"){r.sharedMaterial=ground;r.enabled=false;continue;}
                r.sharedMaterial=structure;
                var box=child.GetComponent<BoxCollider>();
                if(box!=null&&child.GetComponent<ClimberSurface>()!=null)EdgeStrips(box);
            }
            var g=body.GetComponent<ClimberGoal>();
            Visual("Goal",g.Center,Quaternion.identity,g.Size,goal);
            if(label!=null)label.transform.localPosition=new Vector3(0,g.Center.y+g.Size.y*.5f+.9f,g.Center.z);
        }
        // Same strips as DemoVisuals.EdgeStrips (DemoShowcase): thin yellow bars on the four top-face edges of each graspable box.
        void EdgeStrips(BoxCollider box)
        {
            var t=box.transform;Vector3 s=Vector3.Scale(t.localScale,box.size);Vector3 c=t.localPosition+t.localRotation*Vector3.Scale(t.localScale,box.center);
            const float width=.03f,height=.012f;float y=s.y*.5f+height*.5f;
            for(int k=0;k<4;k++)
            {
                bool alongX=k<2;float sign=k%2==0?-1:1;
                Vector3 shift=alongX?new Vector3(0,y,sign*(s.z*.5f-width*.5f)):new Vector3(sign*(s.x*.5f-width*.5f),y,0);
                Vector3 size=alongX?new Vector3(s.x,height,width):new Vector3(width,height,s.z);
                Visual("Edge_"+t.name+"_"+k,c+t.localRotation*shift,t.localRotation,size,edge);
            }
        }
        void Visual(string name,Vector3 position,Quaternion rotation,Vector3 size,Material material)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=VisualPrefix+name;
            DestroyImmediate(go.GetComponent<Collider>()); // never part of the physics scene, not even for one step
            go.transform.SetParent(visuals,false);go.transform.localPosition=position;go.transform.localRotation=rotation;go.transform.localScale=size;
            var r=go.GetComponent<Renderer>();r.sharedMaterial=material;r.shadowCastingMode=ShadowCastingMode.Off;
        }
    }
}
