using System.Reflection;
using FishNet;
using FishNet.Managing;
using FishNet.Transporting.Tugboat;
using LiteNetLib;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Settings;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MainHud.Components
{
    /// <summary>
    /// Small readout in the top-left corner: frame rate when Settings > Display > Show FPS is on, ping to the server
    /// when Show ping is on, stacked in that order. Lives for the whole process (lobby, round, map editor). It polls
    /// every refresh interval and averages frames over it, so it costs nothing per frame.
    /// </summary>
    public sealed class CornerReadoutView : View
    {
        private const long RefreshMilliseconds = 500;

        /// <summary>Above the HUD, lobby and dev windows; the labels never take input.</summary>
        private const float SortingOrder = 3000f;

        private static readonly Color TextColor = new(1f, 1f, 1f, 0.55f);

        /// <summary>
        /// Tugboat keeps its LiteNetLib manager internal (<c>CommonSocket.NetManager</c>); reading it by reflection
        /// leaves the vendored FishNet code untouched. Null if a FishNet upgrade renames it, and then the tick-based
        /// fallback shows instead.
        /// </summary>
        private static readonly FieldInfo SocketNetManagerField =
            typeof(CommonSocket).GetField("NetManager", BindingFlags.Instance | BindingFlags.NonPublic);

        private static bool Bootstrapped;

        private UIDocument _document;
        private Label _fpsLabel;
        private Label _pingLabel;
        private PlayerSettingsSubSystem _settings;
        private int _lastFrame;
        private float _lastTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Bootstrapped = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (Bootstrapped || PlayerSettingsSubSystem.IsHeadless)
            {
                return;
            }

            Bootstrapped = true;
            GameObject host = new(nameof(CornerReadoutView));
            DontDestroyOnLoad(host);
            host.AddComponent<CornerReadoutView>();
        }

        /// <summary>
        /// The ping line's text, or null when there is no server to measure against (offline, connecting). A host is
        /// its own server, so it reads "Host" rather than a meaningless 0 ms.
        /// </summary>
        private static string PingText()
        {
            NetworkManager network = InstanceFinder.NetworkManager;
            if (network == null || !network.IsClientStarted)
            {
                return null;
            }

            if (network.IsServerStarted)
            {
                return "Host";
            }

            int? transportRtt = TransportRoundTripMilliseconds(network);
            if (transportRtt.HasValue)
            {
                return transportRtt.Value < 1 ? "<1 ms ping" : $"{transportRtt.Value} ms ping";
            }

            // FishNet's own RTT counts whole ticks (33 ms at 30 Hz) and averages 5 of them: only a rough figure.
            return $"~{network.TimeManager.RoundTripTime} ms ping";
        }

        /// <summary>
        /// The transport's round-trip time to the server, in ms: LiteNetLib times each ping with a stopwatch on its
        /// receive thread, once a second, and averages them over about 3 s. Unlike <c>TimeManager.RoundTripTime</c>
        /// it is not rounded to ticks, and it is measured the way the server list measures its ping. Null when the
        /// transport is not Tugboat or no peer is connected yet.
        /// </summary>
        private static int? TransportRoundTripMilliseconds(NetworkManager network)
        {
            Tugboat tugboat = network.TransportManager.GetTransport<Tugboat>();
            if (tugboat == null || SocketNetManagerField == null)
            {
                return null;
            }

            NetPeer peer = (SocketNetManagerField.GetValue(tugboat.ClientSocket) as NetManager)?.FirstPeer;
            return peer?.RoundTripTime;
        }

        protected override void OnStart()
        {
            base.OnStart();

            _document = gameObject.AddComponent<UIDocument>();
            _document.panelSettings = Resources.Load<MainHudAssetCatalog>(MainHudAssetPaths.ResourcesCatalogName)?.PanelSettings;
            _document.sortingOrder = SortingOrder;

            VisualElement root = _document.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;

            VisualElement column = new() { name = "corner-readout", pickingMode = PickingMode.Ignore };
            column.style.position = UnityEngine.UIElements.Position.Absolute;
            column.style.left = 4f;
            column.style.top = 2f;
            column.style.flexDirection = FlexDirection.Column;
            root.Add(column);

            _fpsLabel = AddLine(column, "fps-counter");
            _pingLabel = AddLine(column, "ping-counter");

            _lastFrame = Time.frameCount;
            _lastTime = Time.realtimeSinceStartup;
            root.schedule.Execute(Refresh).Every(RefreshMilliseconds);
        }

        private static Label AddLine(VisualElement column, string name)
        {
            Label label = new() { name = name, pickingMode = PickingMode.Ignore };
            label.style.fontSize = 11;
            label.style.color = TextColor;
            label.style.display = DisplayStyle.None;
            column.Add(label);
            return label;
        }

        private void Refresh()
        {
            // PlayerSettingsSubSystem may come up after this view; keep looking until it exists.
            if (_settings == null)
            {
                SubSystems.TryGet(out _settings);
            }

            PlayerDisplaySettings display = _settings != null ? _settings.Settings.Display : null;
            RefreshFps(display != null && display.ShowFps);
            RefreshPing(display != null && display.ShowPing);
        }

        private void RefreshFps(bool show)
        {
            _fpsLabel.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;

            int frame = Time.frameCount;
            float now = Time.realtimeSinceStartup;
            float elapsed = now - _lastTime;
            int frames = frame - _lastFrame;
            _lastFrame = frame;
            _lastTime = now;

            if (show && elapsed > 0f && frames > 0)
            {
                float fps = frames / elapsed;
                _fpsLabel.text = $"{Mathf.RoundToInt(fps)} FPS  {1000f / fps:0.0} ms";
            }
        }

        private void RefreshPing(bool show)
        {
            string text = show ? PingText() : null;
            _pingLabel.style.display = text != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (text != null)
            {
                _pingLabel.text = text;
            }
        }
    }
}
