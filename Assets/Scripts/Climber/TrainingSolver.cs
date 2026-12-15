using UnityEngine;

namespace PhysicalAI.Climber
{
    // Solver iterations of the robot's rigidbodies (torso, hands) as in training and in every policy evaluation (docs/FINAL_LOOK.md §4):
    // the training and evaluation players load their arenas from saved scenes (ClimbTraining.unity and the other player scenes), and a
    // scene does not store a rigidbody's solver iterations, so those arenas run with the project defaults of the time, 6 / 1
    // (ProjectSettings/DynamicsManager.asset; measured in Play mode by FinalLookTests.SceneArenasUseTheTrainingSolverIterations).
    // ClimberArenaFactory sets 16 / 8 on arenas it builds, which only arenas created in code (PlayMode tests, tools) keep.
    // The demonstration scenes (DemoPolicy, the HumanBuildPlay try-out) set these values explicitly at run time instead of relying on
    // the scene or the project defaults.
    public static class TrainingSolver
    {
        public const int Iterations=6,VelocityIterations=1;
        // Call while the arena is active (an inactive rigidbody is not in the physics scene).
        public static void Apply(ClimberBody body)
        {
            foreach(var r in body.GetComponentsInChildren<Rigidbody>(true)){r.solverIterations=Iterations;r.solverVelocityIterations=VelocityIterations;}
        }
    }
}
