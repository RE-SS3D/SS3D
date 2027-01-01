#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
using IngameDebugConsole;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Settings;
using UnityEngine;

namespace SS3D.UI.MainHud.Components
{
    /// <summary>
    /// Shows the in-game console's info/warning/error counter when Settings > Display > Show Log Indicator is on. Lives
    /// for the whole process. The console keeps logging while the counter is hidden, so turning it on reports what
    /// already happened, and the toggle key still opens the log window.
    /// </summary>
    public sealed class LogIndicatorView : View
    {
        private static bool Bootstrapped;

        private PlayerSettingsSubSystem _settings;

        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            Bootstrapped = false;
            return 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (StandaloneSceneMarker.IsLoaded)
            {
                return;
            }

            if (Bootstrapped || PlayerSettingsSubSystem.IsHeadless)
            {
                return;
            }

            Bootstrapped = true;
            GameObject host = new(nameof(LogIndicatorView));
            SessionScope.KeepAcrossScenes(host, typeof(LogIndicatorView));
            host.AddComponent<LogIndicatorView>();
        }

        protected override void OnStart()
        {
            base.OnStart();
            AddHandle(UpdateEvent.AddListener(HandleUpdate));
        }

        // Checked per frame rather than on Changed: DebugLogManager.Start overwrites PopupEnabled with its serialized
        // value, and both it and PlayerSettingsSubSystem may come up after this view.
        private void HandleUpdate(ref EventContext context, in UpdateEvent updateEvent)
        {
            DebugLogManager console = DebugLogManager.Instance;
            if (console == null || (_settings == null && !SubSystems.TryGet(out _settings)))
            {
                return;
            }

            bool show = _settings.Settings.Display.ShowLogIndicator;
            if (console.PopupEnabled != show)
            {
                console.PopupEnabled = show;
            }
        }
    }
}
