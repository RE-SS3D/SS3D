#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Interactions.Interfaces;
using SS3D.Interactions;
using System.Collections.Generic;
using UnityEngine;
using SS3D.Core;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Electricity;

namespace SS3D.Systems.Audio
{
    /// <summary>
    /// Script for jukeboxes and boomboxes, allowing switching between different sounds and toggling it on and off.
    /// The server only changes <see cref="JukeboxPlayback"/>; each client starts and stops its own audio from it.
    /// </summary>
    public class Boombox : InteractionTargetNetworkBehaviour, IToggleable, IUseTarget
    {
        // Full volume within a few tiles, silent past MaxRange; music sources roll off linearly (audio.md).
        private const float Volume = 1f;
        private const float MinRange = 4f;
        private const float MaxRange = 18f;

        [SerializeField]
        private MachinePowerConsumer _powerConsumer;

        [SerializeField]
        private List<ObjectAssetReference> _songReferences;

        private readonly SyncVar<JukeboxPlayback> _playback = new();

        // TODO: Update this file with boombox icons from asset data.
        public Sprite InteractionIcon;
        public Sprite InteractionIconOn;

        public bool GetState()
        {
            return _playback.Value.IsOn;
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _playback.OnChange += HandlePlaybackChanged;
        }

        protected override void OnEnabled()
        {
            base.OnEnabled();
            _powerConsumer.OnPowerStatusUpdated += HandlePowerStatusUpdated;
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            _powerConsumer.OnPowerStatusUpdated -= HandlePowerStatusUpdated;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            ApplyPlayback(_playback.Value);
        }

        public override void OnStopClient()
        {
            base.OnStopClient();

            // Hand the pooled source back before this object goes, or it is destroyed with it.
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.StopAudioSourceLocal(NetworkObject);
            }
        }

        public void Toggle()
        {
            if (!IsServerInitialized || _powerConsumer.PowerStatus != PowerStatus.Powered)
            {
                return;
            }

            JukeboxPlayback playback = _playback.Value;
            SetPlayback(playback.IsOn ? playback.Stopped() : new JukeboxPlayback(true, playback.Song, TimeManager.Tick));
        }

        public void ChangeCurrentMusic()
        {
            if (!IsServerInitialized || !_playback.Value.IsOn || _powerConsumer.PowerStatus != PowerStatus.Powered)
            {
                return;
            }

            SetPlayback(_playback.Value.NextSong(_songReferences.Count, TimeManager.Tick));
        }

        private void HandlePowerStatusUpdated(object sender, PowerStatus newStatus)
        {
            // The power SyncVar raises this on clients too; only the server owns the playback state.
            if (IsServerInitialized && newStatus != PowerStatus.Powered && _playback.Value.IsOn)
            {
                SetPlayback(_playback.Value.Stopped());
            }
        }

        [Server]
        private void SetPlayback(JukeboxPlayback playback)
        {
            _playback.Value = playback;
            _powerConsumer.isIdle = !playback.IsOn;
        }

        private void HandlePlaybackChanged(JukeboxPlayback previous, JukeboxPlayback next, bool asServer)
        {
            // A host gets this twice; its client half plays the audio, like any other client.
            if (asServer || !IsClientInitialized)
            {
                return;
            }

            ApplyPlayback(next);
        }

        private void ApplyPlayback(JukeboxPlayback playback)
        {
            if (!SubSystems.TryGet(out AudioSubSystem audio))
            {
                return;
            }

            audio.StopAudioSourceLocal(NetworkObject);
            if (!playback.IsOn || _songReferences.Count == 0)
            {
                return;
            }

            int song = Mathf.Clamp(playback.Song, 0, _songReferences.Count - 1);
            uint serverTick = IsServerInitialized ? TimeManager.Tick : TimeManager.LastPacketTick.LastRemoteTick;
            float elapsed = serverTick > playback.StartTick ? (float)TimeManager.TicksToTime(serverTick - playback.StartTick) : 0f;
            audio.PlayAudioSourceLocal(AudioType.Music, _songReferences[song].Id, GameObject.transform.position, NetworkObject,
                false, Volume, 1f, MinRange, MaxRange, elapsed);
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            List<IInteraction> interactions = new List<IInteraction>(2)
            {
                new ChangeMusicInteraction()
            };
            ToggleInteraction toggleInteraction = new ToggleInteraction
            {
                IconOn = InteractionIconOn,
                IconOff = InteractionIconOn,
            };

            interactions.Insert(GetState() ? interactions.Count : interactions.Count - 1, toggleInteraction);
            return interactions.ToArray();
        }
    }
}
