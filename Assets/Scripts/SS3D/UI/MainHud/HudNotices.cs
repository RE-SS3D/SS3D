using SS3D.Core;
using SS3D.Systems.ActionMessages;

namespace SS3D.UI.MainHud
{
    /// <summary>
    /// The HUD's notice line for what is said outside it: it follows the client's action warnings and the map editor's
    /// refusals, and shows each as a notice.
    /// </summary>
    public sealed class HudNotices
    {
        private ActionMessageSubSystem _actionMessages;
        private MainHudView _view;

        /// <summary>Asked every frame: the HUD outlives the session, and each session brings new action messages.</summary>
        public void Follow(MainHudView view)
        {
            _view = view;
            if (_actionMessages != null || !SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                return;
            }

            _actionMessages = messages;
            _actionMessages.ClientWarningReceived += Show;
        }

        public void Unfollow()
        {
            if (_actionMessages == null)
            {
                return;
            }

            _actionMessages.ClientWarningReceived -= Show;
            _actionMessages = null;
        }

        public void Show(string message) => _view?.ShowNotice(message);
    }
}
