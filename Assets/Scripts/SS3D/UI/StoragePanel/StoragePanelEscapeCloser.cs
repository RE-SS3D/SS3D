using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Core;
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
    /// Anything above the panels in <see cref="EscapeOrder"/> takes Escape first. That is read at the end of a frame and
    /// used on the next, because the menu's Escape action fires before Update and the others clear their claim in the
    /// frame they take Escape.
    /// </para>
    /// </summary>
    [ProcessScoped("input hook for the storage panels, process-wide")]
    public sealed class StoragePanelEscapeCloser : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (StandaloneSceneMarker.IsLoaded)
            {
                return;
            }

            EscapeOrder.StoragePanelOpen = false;
            GameObject closer = new(nameof(StoragePanelEscapeCloser));
            SessionScope.KeepAcrossScenes(closer, typeof(StoragePanelEscapeCloser));
            closer.AddComponent<StoragePanelEscapeCloser>();
        }

        private readonly LastOpenedFirst<AttachedContainer> _openOrder = new();

        private ContainerViewer _viewer;

        /// <summary>A panel was open at the end of the last frame and nothing above the panels held Escape.</summary>
        private bool _claimsEscape;

        private void Update()
        {
            if (!_claimsEscape || Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                return;
            }

            if (_viewer == null || !SubSystems.TryGet(out StoragePanelHost host))
            {
                return;
            }

            if (_openOrder.TryTakeLast(host.IsOpen, out AttachedContainer container))
            {
                host.RequestClose(_viewer, container);
            }
        }

        private void LateUpdate()
        {
            BindLocalViewer();

            bool anyOpen = false;
            if (_viewer != null && SubSystems.TryGet(out StoragePanelHost host))
            {
                _openOrder.Prune(host.IsOpen);
                anyOpen = _openOrder.Count > 0;
            }
            else
            {
                _openOrder.Clear();
            }

            EscapeOrder.StoragePanelOpen = anyOpen;
            _claimsEscape = anyOpen && !EscapeOrder.IsTakenAbove(EscapeOrder.Taker.StoragePanel);
        }

        private void OnDestroy()
        {
            Bind(null);
            EscapeOrder.StoragePanelOpen = false;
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

        private void HandleContainerOpened(AttachedContainer container) => _openOrder.Opened(container);
    }
}
