using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Liquids;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// /tg/'s cleaner grenade (cleaning.md §3): a <see cref="Grenade"/> that bursts into cleaner foam (<see cref="CleanerFoam"/>).
    /// </summary>
    public sealed class CleanerGrenade : Grenade
    {
        protected override void ServerGoOff(Vector3 at, Entity holder)
        {
            if (CleanerFoam.ServerBurst(at, out float floor, out int mapId, out Vector2Int[] tiles, out byte[] steps, out byte[] walled))
            {
                RpcFoam(floor, mapId, tiles, steps, walled);
            }

            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, FloorLiquidAudio.Splash, at, null, false, 0.9f, 0.8f * SoundPitch.Vary(), 1f, 14f);
            }
        }

        [ObserversRpc]
        private void RpcFoam(float floor, int mapId, Vector2Int[] tiles, byte[] steps, byte[] walled) =>
            CleanerFoamView.Play(floor, mapId, tiles, steps, walled);
    }
}
