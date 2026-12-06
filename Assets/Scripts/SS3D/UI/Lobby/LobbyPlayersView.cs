using System.Collections.Generic;
using UnityEngine.UIElements;

namespace SS3D.UI.Lobby
{
    /// <summary>
    /// The lobby's Players tab (UI bible, "Players"): a stats row (how many are here, who hosts, your own ping), a column
    /// header and one row per account with its Host / Admin / You tags, a status and a ping. The same panel serves the
    /// in-round Escape menu, which is the same shell. It only paints a <see cref="LobbyPlayersSnapshot"/>; the host
    /// gathers it and <see cref="LobbyPlayersModel"/> decides the words.
    /// </summary>
    public sealed class LobbyPlayersView
    {
        private const string SlowTooltip = "A slow connection: its owner may lag";
        private const string PingTooltip = "Round trip to the server, refreshed every few seconds";

        private readonly Label _count;
        private readonly Label _host;
        private readonly VisualElement _hostIcon;
        private readonly Signal _yourSignal;
        private readonly Label _yourMs;
        private readonly ScrollView _list;
        private readonly List<RowParts> _rows = new();

        public VisualElement Root { get; }

        public LobbyPlayersView()
        {
            Root = LobbyUi.Box("lobby-players");
            Root.name = "players";

            VisualElement stats = LobbyUi.Box("lobby-players__stats");
            Root.Add(stats);
            _count = LobbyUi.Text("—", "lobby-players__big");
            _count.name = "players-count";
            Stat(stats, "Players", false).Add(_count);

            VisualElement hostValue = Stat(stats, "Host", false);
            _hostIcon = LobbyUi.Icon("host");
            _hostIcon.AddToClassList("lobby-players__host-icon");
            hostValue.Add(_hostIcon);
            _host = LobbyUi.Text("—", "lobby-players__big");
            _host.name = "players-host";
            hostValue.Add(_host);

            VisualElement pingValue = Stat(stats, "Your ping", true);
            _yourSignal = new Signal();
            pingValue.Add(_yourSignal.Root);
            _yourMs = LobbyUi.Text("—", "lobby-players__big");
            _yourMs.name = "players-your-ping";
            pingValue.Add(_yourMs);

            VisualElement head = LobbyUi.Box("lobby-players__head");
            head.Add(LobbyUi.Text("PLAYER", "lobby-players__col-name"));
            head.Add(LobbyUi.Box("lobby__grow"));
            head.Add(LobbyUi.Text("STATUS", "lobby-players__col-state"));
            Label ping = LobbyUi.Text("PING", "lobby-players__col-ping");
            ping.tooltip = PingTooltip;
            head.Add(ping);
            Root.Add(head);

            _list = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            _list.name = "players-list";
            _list.AddToClassList("lobby-players__list");
            Root.Add(_list);
        }

        /// <summary>
        /// Paints the snapshot (null while not connected). The rows are reused in place, so a repaint every few
        /// hundred ms moves nothing and keeps the scroll position.
        /// </summary>
        public void Set(LobbyPlayersSnapshot snapshot)
        {
            if (snapshot == null)
            {
                _count.text = "—";
                _host.text = "—";
                _hostIcon.style.display = DisplayStyle.None;
                SetPing(_yourSignal, _yourMs, LobbyPlayersModel.Ping(-1));
                Resize(0);
                return;
            }

            _count.text = snapshot.CountText;
            _host.text = snapshot.HostName;
            _hostIcon.style.display = snapshot.HasHost ? DisplayStyle.Flex : DisplayStyle.None;
            SetPing(_yourSignal, _yourMs, snapshot.YourPing);

            Resize(snapshot.Rows.Count);
            for (int i = 0; i < snapshot.Rows.Count; i++) Bind(_rows[i], snapshot.Rows[i]);
        }

        private static VisualElement Stat(VisualElement stats, string label, bool last)
        {
            VisualElement cell = LobbyUi.Box("lobby-players__stat");
            cell.EnableInClassList("lobby-players__stat--last", last);
            cell.Add(LobbyUi.Text(label, "lobby__eyebrow"));
            VisualElement value = LobbyUi.Box("lobby-players__stat-value");
            cell.Add(value);
            stats.Add(cell);
            return value;
        }

        /// <summary>Grows or trims the pool of rows to <paramref name="count"/>.</summary>
        private void Resize(int count)
        {
            while (_rows.Count < count)
            {
                RowParts row = new();
                _rows.Add(row);
                _list.Add(row.Root);
            }

            while (_rows.Count > count)
            {
                _rows[^1].Root.RemoveFromHierarchy();
                _rows.RemoveAt(_rows.Count - 1);
            }
        }

        private static void Bind(RowParts row, in LobbyPlayerRow data)
        {
            row.Root.EnableInClassList("lobby-players__row--you", data.IsYou);
            row.Root.EnableInClassList("lobby-players__row--host", data.IsHost);
            row.Name.text = data.Name;
            row.Name.EnableInClassList("lobby-players__name--admin", data.IsAdmin);
            Show(row.HostTag, data.IsHost);
            Show(row.AdminTag, data.IsAdmin);
            Show(row.YouTag, data.IsYou);

            // A hidden status (the round runs and the viewer can't see ghosts) leaves the cell empty.
            bool hasState = data.State.Status != LobbyPlayerStatus.Hidden;
            Show(row.State, hasState);
            if (hasState)
            {
                if (row.StateKey != data.State.Key)
                {
                    if (row.StateKey != null) row.State.RemoveFromClassList("lobby-players__state--" + row.StateKey);
                    row.State.AddToClassList("lobby-players__state--" + data.State.Key);
                    row.StateKey = data.State.Key;
                }

                if (row.IconKey != data.State.Icon)
                {
                    if (row.IconKey != null) row.StateIcon.RemoveFromClassList("lobby__icon--" + row.IconKey);
                    row.StateIcon.AddToClassList("lobby__icon--" + data.State.Icon);
                    row.IconKey = data.State.Icon;
                }

                row.StateLabel.text = data.State.Label;
            }

            row.Ping.tooltip = data.Ping.Slow ? SlowTooltip : string.Empty;
            SetPing(row.PingBars, row.Ms, data.Ping);
        }

        /// <summary>Lights the bars and sets the number's words and colour; the host's local ping has no bars.</summary>
        private static void SetPing(Signal signal, Label ms, in LobbyPing ping)
        {
            signal.Root.style.display = ping.Local ? DisplayStyle.None : DisplayStyle.Flex;
            signal.Root.EnableInClassList("lobby-players__signal--fair", ping.Tier == LobbyPingTier.Fair);
            signal.Root.EnableInClassList("lobby-players__signal--poor", ping.Tier == LobbyPingTier.Poor);
            for (int i = 0; i < signal.Bars.Length; i++)
                signal.Bars[i].EnableInClassList("lobby-players__bar--on", i < ping.Lit);
            ms.text = ping.Label;
            ms.EnableInClassList("lobby-players__ms--good", ping.Tier == LobbyPingTier.Good && !ping.Local);
            ms.EnableInClassList("lobby-players__ms--fair", ping.Tier == LobbyPingTier.Fair);
            ms.EnableInClassList("lobby-players__ms--poor", ping.Tier == LobbyPingTier.Poor);
            ms.EnableInClassList("lobby-players__ms--local", ping.Local);
        }

        private static void Show(VisualElement element, bool on) =>
            element.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;

        /// <summary>Three bars of rising height; <see cref="LobbyPlayersModel.Ping"/> says how many are lit.</summary>
        private sealed class Signal
        {
            public VisualElement Root { get; }
            public VisualElement[] Bars { get; }

            public Signal()
            {
                Root = LobbyUi.Box("lobby-players__signal");
                Root.pickingMode = PickingMode.Ignore;
                Bars = new VisualElement[3];
                for (int i = 0; i < Bars.Length; i++)
                {
                    Bars[i] = LobbyUi.Box("lobby-players__bar", "lobby-players__bar--" + (i + 1));
                    Bars[i].pickingMode = PickingMode.Ignore;
                    Root.Add(Bars[i]);
                }
            }
        }

        /// <summary>One row's parts, built once and rebound on every repaint.</summary>
        private sealed class RowParts
        {
            public VisualElement Root { get; }
            public Label Name { get; }
            public Label HostTag { get; }
            public Label AdminTag { get; }
            public Label YouTag { get; }
            public VisualElement State { get; }
            public VisualElement StateIcon { get; }
            public Label StateLabel { get; }
            public VisualElement Ping { get; }
            public Signal PingBars { get; }
            public Label Ms { get; }
            public string StateKey { get; set; }
            public string IconKey { get; set; }

            public RowParts()
            {
                Root = LobbyUi.Box("lobby-players__row");
                Name = LobbyUi.Text(string.Empty, "lobby-players__name");
                Root.Add(Name);
                HostTag = Tag("HOST", "host");
                AdminTag = Tag("ADMIN", "admin");
                YouTag = Tag("YOU", "you");
                Root.Add(HostTag);
                Root.Add(AdminTag);
                Root.Add(YouTag);
                Root.Add(LobbyUi.Box("lobby__grow"));

                State = LobbyUi.Box("lobby-players__state");
                StateIcon = LobbyUi.Box("lobby__icon", "lobby-players__state-icon");
                StateIcon.pickingMode = PickingMode.Ignore;
                StateLabel = LobbyUi.Text(string.Empty, "lobby-players__state-label");
                State.Add(StateIcon);
                State.Add(StateLabel);
                Root.Add(State);

                Ping = LobbyUi.Box("lobby-players__ping");
                PingBars = new Signal();
                Ms = LobbyUi.Text(string.Empty, "lobby-players__ms");
                Ping.Add(PingBars.Root);
                Ping.Add(Ms);
                Root.Add(Ping);
            }

            private static Label Tag(string text, string kind) =>
                LobbyUi.Text(text, "lobby-players__tag", "lobby-players__tag--" + kind);
        }
    }
}
