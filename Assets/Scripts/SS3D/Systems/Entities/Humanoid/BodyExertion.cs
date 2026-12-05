using SS3D.Systems.Stamina;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The sprint in the movement step (P4.3): the server's step drains the pool, the owner predicts the drain, and the
    /// reconcile carries the server's stamina back. Bodies without a <see cref="StaminaController"/> skip it.
    /// </summary>
    public static class BodyExertion
    {
        /// <summary>
        /// How hard a step sprinted: the gait toward <paramref name="intent"/> scaled by the share of it the body really moved,
        /// so walking, standing and running into a wall don't drain (<see cref="SprintExertion.DrainFraction"/>).
        /// </summary>
        public static float DrainFraction(Vector3 intent, bool running, float movedShare, float walkGait, float runGait) =>
            intent.sqrMagnitude > 1e-8f ? SprintExertion.DrainFraction((running ? runGait : walkGait) * movedShare, walkGait, runGait) : 0f;

        public static void Step(StaminaController stamina, float drainFraction, float deltaTime)
        {
            if (stamina != null)
            {
                stamina.StepSprint(drainFraction, deltaTime);
            }
        }

        public static PredictedExertion Save(StaminaController stamina) => stamina != null ? stamina.ExertionForReconcile() : default;

        public static void Load(StaminaController stamina, PredictedExertion exertion)
        {
            if (stamina != null)
            {
                stamina.ReconcileExertion(exertion);
            }
        }
    }
}
