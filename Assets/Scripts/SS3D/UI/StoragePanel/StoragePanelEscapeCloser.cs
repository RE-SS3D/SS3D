using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Combat;
using SS3D.Systems.Inputs;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.UI.StoragePanel
{
    /// <summary>
    /// Escape closes the storage panel opened last, one panel a press, and the Escape menu opens only once none is left
    /// (owner, 2026-12-14). It stands apart from <see cref="StoragePanelHost"/>, which is over the class-size cap: it
    /// keeps its own open order from the local player's <see cref="ContainerViewer"/> and closes through the host.
    /// <para>
    /// Anything above the panels takes Escape first: the Escape menu, a machine panel, a dialog, the console, a text
    /// field, the map editor, a drop under way, throw mode and an armed interaction. That is read at the end of a frame
    /// and used on the next, because the menu's Escape action fires before Update and the others clear their claim in
    /// the frame they take Escape.
    /// </para>
    /// </summary>
    public sealed class StoragePanelEscapeCloser : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            StoragePanelEscape.ClaimsEscape = false;
            GameObject closer = new(nameof(StoragePanelEscapeCloser));
            DontDestroyOnLoad(closer);
            closer.AddComponent<StoragePanelEscapeCloser>();
        }

        private readonly List<AttachedContainer> _openOrder = new();

        private ContainerViewer _viewer;

        private void Update()
        {
            if (!StoragePanelEscape.ClaimsEscape || Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                return;
            }

            if (_viewer == null || !SubSystems.TryGet(out StoragePanelHost host))
            {
                return;
            }

            for (int i = _openOrder.Count - 1; i >= 0; i--)
            {
                AttachedContainer container = _openOrder[i];
                _openOrder.RemoveAt(i);
                if (host.IsOpen(container))
                {
                    host.RequestClose(_viewer, container);
                    return;
                }
            }
        }

        private void LateUpdate()
        {
            BindLocalViewer();

            bool anyOpen = false;
            if (_viewer != null && SubSystems.TryGet(out StoragePanelHost host))
            {
                _openOrder.RemoveAll(container => !host.IsOpen(container));
                anyOpen = _openOrder.Count > 0;
            }
            else
            {
                _openOrder.Clear();
            }

            StoragePanelEscape.ClaimsEscape = anyOpen && !IsEscapeTakenAbove();
        }

        private void OnDestroy()
        {
            Bind(null);
            StoragePanelEscape.ClaimsEscape = false;
        }

        private static bool IsEscapeTakenAbove()
        {
            if (InputInterface.IsCapturingText || DropAim.ClaimsEscape || CombatInteractionNetwork.ThrowModeClaimsEscape)
            {
                return true;
            }

            if (SubSystems.TryGet(out ArmedInteractionSubSystem armed) && armed.IsArmed)
            {
                return true;
            }

            return SubSystems.TryGet(out InputSubSystem input)
                && (input.IsContextPushed(InputContext.MachineUI) || input.IsContextPushed(InputContext.Menu)
                    || input.IsContextPushed(InputContext.Dialog) || input.IsContextPushed(InputContext.Console)
                    || input.IsContextPushed(InputContext.TextEntry) || input.IsContextPushed(InputContext.MapEditor));
        }

        /// <summary>The viewer this client owns; one a player, so the scan is short.</summary>
        private void BindLocalViewer()
        {
            if (_viewer != null && _viewer.IsOwner)
            {
                return;
            }

            ContainerViewer local = null;
            IReadOnlyList<ContainerViewer> viewers = SceneRegistry<ContainerViewer>.All;
            for (int i = 0; i < viewers.Count; i++)
            {
                if (viewers[i] != null && viewers[i].IsOwner)
                {
                    local = viewers[i];
                    break;
                }
            }

            Bind(local);
        }

        private void Bind(ContainerViewer viewer)
        {
            if (_viewer == viewer)
            {
                return;
            }

            if (_viewer != null)
            {
                _viewer.OnContainerOpened -= HandleContainerOpened;
            }

            _viewer = viewer;
            _openOrder.Clear();
            if (_viewer != null)
            {
                _viewer.OnContainerOpened += HandleContainerOpened;
            }
        }

        private void HandleContainerOpened(AttachedContainer container)
        {
            _openOrder.Remove(container);
            _openOrder.Add(container);
        }
    }
}
