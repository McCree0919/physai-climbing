using System;
using System.Collections;
using System.IO;
using System.Linq;
using PhysicalAI.Learning;
using UnityEngine;

namespace PhysicalAI.Demo
{
    // Backup demo video (visualization only; scene DemoVideo = DemoPolicy + this object, player Builds/DemoVideo). Active only with
    // --demo-video=<frame folder>. Time.captureFramerate = 30 fixes 1/30 s of game time per rendered frame, so the frames play back in
    // real time whatever the machine's speed. The camera renders off-screen to a 1920x1080 texture that is saved as one JPEG per frame;
    // DemoVideoBuild.Encode turns the folder into an H.264 mp4. Shot list: overview, then follow freshly started climbs in the order
    // Standard, Hard, Standard, Hard on four different structures until each has reached the goal once (failed climbs are shown and
    // skipped), 60-90 s in total.
    // Nothing here changes physics, observations, actions or episodes: it only moves the camera and reads public state.
    [DefaultExecutionOrder(100)]
    public sealed class DemoVideoDirector : MonoBehaviour
    {
        public const int Width=1920,Height=1080,Fps=30;
        public float OverviewSeconds=6,MinSeconds=60,MaxSeconds=90,TailSeconds=1.5f,FreshSeconds=1.0f,FollowDistance=6.5f;
        public string Corner="C2 policy, deterministic inference";
        static readonly string[] Order={"Standard","Hard","Standard","Hard"};
        string folder;DemoCamera cam;DemoPolicyArena[] arenas;ClimberAgent[] agents;Camera view;RenderTexture target;Texture2D frame;
        TextMesh corner,caption;StreamWriter log;
        int frames,following=-1,shotsDone;float tailUntil=-1;bool finished;

        void Awake()
        {
            foreach(string arg in Environment.GetCommandLineArgs())if(arg.StartsWith("--demo-video="))folder=arg.Substring("--demo-video=".Length);
            if(folder==null){enabled=false;return;}
            Directory.CreateDirectory(folder);Application.runInBackground=true;Time.captureFramerate=Fps;
            log=new StreamWriter(Path.Combine(folder,"shots.csv")){AutoFlush=true};log.WriteLine("frame,seconds,event,arena,structure,detail");
        }
        void Start()
        {
            view=Camera.main;cam=view.GetComponent<DemoCamera>();
            arenas=FindObjectsByType<DemoPolicyArena>(FindObjectsSortMode.None).OrderBy(a=>a.name,StringComparer.Ordinal).ToArray();
            agents=arenas.Select(a=>a.GetComponent<ClimberAgent>()).ToArray();
            // The guarded runner starts the player with a hidden window, where automatic camera rendering is skipped: render explicitly instead.
            target=new RenderTexture(Width,Height,24) {antiAliasing=4};view.targetTexture=target;view.enabled=false;frame=new Texture2D(Width,Height,TextureFormat.RGB24,false);
            corner=Text("Corner",TextAnchor.UpperRight,.025f);corner.text=Corner;caption=Text("Caption",TextAnchor.LowerLeft,.022f);
            // Video framing only: the arena labels repeat the caption and collide with the corner text; the follow view is pulled back a little
            // so the whole structure stays in the 16:9 frame.
            foreach(var t in FindObjectsByType<TextMesh>(FindObjectsSortMode.None))if(t!=corner&&t!=caption)t.gameObject.SetActive(false);
            cam.FollowDistance=FollowDistance;
            cam.ShowOverview();Log("overview",-1,"","start");StartCoroutine(Capture());
        }
        TextMesh Text(string name,TextAnchor anchor,float size)
        {
            var go=new GameObject("DemoVideo"+name);go.transform.SetParent(view.transform,false);
            var font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");var t=go.AddComponent<TextMesh>();
            t.font=font;t.fontSize=64;t.characterSize=size*.1f;t.anchor=anchor;t.color=Color.white;go.GetComponent<MeshRenderer>().sharedMaterial=font.material;
            // Screen corner at 0.5 m in front of the camera (aspect of the 16:9 target).
            float d=.5f,h=Mathf.Tan(view.fieldOfView*.5f*Mathf.Deg2Rad)*d,w=h*Width/Height;
            go.transform.localPosition=anchor==TextAnchor.UpperRight?new Vector3(w*.96f,h*.93f,d):new Vector3(-w*.96f,-h*.9f,d);
            return t;
        }
        float Seconds => frames/(float)Fps;
        string Tier(int i) => arenas[i].Title;
        void Log(string what,int arena,string structure,string detail){log?.WriteLine($"{frames},{Seconds:F2},{what},{arena},{structure},{detail}");}

        // Episode ends are read from the arena's own display tally (DemoPolicyArena.FixedUpdate), which already classified them.
        int Ended(int i) => arenas[i].Completions+arenas[i].Failures;
        void Update()
        {
            if(finished)return;
            if(following>=0)
            {
                // The followed climb ended: a reached goal counts (short tail on the next start), a failure is logged and skipped.
                if(tailUntil<0&&Ended(following)!=followEnded)
                {
                    bool success=arenas[following].Completions>followReached;
                    Log(success?"reached":"failed",following,lastId,"");
                    if(success){shotsDone++;shown.Add(lastId);}
                    tailUntil=Seconds+(success?TailSeconds:0);
                }
                if(tailUntil>=0&&Seconds>=tailUntil){following=-1;tailUntil=-1;cam.ShowOverview();}
            }
            if(following<0&&Seconds>=OverviewSeconds&&shotsDone<Order.Length)
            {
                // Next shot: a climb of the wanted tier that has just started (so the whole climb is on screen).
                for(int i=0;i<arenas.Length;i++)
                    if(agents[i].StructureId!=""&&Tier(i)==Order[shotsDone]&&agents[i].Elapsed<=FreshSeconds&&!shown.Contains(agents[i].StructureId))
                    {
                        following=i;followEnded=Ended(i);followReached=arenas[i].Completions;lastId=agents[i].StructureId;
                        cam.Show(i);Log("follow",i,lastId,Order[shotsDone]);break;
                    }
            }
            bool done=shotsDone>=Order.Length&&following<0;
            if((done&&Seconds>=MinSeconds)||Seconds>=MaxSeconds)
            {finished=true;Log(done?"done":"max-length",-1,"",$"climbs reached {shotsDone}/{Order.Length}");StartCoroutine(Quit());}
            caption.text=following>=0?$"{Tier(following)} structure  {agents[following].StructureId}  (climb {shotsDone+1} of {Order.Length})":
                "Overview: 4 arenas, frozen confirmation structures";
        }
        int followEnded,followReached;string lastId="";readonly System.Collections.Generic.HashSet<string> shown=new System.Collections.Generic.HashSet<string>();

        IEnumerator Capture()
        {
            while(true)
            {
                yield return new WaitForEndOfFrame();
                view.Render();var old=RenderTexture.active;RenderTexture.active=target;frame.ReadPixels(new Rect(0,0,Width,Height),0,0,false);frame.Apply(false);RenderTexture.active=old;
                File.WriteAllBytes(Path.Combine(folder,$"frame_{frames:D5}.jpg"),frame.EncodeToJPG(95));frames++;
            }
        }
        IEnumerator Quit()
        {
            yield return new WaitForEndOfFrame();yield return null;
            File.WriteAllText(Path.Combine(folder,"done.json"),$"{{\"frames\":{frames},\"fps\":{Fps},\"seconds\":{Seconds:F2},\"climbsReached\":{shotsDone},\"wanted\":{Order.Length}}}\n");
            log?.Dispose();Application.Quit();
        }
    }
}
