using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Construction;
using SS3D.Systems.Electricity;
using SS3D.Systems.Engineering;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Furniture;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Selection;
using SS3D.Systems.Tile;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SS3D.Tests
{
    /// <summary>
    /// Cable by hand (electricity.md §3, §6, §7): a coil lays it on open plating, wirecutters take it out, a multitool
    /// reads it, and a live run shocks bare hands. The run hangs off an SMES set down in the test room.
    /// </summary>
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Cable)]
    public class CableScenarios : ScenarioFixture
    {
        private static readonly Vector3 SmesCell = new(1f, 0f, -2f);
        private static readonly Vector3 Covered = new(1f, 0f, -1f);
        private static readonly Vector3 Gap = new(1f, 0f, 0f);
        private static readonly Vector3 Far = new(1f, 0f, 1f);

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        private static ElectricitySubSystem Power => SubSystems.Get<ElectricitySubSystem>();

        // Guards: a coil joins two runs across open plating and spends one length, a multitool reads the joined run, and wirecutters split it again and hand the length back, all without a shock in insulated gloves (ConstructionStep.LayCable, CableWork, CablePower, the ElectricalCable and Cables prefabs) · Not cheaper because: the cell-action RPC, the interaction pipeline, the tile map and the grid's rebuild only meet in a live round
        [UnityTest]
        public IEnumerator Coil_JoinsARun_AndCuttersSplitIt_InInsulatedGloves()
        {
            yield return BuildRun();
            Place("Cables", Far);
            WearInsulatedGloves();
            Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
            yield return WaitFor(() => CablePower.TryRead(Power, Cable(Far), out CableReading alone) && !alone.IsLive, "the far end has no power");

            yield return StandAtGap();
            Item coil = HoldNew(Items.ElectricalCable);
            int before = coil.StackCount;
            yield return Lay(Covered);
            yield return Hold(1f);
            Assert.AreEqual(before, coil.StackCount, "No cable goes under a floor tile");

            yield return Lay(Gap);
            yield return WaitFor(() => Cable(Gap) != null, "the coil lays a cable");
            Assert.AreEqual(before - 1, coil.StackCount, "Laying one spends one");
            Assert.IsFalse(ragdoll.IsKnockedDown, "The gloves take the shock");
            yield return WaitFor(() => CablePower.TryRead(Power, Cable(Far), out CableReading joined) && joined.IsLive, "the far end is joined to the SMES");
            string line = Cable(Far).GetComponent<CableWork>().ServerRead();
            StringAssert.StartsWith("Supply", line);
            StringAssert.DoesNotStartWith("Supply 0.0", line, "With no generator, the SMES is the supply");

            HoldNew(Items.Wirecutters);
            yield return Hold(0.3f);
            Run(Cable(Gap), "CutInteraction");
            yield return WaitFor(() => Cable(Gap) == null, "the cutters take it out", CableWork.CutSeconds + 3f);
            Assert.IsFalse(ragdoll.IsKnockedDown, "The gloves take that shock too");
            Assert.AreEqual("1", string.Join(", ", Coils().Select(item => item.StackCount.ToString())), "One length comes back");
            yield return WaitFor(() => CablePower.TryRead(Power, Cable(Far), out CableReading cut) && !cut.IsLive, "the far end is dead again");

            CableWork last = Cable(Far).GetComponent<CableWork>();
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            Assert.IsTrue(last.ServerCut(Body.NetworkObject, hand));
            Assert.IsFalse(last.ServerCut(Body.NetworkObject, hand), "A second cut in the same frame finds nothing to take");
        }

        // Guards: bare hands on a live run are shocked: the cut never starts, and a length laid onto it stays down (CableWork.ServerTouch, CablePower.IsLive for a cable the grid hasn't taken in) · Not cheaper because: the shock lands on a live body and the grid decides what is live
        [UnityTest]
        public IEnumerator BareHands_OnALiveRun_AreShocked()
        {
            yield return BuildRun();
            Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
            yield return StandAtGap();
            HoldNew(Items.ElectricalCable);
            yield return Hold(0.3f);
            yield return Lay(Gap);
            yield return WaitFor(() => ragdoll.IsKnockedDown, "joining a live run shocks");
            Assert.IsNotNull(Cable(Gap), "The cable stays down");

            yield return WaitFor(() => Body.GetComponent<Hands>().SelectedHand.CanUseHand, "they get up", 25f);
            yield return WaitFor(() => !ragdoll.IsKnockedDown, "they are up", 5f);
            yield return StandAtGap();
            HoldNew(Items.Wirecutters);
            yield return Hold(0.3f);
            Run(Cable(Gap), "CutInteraction");
            yield return WaitFor(() => ragdoll.IsKnockedDown, "cutting a live run shocks before the cut starts", 1f);
            yield return Hold(CableWork.CutSeconds + 0.5f);
            Assert.IsNotNull(Cable(Gap), "The shock stops the cut");
        }

        // Guards: with a coil in hand the ghost shows on open plating under the cursor, and once laid the thin cable is what the cursor picks, not the plating (ConstructionPlacementSubSystem's ghost, the Cables prefab's Selectable) · Not cheaper because: the pick is a render pass of the live camera
        [UnityTest]
        public IEnumerator Cursor_ShowsTheGhostOnPlating_ThenPicksTheCable()
        {
            yield return BuildRun();
            WearInsulatedGloves();
            yield return StandAtGap();
            HoldNew(Items.ElectricalCable);
            yield return Hold(1f);

            // As PosterScenarios: batchmode renders no camera unless asked, and the pick skips the world under the HUD.
            using System.IDisposable rendering = BatchModeCameraDriver.Render();
            VisualElement hud = SubSystems.TryGet(out UiShellSubSystem shell) && shell.TryGetLayer(UiLayer.Hud, out VisualElement layer) ? layer : null;
            StyleEnum<DisplayStyle> hudDisplay = hud != null ? hud.style.display : default;

            // As MapEditorRoomPaintScenarios: the ghost reads the current mouse in the next frame's Update, and by then the
            // machine's own mouse can be it again.
            InputSettings.EditorInputBehaviorInPlayMode behaviour = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            List<InputDevice> silenced = InputSystem.devices.Where(device => device is Mouse && device.enabled).ToList();
            silenced.ForEach(device => InputSystem.DisableDevice(device));
            Mouse mouse = InputSystem.AddDevice<Mouse>("CableScenarioMouse");
            try
            {
                if (hud != null)
                    hud.style.display = DisplayStyle.None;

                ConstructionPlacementSubSystem placement = SubSystems.Get<ConstructionPlacementSubSystem>();
                yield return PointUntil(mouse, Far, () => placement.HasGhost, "a ghost on the plating");
                Assert.IsTrue(placement.TryHandlePrimaryClick(), "The click is the ghost's");
                yield return PointUntil(mouse, Far, () => Cable(Far) != null, "the click lays it");
                Selectable cable = Cable(Far).GetComponent<Selectable>();
                yield return PointUntil(mouse, Cable(Far).GetComponent<Renderer>().bounds.center,
                    () => SubSystems.Get<SelectionSubSystem>().GetCurrentSelectable() == cable, "the cursor picks the cable");
            }
            finally
            {
                if (hud != null)
                    hud.style.display = hudDisplay;

                InputSystem.RemoveDevice(mouse);
                silenced.ForEach(device => InputSystem.EnableDevice(device));
                InputSystem.settings.editorInputBehaviorInPlayMode = behaviour;
                InputSystem.settings.backgroundBehavior = background;
            }
        }

        private static IEnumerator PointUntil(Mouse mouse, Vector3 point, System.Func<bool> done, string what)
        {
            float start = Time.time;
            while (!done())
            {
                Assert.Less(Time.time - start, 5f, $"{what}; it is on {SubSystems.Get<SelectionSubSystem>().GetCurrentSelectable()}");
                // Every frame: in a batchmode editor another mouse becomes Mouse.current again, at (0, 0).
                InputSystem.QueueStateEvent(mouse, new MouseState { position = Camera.main.WorldToScreenPoint(point) });
                InputSystem.Update();
                mouse.MakeCurrent();
                yield return null;
            }
        }

        /// <summary>A full SMES with a cable under it and one beside it, and open plating past that.</summary>
        private IEnumerator BuildRun()
        {
            ChangesRoom = true;
            // An engineer spawns with insulated gloves on and a coil in the bag.
            foreach (Item worn in GloveSlot().Items.ToList())
                worn.Delete();
            foreach (Item coil in Coils().ToList())
                coil.Delete();

            Place("SMES", SmesCell);
            Place("Cables", SmesCell);
            Place("Cables", Covered);
            foreach (Vector3 cell in new[] { Gap, Far })
                Assert.IsTrue(Tiles.Construction.TryClearTile(cell, TileLayer.Turf, Direction.North).Success, $"the floor comes up at {cell}");

            yield return WaitFor(() => CablePower.TryRead(Power, Cable(Covered), out CableReading reading) && reading.IsLive, "the SMES feeds its run");
        }

        private IEnumerator StandAtGap()
        {
            Teleport(Body, Gap + Vector3.left + (Vector3.up * Body.transform.position.y));
            Body.transform.rotation = Quaternion.LookRotation(Vector3.right);
            yield return Hold(0.5f);
            Physics.SyncTransforms();
        }

        private AttachedContainer GloveSlot()
        {
            Assert.IsTrue(Body.TryGetHumanInventory(out HumanInventory inventory));
            return inventory.Containers.First(container => container.Type == ContainerType.GloveLeft);
        }

        /// <summary>Spawned ones only: drawing an item's icon makes a short-lived copy of its own.</summary>
        private static IEnumerable<Item> Coils() => Object.FindObjectsByType<Item>(FindObjectsSortMode.None)
            .Where(item => item.IsSpawned && item.Asset != null && item.Asset.Id == Items.ElectricalCable);

        private void WearInsulatedGloves()
        {
            Assert.IsTrue(GloveSlot().AddItem(SubSystems.Get<ItemSubSystem>().SpawnItem(Items.GloveInsulated, Body.transform.position, Quaternion.identity)));
            Assert.IsTrue(Electrocution.IsInsulated(Body));
        }

        private Item HoldNew(string id)
        {
            EmptyHands(Body);
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItem(id, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(Body.GetComponent<Hands>().SelectedHand.Container.AddItem(item), $"{item.name} goes in the hand");
            return item;
        }

        private void Run(PlacedTileObject cable, string interaction)
        {
            // A shock refuses the start, which is a refusal here too; what it did is what the caller checks.
            Body.GetComponent<InteractionController>().RunInteractionForTesting(cable.gameObject, cable.transform.position + (Vector3.up * 0.05f),
                interaction, IntentType.Help);
        }

        /// <summary>The ServerRpc a click on a valid ghost sends.</summary>
        private static IEnumerator Lay(Vector3 cell)
        {
            typeof(ConstructionPlacementSubSystem).GetMethod("CmdRequestCellAction", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(SubSystems.Get<ConstructionPlacementSubSystem>(), new object[] { (byte)ConstructionStep.LayCable, TileCoord.At(cell, TileMapRegistry.StationId), null });
            yield return null;
        }

        private static PlacedTileObject Cable(Vector3 cell) =>
            Tiles.CurrentMap.TryGetTileLocation(TileLayer.Wire, cell, out ITileLocation location)
            && location.TryGetPlacedObject(out PlacedTileObject placed) && placed != null
                ? placed
                : null;

        private static void Place(string asset, Vector3 cell) =>
            Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject((TileObjectSo)Tiles.GetAsset(asset), cell, Direction.North, true, false, false, out _),
                $"{asset} places at {cell}");
    }
}
