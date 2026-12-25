using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Audio;
using SS3D.Systems.Furniture;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Computers
{
    /// <summary>
    /// The sounds of a device's slots. A card or a disk plays /tg/'s <c>terminal_insert_disc.ogg</c> both ways, as there; a pen clicks
    /// (/tg/ <c>pda_button1.ogg</c> and <c>2</c>, for which the terminal's buttons stand in); a cell goes in without a sound.
    /// </summary>
    public static class DeviceAudio
    {
        /// <summary>/tg/station <c>sound/machines/terminal/terminal_button01.ogg</c> and <c>02</c>.</summary>
        public const string PenIn = "fcbca51047e940b1a560b931bde7f1ea";
        public const string PenOut = "87693ed5051c4a09aad494a8896ae8c3";

        /// <summary>/tg/station <c>sound/machines/ping.ogg</c>, for <c>twobeep_high.ogg</c>, which we don't have.</summary>
        public const string Alert = "9a9c018cb648483fbd461526d38d5d41";

        private const float Volume = 0.5f;
        private const float MaxRange = 10f;

        /// <summary>Server: <paramref name="device"/> has something to tell whoever is near it.</summary>
        public static void ServerPlayAlert(NetworkActor device)
        {
            if (device.IsServerInitialized && SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, Alert, device.transform.position, null, false, Volume, 1f, 1f, MaxRange);
            }
        }

        /// <summary>Server: the sound of something going into or out of <paramref name="device"/>'s <paramref name="kind"/> slot.</summary>
        public static void ServerPlay(NetworkActor device, DeviceSlotKind kind, bool inserting)
        {
            if (kind == DeviceSlotKind.Cell || device.NetworkObject == null || !device.IsServerInitialized
                || !SubSystems.TryGet(out AudioSubSystem audio))
            {
                return;
            }

            bool slides = kind is DeviceSlotKind.Card or DeviceSlotKind.Disk;
            string clip = slides ? NukeAudioTrackIds.DiskInsert : inserting ? PenIn : PenOut;
            audio.PlayAudioSource(AudioType.Sfx, clip, device.transform.position, null, false, Volume,
                slides ? 1f : Random.Range(0.9f, 1.1f), 1f, MaxRange);
        }
    }
}
