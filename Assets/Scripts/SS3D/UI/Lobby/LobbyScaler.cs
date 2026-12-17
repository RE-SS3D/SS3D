using System;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Lobby
{
    /// <summary>
    /// Draws the lobby shell at <see cref="LobbySettings"/>: the whole shell at the global scale (over the player's UI
    /// Scale, through <see cref="UiReferenceScale"/>), and the sidebar, the panel, the character stage and the Join
    /// picker's card each at their own. The sidebar and the panel are laid out at their size divided by their scale and
    /// drawn scaled from their screen corner, so they keep running the full height and keep their insets; the stage then
    /// fills what they leave, and the wide panel (Settings, Last Round, Server Settings) starts past the sidebar. A part at
    /// 100 % takes no inline style, so <c>Lobby.uss</c> stays the layout. Checked once a frame, applied on a change.
    /// </summary>
    internal sealed class LobbyScaler
    {
        // Lobby.uss, layout B: the sidebar's width, the panel's width and its inset from the screen's edges.
        private const float SidebarWidth = 264f;
        private const float PanelWidth = 360f;
        private const float PanelInset = 16f;
        private const string WideClass = "lobby__main--wide";

        private readonly VisualElement _host;
        private readonly VisualElement _root;
        private readonly VisualElement _sidebar;
        private readonly VisualElement _stage;
        private readonly VisualElement _panel;
        private readonly VisualElement _joinCard;
        private readonly Func<float> _userScale;
        private readonly IVisualElementScheduledItem _tick;
        private float _shellScale = float.NaN;
        private Vector4 _parts = new(float.NaN, 0f, 0f, 0f);
        private Vector2 _surface;
        private bool _wide;
        private float _join = float.NaN;

        public LobbyScaler(VisualElement host, VisualElement root, Func<float> userScale)
        {
            _host = host;
            _root = root;
            _userScale = userScale;
            _sidebar = root.Q("lobby-sidebar");
            _stage = root.Q("lobby-character-stage");
            _panel = root.Q("lobby-shell-window");
            _joinCard = root.Q("lobby-join-card");
            _tick = root.schedule.Execute(Tick).Every(0);
        }

        /// <summary>The shell's scale over the screen fit: the player's UI Scale times the lobby's global scale.</summary>
        public float ShellScale => (_userScale?.Invoke() ?? 1f) * LobbySettings.Current.Global;

        public void Stop() => _tick.Pause();

        private void Tick()
        {
            LobbySettings settings = LobbySettings.Current;
            float shell = ShellScale;
            if (!Mathf.Approximately(shell, _shellScale))
            {
                _shellScale = shell;
                UiReferenceScale.Apply(_host, _root, shell);
            }

            if (!Mathf.Approximately(settings.JoinPicker, _join) && _joinCard != null)
            {
                _join = settings.JoinPicker;
                _joinCard.style.scale = Mathf.Approximately(_join, 1f) ? StyleKeyword.Null : new Scale(new Vector2(_join, _join));
            }

            Vector4 parts = new(settings.Sidebar, settings.Panel, settings.Stage, 0f);
            Vector2 surface = _root.layout.size;
            bool wide = _panel != null && _panel.ClassListContains(WideClass);
            if (parts == _parts && surface == _surface && wide == _wide)
            {
                return;
            }

            _parts = parts;
            _surface = surface;
            _wide = wide;
            if (!(surface.x > 0f) || !(surface.y > 0f))
            {
                return;
            }

            ApplySidebar(parts.x, surface.y);
            ApplyPanel(parts.y, parts.x, surface, wide);
            ApplyStage(parts.z, parts.x, parts.y, surface);
        }

        /// <summary>Full height from the top left corner, <see cref="SidebarWidth"/> × scale wide on screen.</summary>
        private void ApplySidebar(float scale, float height)
        {
            if (_sidebar == null)
            {
                return;
            }

            if (Mathf.Approximately(scale, 1f))
            {
                Clear(_sidebar);
                return;
            }

            _sidebar.style.transformOrigin = new TransformOrigin(0f, 0f, 0f);
            _sidebar.style.scale = new Scale(new Vector2(scale, scale));
            _sidebar.style.bottom = StyleKeyword.Auto;
            _sidebar.style.height = height / scale;
        }

        /// <summary>Inset from the top, right and bottom; scaled from its top right corner. Wide, it starts past the sidebar.</summary>
        private void ApplyPanel(float scale, float sidebarScale, Vector2 surface, bool wide)
        {
            if (_panel == null)
            {
                return;
            }

            if (Mathf.Approximately(scale, 1f) && (!wide || Mathf.Approximately(sidebarScale, 1f)))
            {
                Clear(_panel);
                return;
            }

            float onScreenWidth = wide ? surface.x - (SidebarWidth * sidebarScale) - (2f * PanelInset) : PanelWidth * scale;
            _panel.style.transformOrigin = new TransformOrigin(Length.Percent(100f), 0f, 0f);
            _panel.style.scale = new Scale(new Vector2(scale, scale));
            _panel.style.left = StyleKeyword.Auto;
            _panel.style.bottom = StyleKeyword.Auto;
            _panel.style.width = onScreenWidth / scale;
            _panel.style.height = (surface.y - (2f * PanelInset)) / scale;
        }

        /// <summary>Between the sidebar and the panel, full height, scaled from its top left corner.</summary>
        private void ApplyStage(float scale, float sidebarScale, float panelScale, Vector2 surface)
        {
            if (_stage == null)
            {
                return;
            }

            if (Mathf.Approximately(scale, 1f) && Mathf.Approximately(sidebarScale, 1f) && Mathf.Approximately(panelScale, 1f))
            {
                Clear(_stage);
                return;
            }

            float left = SidebarWidth * sidebarScale;
            float right = PanelInset + (PanelWidth * panelScale);
            _stage.style.transformOrigin = new TransformOrigin(0f, 0f, 0f);
            _stage.style.scale = new Scale(new Vector2(scale, scale));
            _stage.style.left = left;
            _stage.style.right = StyleKeyword.Auto;
            _stage.style.bottom = StyleKeyword.Auto;
            _stage.style.width = Mathf.Max(0f, surface.x - left - right) / scale;
            _stage.style.height = surface.y / scale;
        }

        private static void Clear(VisualElement element)
        {
            element.style.transformOrigin = StyleKeyword.Null;
            element.style.scale = StyleKeyword.Null;
            element.style.left = StyleKeyword.Null;
            element.style.right = StyleKeyword.Null;
            element.style.bottom = StyleKeyword.Null;
            element.style.width = StyleKeyword.Null;
            element.style.height = StyleKeyword.Null;
        }
    }
}
