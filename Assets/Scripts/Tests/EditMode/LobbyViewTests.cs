using NUnit.Framework;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inputs;
using SS3D.Systems.Roles;
using SS3D.Systems.Rounds;
using SS3D.UI.Lobby;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Lobby effort Phase 4: the shell binds <c>Lobby.uxml</c> through the committed catalog, keeps its stylesheet
    /// after leaving the TemplateContainer, and paints the sidebar and tabs from snapshots. No panel or window: the
    /// tree is checked as built.
    /// </summary>
    public sealed class LobbyViewTests
    {
        private LobbyView _view;
        private VisualElement _layer;

        private static LobbySessionInfo PreRound() => new()
        {
            State = RoundState.Stopped,
            AutoStartEnabled = true,
            AutoStartSecondsLeft = 161,
            Connected = 1,
            MinimumConnected = 1,
            LateJoinAllowed = true,
            FirstName = "Rory",
        };

        private static bool Shown(VisualElement element) => element.style.display != DisplayStyle.None;

        private static VisualElement RowOf(LobbyServerSettingsView view, string field)
        {
            VisualElement element = view.Root.Q(field);
            while (!element.ClassListContains("settings-panel__row"))
            {
                element = element.parent;
            }

            return element;
        }

        [SetUp]
        public void SetUp()
        {
            LobbyAssetCatalog catalog = Resources.Load<LobbyAssetCatalog>(LobbyAssetPaths.ResourcesCatalogName);
            Assert.IsNotNull(catalog, "The lobby catalog is committed under Resources");
            Assert.IsTrue(catalog.HasRequiredAssets(out string missing), "Catalog is missing " + missing);
            _layer = new VisualElement();
            _view = new LobbyView(catalog);
            _view.Attach(_layer);
            Assert.IsNotNull(_view.Root, "The shell bound its template");
        }

        [TearDown]
        public void TearDown() => _view.Detach();

        [Test]
        public void Shell_KeepsItsStylesheetAndTabs()
        {
            Assert.AreSame(_layer, _view.Root.parent, "The root moved out of its TemplateContainer into the layer");
            Assert.Greater(_view.Root.styleSheets.count, 0, "Lobby.uss is linked on the root, so it survives the move");
            Assert.IsNull(_view.Root.Q("tab-jobs"), "No job list in the lobby (lobby.md §8)");
            Assert.IsNotNull(_view.Root.Q("tab-players"), "The Players tab sits between Chat and Settings (UI bible, 2026-12-04)");
            Assert.AreEqual(LobbyView.TabServerInfo, _view.ActiveTab, "A player lands on Server Info");
            Assert.IsNotNull(_view.Root.Q("server-info"), "Server Info is mounted");
        }

        [Test]
        public void TheStoryteller_IsShownOnlyWhenThereIsOne()
        {
            _view.SetServerInfo("Server", "", "Secret", "Ian", "", null);
            Label storyteller = _view.Root.Q<Label>("server-info-storyteller");
            Assert.AreEqual("Ian", storyteller.text);
            Assert.AreEqual(DisplayStyle.Flex, storyteller.parent.style.display.value);
            _view.SetServerInfo("Server", "", "Secret", "", "", null);
            Assert.AreEqual(DisplayStyle.None, storyteller.parent.style.display.value);
        }

        [Test]
        public void StationEvents_ShowTheSettings_AndHideWhatOffLeavesUnused()
        {
            LobbyEventSettings view = new();
            EventDirectorSettings settings = EventDirectorSettings.Default.With("meteor-shower", enabled: false);
            settings.Storyteller = Storyteller.Random;
            view.Show(settings, true);
            Assert.IsFalse(view.Root.Q<Toggle>("server-event-meteor-shower").value);
            Assert.IsTrue(view.Root.Q<Toggle>("server-event-carp-migration").value);
            Assert.AreEqual("EVENTS · 7 OF 8 ON", view.Root.Q<Label>("server-events-count").text);
            Assert.AreEqual("server-storyteller-random", view.Root.Q(className: "lobby-admin__teller--on").name);
            Assert.AreEqual(System.Enum.GetValues(typeof(Storyteller)).Length, view.Root.Query(className: "lobby-admin__teller").ToList().Count);
            Assert.IsTrue(Shown(view.Root.Q("server-events-used")));

            view.Root.Q<LobbySegments>("server-events-mode").Pick("Off");
            Assert.IsFalse(Shown(view.Root.Q("server-events-used")), "nothing to tune while it is off");
        }

        [Test]
        public void ServerSettings_HideWhatDoesNothing_AndLockTheRoundsOwnDuringOne()
        {
            LobbyServerSettingsView view = new(new InputTextEntryScope());
            ServerSetting changed = default;
            ServerSettings sent = default;
            view.Changed += (field, settings) => (changed, sent) = (field, settings);
            ServerSettings settings = ServerSettings.Default;
            settings.AutoStart = true;
            view.SetServerSettings(settings, null, "");
            view.SetSession(PreRound(), 0, 1);
            Assert.IsTrue(Shown(view.Root.Q("server-start")));
            Assert.IsFalse(Shown(view.Root.Q("server-stop")));
            StringAssert.EndsWith("0/1 ready", view.Root.Q<Label>("server-round-detail").text);

            view.Root.Q<LobbySegments>("server-mode").Pick("Extended");
            Assert.AreEqual((ServerSetting.Mode, "Extended"), (changed, sent.Mode));
            Assert.IsFalse(Shown(RowOf(view, "server-minimum-operatives")), "Extended has no operatives");
            Assert.IsTrue(Shown(RowOf(view, "server-countdown")));
            view.Root.Q<LobbySegments>("server-auto-start").Pick("Off");
            Assert.IsFalse(Shown(RowOf(view, "server-countdown")), "no countdown without auto start");
            Assert.AreEqual("Extended", sent.Mode, "the earlier pick is kept");

            LobbySessionInfo ongoing = PreRound();
            ongoing.State = RoundState.Ongoing;
            view.SetSession(ongoing, 0, 1);
            Assert.IsTrue(Shown(view.Root.Q("server-locked-notice")));
            Assert.IsFalse(view.Root.Q<LobbySegments>("server-mode").enabledSelf);
            Assert.IsTrue(view.Root.Q<LobbySegments>("server-auto-start").enabledSelf, "a server rule");
            Assert.IsTrue(Shown(view.Root.Q("server-stop")));
            Assert.IsFalse(Shown(view.Root.Q("server-start")));
        }

        [Test]
        public void ServerRestart_IsOfferedOnlyWhereTheServerComesBack()
        {
            LobbyServerSettingsView view = new(new InputTextEntryScope());
            LobbySessionInfo session = PreRound();
            view.SetSession(session, 0, 1);
            Assert.IsFalse(Shown(view.Root.Q("server-restart")), "a hosted game would just end");

            session.CanRestartServer = true;
            view.SetSession(session, 0, 1);
            Assert.IsTrue(Shown(view.Root.Q("server-restart")));
            Assert.IsTrue(Shown(view.Root.Q("server-restart-now")));
            Assert.IsFalse(Shown(view.Root.Q("server-restart-after")), "no round to wait for");

            session.State = RoundState.Ongoing;
            view.SetSession(session, 0, 1);
            Assert.IsTrue(Shown(view.Root.Q("server-restart-after")));
            Assert.IsFalse(Shown(view.Root.Q("server-restart-cancel")));

            session.PlannedRestart = ServerRestart.AfterRound;
            view.SetSession(session, 0, 1);
            Assert.IsFalse(Shown(view.Root.Q("server-restart-after")));
            Assert.IsTrue(Shown(view.Root.Q("server-restart-now")), "an admin may stop waiting");
            Assert.IsTrue(Shown(view.Root.Q("server-restart-cancel")));
        }

        [Test]
        public void RestartNow_TakesTwoClicks()
        {
            LobbyServerRestart restart = new(new VisualElement());
            RoundAdminAction? asked = null;
            restart.Requested += action => asked = action;
            LobbySessionInfo session = PreRound();
            session.State = RoundState.Ongoing;
            session.CanRestartServer = true;
            restart.Show(session);
            restart.Confirm();
            restart.AskNow();
            Assert.IsNull(asked, "the first click only asks");
            restart.Show(session);
            Assert.IsTrue(Shown(restart.Root.Q("server-restart-confirm")), "the next snapshot keeps the question");
            restart.Confirm();
            Assert.AreEqual(RoundAdminAction.RestartServerNow, asked);
            Assert.IsFalse(Shown(restart.Root.Q("server-restart-confirm")));
        }

        [TestCase("sub-tab")]
        [TestCase("tab")]
        [TestCase("menu")]
        public void LeavingServerSettings_ForgetsTheFirstClickOnRestartNow(string left)
        {
            // Clicks only reach a button that is on a panel.
            EditorWindow window = ScriptableObject.CreateInstance<EditorWindow>();
            window.Show();
            try
            {
                window.rootVisualElement.Add(_layer);
                LobbySessionInfo session = PreRound();
                session.CanRestartServer = true;
                _view.SetSession(session, true);
                Click("lobby-admin-switch");
                Click("server-tab-server");
                Click("server-restart-now");
                VisualElement confirm = _view.Root.Q("server-restart-confirm");
                Assert.IsTrue(Shown(confirm), "the first click asks");

                switch (left)
                {
                    case "sub-tab":
                        Click("server-tab-round");
                        break;
                    case "tab":
                        _view.SelectTab(LobbyView.TabChat);
                        break;
                    default:
                        _view.SetVisible(false);
                        break;
                }

                Assert.IsFalse(Shown(confirm));
            }
            finally
            {
                _layer.RemoveFromHierarchy();
                window.Close();
            }
        }

        private void Click(string button)
        {
            Button target = _view.Root.Q<Button>(button);
            using NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled();
            submit.target = target;
            target.SendEvent(submit);
        }

        [Test]
        public void ServerSettings_KeepEverySubTabBuilt()
        {
            LobbyServerSettingsView view = new(new InputTextEntryScope());
            view.SelectTab("server");
            Assert.IsTrue(Shown(view.Root.Q("server-general-settings")));
            Assert.IsFalse(Shown(view.Root.Q("server-round-settings")));
            Assert.IsNotNull(view.Root.Q<IntegerField>("server-round-length"));
        }

        [Test]
        public void AStepper_GoesToWholeSteps_WithinItsLimits()
        {
            LobbyStepper stepper = new("length", 1, 60, 5, "min", new InputTextEntryScope());
            int sent = 0;
            stepper.Changed += value => sent = value;
            stepper.Show(1, true);
            stepper.Step(1);
            Assert.AreEqual(5, sent);
            stepper.Step(-1);
            Assert.AreEqual(1, sent, "not below the least");
            stepper.Show(30, true);
            Assert.AreEqual(1, stepper.Value, "a snapshot from before the server knew doesn't undo it");
        }

        [Test]
        public void PlayersTab_MountsItsListOnlyWhenOpened_AndPaintsASnapshot()
        {
            Assert.IsNull(_view.Root.Q("players"), "The list is not in the panel until its tab opens");
            _view.SelectTab(LobbyView.TabPlayers);
            Assert.AreEqual(LobbyView.TabPlayers, _view.ActiveTab);
            Assert.IsNotNull(_view.Root.Q("players"), "The Players tab mounted its list");
            Assert.IsTrue(_view.Root.Q("tab-players").ClassListContains("lobby__tab--active"));

            LobbyPlayerEntry me = new() { Name = "Rory", IsYou = true, PingMs = 38 };
            _view.SetPlayerList(LobbyPlayersModel.Build(new[] { me }, false, true, 40));
            Assert.AreEqual("1 / 40", _view.Root.Q<Label>("players-count").text);
            Assert.AreEqual(1, _view.Root.Query(className: "lobby-players__row").ToList().Count);
            Assert.AreEqual("Last round", _view.Root.Q("tab-last-round").tooltip, "Layout B's strip abbreviates the tab");
        }

        [Test]
        public void Sidebar_PaintsTheCountdownAndReadyUp()
        {
            _view.SetSession(PreRound(), false);
            Assert.AreEqual("02:41", _view.Root.Q<Label>("lobby-round-timer").text);
            Assert.AreEqual("READY UP", _view.Root.Q<Label>("lobby-ready-title").text);
            Assert.IsFalse(_view.Root.Q<Button>("lobby-observe").enabledSelf, "Observe waits for a loaded station");
            Assert.IsTrue(_view.Root.Q("lobby-admin").ClassListContains("lobby__admin--hidden"), "Players see no Admin switch");
        }

        [Test]
        public void HeldCountdown_IsStruckThrough()
        {
            _view.SetSession(PreRound(), false);
            LobbySessionInfo held = PreRound();
            held.AutoStartSecondsLeft = 0;
            held.AutoStartHeld = true;
            _view.SetSession(held, false);
            Assert.IsTrue(_view.Root.Q("lobby-round-timer-wrap").ClassListContains("lobby__timer-wrap--held"));
            Assert.AreEqual("02:41", _view.Root.Q<Label>("lobby-round-timer").text, "The held timer keeps its last value");
            Assert.AreEqual("Countdown held by an admin", _view.Root.Q<Label>("lobby-round-note-text").text);
        }

        [Test]
        public void InRound_WithABody_OffersBackToRound()
        {
            LobbySessionInfo info = PreRound();
            info.State = RoundState.Ongoing;
            info.Spawned = true;
            _view.SetSession(info, false);
            Assert.IsTrue(_view.Root.Q("lobby-back-to-round").ClassListContains("lobby__back--shown"));
            Assert.AreEqual("IN ROUND", _view.Root.Q<Label>("lobby-ready-title").text);
        }

        [Test]
        public void Admin_GetsTheSwitch_ServerSettingsStaysOffUntilTurnedOn()
        {
            _view.SetSession(PreRound(), true);
            Assert.IsFalse(_view.Root.Q("lobby-admin").ClassListContains("lobby__admin--hidden"));
            Assert.IsTrue(_view.Root.Q("tab-server-settings").ClassListContains("lobby__tab--hidden"));
            Assert.IsTrue(_view.Root.Q("tab-last-round").ClassListContains("lobby__tab--hidden"), "No Last Round before a round ends");
        }

        [Test]
        public void JoinPicker_PaintsOpenJobsAndTheManifest_AndClosesOnceSpawned()
        {
            LobbySessionInfo info = PreRound();
            info.State = RoundState.Ongoing;
            info.TimerSeconds = 2832;
            _view.SetSession(info, false);
            JobSlotInfo[] jobs =
            {
                new() { Name = "Assistant", Department = (byte)Department.Civilian },
                new() { Name = "Doctor", Department = (byte)Department.Medical, Slots = 3 },
                new() { Name = "Security", Department = (byte)Department.Security, Slots = 2, Assigned = 2 },
            };
            CrewManifestEntry[] crew = { new() { Name = "Lena Hart", Job = "Security" } };
            CharacterPreferences preferences = new();
            preferences.SetPriority("Doctor", JobPriority.Medium);
            _view.SetJoinData(jobs, "Assistant", _ => "", crew, preferences, "Rory Lindqvist");

            LobbyJoinPicker picker = _view.JoinPicker;
            Assert.IsFalse(picker.IsOpen, "The picker waits for Join");
            picker.Open();
            VisualElement root = _view.Root;
            Assert.IsTrue(picker.IsOpen);
            Assert.AreEqual("00:47:12", root.Q<Label>("lobby-join-round-time").text);
            Assert.AreEqual("2 open", root.Q<Label>("lobby-join-open-count").text, "Security is full");
            Assert.IsNull(root.Q("lobby-join-job-Security"), "A full job isn't offered");
            Assert.IsTrue(root.Q("lobby-join-job-Doctor").ClassListContains("lobby-join__job-item--on"), "Medium Doctor is chosen");
            Assert.AreEqual("JOIN AS DOCTOR", root.Q<Label>("lobby-join-confirm-title").text);
            Assert.AreEqual("Rory Lindqvist", root.Q<Label>("lobby-join-character").text);
            Assert.AreEqual("1 aboard", root.Q<Label>("lobby-join-aboard").text);
            Assert.IsNotNull(root.Q("lobby-join-dept-security"), "The manifest groups by department");
            Assert.IsNotNull(root.Q("lobby-join-missing-Doctor"), "The open Doctor slot shows as a gap");
            StringAssert.StartsWith("Treats the injured", root.Q("lobby-join-job-Doctor").Q<Label>("lobby-join-description").text,
                "No role description: the roster's line");

            jobs[1].Assigned = 3;
            _view.SetJoinData(jobs, "Assistant", _ => "", crew, preferences, "Rory Lindqvist");
            Assert.AreEqual("JOIN AS ASSISTANT", root.Q<Label>("lobby-join-confirm-title").text, "The filled pick moved");
            Assert.IsFalse(root.Q("lobby-join-notice").ClassListContains("lobby-join__notice--hidden"), "And says why");

            info.Spawned = true;
            _view.SetSession(info, false);
            Assert.IsFalse(picker.IsOpen, "A body closes the picker");
        }

        [Test]
        public void CharacterCard_ShowsTheHighJobInItsDepartmentColour()
        {
            _view.SetCharacter("Rory Lindqvist", "Security", Department.Security, 3, 10);
            Assert.AreEqual("Rory Lindqvist", _view.Root.Q<Label>("lobby-character-name").text);
            Assert.AreEqual("Security", _view.Root.Q<Label>("lobby-high-job").text);
            Assert.IsTrue(_view.Root.Q("lobby-high-job").ClassListContains("lb-dept--security"));
            Assert.AreEqual("3/10", _view.Root.Q<Label>("lobby-character-count").text);

            _view.SetCharacter("Rory Lindqvist", null, Department.None, 3, 10);
            Assert.AreEqual("No job preferences", _view.Root.Q<Label>("lobby-high-prefix").text);
            Assert.IsFalse(_view.Root.Q("lobby-high-job").ClassListContains("lb-dept--security"));
        }
    }
}
