using SS3D.UI.MachineInterface.Components;
using System;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Bindings
{
    public class VendingMachineBinder : IMachineInterfaceBinder
    {
        public event Action CloseRequested;

        public event Action<byte, bool> BoolControlChanged;

        public event Action<byte, float> NumericControlChanged;

        public event Action<byte, int> ActionControlChanged;

        private readonly DiegeticDeviceShell _shell;
        private readonly ConnectionStatusRow _connectionRow;
        private readonly DeviceIdentityBlock _identity;
        private readonly AtmosIdReaderRow _idReader;
        private readonly ProductGrid _productGrid;
        private readonly DispenseTray _dispenseTray;
        private readonly ActionLog _actionLog;
        private readonly VisualElement _idSection;

        public VendingMachineBinder(VisualElement root)
        {
            _shell = root.Q<DiegeticDeviceShell>("device-shell") ?? root.Q<DiegeticDeviceShell>();
            VisualElement contentRoot = _shell ?? root;

            _connectionRow = contentRoot.Q<ConnectionStatusRow>("connection-row");
            _identity = contentRoot.Q<DeviceIdentityBlock>("identity");
            _idReader = contentRoot.Q<AtmosIdReaderRow>("id-reader");
            _productGrid = contentRoot.Q<ProductGrid>("product-grid");
            _dispenseTray = contentRoot.Q<DispenseTray>("dispense-tray");
            _actionLog = contentRoot.Q<ActionLog>("action-log");
            _idSection = contentRoot.Q<VisualElement>("id-reader-section");

            if (_shell != null)
            {
                _shell.CloseClicked += HandleCloseRequested;
                if (_connectionRow != null)
                {
                    _shell.AddToHeader(_connectionRow);
                }
            }

            if (_productGrid != null)
            {
                _productGrid.ProductSelected += index =>
                    ActionControlChanged?.Invoke(MachineInterfaceControlIds.Vending.SelectProduct, index);
            }

            if (_dispenseTray != null)
            {
                _dispenseTray.TakeRequested += index =>
                    ActionControlChanged?.Invoke(MachineInterfaceControlIds.Vending.TakeTrayItem, index);
            }

            if (_idReader != null)
            {
                _idReader.ReadRequested += () =>
                    ActionControlChanged?.Invoke(MachineInterfaceControlIds.Vending.ReadId, 0);
            }
        }

        public void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not VendingInterfaceViewModel model)
            {
                return;
            }

            if (_shell != null)
            {
                _shell.ModelLabel = ModelName(model.ModelLabel);
                _shell.PowerOk = model.PowerOk;
                _shell.EnableInClassList("vending-interface--no-power", !model.PowerOk);
            }

            if (_connectionRow != null)
            {
                _connectionRow.StatusText = "Power net";
                _connectionRow.ReadoutText = model.StockedReadout;
                _connectionRow.DotTone = model.PowerOk ? StatusTone.Info : StatusTone.Danger;
            }

            if (_identity != null)
            {
                _identity.Title = model.Title;
                _identity.Subtitle = model.Subtitle;
            }

            BindIdReader(model);

            if (_productGrid != null)
            {
                _productGrid.SetProducts(model.Products, model.VendingProductIndex);
            }

            if (_dispenseTray != null)
            {
                _dispenseTray.SetTrayItems(model.TrayItems);
            }

            if (_actionLog != null)
            {
                _actionLog.SetEntries(model.ActionLog);
            }

        }

        public void Disconnect()
        {
            if (_shell != null)
            {
                _shell.CloseClicked -= HandleCloseRequested;
            }
        }

        /// <summary>The model without its description: "VND-7 · tool dispenser" shows as "VND-7".</summary>
        private static string ModelName(string modelLabel)
        {
            int end = modelLabel?.IndexOf('·') ?? -1;
            return end > 0 ? modelLabel.Substring(0, end).TrimEnd() : modelLabel;
        }

        /// <summary>The ID row's words for this viewer's state; the server decides the state.</summary>
        private void BindIdReader(VendingInterfaceViewModel model)
        {
            if (_idReader == null)
            {
                return;
            }

            bool granted = model.IdState == VendingIdState.Granted;
            bool refused = model.IdState is VendingIdState.NoCard or VendingIdState.Denied;
            _idReader.SetAccessState(model.IdState == VendingIdState.Scanning, granted, refused);

            (string status, string sub, string button) = model.IdState switch
            {
                VendingIdState.Scanning => ("Reading ID…", model.AccessNeeded, "Reading…"),
                VendingIdState.Granted => ("Unlocked", "ID accepted", "Lock"),
                VendingIdState.NoCard => ("No ID card", "Wear it or hold it", "Read ID"),
                VendingIdState.Denied => ("Access denied", model.AccessNeeded, "Read ID"),
                VendingIdState.CheckOff => ("Unlocked", "The ID check is off", "Read ID"),
                _ => ("Locked", model.AccessNeeded, "Read ID"),
            };

            // Once the ID is read, what it can spend is the headline.
            if (model.Unlocked)
            {
                bool hasAccount = model.Balance != VendingInterfaceSnapshot.NoBalance;
                (status, sub) = hasAccount ? ($"{model.Balance} cr", status) : (status, "No bank account");
            }

            _idReader.StatusText = status;
            _idReader.SubText = sub;
            _idReader.ButtonText = button;

            _idSection?.EnableInClassList("vending-id--unlocked", model.Unlocked);
            _idSection?.EnableInClassList("vending-id--refused", refused);
            _idSection?.EnableInClassList("vending-id--check-off", model.IdState == VendingIdState.CheckOff);
        }

        private void HandleCloseRequested()
        {
            CloseRequested?.Invoke();
        }
    }
}
