using System;
using SS3D.Systems.Rounds;
using UnityEngine.UIElements;

namespace SS3D.UI.Lobby
{
    /// <summary>
    /// The Server sub-tab's <b>Restart</b> group: restart the server process after the round or now, and call it off. "Now"
    /// takes a second click. Hidden on a server that wouldn't come back by itself.
    /// </summary>
    public sealed class LobbyServerRestart
    {
        private const string Idle = "For a bug that stays from round to round. The server is back in about a minute.";

        private readonly LobbySettingRow _row;
        private readonly Button _after;
        private readonly Button _now;
        private readonly Button _confirm;
        private readonly Button _back;
        private readonly Button _cancel;
        private ServerRestart _planned;
        private bool _available;
        private bool _roundOn;
        private bool _confirming;

        public LobbyServerRestart(VisualElement parent)
        {
            Root = LobbySettingRow.Group(parent, "Restart");
            Root.name = "server-restart";
            _row = new LobbySettingRow(Root, "Restart the server");
            _after = AddButton("After this round", "server-restart-after", "warn", () => Request(RoundAdminAction.RestartServerAfterRound));
            // The row ends with Restart now, and with Back while it asks, so a double click on the first can't confirm.
            _cancel = AddButton("Cancel restart", "server-restart-cancel", null, () => Request(RoundAdminAction.CancelServerRestart));
            _now = AddButton("Restart now", "server-restart-now", "danger", AskNow);
            _confirm = AddButton("Confirm restart", "server-restart-confirm", "danger", Confirm);
            _back = AddButton("Back", "server-restart-back", null, () => SetConfirming(false));
            Refresh();
        }

        public event Action<RoundAdminAction> Requested;

        public VisualElement Root { get; }

        public void Show(in LobbySessionInfo session)
        {
            _available = session.CanRestartServer;
            _planned = session.PlannedRestart;
            _roundOn = ServerRestartRules.IsRoundOn(session.State);
            _confirming &= _available && _planned != ServerRestart.Now;
            Refresh();
        }

        /// <summary>The first click on Restart now: shows what it costs.</summary>
        public void AskNow() => SetConfirming(true);

        /// <summary>The second click.</summary>
        public void Confirm()
        {
            if (_confirming)
            {
                Request(RoundAdminAction.RestartServerNow);
            }
        }

        /// <summary>Forgets a first click on Restart now, so it can't be confirmed by accident after coming back.</summary>
        public void StopConfirming() => SetConfirming(false);

        private Button AddButton(string text, string name, string look, Action clicked)
        {
            Button button = new(clicked) { name = name, text = text.ToUpperInvariant() };
            button.AddToClassList("lobby-admin__button");
            button.AddToClassList("lb-titling");
            if (look != null)
            {
                button.AddToClassList("lobby-admin__button--" + look);
            }

            _row.Control.Add(button);
            return button;
        }

        private void Request(RoundAdminAction action)
        {
            SetConfirming(false);
            Requested?.Invoke(action);
        }

        private void SetConfirming(bool confirming)
        {
            _confirming = confirming;
            Refresh();
        }

        private void Refresh()
        {
            LobbySettingRow.Show(Root, _available);
            LobbySettingRow.Show(_after, !_confirming && _planned == ServerRestart.None && _roundOn);
            LobbySettingRow.Show(_now, !_confirming && _planned != ServerRestart.Now);
            LobbySettingRow.Show(_confirm, _confirming);
            LobbySettingRow.Show(_back, _confirming);
            LobbySettingRow.Show(_cancel, !_confirming && _planned != ServerRestart.None);
            if (_confirming)
            {
                _row.SetNote(_roundOn ? "This round is lost, everyone is disconnected, and the map and round settings start over."
                    : "Everyone is disconnected, and the map and round settings start over.", LobbyNoteTone.Danger);
            }
            else if (_planned == ServerRestart.Now)
            {
                _row.SetNote("Restarting in a few seconds", LobbyNoteTone.Danger);
            }
            else if (_planned == ServerRestart.AfterRound)
            {
                _row.SetNote("Restarts after this round", LobbyNoteTone.Warning);
            }
            else
            {
                _row.SetNote(Idle);
            }
        }
    }
}
