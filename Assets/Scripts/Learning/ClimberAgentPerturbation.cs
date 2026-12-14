using System;
using System.Collections.Generic;
using PhysicalAI.Climber;
using Unity.MLAgents;
using UnityEngine;

namespace PhysicalAI.Learning
{
    // Robustness evaluation only (docs/PERTURBATION_EVAL.md). Environment parameters, read at every episode start; their defaults are
    // "off" and then the code paths are skipped (noise, delay) or bit-identical (force factor 1):
    //   perturb_left_arm_force : factor in (0,1] on the left arm's force cap (held and free), default 1
    //   perturb_obs_noise_std  : N(0, std^2) added to every observation element, then clamped to [-1,1], default 0
    //   perturb_action_delay   : the command applied at decision t is the policy's action from decision t-k; for t<k a zero command
    //                            (incremental mode: hold the targets, no grab), default 0
    public sealed partial class ClimberAgent
    {
        float obsNoiseStd;int actionDelay;System.Random noiseRandom;
        readonly Queue<(Vector3 left,Vector3 right,int grabLeft,int grabRight)> delayedActions=new Queue<(Vector3,Vector3,int,int)>();

        void BeginPerturbation()
        {
            var p=Academy.Instance.EnvironmentParameters;
            float arm=p.GetWithDefault("perturb_left_arm_force",1f);
            if(!(arm>0&&arm<=1))throw new InvalidOperationException("perturb_left_arm_force must be in (0,1]: "+arm);
            body.SetArmForceScale(HandId.Left,arm);
            obsNoiseStd=p.GetWithDefault("perturb_obs_noise_std",0f);
            if(!(obsNoiseStd>=0&&obsNoiseStd<=1))throw new InvalidOperationException("perturb_obs_noise_std must be in [0,1]: "+obsNoiseStd);
            float delay=p.GetWithDefault("perturb_action_delay",0f);
            if(delay<0||delay>10||delay!=Mathf.Round(delay))throw new InvalidOperationException("perturb_action_delay must be an integer in 0..10: "+delay);
            actionDelay=(int)delay;delayedActions.Clear();
            if(obsNoiseStd>0&&noiseRandom==null)noiseRandom=new System.Random(ClimbSnapshotLibrary.StableSeed(name+"#"+WorkerPort()+"#obsnoise",(int)p.GetWithDefault("spawn_seed",0)));
        }

        void DelayAction(ref Vector3 left,ref Vector3 right,ref int grabLeft,ref int grabRight)
        {
            delayedActions.Enqueue((left,right,grabLeft,grabRight));
            if(delayedActions.Count>actionDelay)(left,right,grabLeft,grabRight)=delayedActions.Dequeue();
            else{left=right=Vector3.zero;grabLeft=grabRight=0;}
        }

        void AddObservationNoise(float[] values)
        {
            for(int i=0;i<values.Length;i++)
            {
                double u1=1-noiseRandom.NextDouble(),u2=noiseRandom.NextDouble();
                float g=(float)(Math.Sqrt(-2*Math.Log(u1))*Math.Cos(2*Math.PI*u2));
                values[i]=Mathf.Clamp(values[i]+obsNoiseStd*g,-1,1);
            }
        }
    }
}
