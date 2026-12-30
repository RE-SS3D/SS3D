using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Permissions;
using SS3D.Systems.IngameConsoleSystem;
using SS3D.Systems.IngameConsoleSystem.Commands;
using SS3D.UI.DevConsole;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace EditorTests
{
    /// <summary>The console's panel, driven with keys and clicks.</summary>
    public class DevConsoleViewTests
    {
        private readonly List<string> _sent = new();
        private EditorWindow _window;
        private DevConsoleView _view;
        private ServerRoleTypes _role;

        private TextField Field => _view.Root.Q<TextField>("con-field");

        [SetUp]
        public void SetUp()
        {
            _sent.Clear();
            _role = ServerRoleTypes.User;
            _window = ScriptableObject.CreateInstance<EditorWindow>();
            _window.Show();
            _view = new DevConsoleView(new CommandRegistry(new Command[] { new Purge() }), () => _role);
            _view.Submitted += _sent.Add;
            _view.Attach(_window.rootVisualElement);
            _view.Open();
        }

        [TearDown]
        public void TearDown() => _window.Close();

        // Guards: the check was made when the text last changed, so Enter refused a line the player could run by now
        [Test]
        public void Role_RaisedWhileALineIsRefused_LetsItRun()
        {
            Field.value = "purge";
            Press(Field, KeyCode.Return);
            Assert.IsEmpty(_sent, "a User can't");
            Assert.AreEqual("purge", _view.Text, "it stays, to fix");

            _role = ServerRoleTypes.Administrator;
            _view.Tick();
            Assert.AreEqual("Administrator", _view.Root.Q<Label>(className: "con-role__name").text);
            Press(Field, KeyCode.Return);
            Assert.AreEqual(new[] { "purge" }, _sent);
        }

        [Test]
        public void Role_TakenAwayWhileALineIsReady_StopsIt()
        {
            _role = ServerRoleTypes.Administrator;
            _view.Tick();
            Field.value = "purge";
            _view.Tick();
            _role = ServerRoleTypes.User;
            _view.Tick();
            Press(Field, KeyCode.Return);
            Assert.IsEmpty(_sent);
        }

        [UnityTest]
        public IEnumerator Down_AfterPickingALineFromTheLog_KeepsIt()
        {
            _view.ShowLine("purge logged", true);
            GoBackToAnEarlierLine();

            Label logged = _view.Root.Q<Label>(className: "con-entry__line");
            for (int i = 0; i < 100 && !(logged.layout.height > 0f); i++)
            {
                _window.Repaint();
                yield return null;
            }

            Click(logged);
            Assert.AreEqual("purge logged", _view.Text);
            Press(Field, KeyCode.DownArrow);
            Assert.AreEqual("purge logged", _view.Text);
        }

        [Test]
        public void Down_AfterTypingWithTheLogFocused_KeepsTheLine()
        {
            GoBackToAnEarlierLine();
            Press(_view.Root, KeyCode.None, '!');
            Assert.AreEqual("purge!", _view.Text);
            Press(Field, KeyCode.DownArrow);
            Assert.AreEqual("purge!", _view.Text);
        }

        private void GoBackToAnEarlierLine()
        {
            _role = ServerRoleTypes.Administrator;
            _view.Tick();
            Field.value = "purge";
            Press(Field, KeyCode.Return);
            Assert.IsEmpty(_view.Text, "it was sent");
            Press(Field, KeyCode.UpArrow);
            Assert.AreEqual("purge", _view.Text);
        }

        /// <summary>One key acts once a frame, and a test is one frame: a key that does nothing here goes between.</summary>
        private static void Press(VisualElement on, KeyCode key, char character = '\0')
        {
            VisualElement target = on is TextField field ? field.Q<TextElement>() : on;
            Send(target, KeyDownEvent.GetPooled(character, key, EventModifiers.None));
            Send(target, KeyDownEvent.GetPooled('\0', KeyCode.PageUp, EventModifiers.None));
        }

        private static void Click(VisualElement on)
        {
            Vector2 at = on.worldBound.center;
            Send(on, PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = at, clickCount = 1 }));
            Send(on, PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = at, clickCount = 1 }));
        }

        private static void Send(VisualElement target, EventBase e)
        {
            using (e)
            {
                e.target = target;
                target.SendEvent(e);
            }
        }

        private sealed class Purge : Command
        {
            public override string Name => "purge";
            public override CommandCategory Category => CommandCategory.Admin;
            public override string Description => "Does nothing";
            public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
            public override CommandType Type => CommandType.Server;
            public override IReadOnlyList<CommandParameter> Parameters { get; } = new[] { P.Rest("why").Optional() };
        }
    }
}
