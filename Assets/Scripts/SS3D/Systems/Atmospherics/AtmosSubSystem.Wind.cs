using SS3D.Core;
using SS3D.Systems.Audio;
using SS3D.Systems.Entities.Humanoid;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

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
                Vector3 wind = AtmosWind.SampleAt(_simulation, body.WindSamplePosition);
                body.ServerApplyWind(wind);
                PlayWindRush(body, wind);
            }

            LooseBodies?.Tick(_simulation);
        }

        /// <summary>
        /// The rush of air on a body the wind pushes, as /tg/'s <c>experience_pressure_difference</c> plays
        /// <c>space_wind.ogg</c>: before magboots or a buckle can hold the body, so an anchored body hears it too.
        /// </summary>
        private static void PlayWindRush(Ragdoll body, Vector3 wind)
        {
            if (wind.sqrMagnitude < AtmosWind.MinSpeed * AtmosWind.MinSpeed || !body.ServerTakeWindSoundTurn()) return;
            if (!SubSystems.TryGet(out AudioSubSystem audio)) return;
            audio.PlayAudioSource(AudioType.Sfx, AtmosAudioTrackIds.SpaceWind, body.transform.position, null, false, 0.5f,
                Random.Range(0.9f, 1.1f));
        }

        private void FixedUpdate()
        {
            if (!SimulationPaused && !WorldSimSuspension.IsSuspended) LooseBodies?.ApplyForces();
            // Server with a simulation, as LooseBodies; a paused sim still lets bodies collide again as their wind fades.
            if (LooseBodies != null) _bodyPassages.Update();
        }
    }
}
