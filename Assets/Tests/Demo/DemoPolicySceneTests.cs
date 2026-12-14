using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PhysicalAI.Demo;
using PhysicalAI.Learning;
using Unity.MLAgents.Policies;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

// Smoke test of the generated final-demo scene (Assets/Editor/DemoPolicyBuilder.cs): every arena runs the bundled model in
// inference mode, episodes follow the demo pool in order from each arena's own offset, and the policy reaches goals.
public sealed class DemoPolicySceneTests
{
    float oldTimeScale;SimulationMode oldSimulation;
    [SetUp] public void Setup(){oldTimeScale=Time.timeScale;oldSimulation=Physics.simulationMode;}
    [TearDown] public void TearDown(){Time.timeScale=oldTimeScale;Physics.simulationMode=oldSimulation;}
#if UNITY_EDITOR
    [UnityTest] public IEnumerator DemoPolicySceneCyclesThePoolWithTheInferenceModel()
    {
        const string path="Assets/Scenes/DemoPolicy.unity";
        var pool=ClimbCurriculum.Load("structures/demo-final/pools.json").Stage(0).Select(d=>d.id).ToList();
        Physics.simulationMode=SimulationMode.FixedUpdate;Time.timeScale=20;
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode(path,new LoadSceneParameters(LoadSceneMode.Additive));
        var scene=SceneManager.GetSceneByPath(path);
        try
        {
            var arenas=scene.GetRootGameObjects().Select(r=>r.GetComponent<DemoPolicyArena>()).Where(a=>a!=null).OrderBy(a=>a.name,System.StringComparer.Ordinal).ToArray();
            Assert.AreEqual(4,arenas.Length);
            foreach(var a in arenas)
            {
                var b=a.GetComponent<BehaviorParameters>();
                Assert.AreEqual(BehaviorType.InferenceOnly,b.BehaviorType,a.name);Assert.IsNotNull(b.Model,a.name);Assert.IsTrue(b.DeterministicInference,a.name);
            }
            var agents=arenas.Select(a=>a.GetComponent<ClimberAgent>()).ToArray();
            var seen=arenas.Select(_=>new List<string>()).ToArray();
            float deadline=Time.realtimeSinceStartup+300;
            while(seen.Any(s=>s.Count<4)&&Time.realtimeSinceStartup<deadline)
            {
                yield return new WaitForFixedUpdate();
                for(int i=0;i<agents.Length;i++){string id=agents[i].StructureId;if(id!=""&&(seen[i].Count==0||seen[i][seen[i].Count-1]!=id))seen[i].Add(id);}
            }
            var starts=new HashSet<int>();
            for(int i=0;i<arenas.Length;i++)
            {
                Assert.GreaterOrEqual(seen[i].Count,4,arenas[i].name+" did not start 4 episodes: "+string.Join(",",seen[i]));
                int o=pool.IndexOf(seen[i][0]);Assert.GreaterOrEqual(o,0);starts.Add(o);
                for(int j=0;j<seen[i].Count;j++)Assert.AreEqual(pool[(o+j)%pool.Count],seen[i][j],$"{arenas[i].name} episode {j}");
            }
            Assert.AreEqual(arenas.Length,starts.Count,"arenas should start at different structures");
            int success=arenas.Sum(a=>a.Completions),failed=arenas.Sum(a=>a.Failures);
            Debug.Log($"DEMO_POLICY_SMOKE reached={success} failed={failed} episodes={agents.Sum(a=>a.CompletedEpisodes)} "+string.Join(" ",arenas.Select(a=>$"{a.name}:{a.Completions}/{a.Completions+a.Failures}")));
            Assert.Greater(success,0,"the policy never reached a goal");
        }
        finally
        {
            foreach(var root in scene.GetRootGameObjects())root.SetActive(false);
            SceneManager.UnloadSceneAsync(scene);
        }
    }
#endif
}
