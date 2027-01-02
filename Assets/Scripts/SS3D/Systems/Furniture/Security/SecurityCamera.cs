using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Audio;
using SS3D.Systems.Electricity;
using SS3D.Systems.Engineering;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Examine;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Furniture.Security
{
    /// <summary>
    /// A camera on the wall (/tg/ <c>camera.dm</c>), the station AI's eyes. It works while it has power, its casing is whole
    /// and its wire isn't cut. Wirecutters cut the wire and mend it again, as in /tg/; the wire hangs in the open on this
    /// model, so there is no panel to unscrew first. The red light goes out when it doesn't work.
    /// </summary>
    [RequireComponent(typeof(PlacedTileObject))]
    [RequireComponent(typeof(BasicPowerConsumer))]
    public sealed class SecurityCamera : InteractionTargetNetworkBehaviour, IExamineContentProvider
    {
        /// <summary>How many tiles it sees to each side (/tg/ <c>view_range</c>).</summary>
        public const float ViewRange = 7f;

        public const string WireCutExamineKey = "examine.security_camera.wire_cut";
        public const string WireCutExamineFallback = "Its wire is cut.";

        /// <summary>How far the lens stands out from the middle of the wall.</summary>
        private const float LensDepth = 0.56f;

        [SerializeField] private BasicPowerConsumer _powerConsumer;
        [SerializeField] private ConsumerPowerVisual _light;
        [SerializeField] private GameObject _wire;
        [SerializeField] private GameObject _cutWire;

        private readonly SyncVar<bool> _isWireCut = new();
        private PlacedTileObject _placed;
        private IBreakable _casing;
        private IInteraction[] _interactions;

        public bool IsWireCut => _isWireCut.Value;

        /// <summary>Nobody has cut or smashed it. It may still be without power.</summary>
        public bool IsIntact => !IsWireCut && (_casing == null || !_casing.IsBroken);

        public bool IsWorking => IsIntact && PowerGate.IsPowered(_powerConsumer, NullConsumerPolicy.Deny);

        public PlacedTileObject Placed => _placed != null ? _placed : _placed = GetComponent<PlacedTileObject>();

        /// <summary>Where it looks from, over the floor in front of its wall.</summary>
        public Vector3 Lens => transform.position + (transform.forward * LensDepth);

        /// <summary>Where a voice that speaks through it comes from.</summary>
        public Vector3 Mouth => Lens + (Vector3.up * VisionOccluder.EyeHeight);

        protected override void OnAwake()
        {
            base.OnAwake();
            TryGetComponent(out _casing);
            _isWireCut.OnChange += HandleWireChanged;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            SceneRegistry<SecurityCamera>.Register(this);
            Show();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            Show();
        }

        public override void OnStopServer()
        {
            SceneRegistry<SecurityCamera>.Unregister(this);
            base.OnStopServer();
        }

        protected override void OnDestroyed()
        {
            SceneRegistry<SecurityCamera>.Unregister(this);
            base.OnDestroyed();
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[] { new WireInteraction(this) };

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (IsWireCut) sections.Add(new ExamineSection(ExamineText.Get(WireCutExamineKey, WireCutExamineFallback)));
        }

        /// <summary>Server: cuts the wire, or mends it.</summary>
        public void ServerSetWireCut(bool isCut)
        {
            if (this.RefuseOnClient()) return;
            _isWireCut.Value = isCut;
        }

        private void HandleWireChanged(bool previous, bool next, bool asServer) => Show();

        private void Show()
        {
            _wire.SetActive(!IsWireCut);
            _cutWire.SetActive(IsWireCut);
            _light.SetCutOut(IsWireCut);
        }

        /// <summary>Wirecutters switch it off by its wire, and on again (/tg/ <c>toggle_cam</c>, at once).</summary>
        private sealed class WireInteraction : IInteraction, IToolInteraction
        {
            private readonly SecurityCamera _camera;

            public WireInteraction(SecurityCamera camera) => _camera = camera;

            public int Priority => 40;

            public string GetName(InteractionEvent interactionEvent) =>
                _camera != null && _camera.IsWireCut ? "Mend camera wire" : "Cut camera wire";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Power;

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _camera != null
                && MaintenancePanel.IsHolding(interactionEvent, Items.Wirecutters)
                && InteractionExtensions.RangeCheck(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (!_camera.IsServerInitialized || !CanInteract(interactionEvent)) return false;
                bool isCut = !_camera.IsWireCut;
                _camera.ServerSetWireCut(isCut);
                if (SubSystems.TryGet(out AudioSubSystem audio))
                {
                    audio.PlayAudioSource(AudioType.Sfx, NukeAudioTrackIds.WireCut, _camera.transform.position, null, false, 0.5f, SoundPitch.Vary(), 1f, 14f);
                }

                if (SubSystems.TryGet(out ActionMessageSubSystem messages))
                {
                    messages.Narrate(isCut ? ActionMessageKeys.CameraCut : ActionMessageKeys.CameraMended,
                        InteractionActor.Of(interactionEvent), _camera.NetworkObject, null, ActionVisibility.Public);
                }

                return false;
            }
        }
    }
}
