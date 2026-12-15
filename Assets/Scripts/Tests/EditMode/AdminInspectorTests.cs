using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Admin;
using SS3D.Systems.Admin.Inspector;
using SS3D.Systems.Electricity;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Tile;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Tests.EditMode
{
    /// <summary>The admin inspector's server core without a network (Documents/architecture/2026-12_admin-inspector.md, Phase 1).</summary>
    public sealed class AdminInspectorTests
    {
        private const BindingFlags DeclaredFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        private GameObject _root;

        [TearDown]
        public void TearDown()
        {
            if (_root != null)
            {
                Object.DestroyImmediate(_root);
            }
        }

        // ---- The log and undo ----

        [Test]
        public void Undo_WorksAsAStackPerRow()
        {
            AdminActionLog log = new();
            AdminLogEntry first = log.RecordEdit("admin", "o:1", "Door", "door.delay", "Delay", "4", "6", 4f, true);
            AdminLogEntry second = log.RecordEdit("admin", "o:1", "Door", "door.delay", "Delay", "6", "9", 6f, true);

            Assert.IsFalse(log.CanUndo(first), "an older change waits for the newer one");
            Assert.IsTrue(log.TryUndo(second, "admin", "Delay", "9", "6"));
            Assert.IsTrue(log.CanUndo(first), "with the newer change undone, the older one is next");
            Assert.IsTrue(log.IsEdited("o:1", "door.delay"));
            Assert.IsTrue(log.TryUndo(first, "admin", "Delay", "6", "4"));
            Assert.IsFalse(log.IsEdited("o:1", "door.delay"));
        }

        [Test]
        public void Undo_RefusesUndoLinesActionsAndDoubleUndo()
        {
            AdminActionLog log = new();
            AdminLogEntry edit = log.RecordEdit("admin", "o:1", "Door", "door.delay", "Delay", "4", "6", 4f, true);
            AdminLogEntry spawn = log.RecordAction("admin", "o:1", "Crate", "item.duplicate", "Spawned crowbar");
            Assert.IsTrue(log.TryUndo(edit, "admin", "Delay", "6", "4"));
            AdminLogEntry undoLine = log.For("o:1")[0];

            Assert.AreEqual(edit.Id, undoLine.UndoOf);
            Assert.IsFalse(log.CanUndo(undoLine), "an undo can't be undone");
            Assert.IsFalse(log.CanUndo(spawn), "a spawn can't be undone");
            Assert.IsFalse(log.TryUndo(edit, "admin", "Delay", "4", "4"), "twice");
        }

        [Test]
        public void Log_KeepsLinesPerTargetNewestFirst_AndClears()
        {
            AdminActionLog log = new();
            log.RecordAction("a", "o:1", "One", "k", "first");
            log.RecordAction("a", "o:2", "Two", "k", "other");
            log.RecordAction("a", "o:1", "One", "k", "second");
            log.RecordCommand("a", "heal nearest", "Bob");

            Assert.AreEqual(new[] { "second", "first" }, log.For("o:1").Select(e => e.Text).ToArray());
            Assert.AreEqual(4, log.Entries.Count);
            log.Clear();
            Assert.AreEqual(0, log.Entries.Count);
        }

        // ---- The limiter ----

        [Test]
        public void Limiter_TakesTenASecondPerClient()
        {
            RequestLimiter limiter = new(AdminInspectorSubSystem.MaxRequestsPerSecond);
            for (int i = 0; i < limiter.MaxPerWindow; i++)
            {
                Assert.IsTrue(limiter.TryTake(7, 10.0 + i * 0.01));
            }

            Assert.IsFalse(limiter.TryTake(7, 10.5), "the eleventh in a second");
            Assert.IsTrue(limiter.TryTake(8, 10.5), "another client has its own window");
            Assert.IsTrue(limiter.TryTake(7, 11.0), "the window slid past the first");
            limiter.Forget(7);
            Assert.AreEqual(1, limiter.TrackedClients);
        }

        // ---- Values from the client ----

        [Test]
        public void TryTake_BoundsEveryValue()
        {
            InspectEdit number = new() { Type = InspectRowType.Number, Min = 0.5f, Max = 60f };
            Assert.IsTrue(number.TryTake(InspectValue.Of(500f), out object clamped));
            Assert.AreEqual(60f, clamped);
            Assert.IsFalse(number.TryTake(InspectValue.Of(float.NaN), out _));
            Assert.IsFalse(number.TryTake(InspectValue.Of(float.PositiveInfinity), out _));

            InspectEdit choice = new() { Type = InspectRowType.Choice, Options = new[] { "A", "B" } };
            Assert.IsTrue(choice.TryTake(InspectValue.Of(1), out _));
            Assert.IsFalse(choice.TryTake(InspectValue.Of(2), out _));
            Assert.IsFalse(choice.TryTake(InspectValue.Of(-1), out _));

            InspectEdit text = new() { Type = InspectRowType.Text };
            Assert.IsTrue(text.TryTake(InspectValue.Of("  " + new string('x', 300)), out object cut));
            Assert.AreEqual(InspectEdit.MaxTextLength, ((string)cut).Length);

            InspectEdit action = new() { Type = InspectRowType.Action, Run = () => "done" };
            Assert.IsFalse(action.TryTake(default, out _), "an action takes no value");
        }

        // ---- Fields and [AdminEditable] ----

        [Test]
        public void FieldPlan_ReadsSyncVarsAndBindsAdminEditable_OnAGameType()
        {
            FieldPlan[] plans = InspectorFieldReader.PlanFor(typeof(BasicPowerConsumer));
            FieldPlan status = plans.Single(p => p.Name == "_powerStatus");
            FieldPlan draw = plans.Single(p => p.Name == "_powerConsumption");

            Assert.AreEqual(FieldPlanKind.SyncVar, status.Kind);
            Assert.AreEqual(typeof(PowerStatus), status.ValueType);
            Assert.IsFalse(status.IsEditable);
            Assert.AreEqual(FieldPlanKind.Plain, draw.Kind);
            Assert.IsTrue(draw.IsEditable, draw.BindError);
        }

        [Test]
        public void AdminEditable_WithoutAMatchingSetter_ShowsReadOnly()
        {
            FieldPlan[] plans = InspectorFieldReader.PlanFor(typeof(BadBindings));
            FieldPlan missing = plans.Single(p => p.Name == "_missing");
            FieldPlan wrongType = plans.Single(p => p.Name == "_wrongType");
            FieldPlan vector = plans.Single(p => p.Name == "_vector");

            Assert.IsFalse(missing.IsEditable);
            StringAssert.Contains("NoSuchMethod", missing.BindError);
            Assert.IsFalse(wrongType.IsEditable, "the setter takes an int, the field is a float");
            Assert.IsFalse(vector.IsEditable);
            StringAssert.Contains("Vector3", vector.BindError);
        }

        [Test]
        public void Fields_ListSimpleFields_SkipOthers_AndCleanBackingFieldNames()
        {
            string[] names = InspectorFieldReader.PlanFor(typeof(Editable)).Select(p => p.Name).ToArray();

            CollectionAssert.Contains(names, "_delay");
            CollectionAssert.Contains(names, "_mode");
            CollectionAssert.Contains(names, "Label");
            CollectionAssert.Contains(names, "Auto");
            CollectionAssert.DoesNotContain(names, "_hidden", "private and not serialized");
            CollectionAssert.DoesNotContain(names, "Shared", "static");
            CollectionAssert.DoesNotContain(names, "Numbers", "not a simple type");
        }

        [Test]
        public void Fields_CapRowsPerComponentAndPerTarget()
        {
            _root = new GameObject("Wide");
            for (int i = 0; i < 8; i++)
            {
                _root.AddComponent<Wide>();
            }

            InspectSnapshot snapshot = new InspectorEngine(null).Snapshot(Subject(), InspectTab.Fields);
            InspectSection first = snapshot.Sections[0];

            Assert.AreEqual(InspectorFieldReader.MaxRowsPerComponent, first.Rows.Length);
            Assert.AreEqual(64 - InspectorFieldReader.MaxRowsPerComponent, first.Omitted);
            Assert.AreEqual(InspectorFieldReader.MaxRowsPerTarget, snapshot.Sections.Sum(s => s.Rows.Length));
            Assert.AreEqual(8 * 64, snapshot.FieldCount, "the count is of every field, shown or not");
        }

        [Test]
        public void Format_WritesValuesInvariantAndShort()
        {
            Assert.AreEqual("1.5", InspectorFieldReader.Format(1.5f));
            Assert.AreEqual("true", InspectorFieldReader.Format(true));
            Assert.AreEqual("null", InspectorFieldReader.Format(null));
            Assert.AreEqual("1, 2.5, 3", InspectorFieldReader.Format(new Vector3(1f, 2.5f, 3f)));
            Assert.AreEqual(96, InspectorFieldReader.Format(new string('y', 500)).Length);
        }

        // ---- Edits through the engine ----

        [Test]
        public void Edit_ClampsThroughTheSetter_LogsAndUndoes()
        {
            _root = new GameObject("Door");
            Editable door = _root.AddComponent<Editable>();
            InspectorEngine engine = new(null);
            string key = KeyOf(engine, "_delay");

            Assert.IsTrue(engine.TryEdit(Subject(), key, InspectValue.Of(500f), out _, out string detail), detail);
            Assert.AreEqual(60f, door.Delay, "clamped to the attribute's Max");
            Assert.AreEqual(1, door.SetterCalls, "through the setter");
            AdminLogEntry line = engine.Log.For("o:0").Single();
            Assert.AreEqual("_delay: 4 → 60", line.Text);
            Assert.IsTrue((RowOf(engine, "_delay").Flags & InspectRowFlags.Edited) != 0);
            Assert.AreEqual(line.Id, RowOf(engine, "_delay").UndoId, "the row's undo arrow names the line it reverses");

            Assert.IsTrue(engine.TryUndo(Subject(), line.Id, out _, out detail), detail);
            Assert.AreEqual(4f, door.Delay);
            Assert.IsFalse((RowOf(engine, "_delay").Flags & InspectRowFlags.Edited) != 0);
            Assert.AreEqual(0, RowOf(engine, "_delay").UndoId);
        }

        [Test]
        public void Edit_AnEnumByIndex()
        {
            _root = new GameObject("Door");
            Editable door = _root.AddComponent<Editable>();
            InspectorEngine engine = new(null);
            InspectRow row = RowOf(engine, "_mode");

            Assert.AreEqual(InspectRowType.Choice, row.Type);
            CollectionAssert.AreEqual(Enum.GetNames(typeof(Mode)), row.Options);
            Assert.IsTrue(engine.TryEdit(Subject(), row.Key, InspectValue.Of((int)Mode.Bolted), out _, out _));
            Assert.AreEqual(Mode.Bolted, door.ModeValue);
            Assert.IsFalse(engine.TryEdit(Subject(), row.Key, InspectValue.Of(9), out InspectRefusal refusal, out _));
            Assert.AreEqual(InspectRefusal.BadValue, refusal);
        }

        [Test]
        public void Edit_RefusesStaleAndReadOnlyKeys()
        {
            _root = new GameObject("Door");
            _root.AddComponent<Editable>();
            InspectorEngine engine = new(null);

            Assert.IsFalse(engine.TryEdit(Subject(), "f:9:_delay", InspectValue.Of(5f), out InspectRefusal refusal, out _));
            Assert.AreEqual(InspectRefusal.NoSuchRow, refusal);
            Assert.IsTrue(string.IsNullOrEmpty(RowOf(engine, "Label").Key), "a field without [AdminEditable] has no key");
            Assert.IsEmpty(engine.Log.Entries);
        }

        [Test]
        public void Edit_AFailingSetter_IsRefusedAndNotLogged()
        {
            _root = new GameObject("Door");
            _root.AddComponent<Throws>();
            InspectorEngine engine = new(null);

            Assert.IsFalse(engine.TryEdit(Subject(), KeyOf(engine, "_value"), InspectValue.Of(3), out InspectRefusal refusal, out _));
            Assert.AreEqual(InspectRefusal.Failed, refusal);
            Assert.IsEmpty(engine.Log.Entries);
        }

        [Test]
        public void Signature_ChangesWithAValue()
        {
            _root = new GameObject("Door");
            Editable door = _root.AddComponent<Editable>();
            InspectorEngine engine = new(null);
            int before = InspectorEngine.Signature(engine.Snapshot(Subject(), InspectTab.Fields));
            Assert.AreEqual(before, InspectorEngine.Signature(engine.Snapshot(Subject(), InspectTab.Fields)));

            door.SetDelay(9f);
            Assert.AreNotEqual(before, InspectorEngine.Signature(engine.Snapshot(Subject(), InspectTab.Fields)));
        }

        [Test]
        public void Signature_ChangesWithTheFooterAndOptions()
        {
            InspectRow jump = new() { Type = InspectRowType.Action, Key = GenericInspectorKind.JumpKey, Label = "Jump to", Flags = InspectRowFlags.Disabled };
            InspectRow choice = new() { Type = InspectRowType.Choice, Key = "k", Label = "Mode", Options = new[] { "A", "B" } };
            InspectSnapshot snapshot = new()
            {
                Name = "Door",
                Sections = new[] { new InspectSection { Title = "Door", Rows = new[] { choice } } },
                Foot = new[] { jump },
            };
            int before = InspectorEngine.Signature(snapshot);

            jump.Flags = 0;
            snapshot.Foot = new[] { jump };
            Assert.AreNotEqual(before, InspectorEngine.Signature(snapshot), "Jump to turning on is pushed");

            jump.Flags = InspectRowFlags.Disabled;
            snapshot.Foot = new[] { jump };
            choice.Options = new[] { "A", "C" };
            snapshot.Sections = new[] { new InspectSection { Title = "Door", Rows = new[] { choice } } };
            Assert.AreNotEqual(before, InspectorEngine.Signature(snapshot), "A changed option is pushed");
        }

        // ---- Who may ask ----

        [Test]
        public void Admit_RefusesANonAdmin_WithoutSpendingTheBudget()
        {
            RequestLimiter limiter = new(AdminInspectorSubSystem.MaxRequestsPerSecond);
            for (int i = 0; i < 50; i++)
            {
                Assert.AreEqual(InspectRefusal.NotAdmin, AdminInspectorSubSystem.Admit(false, limiter, 3, 10.0));
            }

            Assert.AreEqual(0, limiter.TrackedClients, "A refused non-admin leaves no history");
            for (int i = 0; i < limiter.MaxPerWindow; i++)
            {
                Assert.IsNull(AdminInspectorSubSystem.Admit(true, limiter, 3, 10.0 + i * 0.01));
            }

            Assert.AreEqual(InspectRefusal.RateLimited, AdminInspectorSubSystem.Admit(true, limiter, 3, 10.5));
            Assert.AreEqual(InspectRefusal.NotAdmin, AdminInspectorSubSystem.Admit(false, limiter, 3, 10.5), "The role is checked first");
        }

        [Test]
        public void EveryAdminEditableInTheGame_BindsToItsSetter()
        {
            int found = 0;
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                string name = assembly.GetName().Name;
                if (!name.StartsWith("SS3D", StringComparison.Ordinal) || name.StartsWith("SS3D.Tests", StringComparison.Ordinal))
                {
                    continue;
                }

                foreach (Type type in assembly.GetTypes())
                {
                    foreach (FieldInfo field in type.GetFields(DeclaredFields))
                    {
                        if (!field.IsDefined(typeof(AdminEditableAttribute), false))
                        {
                            continue;
                        }

                        found++;
                        FieldPlan plan = FieldPlan.TryCreate(field);
                        Assert.IsNotNull(plan, $"{type.Name}.{field.Name} isn't read by the inspector (public or [SerializeField], or a SyncVar)");
                        Assert.IsTrue(plan.IsEditable, $"{type.Name}.{field.Name}: {plan.BindError}");
                    }
                }
            }

            Assert.GreaterOrEqual(found, 2, "The scan finds the airlock's and the power consumer's fields");
        }

        [Test]
        public void AnIntField_WithDefaultBounds_DoesNotWrap()
        {
            _root = new GameObject("Counter");
            Counter counter = _root.AddComponent<Counter>();
            InspectorEngine engine = new(null);

            Assert.IsTrue(engine.TryEdit(Subject(), KeyOf(engine, "_count"), InspectValue.Of(float.MaxValue), out _, out string detail), detail);
            Assert.Greater(counter.Count, 0, "A huge value stays positive");
            Assert.IsTrue(engine.TryEdit(Subject(), KeyOf(engine, "_count"), InspectValue.Of(-float.MaxValue), out _, out detail), detail);
            Assert.Less(counter.Count, 0, "A huge negative value stays negative");
        }

        // ---- Kinds ----

        [Test]
        public void Search_TakesATrimmedId_AndClampsTheCount()
        {
            InspectEdit edit = new() { Key = "container.0.add", Type = InspectRowType.Search, Min = 1, Max = 20 };

            Assert.IsFalse(edit.TryTake(new InspectValue { Text = "  ", Int = 3 }, out _), "An empty id is refused");
            Assert.IsFalse(edit.TryTake(new InspectValue { Text = new string('x', InspectEdit.MaxTextLength + 1) }, out _), "So is a long one");
            Assert.IsTrue(edit.TryTake(new InspectValue { Text = " crowbar ", Int = 99 }, out object taken));
            Assert.AreEqual("crowbar", ((InspectValue)taken).Text);
            Assert.AreEqual(20, ((InspectValue)taken).Int, "The count is clamped to the row's");
            Assert.IsTrue(edit.TryTake(new InspectValue { Text = "crowbar", Int = 0 }, out taken));
            Assert.AreEqual(1, ((InspectValue)taken).Int);
        }

        [Test]
        public void Builder_SearchAndCellRows_RegisterTheirActions()
        {
            InspectBuilder builder = new(InspectTarget.ForObject(1));
            string picked = null;
            builder.Section("Contents", "box", "trade")
                .Cell("cell.5", "Wrench", 1, "wrench", InspectTarget.ForObject(5), () => "Deleted Wrench")
                .Cell(null, "Cable", 3, "cable", InspectTarget.ForObject(6), null)
                .Search("container.0.add", "Add item", 20, (id, count) => picked = id + "×" + count);

            InspectRow[] rows = builder.ToSnapshot(InspectTab.Overview, null, 0).Sections[0].Rows;
            Assert.AreEqual(InspectRowType.Cell, rows[0].Type);
            Assert.AreEqual(string.Empty, rows[0].Value, "A single item shows no count");
            Assert.AreEqual("3", rows[1].Value);
            Assert.AreEqual(string.Empty, rows[1].Key, "A cell without a remove has no key");
            Assert.AreEqual(20f, rows[2].Max);
            Assert.IsTrue(builder.TryGetEdit("cell.5", out InspectEdit remove) && remove.IsAction && !remove.Undoable);
            Assert.IsTrue(builder.TryGetEdit("container.0.add", out InspectEdit add) && add.IsAction);
            add.RunWith(new InspectValue { Text = "crowbar", Int = 2 });
            Assert.AreEqual("crowbar×2", picked);
        }

        [Test]
        public void Builder_LayerRow_RegistersItsSwapAndItsRemove()
        {
            InspectBuilder builder = new(InspectTarget.ForTile(new TileCoord(0, 3, -2)));
            string swapped = null;
            builder.Section("Layers", "grid4", "access")
                .Layer("tile.layer.Turf.North", "Floor", "Wood Floor", InspectTarget.ForObject(9), InspectCatalogs.Tiles(TileLayer.Turf),
                    id => swapped = id, () => new InspectDone("Removed Wood Floor", () => "put back Wood Floor"))
                .Layer("tile.add", "Add", string.Empty, default, InspectCatalogs.TilePrefix, id => "Placed " + id, null);

            InspectRow[] rows = builder.ToSnapshot(InspectTab.Overview, null, 0).Sections[0].Rows;
            Assert.AreEqual(InspectRowType.Layer, rows[0].Type);
            Assert.AreEqual("tile:Turf", rows[0].Hint, "The swap searches the row's own layer");
            Assert.IsTrue(builder.TryGetEdit("tile.layer.Turf.North", out InspectEdit swap) && swap.IsAction);
            Assert.IsTrue(builder.TryGetEdit("tile.layer.Turf.North" + InspectCatalogs.RemoveSuffix, out InspectEdit remove));
            Assert.IsNotNull(remove.Run().Undo, "A removal brings its undo");
            swap.RunWith(InspectValue.Of("TileGreyDark"));
            Assert.AreEqual("TileGreyDark", swapped);
            Assert.IsFalse(builder.TryGetEdit("tile.add" + InspectCatalogs.RemoveSuffix, out _), "An empty row has no ×");
        }

        [Test]
        public void ActionUndo_RunsTheActionsOwnUndo_Once_AndARefusalKeepsIt()
        {
            AdminActionLog log = new();
            InspectorEngine engine = new(log);
            InspectTarget tile = InspectTarget.ForTile(new TileCoord(0, 3, -2));
            InspectSubject subject = new(tile, null, null, "admin");
            int ran = 0;
            bool refuse = true;
            AdminLogEntry swap = log.RecordAction("admin", tile.LogKey, "Tile 3, -2", "tile.layer.Turf.North", "Swapped Wood Floor for Grey Dark", () =>
            {
                if (refuse)
                {
                    throw new InspectRefusedException("Something else stands there now");
                }

                ran++;
                return "put back Wood Floor";
            });

            Assert.IsTrue(log.CanUndo(swap), "An action with an undo can be undone");
            Assert.IsFalse(engine.TryUndo(subject, swap.Id, out _, out string why));
            Assert.AreEqual("Something else stands there now", why, "A refused undo says why");
            Assert.IsTrue(log.CanUndo(swap), "and stays undoable");

            refuse = false;
            Assert.IsTrue(engine.TryUndo(subject, swap.Id, out _, out _), "No row is needed: the removed layer has none");
            Assert.AreEqual(1, ran);
            StringAssert.StartsWith("Undid Swapped Wood Floor for Grey Dark: put back", log.For(tile.LogKey)[0].Text);
            Assert.IsFalse(engine.TryUndo(subject, swap.Id, out _, out _), "twice");
        }

        [Test]
        public void Builder_TagRows_RemoveWithTheirOwnUndo()
        {
            InspectBuilder builder = new(InspectTarget.ForObject(4));
            builder.Section("Access", "lock", "access")
                .Tag("door.access.Security", "Security", "info", () => new InspectDone("Removed Security", () => "put back"))
                .Tag(null, "Read only", "warn", null);

            InspectRow[] rows = builder.ToSnapshot(InspectTab.Overview, null, 0).Sections[0].Rows;
            Assert.AreEqual(InspectRowType.Tag, rows[0].Type);
            Assert.AreEqual("info", rows[0].Tone);
            Assert.AreEqual(string.Empty, rows[1].Key, "A tag without a remove has no ×");
            Assert.IsTrue(builder.TryGetEdit("door.access.Security", out InspectEdit remove) && remove.IsAction);
            Assert.IsNotNull(remove.Run().Undo);
        }

        [Test]
        public void Door_AccessLevels_ResolveByName_AndTheGateTakesAnAdminsAccess()
        {
            Assert.AreEqual(AccessLevel.Engineering, DoorInspectorKind.ResolveLevel("Engineering").Level);
            Assert.Throws<InspectRefusedException>(() => DoorInspectorKind.ResolveLevel("engineering"), "Names are exact");
            Assert.Throws<InspectRefusedException>(() => DoorInspectorKind.ResolveLevel("Command, Security"), "One level at a time");
            Assert.Throws<InspectRefusedException>(() => DoorInspectorKind.ResolveLevel("4"), "By name, not number");

            GameObject made = new("Airlock");
            try
            {
                AirLockAccessGate gate = made.AddComponent<AirLockAccessGate>();
                Assert.IsFalse(gate.HasAccessOverride);
                Assert.IsTrue(gate.NeedsAll, "A room's access needs all of it");

                AccessMask both = AccessMask.FromLevels(AccessLevel.Security, AccessLevel.Engineering);
                gate.ServerSetRequiredAccess(both, false);
                Assert.AreEqual(both, gate.ResolveRequiredAccess());
                Assert.IsFalse(gate.NeedsAll, "An admin's can need any one");

                gate.ServerClearRequiredAccess();
                Assert.IsFalse(gate.HasAccessOverride);
                Assert.IsTrue(gate.NeedsAll);
                Assert.AreEqual(AccessMask.None, gate.ResolveRequiredAccess(), "Back to the door's own (none here)");
            }
            finally
            {
                Object.DestroyImmediate(made);
            }
        }

        [Test]
        public void Catalogs_NameTilesByLayer()
        {
            Assert.IsTrue(InspectCatalogs.TryParseTiles("tile:Wire", out TileLayer? wire));
            Assert.AreEqual(TileLayer.Wire, wire);
            Assert.IsTrue(InspectCatalogs.TryParseTiles(InspectCatalogs.TilePrefix, out TileLayer? any));
            Assert.IsNull(any, "tile: alone is every layer");
            Assert.IsFalse(InspectCatalogs.TryParseTiles(InspectCatalogs.Items, out _), "Empty is items");
            Assert.AreEqual("Tile 3, -2", TileInspectorKind.NameOf(new TileCoord(0, 3, -2)));
        }

        [Test]
        public void Kinds_AreTriedInOrder_WithGenericLast()
        {
            int[] orders = InspectorKinds.All.Select(k => k.Order).ToArray();
            CollectionAssert.IsOrdered(orders);
            Assert.IsInstanceOf<GenericInspectorKind>(InspectorKinds.All[InspectorKinds.All.Count - 1]);
            Assert.Less(InspectorKinds.All.ToList().FindIndex(k => k is ItemInspectorKind), InspectorKinds.All.Count - 1);
            Assert.IsInstanceOf<CharacterInspectorKind>(InspectorKinds.All[0], "Character is tried first (Decision 4)");
            Assert.IsInstanceOf<ContainerInspectorKind>(InspectorKinds.All[1], "then Container, before Item");
            Assert.IsInstanceOf<DoorInspectorKind>(InspectorKinds.All[2], "then Door");
            Assert.IsInstanceOf<TileInspectorKind>(InspectorKinds.For(new InspectSubject(InspectTarget.ForTile(new TileCoord(0, 1, 1)), null, null, "admin")),
                "A tile has no object: only the Tile kind takes it");
        }

        [Test]
        public void Generic_ShowsTheObject_AndCantDeleteASubsystemHolder()
        {
            _root = new GameObject("Thing(Clone)");
            InspectSnapshot snapshot = new InspectorEngine(null).Snapshot(Subject(), InspectTab.Overview);

            Assert.AreEqual("Thing", snapshot.Name);
            InspectRow[] rows = snapshot.Sections.Single().Rows;
            CollectionAssert.AreEqual(new[] { "Prefab", "Position", "Parent", "Network id" }, rows.Select(r => r.Label).ToArray());
            InspectRow[] foot = snapshot.Foot;
            CollectionAssert.AreEqual(new[] { "Jump to", "Delete" }, foot.Select(r => r.Label).ToArray(), "Jump to leads the footer; Delete ends it");
            InspectRow jump = foot.First();
            Assert.IsTrue((jump.Flags & InspectRowFlags.Disabled) != 0, "No ghost to move without a connection");
            Assert.AreEqual("Only as a ghost", jump.Hint);
            InspectRow delete = foot.Last();
            Assert.AreEqual(GenericInspectorKind.DeleteKey, delete.Key);
            Assert.IsTrue((delete.Flags & InspectRowFlags.Danger) != 0);
            Assert.IsTrue(GenericInspectorKind.CanDelete(_root));

            GameObject holder = new("Systems");
            holder.transform.SetParent(_root.transform);
            holder.AddComponent<FakeSubSystem>();
            InspectorEngine engine = new(null);
            Assert.IsFalse(GenericInspectorKind.CanDelete(_root), "A subsystem below the root keeps it");
            InspectRow refused = engine.Snapshot(Subject(), InspectTab.Overview).Foot.Single(r => r.Key == GenericInspectorKind.DeleteKey);
            Assert.IsTrue((refused.Flags & InspectRowFlags.Disabled) != 0, "Delete is disabled on a subsystem holder");
            Assert.AreEqual("Part of the station's systems", refused.Hint);
            Assert.IsFalse(engine.TryEdit(Subject(), GenericInspectorKind.DeleteKey, default, out InspectRefusal refusal, out _),
                "A client that sends Delete anyway is refused");
            Assert.AreEqual(InspectRefusal.NoSuchRow, refusal);
            Assert.IsTrue(_root != null && holder != null, "Nothing was deleted");
        }

        [Test]
        public void Text_PrintsRowsKeysAndEditMarks()
        {
            _root = new GameObject("Door");
            _root.AddComponent<Editable>();
            InspectorEngine engine = new(null);
            Assert.IsTrue(engine.TryEdit(Subject(), KeyOf(engine, "_delay"), InspectValue.Of(6f), out _, out _));

            string text = InspectText.Format(engine.Snapshot(Subject(), InspectTab.Fields));
            StringAssert.StartsWith("Door", text);
            StringAssert.Contains("_delay: 6 (Single) {f:1:_delay} *", text);
            StringAssert.Contains("_mode: Open", text);
        }

        private InspectSubject Subject() => new(InspectTarget.ForObject(0), _root, null, "admin");

        private InspectRow RowOf(InspectorEngine engine, string label) =>
            engine.Snapshot(Subject(), InspectTab.Fields).Sections.SelectMany(s => s.Rows).Single(r => r.Label == label);

        private string KeyOf(InspectorEngine engine, string label) => RowOf(engine, label).Key;

        public enum Mode
        {
            Open,
            Closed,
            Bolted,
        }

        private sealed class Editable : MonoBehaviour
        {
            public static int Shared;

            public string Label = "door";

            public int[] Numbers = { 1 };

            [SerializeField, AdminEditable(nameof(SetDelay), Min = 0.5f, Max = 60f)]
            private float _delay = 4f;

            [SerializeField, AdminEditable(nameof(SetMode))]
            private Mode _mode;

            private int _hidden;

            [field: SerializeField]
            public bool Auto { get; private set; }

            public float Delay => _delay;

            public Mode ModeValue => _mode;

            public int SetterCalls { get; private set; }

            public void SetDelay(float seconds)
            {
                _delay = seconds;
                SetterCalls++;
                _hidden++;
            }

            public void SetMode(Mode mode) => _mode = mode;
        }

        private sealed class Counter : MonoBehaviour
        {
            [SerializeField, AdminEditable(nameof(SetCount))]
            private int _count;

            public int Count => _count;

            public void SetCount(int count) => _count = count;
        }

        private sealed class FakeSubSystem : MonoBehaviour, ISubSystem
        {
        }

        private sealed class BadBindings : MonoBehaviour
        {
            [SerializeField, AdminEditable("NoSuchMethod")]
            private bool _missing;

            [SerializeField, AdminEditable(nameof(SetWrongType))]
            private float _wrongType;

            [SerializeField, AdminEditable(nameof(SetVector))]
            private Vector3 _vector;

            public bool Missing => _missing;

            public float WrongType => _wrongType;

            public Vector3 Vector => _vector;

            public void SetWrongType(int value) => _wrongType = value;

            public void SetVector(Vector3 value) => _vector = value;
        }

        private sealed class Throws : MonoBehaviour
        {
            [SerializeField, AdminEditable(nameof(SetValue))]
            private int _value;

            public int Value => _value;

            public void SetValue(int value) => throw new InvalidOperationException("no " + value);
        }

        private sealed class Wide : MonoBehaviour
        {
            public float F00, F01, F02, F03, F04, F05, F06, F07, F08, F09, F10, F11, F12, F13, F14, F15;
            public float F16, F17, F18, F19, F20, F21, F22, F23, F24, F25, F26, F27, F28, F29, F30, F31;
            public float F32, F33, F34, F35, F36, F37, F38, F39, F40, F41, F42, F43, F44, F45, F46, F47;
            public float F48, F49, F50, F51, F52, F53, F54, F55, F56, F57, F58, F59, F60, F61, F62, F63;
        }
    }
}
