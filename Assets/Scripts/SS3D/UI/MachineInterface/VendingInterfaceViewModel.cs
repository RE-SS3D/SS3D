using SS3D.Systems.Economy;
using System.Collections.Generic;

namespace SS3D.UI.MachineInterface
{
    public class VendingInterfaceViewModel : IMachineInterfaceViewModel
    {
        public string Title { get; set; } = "VENDOMAT";

        public string Subtitle { get; set; } = "Vending Machine";

        public string ModelLabel { get; set; } = "VND-7 · ration & sundries dispenser";

        public string ConnectionStatus { get; set; } = MachineStatusLine.Unpowered;

        public string StockedReadout { get; set; } = "0/0";

        public bool PowerOk { get; set; } = true;

        public VendingIdState IdState { get; set; }

        /// <summary>The ID this machine asks for, in words.</summary>
        public string AccessNeeded { get; set; } = "Needs a crew ID";

        /// <summary>This viewer may vend and take: their ID was accepted, or the machine stopped checking.</summary>
        public bool Unlocked => IdState is VendingIdState.Granted or VendingIdState.CheckOff;

        public int VendingProductIndex { get; set; } = -1;

        public List<VendingProductViewData> Products { get; set; } = new();

        /// <summary>The viewer's balance, or <see cref="VendingInterfaceSnapshot.NoBalance"/>.</summary>
        public int Balance { get; set; } = VendingInterfaceSnapshot.NoBalance;

        public List<VendingTrayItemViewData> TrayItems { get; set; } = new();

        public List<string> ActionLog { get; set; } = new();

        public static VendingInterfaceViewModel CreateSample()
        {
            return new VendingInterfaceViewModel
            {
                Title = "YOUTOOL VENDOMAT",
                Subtitle = "Engineering — Tool Dispenser",
                ModelLabel = "VND-7 · tool dispenser",
                ConnectionStatus = MachineStatusLine.Powered,
                StockedReadout = "7/9",
                PowerOk = true,
                IdState = VendingIdState.Granted,
                Balance = 275,
                Products = new List<VendingProductViewData>
                {
                    new() { Index = 0, Name = "Wrench", Stock = 5, Price = 50, CanSelect = true },
                    new() { Index = 1, Name = "Crowbar", Stock = 4, Price = 50, CanSelect = true },
                    new() { Index = 2, Name = "Welder", Stock = 3, Price = 50, CanSelect = true },
                    new() { Index = 3, Name = "Screwdriver", Stock = 0, Price = 50, CanSelect = false },
                    new() { Index = 4, Name = "Multitool", Stock = 4, Price = 150, Tier = VendorTier.Premium, CanSelect = true },
                    new() { Index = 5, Name = "Insulated gloves", Stock = 1, Price = 600, Tier = VendorTier.Premium, Affordable = false },
                },
                ActionLog = new List<string>
                {
                    "[07:45] Connection established — Port J1",
                },
            };
        }
    }
}
