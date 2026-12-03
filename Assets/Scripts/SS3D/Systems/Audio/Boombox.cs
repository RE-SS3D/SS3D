using FishNet.Object.Synchronizing;
using SS3D.Interactions.Interfaces;
using SS3D.Interactions;
using System.Collections.Generic;
using UnityEngine;
using SS3D.Core;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Electricity;
using UnityEngine.Serialization;

namespace SS3D.Systems.Audio
{
    /// <summary>
    /// Script for jukeboxes and boomboxes, allowing switching between different sounds and toggling it on and off.
    /// </summary>
    public class Boombox : InteractionTargetNetworkBehaviour, IToggleable
    {
        [SerializeField]
        private MachinePowerConsumer _powerConsumer;
        
        [SerializeField]
        private List<ObjectAssetReference> _songReferences;

        public readonly SyncVar<bool> AudioOn = new();

        public readonly SyncVar<int> CurrentMusic = new();

        // TODO: Update this file with boombox icons from asset data.
        public Sprite InteractionIcon;
        public Sprite InteractionIconOn;

        public bool GetState()
        {
            return AudioOn.Value;
        }
        
        protected override void OnEnabled()
        {
            base.OnEnabled();
            
            _powerConsumer.OnPowerStatusUpdated += HandlePowerStatusUpdated;
        }

        public void Toggle()
        {
            if (_powerConsumer.PowerStatus != PowerStatus.Powered)
            {
                return;
            }
            
            AudioOn.Value = !AudioOn.Value;
            _powerConsumer.isIdle = !AudioOn.Value;
            
            if (AudioOn.Value)
            {
                // Diegetic music should carry across a room — prefab max is 15m; the old 5m
                // override made the jukebox inaudible a couple tiles away.
                SubSystems.Get<AudioSubSystem>().PlayAudioSource(AudioType.Music, _songReferences[CurrentMusic.Value].Id, GameObject.transform.position, NetworkObject,
                    false, 0.7f, 1, 3f, 20f);
            }
            else
            {
                SubSystems.Get<AudioSubSystem>().StopAudioSource(NetworkObject);
            }
        }

        private void HandlePowerStatusUpdated(object sender, PowerStatus newStatus)
        {
            UpdateMusic(newStatus);
        }

        private void UpdateMusic(PowerStatus powerStatus)
        {
            if (AudioOn.Value && powerStatus != PowerStatus.Powered)
            {
                AudioOn.Value = false;
                SubSystems.Get<AudioSubSystem>().StopAudioSource(NetworkObject);
            }
        }

        public void ChangeCurrentMusic()
        {
            if (!AudioOn.Value)
            {
                return;
            }
            
            SubSystems.Get<AudioSubSystem>().StopAudioSource(NetworkObject);
            SubSystems.Get<AudioSubSystem>().SetTimeAudioSource(NetworkObject, 0f);
            CurrentMusic.Value = (CurrentMusic.Value + 1) % _songReferences.Count;
            SubSystems.Get<AudioSubSystem>().PlayAudioSource(AudioType.Music, _songReferences[CurrentMusic.Value].Id, GameObject.transform.position, NetworkObject,
                false, 0.7f, 1, 3f, 20f);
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
