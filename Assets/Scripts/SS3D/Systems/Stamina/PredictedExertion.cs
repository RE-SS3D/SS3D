using UnityEngine;

namespace SS3D.Systems.Stamina
{
    /// <summary>
    /// The owner's copy of its own exertion between the server's reconciles (Documents/architecture/2026-12_body-network-state.md
    /// P4.3). The server drains stamina in its movement step from the run bit; the owner steps this the same way, so the speed its
    /// step reads matches the server's, and each reconcile puts the server's value back. Pure, so EditMode tests it
    /// (<c>PredictedExertionTests</c>).
    /// </summary>
    public struct PredictedExertion
    {
        /// <summary>The longest gap since a sprint carried, seconds: regen has long resumed by then.</summary>
        private const float MaxSinceSprint = 60f;

        /// <summary>0 rested .. 1 empty, as <see cref="IStamina.ExertionPenalty"/>.</summary>
        public float Penalty;

        /// <summary>Penalty a second of full sprint adds (<see cref="SprintExertion.SprintDrainPerSecond"/> over the pool's max). 0 until the server sent one.</summary>
        public float DrainPerSecond;

        /// <summary>Penalty a second of regen takes off (<see cref="IStamina.RegenPerSecond"/>).</summary>
        public float RegenPerSecond;

        /// <summary>Seconds since the last sprint drain; regen waits <see cref="SprintExertion.RegenDelayAfterSprint"/>.</summary>
        public float SinceSprint;

        /// <summary>Whether this came from the server: before the first reconcile the owner reads the synced penalty.</summary>
        public bool Known => DrainPerSecond > 0f;

        /// <summary>The server's pool as the owner's replay needs it.</summary>
        public static PredictedExertion From(IStamina stamina, float sinceSprint) => new()
        {
            Penalty = stamina.ExertionPenalty,
            DrainPerSecond = SprintExertion.SprintDrainPerSecond / stamina.Max,
            RegenPerSecond = stamina.RegenPerSecond,
            SinceSprint = Mathf.Min(sinceSprint, MaxSinceSprint),
        };

        /// <summary>
        /// One movement step: a sprint (<paramref name="drainFraction"/> above 0, from <see cref="SprintExertion.DrainFraction"/>)
        /// drains and holds regen back, as the server's pool does; otherwise the pool regenerates once the delay has passed.
        /// </summary>
        public void Step(float drainFraction, float deltaTime)
        {
            if (drainFraction > 0f)
            {
                Penalty = Mathf.Min(1f, Penalty + drainFraction * DrainPerSecond * deltaTime);
                SinceSprint = 0f;
                return;
            }

            SinceSprint = Mathf.Min(SinceSprint + deltaTime, MaxSinceSprint);
            if (SprintExertion.ShouldRegenerate(SinceSprint))
            {
                Penalty = Mathf.Max(0f, Penalty - RegenPerSecond * deltaTime);
            }
        }
    }
}
