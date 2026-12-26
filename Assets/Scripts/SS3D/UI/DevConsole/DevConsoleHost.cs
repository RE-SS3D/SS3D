using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.IngameConsoleSystem;
using SS3D.Systems.Inputs;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace SS3D.UI.DevConsole
{
    /// <summary>
    /// Puts the console's panel (<see cref="DevConsoleView"/>) on the shell's Debug layer and joins it to the
    /// <see cref="CommandsController"/> on the same prefab: F12 opens and closes it, a typed line goes to the controller, and
    /// what the controller runs and answers goes in the log. It lives and dies with the controller, so it needs no bootstrap.
    /// </summary>
    public sealed class DevConsoleHost : Actor
    {
        [SerializeField] private CommandsController _commands;
        [SerializeField] private StyleSheet _uiTokens;
        [SerializeField] private StyleSheet _consoleTokens;
        [SerializeField] private StyleSheet _style;

        // Held while something in the panel has focus, not while it is open: with the panel open and the world clicked,
        // the player walks on.
        private readonly InputTextEntryScope _textEntry = new(InputContext.Console);
        private DevConsoleView _view;
        private InputSubSystem _input;
        private bool _hasFocus;

        /// <summary>The panel; null until the shell is up, and always on a server without a screen.</summary>
        public DevConsoleView View => _view;

        public void Open() => _view?.Open();

        protected override void OnEnabled()
        {
            base.OnEnabled();
            _commands.LineRun += HandleLineRun;
            _commands.AnswerShown += HandleAnswerShown;
            if (SubSystems.TryGet(out _input) && _input.Inputs != null)
            {
                _input.Inputs.Console.Open.performed += HandleOpenPressed;
            }
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            _commands.LineRun -= HandleLineRun;
            _commands.AnswerShown -= HandleAnswerShown;
            if (_input != null && _input.Inputs != null)
            {
                _input.Inputs.Console.Open.performed -= HandleOpenPressed;
            }

            _view?.Close();
            _textEntry.Exit();
        }

        protected override void OnDestroyed()
        {
            base.OnDestroyed();
            _view?.Detach();
        }

        /// <summary>
        /// Builds the panel as soon as there is a shell to put it on, not on the first F12: what a tool runs before then is
        /// logged too, in colours that need the styles.
        /// </summary>
        private void Update()
        {
            if (TryBuild())
            {
                _view.Tick();
            }
        }

        /// <summary>
        /// Lets go of the keyboard at the end of the frame, not as the focus goes: a machine panel under the console reads
        /// Escape in its own Update, and would close on the press that closed the console.
        /// </summary>
        private void LateUpdate()
        {
            if (!_hasFocus)
            {
                _textEntry.Exit();
            }
        }

        /// <summary>F12 closes it too, from its line or from the world. A machine panel that has the keyboard keeps F12 off.</summary>
        private void HandleOpenPressed(InputAction.CallbackContext context)
        {
            if (_view is { IsOpen: true })
            {
                _view.Close();
            }
            else
            {
                Open();
            }
        }

        private void HandleSubmitted(string line) => _commands.ClientProcessCommand(line);

        private void HandleLineRun(string line, bool answeredByServer) => _view?.ShowLine(line, answeredByServer);

        private void HandleAnswerShown(string answer) => _view?.ShowAnswer(answer);

        private void HandleFocusChanged(bool focused)
        {
            _hasFocus = focused;
            if (focused)
            {
                _textEntry.Enter();
            }
        }

        private bool TryBuild()
        {
            if (_view != null)
            {
                return true;
            }

            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !SubSystems.TryGet(out UiShellSubSystem shell)
                || !shell.TryGetLayer(UiLayer.Debug, out VisualElement layer))
            {
                return false;
            }

            _view = new DevConsoleView(_commands.Registry, CommandsController.LocalRole, _uiTokens, _consoleTokens, _style);
            _view.Submitted += HandleSubmitted;
            _view.FocusChanged += HandleFocusChanged;
            _view.Attach(layer);
            InputInterface.RegisterDocument(shell.Document);
            return true;
        }
    }
}
