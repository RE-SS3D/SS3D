using System;
using SS3D.Permissions;
using SS3D.Systems.Comms;
using SS3D.Systems.IngameConsoleSystem;
using SS3D.Systems.IngameConsoleSystem.Commands;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.DevConsole
{
    /// <summary>
    /// The F12 console's panel (UI bible, <c>gameplay/dev-console.js</c>): the log, the line with its suggestions and the keys.
    /// Tab takes the lit suggestion and Right does at the end of the line; Down goes into the list, where Enter takes a row;
    /// Up steps through earlier lines that start with what is typed. A line that can't work isn't sent: it stays, with the
    /// reason. It knows nothing of the game but its commands: <see cref="DevConsoleHost"/> runs what is submitted.
    /// </summary>
    public sealed class DevConsoleView : IUiSurface
    {
        /// <summary>The slide's length, a little over DevConsole.uss's.</summary>
        private const long SlideMilliseconds = 200;

        private readonly CommandRegistry _registry;
        private readonly CommandCompletion _completion;
        private readonly Func<ServerRoleTypes> _role;
        private readonly ConsoleHistory _history = new();

        private readonly DevConsoleWords _words = new();
        private readonly DevConsoleLog _log;
        private readonly DevConsoleStrip _strip = new();
        private readonly DevConsoleList _list;
        private readonly VisualElement _host = DevConsoleParts.Box("con-host");
        private readonly VisualElement _root = DevConsoleParts.Box("con");
        private readonly VisualElement _line = DevConsoleParts.Box("con-line");
        private readonly VisualElement _ready = DevConsoleParts.Box("con-line__ready", DevConsoleParts.Key("Enter"), DevConsoleParts.Icon("check"));
        private readonly VisualElement _wrong = DevConsoleParts.Icon("x", "con-line__wrong");
        private readonly Label _paint = DevConsoleParts.RichText("con-line__paint");
        private readonly Label _roleName = DevConsoleParts.Text(string.Empty, "con-role__name");
        private readonly TextField _field = new();

        private CommandSuggestions _found = new();
        private CommandLineCheck _check;
        private string _text = string.Empty;
        private string _ghost = string.Empty;
        private ServerRoleTypes? _shownRole;
        private int _caret;
        private int _picked = -1;
        private bool _shut;
        private int _writeFrame = -1;
        private int _keyFrame = -1;
        private KeyCode _keyDone;

        public DevConsoleView(CommandRegistry registry, Func<ServerRoleTypes> role, params StyleSheet[] styles)
        {
            _registry = registry;
            _completion = new CommandCompletion(registry);
            _role = role;
            _log = new DevConsoleLog(_words);
            _list = new DevConsoleList(_words);
            foreach (StyleSheet style in styles)
            {
                _host.styleSheets.Add(style);
            }

            Build();
            Refresh();
        }

        /// <summary>A line to run.</summary>
        public event Action<string> Submitted;

        /// <summary>Something in the panel took the keyboard, or let it go.</summary>
        public event Action<bool> FocusChanged;

        public bool IsOpen { get; private set; }

        /// <summary>What is typed; for automation.</summary>
        public string Text => _field.value;

        /// <summary>The panel's root; for automation.</summary>
        public VisualElement Root => _root;

        public void Attach(VisualElement layerRoot) => layerRoot.Add(_host);

        public void Detach() => _host.RemoveFromHierarchy();

        /// <summary>Slides it in with the line as it was left, ready to type.</summary>
        public void Open()
        {
            IsOpen = true;
            FollowRole();
            _completion.Forget();
            _root.RemoveFromClassList("con--gone");
            // A frame later: a hidden element can't take focus, and the slide needs a place to start from.
            _root.schedule.Execute(() =>
            {
                if (IsOpen)
                {
                    _root.RemoveFromClassList("con--closed");
                    FocusLine(_caret);
                    Refresh();
                }
            });
        }

        public void Close()
        {
            if (!IsOpen)
            {
                return;
            }

            IsOpen = false;
            _root.focusController?.focusedElement?.Blur();
            _list.Hide();
            _root.AddToClassList("con--closed");
            _root.schedule.Execute(() => _root.EnableInClassList("con--gone", !IsOpen)).StartingIn(SlideMilliseconds);
        }

        /// <summary>A line went off, typed here or sent by a tool.</summary>
        public void ShowLine(string line, bool answeredByServer) =>
            _log.AddLine(line, CommandLineCheck.Of(_registry, line, _role()).Marks, answeredByServer);

        public void ShowAnswer(string answer) => _log.AddAnswer(answer);

        /// <summary>Once a frame: follows the player's role, and what the field did with the keys and the mouse.</summary>
        public void Tick()
        {
            if (!IsOpen)
            {
                return;
            }

            FollowRole();
            ReadField();
            FollowScroll();
        }

        private void Build()
        {
            _root.AddToClassList("con--closed");
            _root.AddToClassList("con--gone");
            _root.pickingMode = PickingMode.Position;

            VisualElement tall = DevConsoleParts.IconButton("arrow", "con-tall", () => _root.ToggleInClassList("con--tall"));
            tall.AddToClassList("con-btn--tall");
            VisualElement head = DevConsoleParts.Box("con-head",
                DevConsoleParts.Icon("terminal", "con-head__icon"),
                DevConsoleParts.Text("Console", "con-head__title"),
                DevConsoleParts.Box("con-role", DevConsoleParts.Icon("admin"), _roleName),
                DevConsoleParts.Filler(),
                DevConsoleParts.IconButton("trash", "con-clear", _log.Clear),
                tall,
                DevConsoleParts.IconButton("x", "con-close", Close));

            _field.name = "con-field";
            _field.AddToClassList("con-line__input");
            _field.selectAllOnFocus = false;
            _field.selectAllOnMouseUp = false;
            _line.pickingMode = PickingMode.Position;
            _line.Add(DevConsoleParts.Text(">", "con-line__mark"));
            _line.Add(DevConsoleParts.Box("con-line__field", _paint, _field));
            _line.Add(_ready);
            _line.Add(_wrong);

            _root.Add(DevConsoleParts.Box("con-panel", head, _log.Root, _line, _strip.Root));
            _root.Add(_list.Root);
            _host.Add(_words);
            _host.Add(_root);

            _log.LinePicked += line => Edit(line, line.Length);
            _log.RunAgain += Run;
            _list.Clicked += Accept;
            _root.RegisterCallback<PointerDownEvent>(HandlePointerDown, TrickleDown.TrickleDown);
            _root.RegisterCallback<KeyDownEvent>(HandleKeyDown, TrickleDown.TrickleDown);
            _root.RegisterCallback<NavigationMoveEvent>(HandleNavigationMove, TrickleDown.TrickleDown);
            _root.RegisterCallback<NavigationSubmitEvent>(ComposeKeys.Suppress, TrickleDown.TrickleDown);
            _root.RegisterCallback<NavigationCancelEvent>(ComposeKeys.Suppress, TrickleDown.TrickleDown);
            _root.RegisterCallback<FocusInEvent>(_ => HandleFocus(true));
            _root.RegisterCallback<FocusOutEvent>(e => HandleFocus(e.relatedTarget is VisualElement next && _root.Contains(next)));
        }

        // ---- The line ----

        /// <summary>
        /// An admin can give or take the role while a line is typed. It decides what the line may run and what is suggested, so
        /// both are read again.
        /// </summary>
        private void FollowRole()
        {
            ServerRoleTypes role = _role();
            if (role == _shownRole)
            {
                return;
            }

            _shownRole = role;
            _roleName.text = role.ToString();
            _completion.Forget();
            Refresh();
        }

        /// <summary>
        /// The field changed, or the caret moved in it: suggest and check again. Not in the frame the line was written: the
        /// field still gives the old caret then.
        /// </summary>
        private void ReadField()
        {
            if (_writeFrame == Time.frameCount)
            {
                return;
            }

            string text = _field.value ?? string.Empty;
            int caret = Mathf.Clamp(_field.cursorIndex, 0, text.Length);
            if (text == _text && caret == _caret)
            {
                return;
            }

            if (text != _text)
            {
                _shut = false;
                _history.Leave();
            }

            _text = text;
            _caret = caret;
            Refresh();
        }

        /// <summary>
        /// A new line to work on, wherever it came from: it is the draft now, so Down doesn't bring back the one before it.
        /// </summary>
        private void Edit(string text, int caret)
        {
            _history.Leave();
            Write(text, caret);
            FocusLine(caret);
        }

        private void Write(string text, int caret)
        {
            _writeFrame = Time.frameCount;
            _text = text;
            _caret = caret;
            _shut = false;
            _field.SetValueWithoutNotify(text);
            _field.SelectRange(caret, caret);
            Refresh();
        }

        private void FocusLine(int caret)
        {
            _field.Focus();
            _field.SelectRange(caret, caret);
        }

        private void Accept(CommandSuggestion item)
        {
            string text = CommandCompletion.Accept(_text, _found, item, out int caret);
            Edit(text, caret);
        }

        private void Submit()
        {
            string line = _text.Trim();
            if (line.Length == 0)
            {
                return;
            }

            if (!_check.CanRun)
            {
                _strip.Show(_found, _check.Error ?? _check.Missing);
                _strip.Shake();
                return;
            }

            Write(string.Empty, 0);
            Run(line);
        }

        private void Run(string line)
        {
            _history.Add(line);
            Submitted?.Invoke(line);
        }

        // ---- Drawing ----

        private void Refresh()
        {
            _found = _completion.Complete(_text, _caret, _role(), _history.RecentCommands);
            _check = CommandLineCheck.Of(_registry, _text, _role());
            _picked = -1;
            _list.Show(IsOpen && !_shut ? _found.Items : Array.Empty<CommandSuggestion>());
            Draw();
        }

        private void Draw()
        {
            // The word at the caret isn't wrong while something in the list would finish it.
            int unfinished = _list.IsOpen ? _found.From : -1;
            CommandSuggestion lit = Lit();
            _ghost = lit != null && _found.Typed.Length > 0 && _caret == _text.Length
                && lit.Value.StartsWith(_found.Typed, StringComparison.OrdinalIgnoreCase)
                    ? lit.Value.Substring(_found.Typed.Length)
                    : string.Empty;
            _paint.text = _words.Paint(_text, _check.Marks, unfinished, _ghost);

            bool wrong = _check.Error != null && !IsBadAt(unfinished);
            _ready.EnableInClassList("con-line__ready--on", _check.CanRun);
            _wrong.EnableInClassList("con-line__wrong--on", wrong);
            _strip.Show(_found, wrong ? _check.Error : null);
        }

        private bool IsBadAt(int from)
        {
            foreach (CommandMark mark in _check.Marks)
            {
                if (mark.Kind == CommandWordKind.Bad && mark.Word.From == from)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The row the list lights: the picked one, else the best.</summary>
        private CommandSuggestion Lit() => _list.IsOpen ? _found.Items[Mathf.Max(0, _picked)] : null;

        /// <summary>The field scrolls sideways when the line is longer than it; the coloured letters go along.</summary>
        private void FollowScroll()
        {
            TextElement typed = _field.Q<TextElement>(className: TextField.inputUssClassName) ?? _field.Q<TextElement>();
            if (typed == null)
            {
                return;
            }

            float shift = typed.resolvedStyle.translate.x;
            if (!Mathf.Approximately(shift, _paint.resolvedStyle.translate.x))
            {
                _paint.style.translate = new Translate(shift, 0f);
            }
        }

        // ---- Keys and clicks ----

        /// <summary>Up is the past, in the log above the line; Down is the list below it.</summary>
        private void Step(bool up)
        {
            if (_list.IsOpen && !_history.IsBack && (!up || _picked >= 0))
            {
                _picked = Mathf.Clamp(_picked + (up ? -1 : 1), -1, _list.Count - 1);
                _list.Pick(_picked);
                Draw();
                return;
            }

            if (_history.TryStep(up, _text, out string line))
            {
                Write(line, line.Length);
                _shut = _history.IsBack;
                Refresh();
            }
        }

        private void HandleKeyDown(KeyDownEvent e)
        {
            if (e.target is VisualElement target && target != _field && !_field.Contains(target))
            {
                HandleKeyInLog(e);
                return;
            }

            ReadField();
            KeyCode key = KeyOf(e);
            Action act = key switch
            {
                KeyCode.Tab => TakeLit,
                KeyCode.RightArrow when _ghost.Length > 0 => TakeLit,
                KeyCode.DownArrow => () => Step(false),
                KeyCode.UpArrow => () => Step(true),
                KeyCode.Return => HandleEnter,
                KeyCode.Escape => HandleEscape,
                KeyCode.PageUp => () => _log.Page(-1),
                KeyCode.PageDown => () => _log.Page(1),
                KeyCode.L when e.ctrlKey => _log.Clear,
                _ => null,
            };
            if (act != null)
            {
                ComposeKeys.Suppress(e);
                Once(key, act);
            }
        }

        /// <summary>Text in the log has focus, to copy it. Escape or typing goes back to the line.</summary>
        private void HandleKeyInLog(KeyDownEvent e)
        {
            if (e.keyCode == KeyCode.Escape)
            {
                ComposeKeys.Suppress(e);
                FocusLine(_caret);
            }
            else if (!e.ctrlKey && !e.commandKey && !e.altKey && e.character >= ' ')
            {
                ComposeKeys.Suppress(e);
                Edit(_text.Insert(_caret, e.character.ToString()), _caret + 1);
            }
        }

        /// <summary>UI Toolkit also sends Tab as a move of the focus, and the arrows, which are the line's.</summary>
        private void HandleNavigationMove(NavigationMoveEvent e)
        {
            ComposeKeys.Suppress(e);
            if (e.direction is NavigationMoveEvent.Direction.Next or NavigationMoveEvent.Direction.Previous)
            {
                ReadField();
                Once(KeyCode.Tab, TakeLit);
            }
        }

        private void TakeLit()
        {
            CommandSuggestion lit = Lit();
            if (lit != null)
            {
                Accept(lit);
            }
        }

        private void HandleEnter()
        {
            if (_picked >= 0)
            {
                TakeLit();
            }
            else
            {
                Submit();
            }
        }

        private void HandleEscape()
        {
            if (_list.IsOpen)
            {
                _shut = true;
                Refresh();
            }
            else
            {
                Close();
            }
        }

        /// <summary>One press comes as a key, as the letter it types and, for Tab, as a move: it acts once.</summary>
        private void Once(KeyCode key, Action act)
        {
            if (_keyFrame == Time.frameCount && _keyDone == key)
            {
                return;
            }

            _keyFrame = Time.frameCount;
            _keyDone = key;
            act();
        }

        private static KeyCode KeyOf(KeyDownEvent e) => e.keyCode switch
        {
            KeyCode.KeypadEnter => KeyCode.Return,
            KeyCode.None => e.character switch
            {
                '\t' => KeyCode.Tab,
                '\n' or '\r' => KeyCode.Return,
                '\f' => KeyCode.L,
                _ => KeyCode.None,
            },
            _ => e.keyCode,
        };

        /// <summary>A click on the panel leaves the keyboard with the line, unless it is on text to select.</summary>
        private void HandlePointerDown(PointerDownEvent e)
        {
            VisualElement target = e.target as VisualElement;
            if (target == _field || _field.Contains(target) || target is Label { selection: { isSelectable: true } })
            {
                return;
            }

            _root.focusController?.IgnoreEvent(e);
            _field.Focus();
        }

        private void HandleFocus(bool focused)
        {
            _line.EnableInClassList("con-line--focus", focused);
            FocusChanged?.Invoke(focused);
        }
    }
}
