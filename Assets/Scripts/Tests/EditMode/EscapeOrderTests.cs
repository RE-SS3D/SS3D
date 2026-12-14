using NUnit.Framework;
using SS3D.Systems.Interactions;
using SS3D.UI.StoragePanel;

namespace EditorTests
{
    /// <summary>
    /// Who takes Escape, top first (<see cref="EscapeOrder"/>), and the storage panels' close order
    /// (<see cref="LastOpenedFirst{T}"/>): Escape closes the last panel opened, one a press, and the Escape menu opens only
    /// once none is left (inventory-storage.md §6, owner 2026-12-14).
    /// </summary>
    public sealed class EscapeOrderTests
    {
        private static readonly EscapeOrder.State StorageOnly = new() { StoragePanelOpen = true };

        [Test]
        public void AnOpenStoragePanelTakesEscapeBeforeTheMenu()
        {
            Assert.IsFalse(EscapeOrder.IsTakenAbove(EscapeOrder.Taker.StoragePanel, StorageOnly), "the panel closes");
            Assert.IsTrue(EscapeOrder.IsTakenAbove(EscapeOrder.Taker.EscapeMenu, StorageOnly), "and the menu waits");
            Assert.IsFalse(EscapeOrder.IsTakenAbove(EscapeOrder.Taker.EscapeMenu, default), "with none open, the menu opens");
        }

        [Test]
        public void EverythingAboveThePanelsTakesEscapeFirst()
        {
            EscapeOrder.State[] above =
            {
                new() { StoragePanelOpen = true, TextOrDialog = true },
                new() { StoragePanelOpen = true, EscapeMenuOpen = true },
                new() { StoragePanelOpen = true, MachinePanelOpen = true },
                new() { StoragePanelOpen = true, Aiming = true },
                new() { StoragePanelOpen = true, MapEditor = true },
            };

            foreach (EscapeOrder.State state in above)
            {
                Assert.IsTrue(EscapeOrder.IsTakenAbove(EscapeOrder.Taker.StoragePanel, state), $"{Describe(state)} is above the panels");
            }
        }

        [Test]
        public void AnOpenMenuClosesItselfOverAStoragePanel()
        {
            EscapeOrder.State menuOverPanel = new() { StoragePanelOpen = true, EscapeMenuOpen = true };

            Assert.IsFalse(EscapeOrder.IsTakenAbove(EscapeOrder.Taker.EscapeMenu, menuOverPanel));
        }

        [Test]
        public void AimingOrAMachinePanelHoldsTheMenuBack()
        {
            Assert.IsTrue(EscapeOrder.IsTakenAbove(EscapeOrder.Taker.EscapeMenu, new EscapeOrder.State { Aiming = true }));
            Assert.IsTrue(EscapeOrder.IsTakenAbove(EscapeOrder.Taker.EscapeMenu, new EscapeOrder.State { MachinePanelOpen = true }));
            Assert.IsTrue(EscapeOrder.IsTakenAbove(EscapeOrder.Taker.EscapeMenu, new EscapeOrder.State { MapEditor = true }));
        }

        [Test]
        public void AMachinePanelGivesWayOnlyToTextDialogsAndTheMenu()
        {
            Assert.IsTrue(EscapeOrder.IsTakenAbove(EscapeOrder.Taker.MachinePanel, new EscapeOrder.State { TextOrDialog = true }));
            Assert.IsTrue(EscapeOrder.IsTakenAbove(EscapeOrder.Taker.MachinePanel, new EscapeOrder.State { EscapeMenuOpen = true }));
            Assert.IsFalse(EscapeOrder.IsTakenAbove(EscapeOrder.Taker.MachinePanel, new EscapeOrder.State { StoragePanelOpen = true }),
                "a storage panel under it waits");
        }

        [Test]
        public void ThePanelOpenedLastClosesFirst_OnePerPress()
        {
            LastOpenedFirst<string> order = new();
            order.Opened("backpack");
            order.Opened("box");
            order.Opened("belt");
            order.Opened("backpack");

            Assert.IsTrue(order.TryTakeLast(_ => true, out string first));
            Assert.AreEqual("backpack", first, "opening it again made it the last opened");
            Assert.IsTrue(order.TryTakeLast(_ => true, out string second));
            Assert.AreEqual("belt", second);
            Assert.AreEqual(1, order.Count, "one a press");
        }

        [Test]
        public void APanelClosedSomeOtherWayIsSkipped()
        {
            LastOpenedFirst<string> order = new();
            order.Opened("box");
            order.Opened("belt");

            Assert.IsTrue(order.TryTakeLast(name => name != "belt", out string taken));
            Assert.AreEqual("box", taken, "the belt was closed with its button");
            Assert.IsFalse(order.TryTakeLast(_ => true, out _), "nothing is left");
        }

        [Test]
        public void PruneForgetsClosedPanels()
        {
            LastOpenedFirst<string> order = new();
            order.Opened("box");
            order.Opened("belt");

            order.Prune(name => name == "box");

            Assert.AreEqual(1, order.Count);
        }

        private static string Describe(EscapeOrder.State state) =>
            state.TextOrDialog ? "a text field or dialog"
            : state.EscapeMenuOpen ? "the Escape menu"
            : state.MachinePanelOpen ? "a machine panel"
            : state.Aiming ? "a drop, throw mode or an armed interaction"
            : "the map editor";
    }
}
