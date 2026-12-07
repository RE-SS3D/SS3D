using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Logging;
using SS3D.Systems.Audio;
using SS3D.Systems.Tile.Connections;
using System.Collections;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// Script for the pacman generator, handling light and noise when turning it on and off. 
    /// </summary>
    public class FuelPowerGenerator : BasicElectricDevice, IRatedPowerProducer
    {
        [SerializeField]
        private float _powerProduction = 10f;

        [SerializeField]
        private SkinnedMeshRenderer _skinnedMeshRenderer;
        private const string OnBlendShapeName = "On";
        private const string OutputBlendShapeName = "Output";
        private const string LowFuel = "LowFuel";
        public float PowerProduction => _enabled.Value ? _onPowerProduction : 0f;

        private readonly SyncVar<bool> _enabled = new(false); // If the generator is working.
        private float _onPowerProduction = 10f;

        private bool _ratingCaptured;

        /// <summary>/tg/ <c>generator_start.ogg</c>, <c>generator_mid1-3.ogg</c> and <c>generator_end.ogg</c>.</summary>
        public const string GeneratorStart = "6e036ce862e34cb081f410254b1a69da";
        public static readonly string[] GeneratorRunning =
        {
            "b777f652bb9f4e809e57eea3994e2430", "a464739d4a4d46dca6274f6f8df9f173", "db45711f5b084e90b784a322f2186f85",
        };
        public const string GeneratorEnd = "3b4524f0705e40c8b203dff310ed88a8";

        private Coroutine _runningSound;

        protected override void OnAwake()
        {
            base.OnAwake();
            _enabled.OnChange += SyncGeneratorToggle;
        }

        /// <summary>
        /// What it gives while running, off or on: the prefab's output, until starting copies it aside (toggling then
        /// writes the serialized field to 0 while it is off).
        /// </summary>
        public float RatedPowerKw => _ratingCaptured ? _onPowerProduction : _powerProduction;

        public override void OnStartServer()
        {
            base.OnStartServer();
            _onPowerProduction = _powerProduction;
            _ratingCaptured = true;
            // OnToggle is raised on the server only; subscribing in OnStartClient never ran on a dedicated server.
            GetComponent<GenericToggleInteractionTarget>().OnToggle += HandleGeneratorToggle;
        }

        public override void OnStopServer()
        {
            if (TryGetComponent(out GenericToggleInteractionTarget toggle))
                toggle.OnToggle -= HandleGeneratorToggle;

            base.OnStopServer();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            _onPowerProduction = _powerProduction;
            _ratingCaptured = true;
            HandlePowerGenerated(false);
        }

        [Server]
        private void HandleGeneratorToggle(bool isEnabled)
        {
            _enabled.Value = isEnabled;
            _powerProduction = isEnabled ? _onPowerProduction : 0f;
        }

        private void SyncGeneratorToggle(bool oldValue, bool newValue, bool asServer)
        {
            if (asServer)
            {
                // Playback is server-owned: the audio subsystem's play/stop entry points are
                // [Server], so a client calling them only logs "server is not active" and
                // returns. Broadcast from here instead.
                RpcSyncRunningSound(newValue);
                return;
            }

            HandleLights(newValue);
            HandlePowerGenerated(newValue);
            GetComponent<MachineVibrate>().Enable = newValue;
        }

        /// <summary>
        /// Buffered so a client that joins, or comes back into AOI, while the generator is
        /// already running starts the loop. The audio subsystem's play call is one-shot and
        /// only reaches observers that existed at that moment.
        /// </summary>
        [ObserversRpc(BufferLast = true)]
        private void RpcSyncRunningSound(bool isEnabled)
        {
            AudioSubSystem audio = SubSystems.Get<AudioSubSystem>();
            if (audio == null)
            {
                return;
            }

            if (isEnabled)
            {
                _runningSound ??= StartCoroutine(PlayRunningSound(audio));
            }
            else if (_runningSound != null)
            {
                StopCoroutine(_runningSound);
                _runningSound = null;
                audio.StopAudioSourceLocal(NetworkObject);
                PlayGeneratorClip(audio, GeneratorEnd);
            }
        }

        /// <summary>
        /// /tg/'s generator <c>looping_sound</c>, the owner's Sound Bible pick: it starts up, then runs on a random
        /// one of its three running clips after another until it's switched off and winds down.
        /// </summary>
        private IEnumerator PlayRunningSound(AudioSubSystem audio)
        {
            AudioSource source = PlayGeneratorClip(audio, GeneratorStart);
            while (true)
            {
                yield return new WaitForSeconds(source != null && source.clip != null ? source.clip.length : 1f);
                source = PlayGeneratorClip(audio, GeneratorRunning[Random.Range(0, GeneratorRunning.Length)]);
            }
        }

        private AudioSource PlayGeneratorClip(AudioSubSystem audio, string clipId) =>
            audio.PlayAudioSourceLocal(AudioType.Sfx, clipId, Position, NetworkObject, false, 0.7f, 1, 1, 10);

        private void HandleLights(bool isEnabled)
        {
            int onblendShapeIndex = _skinnedMeshRenderer.sharedMesh.GetBlendShapeIndex(OnBlendShapeName);
            int outputBlendShapeIndex = _skinnedMeshRenderer.sharedMesh.GetBlendShapeIndex(OutputBlendShapeName);

            if (onblendShapeIndex != -1)
            {
                _skinnedMeshRenderer.SetBlendShapeWeight(onblendShapeIndex, isEnabled ? 100 : 0);
            }
            else
            {
                Log.Error(typeof(FuelPowerGenerator), "Blend shape {blendShapeName} not found.", Logs.Generic, OnBlendShapeName);
            }

            if (outputBlendShapeIndex != -1)
            {
                _skinnedMeshRenderer.SetBlendShapeWeight(outputBlendShapeIndex, isEnabled ? 100 : 0);
            }
            else
            {
                Log.Error(typeof(FuelPowerGenerator), "Blend shape {blendShapeName} not found.", Logs.Generic, OutputBlendShapeName);
            }
        }

        private void HandlePowerGenerated(bool isEnabled)
        {
            _powerProduction = isEnabled ? _onPowerProduction : 0f; 
        }
    }
}
