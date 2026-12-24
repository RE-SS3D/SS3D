using SS3D.Core;
using SS3D.Systems.Audio;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Atmospherics
{
    public sealed partial class AtmosSubSystem
    {
        /// <summary>Server only, and only while a simulation exists.</summary>
        public AtmosLooseBodies LooseBodies { get; private set; }

        private readonly AtmosBodyPassages _bodyPassages = new();

        /// <summary>Client: the wind at a point aboard a shuttle, as last told by the server. False where none is known.</summary>
        internal bool TrySampleGridWind(MapPoint at, out Vector3 wind)
        {
            wind = default;
            return _clientVisualizationBridge != null && _clientVisualizationBridge.GridWind.TrySampleAt(at, out wind);
        }

        private void TickWind()
        {
            foreach (Ragdoll body in Ragdoll.WindBodies)
            {
                // Wind a body already felt fades by itself within AtmosWind.HoldSeconds.
                if (AtmosWind.BodiesIgnoreWind) break;
                if (body == null || !body.IsServerInitialized) continue;
                if (body.ServerApplyWind(AtmosWind.SampleAt(_simulation, body.WindSamplePosition)))
                {
                    PlayWindRush(body.transform.position);
                }
            }

            LooseBodies?.Tick(_simulation);
        }

        /// <summary>
        /// The rush of air on a body the wind pushes, when <see cref="Ragdoll.ServerApplyWind"/> says it is due
        /// (<see cref="BodyWind.TakeRush"/>). Atmos plays it, so Entities takes no dependency on Audio.
        /// </summary>
        private static void PlayWindRush(Vector3 position)
        {
            if (!SubSystems.TryGet(out AudioSubSystem audio)) return;
            audio.PlayAudioSource(AudioType.Sfx, AtmosAudioTrackIds.SpaceWind, position, null, false, 0.5f,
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
