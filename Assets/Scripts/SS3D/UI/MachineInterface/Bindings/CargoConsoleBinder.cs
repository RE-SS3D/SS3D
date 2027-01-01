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
    /// Supply ordering console (cargo.md §2–§4, §7): the cargo shuttle, and Catalog, Orders and Ledger tabs, on the diegetic shell. The tab and the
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
        private readonly Button _ledgerTab;
        private readonly Label _catalogCount;
        private readonly Label _ordersCount;
        private readonly Label _ledgerCount;
        private readonly VisualElement _catalogPage;
        private readonly VisualElement _ordersPage;
        private readonly VisualElement _ledgerPage;
        private readonly VisualElement _categoryTabs;
        private readonly Label _catalogReadout;
        private readonly VisualElement _packRows;
        private readonly VisualElement _payers;
        private readonly TextField _words;
        private readonly PanelTextEntry _wordsEntry;
        private readonly NumericStepper _amount;
        private readonly Label _ordersReadout;
        private readonly VisualElement _orderRows;
        private readonly Label _shuttlePlace;
        private readonly Label _centComMessage;
        private readonly SteelButton _sendShuttle;
        private readonly SteelButton _clearCart;
        private readonly SteelButton _denyAll;
        private readonly Label _ledgerReadout;
        private readonly VisualElement _ledgerRows;
        private readonly IVisualElementScheduledItem _shuttleTicker;


        private CargoConsoleViewModel _model;
        private Page _page = Page.Catalog;
        private string _category;
        private CargoPayer _payer;

        /// <summary>How many of a pack the next order is for.</summary>
        private int _count = 1;

        /// <summary>An order was sent and its answer hasn't come: a notice clears what was typed for it, a refusal keeps it.</summary>
        private bool _ordering;
        private bool _bound;
        private int _seenRefusal;
        private int _seenNotice;
        private float _shuttleBoundAt;
        private string _categoriesSignature;
        private string _packsSignature;
        private string _payersSignature;
        private string _ordersSignature;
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
            _ledgerTab = content.Q<Button>("tab-ledger");
            _catalogCount = content.Q<Label>("catalog-count");
            _ordersCount = content.Q<Label>("orders-count");
            _ledgerCount = content.Q<Label>("ledger-count");
            _catalogPage = content.Q<VisualElement>("page-catalog");
            _ordersPage = content.Q<VisualElement>("page-orders");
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

            _amount = new NumericStepper { HintText = "Amount", ValueText = "1", Typed = true };
            _amount.AddToClassList("cargo__amount");
            _amount.DeltaRequested += StepAmount;
            _amount.ValueEntered += PickAmount;
            content.Q<VisualElement>("order-amount")?.Add(_amount);

            _ordersReadout = content.Q<Label>("orders-readout");
            VisualElement cart = content.Q<VisualElement>("cart-actions");
            _denyAll = CartButton(cart, "Deny all", SteelButtonVariant.Danger, DenyAll);
            _clearCart = CartButton(cart, "Clear cart", SteelButtonVariant.Danger, ClearCart);
            _orderRows = content.Q<VisualElement>("order-rows");
            _shuttlePlace = content.Q<Label>("shuttle-place");
            _centComMessage = content.Q<Label>("centcom-message");
            _sendShuttle = CartButton(content.Q<VisualElement>("shuttle-send"), "Call shuttle", SteelButtonVariant.Blue, SendShuttle);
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

            if (_ledgerTab != null)
            {
                _ledgerTab.clicked += PickLedger;
            }

            _shuttleTicker = content.schedule.Execute(UpdateShuttle).Every(1000);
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
            BindShuttle(model);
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

            if (_ledgerTab != null)
            {
                _ledgerTab.clicked -= PickLedger;
            }

            _sendShuttle.Clicked -= SendShuttle;
            _clearCart.Clicked -= ClearCart;
            _denyAll.Clicked -= DenyAll;
            _amount.DeltaRequested -= StepAmount;
            _amount.ValueEntered -= PickAmount;
            _wordsEntry?.Release();

            _refusalBanner.Dispose();
            _noticeBanner.Dispose();
            _shuttleTicker?.Pause();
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
                        PickAmount(1);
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
            BindLedger(model);
        }

        /// <summary>Where the cargo shuttle is, the button that calls it or sends it away, and what CentCom said.</summary>
        private void BindShuttle(CargoConsoleViewModel model)
        {
            _sendShuttle.Text = model.ShuttleAction;
            _sendShuttle.Disabled = !model.Powered;
            Show(_sendShuttle, model.MayOrder && model.IsShuttleStanding);
            if (_centComMessage != null)
            {
                _centComMessage.text = model.CentComMessage;
            }

            _shuttleBoundAt = Time.realtimeSinceStartup;
            UpdateShuttle();
        }

        /// <summary>Counts it down between snapshots, which only refresh when something changes.</summary>
        private void UpdateShuttle()
        {
            if (_shuttlePlace != null && _model != null)
            {
                _shuttlePlace.text = _model.ShuttleReadout(Mathf.FloorToInt(Time.realtimeSinceStartup - _shuttleBoundAt));
            }
        }

        private void BindTabs(CargoConsoleViewModel model)
        {
            _catalogTab?.EnableInClassList("cargo__tab--active", _page == Page.Catalog);
            _ordersTab?.EnableInClassList("cargo__tab--active", _page == Page.Orders);
            _ledgerTab?.EnableInClassList("cargo__tab--active", _page == Page.Ledger);

            Show(_catalogPage, _page == Page.Catalog);
            Show(_ordersPage, _page == Page.Orders);
            Show(_ledgerPage, _page == Page.Ledger);

            if (_catalogCount != null)
            {
                _catalogCount.text = model.Packs.Count.ToString();
            }

            if (_ordersCount != null)
            {
                _ordersCount.text = model.PendingOrderCount > 0
                    ? model.PendingOrderCount + " pending"
                    : model.CartCount > 0 ? model.CartCount + " in cart" : model.OrderCount.ToString();
                _ordersCount.EnableInClassList("cargo__tab-count--attention", model.PendingOrderCount > 0);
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

        /// <summary>Who can pay for this viewer's next order. Only who isn't Cargo says why, as in /tg/.</summary>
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
                _words.textEdition.placeholder = "Reason";
                _words.EnableInClassList("cargo__words--hidden", model.MayOrder || _payer == CargoPayer.Account);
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
                    .Append(':').Append(model.IsAffordable(pack, _payer)).Append(':').Append(pack.LockedTo).Append(':').Append(pack.Coupon);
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
            bool sold = CargoConsoleViewModel.IsSoldTo(pack, _payer);
            VisualElement card = new();
            card.AddToClassList("cargo__card");
            card.EnableInClassList("cargo__card--dim", !affordable || !sold);

            VisualElement info = new();
            info.AddToClassList("cargo__card-info");

            VisualElement titleRow = new();
            titleRow.AddToClassList("cargo__card-title-row");
            titleRow.Add(MakeLabel(pack.Name.ToUpperInvariant(), "font-titling", "cargo__card-name"));
            if (pack.IsLocked)
            {
                titleRow.Add(Badge(pack.LockBadge.ToUpperInvariant(), "lock"));
            }

            if (pack.Coupon > 0)
            {
                titleRow.Add(Badge($"COUPON: {pack.Coupon}% OFF", "approval"));
            }

            if (!sold)
            {
                titleRow.Add(Badge("PRIVATE PURCHASE ONLY", "approval"));
            }
            else if (!affordable)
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

            // Never off for want of money: an order is paid for when it ships.
            SteelButton order = new()
            {
                Text = _payer == CargoPayer.Account ? "Buy" : model.MayOrder ? "Order" : "Request",
                Variant = SteelButtonVariant.Blue,
                Disabled = !model.Powered || !sold,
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
                _ordersReadout.text = model.OrdersReadout;
            }

            _denyAll.Disabled = !model.Powered;
            _clearCart.Disabled = !model.Powered;
            Show(_denyAll, model.MayOrder && model.PendingOrderCount > 0);
            Show(_clearCart, model.MayOrder && model.CartCount > 0);

            StringBuilder signature = new();
            signature.Append(model.Powered).Append(model.MayOrder);
            foreach (CargoOrderViewData order in model.Orders)
            {
                signature.Append('|').Append(order.Id).Append(':').Append((int)order.State).Append(':').Append(order.DecidedBy)
                    .Append(':').Append(order.Amount);
            }

            string key = signature.ToString();
            if (key != _ordersSignature)
            {
                _ordersSignature = key;
                _orderRows.Clear();
                if (model.Orders.Count == 0)
                {
                    _orderRows.Add(MakeLabel("The cart is empty. Pick something from the Catalog.", "font-terminal", "cargo__empty"));
                }

                foreach (CargoOrderViewData order in model.Orders)
                {
                    _orderRows.Add(BuildOrderRow(order, model.Powered, model.Powered && model.MayOrder));
                }
            }
        }

        private VisualElement BuildOrderRow(CargoOrderViewData order, bool powered, bool inCharge)
        {
            VisualElement row = new();
            row.AddToClassList("cargo__row");
            row.Add(Cell("#" + order.Id, "cargo__col-id", "cargo__cell--strong"));

            VisualElement pack = new();
            pack.AddToClassList("cargo__col-pack");
            pack.Add(MakeLabel(order.Title, "font-terminal", "cargo__cell", "cargo__cell--strong"));
            pack.Add(MakeLabel(order.CostText, "font-terminal", "cargo__cell", "cargo__cell--muted"));
            if (order.Note.Length > 0)
            {
                pack.Add(MakeLabel(order.Note, "font-body", "cargo__cell"));
            }

            row.Add(pack);

            row.Add(Cell(order.OrderedBy, "cargo__col-by"));

            VisualElement stateCell = new();
            stateCell.AddToClassList("cargo__col-state");
            Label chip = MakeLabel(order.StateLabel.ToUpperInvariant(), "font-arcade", "cargo__chip", "cargo__chip--" + order.StateLabel.ToLowerInvariant().Replace(' ', '-'));
            stateCell.Add(chip);
            row.Add(stateCell);

            string decided = !string.IsNullOrEmpty(order.DecidedBy)
                ? order.DecidedBy
                : order.IsPending ? "—" : "Cargo";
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
            else if (order.HasAmount)
            {
                int id = order.Id;
                int amount = order.Amount;
                NumericStepper stepper = new() { ValueText = amount.ToString(), Typed = true, Locked = !inCharge };
                stepper.AddToClassList("cargo__amount");
                stepper.DeltaRequested += delta => SetAmount(id, amount + (int)Mathf.Clamp(delta, -CargoLedger.MaxOfAPack, CargoLedger.MaxOfAPack));
                stepper.ValueEntered += number => SetAmount(id, number);
                actions.Add(stepper);
            }
            else if (order.IsInCart && !order.IsDepartments)
            {
                int id = order.Id;
                SteelButton remove = new() { Text = "Remove", Variant = SteelButtonVariant.Danger, Disabled = !inCharge };
                remove.AddToClassList("cargo__action");
                remove.Clicked += () => SetAmount(id, 0);
                actions.Add(remove);
            }

            row.Add(actions);
            return row;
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
            }, packIndex, CargoOrderText.Write(_count, _payer == CargoPayer.Account || _model.MayOrder ? string.Empty : _words?.value ?? string.Empty));
        }

        private void StepAmount(float delta) => PickAmount(_count + (int)Mathf.Clamp(delta, -CargoLedger.MaxOfAPack, CargoLedger.MaxOfAPack));

        private void PickAmount(int amount)
        {
            _count = Mathf.Clamp(amount, 1, CargoLedger.MaxOfAPack);
            _amount.ValueText = _count.ToString();
        }

        private void SetAmount(int orderId, int amount)
        {
            if (_model is { Powered: true })
            {
                _model.SendText?.Invoke(MachineInterfaceControlIds.Cargo.SetAmount, orderId,
                    CargoOrderText.Write(Mathf.Clamp(amount, 0, CargoLedger.MaxOfAPack), string.Empty));
            }
        }

        private void SendShuttle() => Decide(MachineInterfaceControlIds.Cargo.SendShuttle, 0);

        private void ClearCart() => Decide(MachineInterfaceControlIds.Cargo.ClearCart, 0);

        private void DenyAll() => Decide(MachineInterfaceControlIds.Cargo.DenyAll, 0);

        private static SteelButton CartButton(VisualElement row, string text, SteelButtonVariant variant, Action clicked)
        {
            SteelButton button = new() { Text = text, Variant = variant };
            button.AddToClassList("cargo__action");
            button.Clicked += clicked;
            row?.Add(button);
            return button;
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
