namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// The final countdown, /tg/'s <c>count_down</c>: it starts once damage passes the explosion point, aborts
    /// if damage falls back below it, and ends the crystal after 15 s. It counts crystal steps, so a paused
    /// atmos holds it too.
    /// </summary>
    public sealed class SupermatterCountdown
    {
        public const float DurationSeconds = 15f;

        public bool Running { get; private set; }

        public float RemainingSeconds { get; private set; }

        public bool Expired { get; private set; }

        /// <summary>Call after each model step. Returns true on the step it starts or aborts.</summary>
        public bool AfterStep(SupermatterModel model)
        {
            if (Expired)
                return false;

            bool changed = false;
            if (!Running && model.PastExplosionPoint)
            {
                Running = true;
                RemainingSeconds = DurationSeconds;
                changed = true;
            }
            else if (Running && model.Damage < SupermatterConstants.ExplosionPoint)
            {
                Running = false;
                RemainingSeconds = 0f;
                changed = true;
            }
            else if (Running)
            {
                RemainingSeconds -= SupermatterConstants.StepSeconds;
                if (RemainingSeconds <= 0f)
                {
                    RemainingSeconds = 0f;
                    Expired = true;
                }
            }

            model.CountingDown = Running || Expired;
            return changed;
        }
    }
}
