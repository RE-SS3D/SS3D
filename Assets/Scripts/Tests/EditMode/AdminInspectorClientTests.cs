using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Admin.Inspector;
using SS3D.Systems.Tile;
using SS3D.UI.AdminInspector;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SS3D.Tests.EditMode
{
    /// <summary>The admin inspector panel's client logic (Documents/architecture/2026-12_admin-inspector.md, Phase 2).</summary>
    public sealed class AdminInspectorClientTests
    {
        private readonly List<GameObject> _made = new();
        private readonly List<ScriptableObject> _assets = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject made in _made)
            {
                if (made != null)
                {
                    Object.DestroyImmediate(made);
                }
            }

            _made.Clear();
            foreach (ScriptableObject asset in _assets)
            {
                Object.DestroyImmediate(asset);
            }

            _assets.Clear();
        }

        [Test]
        public void Here_OneChipPerRootNetworkObject_InOrder_AtMostFour()
        {
            GameObject a = Spawned("Locker(Clone)");
            GameObject aPart = new("Door");
            aPart.transform.SetParent(a.transform);
            GameObject b = Spawned("Wrench");
            GameObject c = Spawned("Floor");
            GameObject d = Spawned("Wall");
            GameObject e = Spawned("Light");
            GameObject scenery = new("Scenery");
            _made.Add(scenery);

            List<HereChip> chips = InspectHere.FromCandidates(new[] { aPart, a, b, null, scenery, c, d, e });

            CollectionAssert.AreEqual(new[] { "Locker", "Wrench", "Floor", "Wall" }, chips.Select(chip => chip.Name).ToArray(),
                "a child counts as its root, things without a network object are skipped, and the row stops at four");
            Assert.AreEqual(InspectHere.MaxChips, chips.Count);
            Assert.IsTrue(chips.All(chip => chip.Target.Kind == InspectTargetKind.Object));
            Assert.AreEqual("cube", chips[0].Icon);
        }

        [Test]
        public void History_GoesBackInOrder_SkippingRepeatsAndCappingDepth()
        {
            InspectHistory history = new();
            history.Push(default);
            Assert.IsFalse(history.CanGoBack, "nothing open is nothing to go back to");

            history.Push(InspectTarget.ForObject(1));
            history.Push(InspectTarget.ForObject(1));
            history.Push(InspectTarget.ForObject(2));
            Assert.AreEqual(2, history.Depth, "the same target twice in a row is one step");

            Assert.IsTrue(history.TryPop(out InspectTarget back));
            Assert.AreEqual(2, back.ObjectId);
            Assert.IsTrue(history.TryPop(out back));
            Assert.AreEqual(1, back.ObjectId);
            Assert.IsFalse(history.TryPop(out _));

            for (int i = 1; i <= InspectHistory.MaxDepth + 5; i++)
            {
                history.Push(InspectTarget.ForObject(i));
            }

            Assert.AreEqual(InspectHistory.MaxDepth, history.Depth);
            Assert.IsTrue(history.TryPop(out back));
            Assert.AreEqual(InspectHistory.MaxDepth + 5, back.ObjectId, "the oldest steps fall off, not the newest");
        }

        [Test]
        public void View_DrawsEveryRowType_AndRebuildsOnlyChangedSections()
        {
            AdminInspectorView view = new();
            VisualElement layer = new();
            view.Attach(layer, null);
            view.OpenAt(Vector2.zero, "Locker", "box");
            Assert.IsTrue(view.IsShown);

            InspectSnapshot snapshot = Snapshot(InspectTab.Overview, "4");
            view.Render(snapshot);
            VisualElement panel = view.Panel;
            Assert.AreEqual("Locker", panel.Q<Label>("insp-name").text);
            Assert.IsNotNull(panel.Q("insp-switch-locker.open"), "a toggle draws a switch");
            Assert.IsNotNull(panel.Q("insp-field-locker.delay"), "an editable number draws a field");
            Assert.IsNotNull(panel.Q("insp-choice-locker.mode"), "a short choice draws a segmented control");
            Assert.IsNotNull(panel.Q("insp-link-Parent"), "a link draws a chip");
            Assert.IsNotNull(panel.Q("insp-undo-locker.open"), "an edited row has its undo arrow");
            Assert.IsNotNull(panel.Q("insp-status-tag"), "the status is a tag");
            Assert.IsTrue(panel.Q(className: "insp__badge").ClassListContains("insp-cat--power"), "the badge takes its category's colour");
            Assert.IsNotNull(panel.Q(className: "insp-ref__arrow"), "a link chip ends in an arrow");
            Button heal = panel.Q<Button>("insp-action-locker.heal");
            Assert.IsTrue(heal.ClassListContains("insp-btn--primary"));
            Assert.IsNotNull(heal.Q(className: "insp-icon--medkit"), "a button draws its icon");
            Assert.AreEqual("Heal", heal.Q<Label>(className: "insp-btn__text").text);
            VisualElement foot = panel.Q("insp-foot");
            Button delete = foot.Q<Button>("insp-action-object.delete");
            Assert.IsNotNull(delete, "Delete is in the footer");
            Assert.IsTrue(delete.ClassListContains("insp-btn--danger"));
            Assert.IsTrue(foot.Q<Button>("insp-action-object.jump").ClassListContains("insp-btn--disabled"));
            Assert.IsNotNull(foot.Q(className: "insp-row__fill"), "the danger button is pushed right");

            VisualElement first = panel.Q("insp-section-Locker");
            VisualElement second = panel.Q("insp-section-Object");
            view.Render(Snapshot(InspectTab.Overview, "6"));
            Assert.AreSame(first, panel.Q("insp-section-Locker"), "an unchanged section is kept");
            Assert.AreNotSame(second, panel.Q("insp-section-Object"), "a changed section is rebuilt");
            Assert.AreEqual(2, panel.Q<ScrollView>("insp-body").contentContainer.childCount);

            InspectSnapshot log = Snapshot(InspectTab.Log, "6");
            log.Log = new[]
            {
                new InspectLogLine { Id = 7, Time = "12:01", Admin = "ckey", Text = "Delay: 4 → 6", Undo = InspectUndoState.Available },
                new InspectLogLine { Id = 5, Time = "12:00", Admin = "ckey", Text = "Open: off → on", Undo = InspectUndoState.Undone },
            };
            log.LogCount = 2;
            view.Render(log);
            Assert.IsNotNull(panel.Q("insp-log-undo-7"));
            Assert.IsNull(panel.Q("insp-log-undo-5"), "an undone line has no undo");
            Assert.AreEqual("Log 2", panel.Q<Button>("insp-tab-log").Q<Label>(className: "insp-tab__text").text);
            Assert.AreEqual("12:01", panel.Q("insp-log-7").Q<Label>(className: "insp-log__time").text);

            view.ShowGone("Locker is no longer there");
            Assert.AreEqual("Locker is no longer there", view.LineText);
            Assert.AreEqual(0, panel.Q<ScrollView>("insp-body").contentContainer.childCount);
            view.Detach();
        }

        [Test]
        public void Catalog_RanksNameStartThenWordThenContainsThenId()
        {
            InspectItemCatalog.Entry[] entries =
            {
                new("id-goggles", "Welding goggles"),
                new("id-welder", "Welder"),
                new("id-fuel", "Fuel tank"),
                new("weld-kit", "Repair kit"),
                new("id-steel", "Steel"),
            };

            List<InspectItemCatalog.Entry> hits = InspectItemCatalog.Search(entries, "wel", 6);

            CollectionAssert.AreEqual(new[] { "Welder", "Welding goggles", "Repair kit" }, hits.Select(hit => hit.Name).ToArray());
            Assert.AreEqual(1, InspectItemCatalog.Search(entries, "wel", 1).Count, "The hits are capped");
            Assert.IsEmpty(InspectItemCatalog.Search(entries, "  ", 6), "An empty query lists nothing");
            Assert.AreEqual("Fuel tank", InspectItemCatalog.Search(entries, "tank", 6).Single().Name, "A later word matches");
        }

        [Test]
        public void View_DrawsASearchAndGroupsCells()
        {
            AdminInspectorView view = new();
            view.Attach(new VisualElement(), null);
            view.OpenAt(Vector2.zero, "Toolbox", "box");
            InspectSnapshot snapshot = Snapshot(InspectTab.Overview, "4");
            snapshot.Sections = new[]
            {
                new InspectSection
                {
                    Title = "Contents",
                    Icon = "box",
                    Rows = new[]
                    {
                        new InspectRow { Type = InspectRowType.Cell, Key = "cell.5", Label = "Wrench", Hint = "wrench", Link = InspectTarget.ForObject(5) },
                        new InspectRow { Type = InspectRowType.Cell, Label = "Cable", Value = "3", Hint = "cable", Link = InspectTarget.ForObject(6) },
                        new InspectRow { Type = InspectRowType.Search, Key = "container.0.add", Label = "Add item", Min = 1, Max = 20 },
                        new InspectRow { Type = InspectRowType.Search, Key = "outfit.puton", Label = "Put on", Min = 1, Max = 1 },
                        new InspectRow { Type = InspectRowType.Action, Key = "container.0.tip", Label = "Tip out" },
                    },
                },
            };

            view.Render(snapshot);
            VisualElement panel = view.Panel;
            VisualElement cells = panel.Q(className: "insp-cells");
            Assert.IsNotNull(cells, "consecutive cells share a grid");
            Assert.AreEqual(2, cells.childCount);
            Assert.IsNotNull(panel.Q("insp-cellx-cell.5"), "a cell with a key has its ×");
            Assert.AreEqual(1, cells.Query(className: "insp-cell__x").ToList().Count, "a cell without one has none");
            Assert.AreEqual("×3", cells[1].Q<Label>(className: "insp-cell__n").text, "a stack shows its count");
            Assert.IsNotNull(panel.Q<TextField>("insp-search-container.0.add"), "a search draws its field");
            Assert.IsNotNull(panel.Q<TextField>("insp-count-container.0.add"), "with a count when it allows more than one");
            Assert.IsNull(panel.Q<TextField>("insp-count-outfit.puton"), "and none when it allows one");
            Assert.IsNotNull(panel.Q<Button>("insp-action-container.0.tip"));
            view.Detach();
        }

        private static InspectSnapshot Snapshot(InspectTab tab, string networkId) => new()
        {
            Target = InspectTarget.ForObject(3),
            Tab = tab,
            Name = "Locker",
            Subtitle = "locker_basic",
            Icon = "box",
            Category = "power",
            Status = "Locked",
            StatusTone = "warn",
            StatusIcon = "lock",
            Foot = new[]
            {
                new InspectRow { Type = InspectRowType.Action, Key = "object.jump", Label = "Jump to", Hint = "Only as a ghost", Icon = "teleport",
                    Flags = InspectRowFlags.Disabled },
                new InspectRow { Type = InspectRowType.Action, Key = "object.delete", Label = "Delete", Icon = "trash", Flags = InspectRowFlags.Danger },
            },
            Sections = new[]
            {
                new InspectSection
                {
                    Title = "Locker",
                    Icon = "box",
                    Rows = new[]
                    {
                        new InspectRow { Type = InspectRowType.Toggle, Key = "locker.open", Label = "Open", Value = "1",
                            Flags = InspectRowFlags.Editable | InspectRowFlags.Edited, UndoId = 5 },
                        new InspectRow { Type = InspectRowType.Number, Key = "locker.delay", Label = "Delay", Value = "4", Hint = "s",
                            Min = 0, Max = 60, Flags = InspectRowFlags.Editable },
                        new InspectRow { Type = InspectRowType.Choice, Key = "locker.mode", Label = "Mode", Value = "1",
                            Options = new[] { "Open", "Shut" }, Flags = InspectRowFlags.Editable },
                        new InspectRow { Type = InspectRowType.Meter, Label = "Fill", Value = "half", Fraction = 0.5f },
                    },
                },
                new InspectSection
                {
                    Title = "Object",
                    Icon = "cube",
                    Rows = new[]
                    {
                        new InspectRow { Type = InspectRowType.Text, Label = "Network id", Value = networkId },
                        new InspectRow { Type = InspectRowType.Link, Label = "Parent", Value = "Shelf", Icon = "cube", Link = InspectTarget.ForObject(9) },
                        new InspectRow { Type = InspectRowType.Action, Key = "locker.heal", Label = "Heal", Icon = "medkit", Flags = InspectRowFlags.Primary },
                    },
                },
            },
        };

        [Test]
        public void Here_EndsWithTheTileUnderTheMouse()
        {
            GameObject[] things = { Spawned("Locker"), Spawned("Wrench"), Spawned("Light"), Spawned("Wall") };

            List<HereChip> chips = InspectHere.FromCandidates(things, new TileCoord(0, 3, -2));

            CollectionAssert.AreEqual(new[] { "Locker", "Wrench", "Light", "Tile 3, -2" }, chips.Select(chip => chip.Name).ToArray(),
                "The tile comes last and keeps its place in a full row");
            Assert.AreEqual(InspectTargetKind.Tile, chips[3].Target.Kind);
            Assert.AreEqual(new Vector2Int(3, -2), chips[3].Target.Tile.Grid);
            Assert.AreEqual("hatch", chips[3].Icon);
        }

        [Test]
        public void TileCatalog_ListsOneLayersTiles_ByPaletteName()
        {
            GenericObjectSo[] assets =
            {
                Tile("TileGreyDark", TileLayer.Turf), Tile("WoodFloor", TileLayer.Turf), Tile("CableRed", TileLayer.Wire),
            };

            List<string> floors = InspectTileCatalog.Of(assets, TileLayer.Turf).Select(entry => entry.Name).ToList();
            CollectionAssert.AreEqual(new[] { "Tile Grey Dark", "Wood Floor" }, floors, "One layer's, by the palette's words");
            Assert.AreEqual(3, InspectTileCatalog.Of(assets, null).Count, "Every layer's for the Add row");
            Assert.AreEqual("CableRed", InspectTileCatalog.Of(assets, TileLayer.Wire)[0].Id, "The id is the asset name the server looks up");
        }

        private TileObjectSo Tile(string assetName, TileLayer layer)
        {
            ObjectAssetReference prefab = ScriptableObject.CreateInstance<ObjectAssetReference>();
            prefab.name = assetName;
            TileObjectSo tile = ScriptableObject.CreateInstance<TileObjectSo>();
            tile.PrefabAsset = prefab;
            tile.layer = layer;
            _assets.Add(prefab);
            _assets.Add(tile);
            return tile;
        }

        private GameObject Spawned(string name)
        {
            GameObject made = new(name);
            made.AddComponent<NetworkObject>();
            _made.Add(made);
            return made;
        }
    }
}
