using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Logging;
using SS3D.Systems.Audio;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using System.Collections;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// The pacman generator: its switch, output, lights and noise. What it burns and how hot it runs is in
    /// <c>FuelPowerGenerator.Fuel</c>, its map setup in <c>FuelPowerGenerator.Setup</c>.
    /// </summary>
    public partial class FuelPowerGenerator : BasicElectricDevice, IRatedPowerProducer, IToggleGate
    {
        [SerializeField, Tooltip("kW at the first power level; each level adds as much again.")]
        private float _powerProduction = 10f;

        [SerializeField]
        private SkinnedMeshRenderer _skinnedMeshRenderer;
        private const string OnBlendShapeName = "On";
        private const string OutputBlendShapeName = "Output";
        private const string LowFuelBlendShapeName = "LowFuel";
        public float PowerProduction => _enabled.Value ? RatedPowerKw : 0f;

        /// <summary>It only starts bolted to the floor and with fuel in it, as on /tg/.</summary>
        public bool MayTurnOn => !FloorAnchor.IsLoose(this) && _fuelState.Value != GeneratorFuelState.Empty;

        private readonly SyncVar<bool> _enabled = new(false); // If the generator is working.

        /// <summary>
        /// A client that hears the switch-on later than this (a late joiner, or one coming back into range, from the
        /// buffered RPC) joins the running sound without the start-up clip.
        /// </summary>
        private const float StartClipLateSeconds = 1f;

        /// <summary>
        /// Where the start-up clip begins (seconds): it swells from near silence, and what comes before this is below -45 dB,
        /// so a generator switched on made no sound for over a second.
        /// </summary>
        private const float StartClipFrom = 1.2f;

        /// <summary>
        /// Full volume out to the first range (metres), then falling off: full only within 1 m, it sank under the room's
        /// ambience a couple of steps away.
        /// </summary>
        private const float RunningMinRange = 3f;
        private const float RunningMaxRange = 30f;
        private const float RunningVolume = 0.85f;

        private Coroutine _runningSound;

        protected override void OnAwake()
        {
            base.OnAwake();
            _enabled.OnChange += SyncGeneratorToggle;
            _fuelState.OnChange += (_, _, asServer) =>
            {
                if (!asServer) ShowLowFuel();
            };
        }

        /// <summary>What it gives while running, off or on: its power level times the prefab's output.</summary>
        public float RatedPowerKw => _powerProduction * PowerLevel;

        public override void OnStartServer()
        {
            base.OnStartServer();
            StartFuel();
            // OnToggle is raised on the server only; subscribing in OnStartClient never ran on a dedicated server.
            GetComponent<GenericToggleInteractionTarget>().OnToggle += HandleGeneratorToggle;
        }

        public override void OnStopServer()
        {
            if (TryGetComponent(out GenericToggleInteractionTarget toggle))
                toggle.OnToggle -= HandleGeneratorToggle;

            StopFuel();
            base.OnStopServer();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            ShowLowFuel();
        }

        private void HandleGeneratorToggle(bool isEnabled)
        {
            _enabled.Value = isEnabled;
        }

        private void SyncGeneratorToggle(bool oldValue, bool newValue, bool asServer)
        {
            if (asServer)
            {
                // Playback is server-owned: the audio subsystem's play/stop entry points
                // refuse a client. Broadcast from here instead.
                RpcSyncRunningSound(newValue, TimeManager.Tick);
                return;
            }

            HandleLights(newValue);
            GetComponent<MachineVibrate>().Enable = newValue;
        }

        /// <summary>
        /// Buffered so a client that joins, or comes back into AOI, while the generator is
        /// already running starts the loop. The audio subsystem's play call is one-shot and
        /// only reaches observers that existed at that moment. <paramref name="switchedTick"/> is the server tick of the
        /// switch, so a replay skips the start-up clip.
        /// </summary>
        [ObserversRpc(BufferLast = true)]
        private void RpcSyncRunningSound(bool isEnabled, uint switchedTick)
        {
            AudioSubSystem audio = SubSystems.Get<AudioSubSystem>();
            if (audio == null)
            {
                return;
            }

            if (isEnabled)
            {
                // Switched on just before it blew up: this can arrive once the generator is already put away.
                if (!gameObject.activeInHierarchy)
                {
                    return;
                }

                uint serverTick = IsServerInitialized ? TimeManager.Tick : TimeManager.LastPacketTick.LastRemoteTick;
                bool late = serverTick > switchedTick && TimeManager.TicksToTime(serverTick - switchedTick) > StartClipLateSeconds;
                _runningSound ??= StartCoroutine(PlayRunningSound(audio, !late));
            }
            else if (_runningSound != null)
            {
                StopCoroutine(_runningSound);
                _runningSound = null;
                audio.StopAudioSourceLocal(NetworkObject);
                PlayGeneratorClip(audio, FuelGeneratorAudioTrackIds.End);
            }
        }

        /// <summary>
        /// /tg/'s generator <c>looping_sound</c>, the owner's Sound Bible pick: it starts up (when
        /// <paramref name="withStart"/>), then runs on a random one of its three running clips after another until it's
        /// switched off and winds down.
        /// </summary>
        private IEnumerator PlayRunningSound(AudioSubSystem audio, bool withStart)
        {
            AudioSource source = withStart ? PlayGeneratorClip(audio, FuelGeneratorAudioTrackIds.Start, StartClipFrom) : null;
            while (true)
            {
                if (source != null)
                {
                    yield return new WaitForSeconds(source.clip != null ? source.clip.length - source.time : 1f);
                }

                string[] running = FuelGeneratorAudioTrackIds.Running;
                source = PlayGeneratorClip(audio, running[Random.Range(0, running.Length)]);
                if (source == null)
                {
                    yield return new WaitForSeconds(1f);
                }
            }
        }

        private AudioSource PlayGeneratorClip(AudioSubSystem audio, string clipId, float from = 0f) =>
            audio.PlayAudioSourceLocal(AudioType.Sfx, clipId, Position, NetworkObject, false, RunningVolume, 1, RunningMinRange, RunningMaxRange, from);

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

        /// <summary>The model's low-fuel lamp.</summary>
        private void ShowLowFuel()
        {
            if (_skinnedMeshRenderer == null || _skinnedMeshRenderer.sharedMesh == null)
            {
                return;
            }

            int shape = _skinnedMeshRenderer.sharedMesh.GetBlendShapeIndex(LowFuelBlendShapeName);
            if (shape != -1)
            {
                _skinnedMeshRenderer.SetBlendShapeWeight(shape, _fuelState.Value == GeneratorFuelState.Fine ? 0f : 100f);
            }
        }
    }
}
