using SS3D.Core;
using SS3D.Systems.Entities.Humanoid;

namespace SS3D.Systems.Atmospherics
{
    public sealed partial class AtmosSubSystem
    {
        /// <summary>Server only, and only while a simulation exists.</summary>
        public AtmosLooseBodies LooseBodies { get; private set; }

        private readonly AtmosBodyPassages _bodyPassages = new();

        private void TickWind()
        {
            foreach (Ragdoll body in Ragdoll.WindBodies)
            {
                // Wind a body already felt fades by itself within AtmosWind.HoldSeconds.
                if (AtmosWind.BodiesIgnoreWind) break;
                if (body == null || !body.IsServerInitialized) continue;
                body.ServerApplyWind(AtmosWind.SampleAt(_simulation, body.WindSamplePosition));
            }

            LooseBodies?.Tick(_simulation);
        }

        private void FixedUpdate()
        {
            if (!SimulationPaused && !WorldSimSuspension.IsSuspended) LooseBodies?.ApplyForces();
            // Server with a simulation, as LooseBodies; a paused sim still lets bodies collide again as their wind fades.
            if (LooseBodies != null) _bodyPassages.Update();
        }
    }
}
