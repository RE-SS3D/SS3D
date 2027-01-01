using System;
using System.Collections.Generic;
using System.Text;
using SS3D.Systems.Cargo;
using SS3D.UI.MachineInterface.Components;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Bindings
{
    /// <summary>
    /// Supply ordering console (cargo.md §2–§4, §7): Catalog, Orders, Exports and Ledger tabs on the diegetic shell. The tab and the
    /// catalog category are local to this viewer; the server owns balance, orders, ledger, refusals and notices and
    /// refreshes after every action, so there is no optimistic handler. The snapshot refreshes on every electricity
    /// tick, so each section rebuilds only when its content signature changes (a rebuild mid-click drops the click).
    /// </summary>
    public sealed class CargoConsoleBinder : IMachineInterfaceBinder
    {
        public event Action CloseRequested;

        public event Action<byte, bool> BoolControlChanged;

        public event Action<byte, float> NumericControlChanged;

        public event Action<byte, int> ActionControlChanged;

        private const long BannerVisibleMs = 8000;

        private enum Page
        {
            Catalog,
            Orders,
            Exports,
            Ledger,
        }

        private readonly DiegeticDeviceShell _shell;
        private readonly Label _location;
        private readonly Label _approvalRule;
        private readonly Label _powerNotice;
        private readonly Label _balance;
        private readonly VisualElement _body;
        private readonly BannerView _refusalBanner;
        private readonly BannerView _noticeBanner;
        private readonly Button _catalogTab;
        private readonly Button _ordersTab;
        private readonly Button _exportsTab;
        private readonly Button _ledgerTab;
        private readonly Label _catalogCount;
        private readonly Label _ordersCount;
        private readonly Label _exportsCount;
        private readonly Label _ledgerCount;
        private readonly VisualElement _catalogPage;
        private readonly VisualElement _ordersPage;
        private readonly VisualElement _exportsPage;
        private readonly VisualElement _ledgerPage;
        private readonly VisualElement _categoryTabs;
        private readonly Label _catalogReadout;
        private readonly VisualElement _packRows;
        private readonly VisualElement _payers;
        private readonly TextField _words;
        private readonly PanelTextEntry _wordsEntry;
        private readonly Label _ordersReadout;
        private readonly VisualElement _orderRows;
        private readonly Label _exportsReadout;
        private readonly VisualElement _exportRows;
        private readonly SteelButton _send;
        private readonly Label _ledgerReadout;
        private readonly VisualElement _ledgerRows;
        private readonly IVisualElementScheduledItem _arrivalTicker;

        private readonly Dictionary<int, Label> _arrivalLabels = new();
        private readonly Dictionary<int, int> _arrivalSeconds = new();

        private CargoConsoleViewModel _model;
        private Page _page = Page.Catalog;
        private string _category;
        private CargoPayer _payer;

        /// <summary>An order was sent and its answer hasn't come: a notice clears what was typed for it, a refusal keeps it.</summary>
        private bool _ordering;
        private bool _bound;
        private int _seenRefusal;
        private int _seenNotice;
        private float _arrivalBoundAt;
        private string _categoriesSignature;
        private string _packsSignature;
        private string _payersSignature;
        private string _ordersSignature;
        private string _exportsSignature;
        private string _ledgerSignature;

        public CargoConsoleBinder(VisualElement root)
        {
            _shell = root.Q<DiegeticDeviceShell>("device-shell") ?? root.Q<DiegeticDeviceShell>();
            VisualElement content = _shell ?? root;

            _location = content.Q<Label>("location");
            _approvalRule = content.Q<Label>("approval-rule");
            _powerNotice = content.Q<Label>("power-notice");
            _balance = content.Q<Label>("balance");
            _body = content.Q<VisualElement>("body");
            _refusalBanner = new BannerView(content.Q<VisualElement>("refusal-banner"));
            _noticeBanner = new BannerView(content.Q<VisualElement>("notice-banner"));
            _catalogTab = content.Q<Button>("tab-catalog");
            _ordersTab = content.Q<Button>("tab-orders");
            _exportsTab = content.Q<Button>("tab-exports");
            _ledgerTab = content.Q<Button>("tab-ledger");
            _catalogCount = content.Q<Label>("catalog-count");
            _ordersCount = content.Q<Label>("orders-count");
            _exportsCount = content.Q<Label>("exports-count");
            _ledgerCount = content.Q<Label>("ledger-count");
            _catalogPage = content.Q<VisualElement>("page-catalog");
            _ordersPage = content.Q<VisualElement>("page-orders");
            _exportsPage = content.Q<VisualElement>("page-exports");
            _ledgerPage = content.Q<VisualElement>("page-ledger");
            _categoryTabs = content.Q<VisualElement>("category-tabs");
            _catalogReadout = content.Q<Label>("catalog-readout");
            _packRows = content.Q<VisualElement>("pack-rows");
            _payers = content.Q<VisualElement>("payers");
            _words = content.Q<TextField>("order-words");
            if (_words != null)
            {
                _words.maxLength = CargoLedger.MaxWords;
                _wordsEntry = new PanelTextEntry(_words);
            }

            _ordersReadout = content.Q<Label>("orders-readout");
            _orderRows = content.Q<VisualElement>("order-rows");
            _exportsReadout = content.Q<Label>("exports-readout");
            _exportRows = content.Q<VisualElement>("export-rows");
            _send = new SteelButton { Text = "Send exports", Variant = SteelButtonVariant.Blue };
            _send.AddToClassList("cargo__action");
            _send.Clicked += SendExports;
            content.Q<VisualElement>("exports-send")?.Add(_send);
            _ledgerReadout = content.Q<Label>("ledger-readout");
            _ledgerRows = content.Q<VisualElement>("ledger-rows");

            if (_shell != null)
            {
                _shell.CloseClicked += HandleCloseRequested;
            }

            if (_catalogTab != null)
            {
                _catalogTab.clicked += PickCatalog;
            }

            if (_ordersTab != null)
            {
                _ordersTab.clicked += PickOrders;
            }

            if (_exportsTab != null)
            {
                _exportsTab.clicked += PickExports;
            }

            if (_ledgerTab != null)
            {
                _ledgerTab.clicked += PickLedger;
            }

            _arrivalTicker = content.schedule.Execute(UpdateArrivals).Every(1000);
        }

        public void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not CargoConsoleViewModel model)
            {
                return;
            }

            _model = model;
            if (_category == null || !model.Categories.Contains(_category))
            {
                _category = model.Categories.Count > 0 ? model.Categories[0] : string.Empty;
            }

            if (_shell != null)
            {
                _shell.ModelLabel = model.ModelLabel;
                _shell.PowerOk = model.Powered;
                _shell.EnableInClassList("cargo-interface--unpowered", !model.Powered);
            }

            if (_location != null)
            {
                _location.text = model.LocationLabel;
            }

            if (_approvalRule != null)
            {
                _approvalRule.text = model.ApprovalRule;
            }

            if (_powerNotice != null)
            {
                _powerNotice.EnableInClassList("cargo__power-notice--visible", !model.Powered);
            }

            if (_balance != null)
            {
                _balance.text = model.Balance.ToString();
                _balance.EnableInClassList("cargo__balance-number--zero", model.Balance <= 0);
            }

            BindBanners(model);
            BindSections(model);
            _bound = true;
        }

        public void Disconnect()
        {
            if (_shell != null)
            {
                _shell.CloseClicked -= HandleCloseRequested;
            }

            if (_catalogTab != null)
            {
                _catalogTab.clicked -= PickCatalog;
            }

            if (_ordersTab != null)
            {
                _ordersTab.clicked -= PickOrders;
            }

            if (_exportsTab != null)
            {
                _exportsTab.clicked -= PickExports;
            }

            if (_ledgerTab != null)
            {
                _ledgerTab.clicked -= PickLedger;
            }

            _send.Clicked -= SendExports;
            _wordsEntry?.Release();

            _refusalBanner.Dispose();
            _noticeBanner.Dispose();
            _arrivalTicker?.Pause();
        }

        /// <summary>
        /// A banner shows once per sequence number. The sequences already on the console when the panel opens belong
        /// to earlier actions, so the first bind only records them.
        /// </summary>
        private void BindBanners(CargoConsoleViewModel model)
        {
            if (!_bound)
            {
                _seenRefusal = model.RefusalSequence;
                _seenNotice = model.NoticeSequence;
                return;
            }

            if (model.RefusalSequence != _seenRefusal)
            {
                _seenRefusal = model.RefusalSequence;
                if (model.RefusalSequence > 0 && !string.IsNullOrEmpty(model.RefusalText))
                {
                    _refusalBanner.Show(model.RefusalText);
                    _ordering = false;
                }
            }

            if (model.NoticeSequence != _seenNotice)
            {
                _seenNotice = model.NoticeSequence;
                if (model.NoticeSequence > 0 && !string.IsNullOrEmpty(model.NoticeText))
                {
                    _noticeBanner.Show(model.NoticeText);
                    if (_ordering)
                    {
                        _ordering = false;
                        _words?.SetValueWithoutNotify(string.Empty);
                    }
                }
            }
        }

        private void BindSections(CargoConsoleViewModel model)
        {
            BindTabs(model);
            BindCategoryTabs(model);
            BindPayers(model);
            BindPacks(model);
            BindOrders(model);
            BindExports(model);
            BindLedger(model);
        }

        private void BindTabs(CargoConsoleViewModel model)
        {
            _catalogTab?.EnableInClassList("cargo__tab--active", _page == Page.Catalog);
            _ordersTab?.EnableInClassList("cargo__tab--active", _page == Page.Orders);
            _exportsTab?.EnableInClassList("cargo__tab--active", _page == Page.Exports);
            _ledgerTab?.EnableInClassList("cargo__tab--active", _page == Page.Ledger);

            Show(_catalogPage, _page == Page.Catalog);
            Show(_ordersPage, _page == Page.Orders);
            Show(_exportsPage, _page == Page.Exports);
            Show(_ledgerPage, _page == Page.Ledger);

            if (_catalogCount != null)
            {
                _catalogCount.text = model.Packs.Count.ToString();
            }

            if (_ordersCount != null)
            {
                _ordersCount.text = model.PendingOrderCount > 0
                    ? model.PendingOrderCount + " pending"
                    : model.Orders.Count.ToString();
                _ordersCount.EnableInClassList("cargo__tab-count--attention", model.PendingOrderCount > 0);
            }

            if (_exportsCount != null)
            {
                _exportsCount.text = model.ExportTotal > 0 ? model.ExportTotal + " cr" : "0";
            }

            if (_ledgerCount != null)
            {
                _ledgerCount.text = model.Ledger.Count.ToString();
            }
        }

        private void BindCategoryTabs(CargoConsoleViewModel model)
        {
            if (_categoryTabs == null || _page != Page.Catalog)
            {
                return;
            }

            StringBuilder signature = new(_category);
            foreach (string category in model.Categories)
            {
                signature.Append('|').Append(category).Append(':').Append(CountIn(model, category));
            }

            string key = signature.ToString();
            if (key == _categoriesSignature)
            {
                return;
            }

            _categoriesSignature = key;
            _categoryTabs.Clear();
            foreach (string category in model.Categories)
            {
                Button tab = new();
                tab.AddToClassList("cargo__category");
                tab.EnableInClassList("cargo__category--active", category == _category);
                tab.Add(MakeLabel(category.ToUpperInvariant(), "font-titling", "cargo__category-label"));
                tab.Add(MakeLabel(CountIn(model, category).ToString(), "font-terminal", "cargo__category-count"));
                string picked = category;
                tab.clicked += () => PickCategory(picked);
                _categoryTabs.Add(tab);
            }
        }

        /// <summary>Who can pay for this viewer's next order, and what the text beside it is for.</summary>
        private void BindPayers(CargoConsoleViewModel model)
        {
            if (_payers == null || _page != Page.Catalog)
            {
                return;
            }

            if (!model.CanPay(_payer))
            {
                _payer = CargoPayer.Cargo;
            }

            string key = $"{_payer}|{model.MayOrder}|{model.Department}|{model.DepartmentBalance}|{model.Funds}";
            if (key == _payersSignature)
            {
                return;
            }

            _payersSignature = key;
            _payers.Clear();
            AddPayer(model, CargoPayer.Cargo, "CARGO BUDGET", string.Empty);
            AddPayer(model, CargoPayer.Department, model.Department.ToUpperInvariant() + " BUDGET", model.DepartmentBalance + " cr");
            AddPayer(model, CargoPayer.Account, "BUY PRIVATELY", model.Funds + " cr");
            if (_words != null)
            {
                _words.textEdition.placeholder = model.MayOrder ? "Who it is for, if somebody else" : "Reason";
                _words.EnableInClassList("cargo__words--hidden", _payer == CargoPayer.Account);
            }
        }

        private void AddPayer(CargoConsoleViewModel model, CargoPayer payer, string name, string holds)
        {
            if (!model.CanPay(payer))
            {
                return;
            }

            Button button = new();
            button.AddToClassList("cargo__category");
            button.EnableInClassList("cargo__category--active", payer == _payer);
            button.Add(MakeLabel(name, "font-titling", "cargo__category-label"));
            if (holds.Length > 0)
            {
                button.Add(MakeLabel(holds, "font-terminal", "cargo__category-count"));
            }

            button.clicked += () => PickPayer(payer);
            _payers.Add(button);
        }

        private void BindPacks(CargoConsoleViewModel model)
        {
            if (_packRows == null || _page != Page.Catalog)
            {
                return;
            }

            int inCategory = 0;
            StringBuilder signature = new();
            signature.Append(_category).Append('#').Append(model.Powered).Append(_payer).Append(model.MayOrder);
            foreach (CargoPackViewData pack in model.Packs)
            {
                if (pack.Category != _category)
                {
                    continue;
                }

                inCategory++;
                signature.Append('|').Append(pack.Index).Append(':').Append(pack.Name).Append(':').Append(pack.Cost)
                    .Append(':').Append(model.IsAffordable(pack, _payer)).Append(':').Append(pack.LockedTo);
            }

            if (_catalogReadout != null)
            {
                _catalogReadout.text = (_category ?? string.Empty).ToUpperInvariant();
            }

            string key = signature.ToString();
            if (key == _packsSignature)
            {
                return;
            }

            _packsSignature = key;
            _packRows.Clear();
            if (inCategory == 0)
            {
                _packRows.Add(MakeLabel("Nothing on offer in this category.", "font-terminal", "cargo__empty"));
                return;
            }

            foreach (CargoPackViewData pack in model.Packs)
            {
                if (pack.Category == _category)
                {
                    _packRows.Add(BuildPackCard(pack, model));
                }
            }
        }

        private VisualElement BuildPackCard(CargoPackViewData pack, CargoConsoleViewModel model)
        {
            bool affordable = model.IsAffordable(pack, _payer);
            VisualElement card = new();
            card.AddToClassList("cargo__card");
            card.EnableInClassList("cargo__card--dim", !affordable);

            VisualElement info = new();
            info.AddToClassList("cargo__card-info");

            VisualElement titleRow = new();
            titleRow.AddToClassList("cargo__card-title-row");
            titleRow.Add(MakeLabel(pack.Name.ToUpperInvariant(), "font-titling", "cargo__card-name"));
            if (pack.IsLocked)
            {
                titleRow.Add(Badge(pack.LockBadge.ToUpperInvariant(), "lock"));
            }

            if (!affordable)
            {
                titleRow.Add(Badge(_payer == CargoPayer.Account ? "NOT ENOUGH CREDITS" : "OVER BUDGET", "approval"));
            }

            info.Add(titleRow);
            if (!string.IsNullOrEmpty(pack.Manifest))
            {
                info.Add(MakeLabel(pack.Manifest, "font-terminal", "cargo__card-manifest"));
            }

            if (!string.IsNullOrEmpty(pack.Description))
            {
                info.Add(MakeLabel(pack.Description, "font-body", "cargo__card-desc"));
            }

            card.Add(info);

            VisualElement buy = new();
            buy.AddToClassList("cargo__card-buy");
            buy.Add(MakeLabel(CargoConsoleViewModel.PriceOf(pack, _payer) + " cr", "font-terminal", "cargo__card-cost"));

            // Never off for want of money: the crew can still ask, and Cargo approves once the budget covers it.
            SteelButton order = new()
            {
                Text = _payer == CargoPayer.Account ? "Buy" : model.MayOrder ? "Order" : "Request",
                Variant = SteelButtonVariant.Blue,
                Disabled = !model.Powered,
            };
            order.AddToClassList("cargo__action");
            int index = pack.Index;
            order.Clicked += () => Order(index);
            buy.Add(order);
            card.Add(buy);
            return card;
        }

        private void BindOrders(CargoConsoleViewModel model)
        {
            if (_orderRows == null || _page != Page.Orders)
            {
                return;
            }

            if (_ordersReadout != null)
            {
                _ordersReadout.text = model.Orders.Count == 0
                    ? string.Empty
                    : model.PendingOrderCount + " pending · " + model.Orders.Count + " total";
            }

            StringBuilder signature = new();
            signature.Append(model.Powered);
            foreach (CargoOrderViewData order in model.Orders)
            {
                // Seconds-to-arrival is deliberately left out: it ticks, and updates its label in place.
                signature.Append('|').Append(order.Id).Append(':').Append((int)order.State).Append(':').Append(order.DecidedBy);
            }

            string key = signature.ToString();
            if (key != _ordersSignature)
            {
                _ordersSignature = key;
                _orderRows.Clear();
                _arrivalLabels.Clear();
                if (model.Orders.Count == 0)
                {
                    _orderRows.Add(MakeLabel("No orders yet. Pick something from the Catalog.", "font-terminal", "cargo__empty"));
                }

                foreach (CargoOrderViewData order in model.Orders)
                {
                    _orderRows.Add(BuildOrderRow(order, model.Powered));
                }
            }

            _arrivalSeconds.Clear();
            foreach (CargoOrderViewData order in model.Orders)
            {
                if (order.IsApproved)
                {
                    _arrivalSeconds[order.Id] = order.ArrivesInSeconds;
                }
            }

            _arrivalBoundAt = Time.realtimeSinceStartup;
            UpdateArrivals();
        }

        private VisualElement BuildOrderRow(CargoOrderViewData order, bool powered)
        {
            VisualElement row = new();
            row.AddToClassList("cargo__row");
            row.Add(Cell("#" + order.Id, "cargo__col-id", "cargo__cell--strong"));

            VisualElement pack = new();
            pack.AddToClassList("cargo__col-pack");
            pack.Add(MakeLabel(order.PackName, "font-terminal", "cargo__cell", "cargo__cell--strong"));
            pack.Add(MakeLabel(order.CostText, "font-terminal", "cargo__cell", "cargo__cell--muted"));
            if (order.Note.Length > 0)
            {
                pack.Add(MakeLabel(order.Note, "font-body", "cargo__cell"));
            }

            row.Add(pack);

            row.Add(Cell(order.OrderedBy, "cargo__col-by"));

            VisualElement stateCell = new();
            stateCell.AddToClassList("cargo__col-state");
            Label chip = MakeLabel(order.StateLabel.ToUpperInvariant(), "font-arcade", "cargo__chip", "cargo__chip--" + order.StateLabel.ToLowerInvariant());
            stateCell.Add(chip);
            row.Add(stateCell);

            string decided = !string.IsNullOrEmpty(order.DecidedBy)
                ? order.DecidedBy
                : order.IsPending ? "—" : "Auto";
            row.Add(Cell(decided, "cargo__col-decided"));

            VisualElement actions = new();
            actions.AddToClassList("cargo__col-actions");
            if (order.IsPending)
            {
                int id = order.Id;
                SteelButton approve = new() { Text = "Approve", Variant = SteelButtonVariant.Blue, Disabled = !powered };
                approve.AddToClassList("cargo__action");
                approve.Clicked += () => Decide(MachineInterfaceControlIds.Cargo.Approve, id);
                SteelButton deny = new() { Text = "Deny", Variant = SteelButtonVariant.Danger, Disabled = !powered };
                deny.AddToClassList("cargo__action");
                deny.Clicked += () => Decide(MachineInterfaceControlIds.Cargo.Deny, id);
                actions.Add(approve);
                actions.Add(deny);
            }
            else if (order.IsApproved)
            {
                Label arrives = MakeLabel(string.Empty, "font-terminal", "cargo__cell", "cargo__arrives");
                _arrivalLabels[order.Id] = arrives;
                actions.Add(arrives);
            }

            row.Add(actions);
            return row;
        }

        /// <summary>Counts the approved orders' arrival down between snapshots, which only refresh when something changes.</summary>
        private void UpdateArrivals()
        {
            int elapsed = Mathf.FloorToInt(Time.realtimeSinceStartup - _arrivalBoundAt);
            foreach (KeyValuePair<int, Label> pair in _arrivalLabels)
            {
                if (!_arrivalSeconds.TryGetValue(pair.Key, out int seconds))
                {
                    continue;
                }

                int remaining = Mathf.Max(0, seconds - elapsed);
                pair.Value.text = remaining > 0 ? $"arrives in {remaining}s" : "arriving";
            }
        }

        private void BindExports(CargoConsoleViewModel model)
        {
            if (_exportRows == null || _page != Page.Exports)
            {
                return;
            }

            // Left on with nothing priced: a stamped packing slip on the pad is sent too.
            _send.Disabled = !model.Powered || model.ExportPads == 0 || model.ExportsBlocked || (model.Exports.Count == 0 && model.ExportsLeft == 0);
            if (_exportsReadout != null)
            {
                _exportsReadout.text = model.ExportReadout;
            }

            StringBuilder signature = new();
            signature.Append(model.ExportPads);
            foreach (CargoExportViewData export in model.Exports)
            {
                signature.Append('|').Append(export.Name).Append(':').Append(export.Amount).Append(':').Append(export.Credits);
            }

            string key = signature.ToString();
            if (key == _exportsSignature)
            {
                return;
            }

            _exportsSignature = key;
            _exportRows.Clear();
            if (model.Exports.Count == 0)
            {
                _exportRows.Add(MakeLabel(model.ExportPads == 0
                    ? "There's no export pad on this station."
                    : "Nothing to sell. Stand crates and goods on an export pad.", "font-terminal", "cargo__empty"));
                return;
            }

            foreach (CargoExportViewData export in model.Exports)
            {
                VisualElement row = new();
                row.AddToClassList("cargo__row");
                row.Add(Cell(export.Name, "cargo__col-text", "cargo__cell--strong"));
                row.Add(Cell(export.Amount.ToString(), "cargo__col-delta"));
                row.Add(Cell(export.Credits + " cr", "cargo__col-after"));
                _exportRows.Add(row);
            }
        }

        private void BindLedger(CargoConsoleViewModel model)
        {
            if (_ledgerRows == null || _page != Page.Ledger)
            {
                return;
            }

            if (_ledgerReadout != null)
            {
                _ledgerReadout.text = model.Ledger.Count + (model.Ledger.Count == 1 ? " entry" : " entries");
            }

            // Entries never change once written, so count plus both ends identify the list (the server trims the oldest).
            string key = model.Ledger.Count == 0
                ? "empty"
                : model.Ledger.Count + ":" + model.Ledger[0].Number + ":" + model.Ledger[model.Ledger.Count - 1].Number;
            if (key == _ledgerSignature)
            {
                return;
            }

            _ledgerSignature = key;
            _ledgerRows.Clear();
            if (model.Ledger.Count == 0)
            {
                _ledgerRows.Add(MakeLabel("Nothing on the books yet.", "font-terminal", "cargo__empty"));
                return;
            }

            foreach (CargoLedgerViewData entry in model.Ledger)
            {
                VisualElement row = new();
                row.AddToClassList("cargo__row");
                row.Add(Cell(entry.Number.ToString(), "cargo__col-n"));
                row.Add(Cell(entry.Time, "cargo__col-time"));
                row.Add(Cell(entry.Text, "cargo__col-text", "cargo__cell--strong"));
                Label delta = Cell(entry.DeltaText, "cargo__col-delta");
                delta.AddToClassList(entry.Delta > 0 ? "cargo__delta--plus" : entry.Delta < 0 ? "cargo__delta--minus" : "cargo__delta--zero");
                row.Add(delta);
                row.Add(Cell(entry.BalanceAfter + " cr", "cargo__col-after"));
                _ledgerRows.Add(row);
            }
        }

        private static int CountIn(CargoConsoleViewModel model, string category)
        {
            int count = 0;
            foreach (CargoPackViewData pack in model.Packs)
            {
                if (pack.Category == category)
                {
                    count++;
                }
            }

            return count;
        }

        private static void Show(VisualElement element, bool visible)
        {
            if (element != null)
            {
                element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        private static Label MakeLabel(string text, string font, params string[] classes)
        {
            Label label = new(text);
            foreach (string name in classes)
            {
                label.AddToClassList(name);
            }

            label.AddToClassList(font);
            return label;
        }

        private static Label Cell(string text, string column, string extra = null)
        {
            Label cell = MakeLabel(text, "font-terminal", column, "cargo__cell");
            if (extra != null)
            {
                cell.AddToClassList(extra);
            }

            return cell;
        }

        private static Label Badge(string text, string tone) =>
            MakeLabel(text, "font-arcade", "cargo__badge", "cargo__badge--" + tone);

        private void PickCatalog() => PickPage(Page.Catalog);

        private void PickOrders() => PickPage(Page.Orders);

        private void PickExports() => PickPage(Page.Exports);

        private void PickLedger() => PickPage(Page.Ledger);

        private void PickPage(Page page)
        {
            if (page == _page)
            {
                return;
            }

            _page = page;
            if (_model != null)
            {
                BindSections(_model);
            }
        }

        private void PickCategory(string category)
        {
            if (category == _category)
            {
                return;
            }

            _category = category;
            if (_model != null)
            {
                BindCategoryTabs(_model);
                BindPacks(_model);
            }
        }

        private void PickPayer(CargoPayer payer)
        {
            _payer = payer;
            if (_model != null)
            {
                BindPayers(_model);
                BindPacks(_model);
            }
        }

        private void Order(int packIndex)
        {
            if (_model == null || !_model.Powered)
            {
                return;
            }

            _ordering = true;
            _model.SendText?.Invoke(_payer switch
            {
                CargoPayer.Department => MachineInterfaceControlIds.Cargo.OrderForDepartment,
                CargoPayer.Account => MachineInterfaceControlIds.Cargo.Buy,
                _ => MachineInterfaceControlIds.Cargo.Order,
            }, packIndex, _payer == CargoPayer.Account ? string.Empty : _words?.value ?? string.Empty);
        }

        private void SendExports()
        {
            if (_model is { Powered: true })
            {
                ActionControlChanged?.Invoke(MachineInterfaceControlIds.Cargo.SendExports, 0);
            }
        }

        private void Decide(byte controlId, int orderId)
        {
            if (_model == null || !_model.Powered)
            {
                return;
            }

            ActionControlChanged?.Invoke(controlId, orderId);
        }

        private void HandleCloseRequested()
        {
            CloseRequested?.Invoke();
        }

        /// <summary>One banner: shows its text, hides on Dismiss or after a few seconds.</summary>
        private sealed class BannerView
        {
            private const string VisibleClass = "cargo__banner--visible";

            private readonly VisualElement _root;
            private readonly Label _text;
            private readonly Button _dismiss;
            private IVisualElementScheduledItem _hide;

            public BannerView(VisualElement root)
            {
                _root = root;
                _text = root?.Q<Label>("banner-text");
                _dismiss = root?.Q<Button>("banner-dismiss");
                if (_dismiss != null)
                {
                    _dismiss.clicked += Hide;
                }
            }

            public void Show(string text)
            {
                if (_root == null)
                {
                    return;
                }

                if (_text != null)
                {
                    _text.text = text;
                }

                _root.AddToClassList(VisibleClass);
                _hide?.Pause();
                _hide = _root.schedule.Execute(Hide).StartingIn(BannerVisibleMs);
            }

            public void Dispose()
            {
                if (_dismiss != null)
                {
                    _dismiss.clicked -= Hide;
                }

                _hide?.Pause();
            }

            private void Hide()
            {
                _root?.RemoveFromClassList(VisibleClass);
                _hide?.Pause();
            }
        }
    }
}
