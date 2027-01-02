using System;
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
using SS3D.Systems.Entities;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Engineering
{
    /// <summary>A machine that keeps its hatch from being screwed open while its controls are locked (/tg/ <c>BOT_COVER_LOCKED</c>).</summary>
    public interface IHatchLock
    {
        bool HatchLocked { get; }
    }

    /// <summary>
    /// The screwed-on hatch over a machine's wiring. A screwdriver takes it off and puts it back (/tg/ <c>panel_open</c>);
    /// while it's off the wires behind it can be worked (<see cref="MachineWiring"/>). The hatch is shown by hiding its
    /// cover meshes (a vending machine's MaintPanel; the panel on each airlock leaf), by a blend shape, or both. What only
    /// shows behind an open hatch (an airlock's wires) is switched off while it's shut.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MaintenancePanel : NetworkBehaviour, IInteractionTarget, IExamineContentProvider
    {
        /// <summary>The panel unscrew/screw sound: the nuke's (<c>NukeAudioTrackIds.Panel</c>), until the hatch gets its own.</summary>
        public const string PanelSoundId = AudioTrackIds.Panel;

        public const string OpenExamineKey = "examine.engineering.hatch_open";
        public const string OpenExamineFallback = "Its maintenance hatch is open.";

        [SerializeField]
        [Tooltip("The hatch covers. Hidden while the panel is open, shown while it's screwed shut.")]
        private GameObject[] _covers = System.Array.Empty<GameObject>();

        [SerializeField]
        [Tooltip("What's behind the covers. Shown while the panel is open, switched off while it's screwed shut.")]
        private GameObject[] _insides = System.Array.Empty<GameObject>();

        [SerializeField]
        [Tooltip("Optional: a mesh whose blend shape opens the hatch (100 = open).")]
        private SkinnedMeshRenderer _shapeRenderer;

        [SerializeField]
        [Tooltip("Name of the blend shape on the renderer above that shows the hatch open.")]
        private string _openShapeName = string.Empty;

        private readonly SyncVar<bool> _open = new();

        private ScrewPanelInteraction _interaction;
        private IInteraction[] _interactions;

        public bool IsOpen => _open.Value;

        private void Awake() => _open.OnChange += OnOpenChanged;

        /// <summary>Examine: a line when the hatch is off (/tg/ "Its maintenance panel is open").</summary>
        public void AppendSections(IExaminable examinable, System.Collections.Generic.List<ExamineSection> sections)
        {
            if (_open.Value)
            {
                sections.Add(new ExamineSection(ExamineText.Get(OpenExamineKey, OpenExamineFallback)));
            }
        }

        /// <summary>Server: the panel was opened (true) or screwed shut (false).</summary>
        public event Action<bool> ServerOpenChanged;

        public override void OnStartClient()
        {
            base.OnStartClient();
            ApplyVisual();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            ApplyVisual();
        }

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            _interaction ??= new ScrewPanelInteraction(this);
            _interactions ??= new IInteraction[] { _interaction };
            return _interactions;
        }

        public void ServerSetOpen(bool open)
        {
            if (this.RefuseOnClient()) return;
            if (_open.Value == open)
            {
                return;
            }

            _open.Value = open;
            ApplyVisual();
            ServerOpenChanged?.Invoke(open);

            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, PanelSoundId, transform.position, NetworkObject, false, 0.7f, 1f, 1f, 6f);
            }
        }

        /// <summary>True when the event's source is the item <paramref name="itemId"/> (a tool in hand).</summary>
        public static bool IsHolding(InteractionEvent interactionEvent, string itemId)
        {
            Item tool = interactionEvent?.Source as Item;
            return tool != null && tool.Asset != null && tool.Asset.Id == itemId;
        }

        private void OnOpenChanged(bool previous, bool next, bool asServer)
        {
            ApplyVisual();
        }

        private void ApplyVisual()
        {
            SetActive(_covers, !_open.Value);
            SetActive(_insides, _open.Value);

            if (_shapeRenderer == null || string.IsNullOrEmpty(_openShapeName) || _shapeRenderer.sharedMesh == null)
            {
                return;
            }

            int shape = _shapeRenderer.sharedMesh.GetBlendShapeIndex(_openShapeName);
            if (shape >= 0)
            {
                _shapeRenderer.SetBlendShapeWeight(shape, _open.Value ? 100f : 0f);
            }
        }

        private static void SetActive(GameObject[] parts, bool active)
        {
            if (parts == null)
            {
                return;
            }

            foreach (GameObject part in parts)
            {
                if (part != null)
                {
                    part.SetActive(active);
                }
            }
        }

        private sealed class ScrewPanelInteraction : IToolInteraction
        {
            private readonly MaintenancePanel _panel;

            public ScrewPanelInteraction(MaintenancePanel panel)
            {
                _panel = panel;
            }

            public int Priority => 45;

            public string GetName(InteractionEvent interactionEvent) => _panel.IsOpen ? "Screw the panel shut" : "Open the maintenance panel";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Open;

            public bool CanInteract(InteractionEvent interactionEvent)
            {
                return _panel != null && IsHolding(interactionEvent, Items.ScrewdriverBlue) && InteractionExtensions.RangeCheck(interactionEvent);
            }

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (_panel.TryGetComponent(out IHatchLock hatchLock) && hatchLock.HatchLocked)
                {
                    if (SubSystems.TryGet(out ActionMessageSubSystem messages))
                    {
                        messages.Warn(ActionMessageKeys.HatchLocked, interactionEvent.Source.GetComponentInParent<Entity>()?.NetworkObject);
                    }

                    return false;
                }

                _panel.ServerSetOpen(!_panel.IsOpen);
                return false;
            }
        }
    }
}
