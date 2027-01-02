using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using NUnit.Framework;
using SS3D.Data.Persistence;
using SS3D.Systems;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Computers;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Tests;
using SS3D.UI.MachineInterface;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace EditorTests
{
    /// <summary>
    /// A PDA has slots for a card, a pen, a power cell and a data disk, and is not storage (pda.md §2). The prefab checks cover every PDA; the
    /// moves run on a real prefab off the network, out of and back into a locker.
    /// </summary>
    public class DeviceSlotTests
    {
        private const string Items = "Assets/Content/WorldObjects/Items/";
        private const string Pdas = Items + "Functional/Generic/Identification/";
        private const string Paper = Items + "Functional/Generic/Paper/";
        private const string Medipen = Items + "Consumable/Chemical/Medications/EpinephrineMedipen.prefab";

        private readonly List<GameObject> _objects = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _objects.Where(go => go != null))
            {
                Object.DestroyImmediate(go);
            }

            _objects.Clear();
        }

        [Test]
        public void EveryPda_HasFourSlots_AndIsNotStorage()
        {
            foreach (GameObject prefab in PdaPrefabs().Select(prefab => Spawn(DB.GetAssetPath(prefab))))
            {
                Assert.IsTrue(prefab.TryGetComponent(out DeviceSlots device), prefab.name + " has slots");
                Assert.IsFalse(ItemStorage.TryGetStorageOn(prefab.GetComponent<Item>(), out _), prefab.name + " offers no panel");
                Assert.IsEmpty(prefab.GetComponentsInChildren<ContainerInteractive>(true), prefab.name + " can't be opened or stored in");
                Assert.AreSame(prefab.GetComponent<AttachedContainer>(), device.Slot(DeviceSlotKind.Card), prefab.name + ": the card is where PDA reads it");
                foreach (DeviceSlotKind kind in new[] { DeviceSlotKind.Card, DeviceSlotKind.Pen, DeviceSlotKind.Cell, DeviceSlotKind.Disk })
                {
                    AttachedContainer slot = device.Slot(kind);
                    Assert.IsNotNull(slot, $"{prefab.name} {kind}");
                    Assert.AreEqual(Vector2Int.one, slot.Size, $"{prefab.name} {kind}");
                    Assert.IsTrue(ItemStorage.IsShut(slot), $"{prefab.name} {kind}: the inventory's commands stay out");
                    // A saved pen or cell would come back beside the one packed at spawn.
                    Assert.AreEqual(kind == DeviceSlotKind.Card, string.IsNullOrEmpty(((IPersistentSetup)slot).SetupKey) == false,
                        $"{prefab.name} {kind}: only the card is saved with the map");
                }

                CollectionAssert.AreEquivalent(prefab.GetComponentsInChildren<NetworkBehaviour>(true),
                    prefab.GetComponent<NetworkObject>().NetworkBehaviours, prefab.name + ": the network list matches the components");
            }
        }

        [Test]
        public void EmptySlots_TakeTheirOwnKind()
        {
            DeviceSlots pda = Pda();
            AttachedContainer locker = Locker();
            Item card = Put(locker, Pdas + "IDCard.prefab");
            Item pen = Put(locker, Paper + "PenBlue.prefab");
            Item cell = Put(locker, Find("PowerCell"));
            Item disk = Put(locker, Find("DataDisk"));

            Assert.IsTrue(pda.ServerInsert(disk, null));
            Assert.IsTrue(pda.ServerInsert(card, null));
            Assert.IsTrue(pda.ServerInsert(pen, null));
            Assert.IsTrue(pda.ServerInsert(cell, null));

            Assert.AreSame(card, pda.ItemIn(DeviceSlotKind.Card));
            Assert.AreSame(card, pda.GetComponent<PDA>().GetInsertedIdCard());
            Assert.AreSame(pen, pda.ItemIn(DeviceSlotKind.Pen));
            Assert.AreSame(cell, pda.Cell.GetComponent<Item>());
            Assert.AreSame(disk, pda.Disk.GetComponent<Item>());
            Assert.AreEqual(0, locker.ItemCount);
        }

        [Test]
        public void AFullCardPenOrDiskSlot_SwapsBackToWhereTheNewOneWas()
        {
            DeviceSlots pda = Pda();
            AttachedContainer locker = Locker();
            foreach ((string first, string second) in new[]
            {
                (Pdas + "IDCard.prefab", Pdas + "IDCard.prefab"), (Paper + "PenBlack.prefab", Medipen),
                (Find("DataDisk"), Find("DataDiskCargo")),
            })
            {
                Item old = Put(locker, first);
                Assert.IsTrue(pda.ServerInsert(old, null));
                Item incoming = Put(locker, second);
                Vector2Int place = locker.PositionOf(incoming);

                Assert.IsTrue(pda.ServerInsert(incoming, null), second);

                Assert.AreSame(incoming, SingleSlotOps.ItemIn<Item>(incoming.Container));
                Assert.AreNotSame(locker, incoming.Container);
                Assert.AreSame(locker, old.Container, "the old one is back in the locker");
                Assert.AreEqual(place, locker.PositionOf(old));
            }
        }

        [Test]
        public void ASecondCell_AMegacell_AndATool_StayOut()
        {
            DeviceSlots pda = Pda();
            AttachedContainer locker = Locker();
            Item cell = Put(locker, Find("PowerCell"));
            Assert.IsTrue(pda.TakesDrop(cell));
            Assert.IsTrue(pda.ServerInsert(cell, null));
            Item spare = Put(locker, Find("PowerCell"));
            Item mega = Put(locker, Find("Megacell"));
            Item crowbar = Put(locker, Find("Crowbar"));

            foreach (Item refused in new[] { spare, mega, crowbar, pda.Item })
            {
                Assert.IsFalse(pda.TakesDrop(refused), refused.name);
                Assert.IsFalse(pda.ServerInsert(refused, null), refused.name);
            }

            Assert.AreSame(cell, pda.Cell.GetComponent<Item>());
            Assert.AreSame(locker, spare.Container);
            Assert.AreSame(locker, mega.Container);
            Assert.AreSame(locker, crowbar.Container);
        }

        [TestCase("DataDisk", 16, "")]
        [TestCase("DataDiskChiefEngineer", 32, "atmos supermatter")]
        [TestCase("DataDiskCargo", 16, "orders")]
        public void ADisk_HoldsItsAppsAndHasRoom(string name, int capacity, string apps)
        {
            DataDisk disk = Spawn(Find(name)).GetComponent<DataDisk>();
            Assert.AreEqual(capacity, disk.Storage.Capacity);
            Assert.AreEqual(apps, string.Join(" ", disk.Storage.Apps.Select(app => app.Id).OrderBy(id => id)));
            Assert.IsEmpty(disk.GetComponents<Component>().Where(part => part.GetType().Name == "StationBound"), "it may leave the station");
        }

        [Test]
        public void AStationComputer_HasACardAndADiskSlot_AndNothingElse()
        {
            GameObject computer = Spawn(Find("StationComputer"));
            DeviceSlots device = computer.GetComponent<DeviceSlots>();
            Assert.IsNotNull(device.Slot(DeviceSlotKind.Card));
            Assert.IsNotNull(device.Slot(DeviceSlotKind.Disk));
            Assert.IsNull(device.Slot(DeviceSlotKind.Pen));
            Assert.IsNull(device.Slot(DeviceSlotKind.Cell));
            Assert.IsEmpty(computer.GetComponentsInChildren<ContainerInteractive>(true));
            CollectionAssert.AreEquivalent(computer.GetComponentsInChildren<NetworkBehaviour>(true), computer.GetComponent<NetworkObject>().NetworkBehaviours);

            AttachedContainer locker = Locker();
            Item card = Put(locker, Pdas + "IDCard.prefab");
            Item disk = Put(locker, Find("DataDisk"));
            Assert.IsTrue(device.ServerInsert(card, null));
            Assert.IsTrue(device.ServerInsert(disk, null));
            Assert.IsFalse(device.ServerInsert(Put(locker, Find("PowerCell")), null), "it runs on the room's power");
            Assert.IsFalse(device.ServerInsert(Put(locker, Paper + "PenBlue.prefab"), null));
            Assert.AreSame(card, computer.GetComponent<ComputerDevice>().Card);
            Assert.Greater(new InsertIntoDeviceInteraction(device).Priority, new OpenMachineInterfaceInteraction().Priority, "a click with a disk puts it in");
        }

        // The slots used to be found as storage of last resort: a sheet of paper could be stored in a baton's cell slot, and the
        // HUD drew an open button on it.
        [Test]
        public void OnlyInteractiveContainers_CountAsStorage()
        {
            foreach (string name in new[] { "StunBaton", "PaperBin", "PaperBundle", "Clipboard" })
            {
                Assert.IsFalse(ItemStorage.TryGetStorageOn(Spawn(Find(name)).GetComponent<Item>(), out _), name);
            }

            Assert.IsTrue(ItemStorage.TryGetStorageOn(Spawn(Find("Backpack")).GetComponent<Item>(), out _), "a backpack");
        }

        [Test]
        public void EverySlotMessage_HasEnglish()
        {
            foreach (string key in new[]
            {
                ActionMessageKeys.DeviceInserted, ActionMessageKeys.DeviceSwapped, ActionMessageKeys.DeviceTakenOut,
                ActionMessageKeys.DeviceCellRemoved, ActionMessageKeys.DeviceNoFit, ActionMessageKeys.DeviceCellFull,
                ActionMessageKeys.DeviceCellTooBig,
            })
            {
                Assert.IsNotNull(ActionMessageKeys.EnglishFor(key), key);
            }
        }

        private static List<GameObject> PdaPrefabs()
        {
            List<GameObject> prefabs = DB.FindAssets("t:Prefab", new[] { Pdas.TrimEnd('/') })
                .Select(guid => DB.LoadAssetAtPath<GameObject>(DB.GUIDToAssetPath(guid)))
                .Where(prefab => prefab.TryGetComponent(out PDA _)).ToList();
            Assert.Greater(prefabs.Count, 20);
            return prefabs;
        }

        private static string Find(string name)
        {
            string path = DB.FindAssets($"{name} t:Prefab", new[] { "Assets/Content/WorldObjects" }).Select(DB.GUIDToAssetPath)
                .SingleOrDefault(candidate => System.IO.Path.GetFileNameWithoutExtension(candidate) == name);
            Assert.IsNotNull(path, name);
            return path;
        }

        private DeviceSlots Pda() => Spawn(Pdas + "PDA.prefab").GetComponent<DeviceSlots>();

        private AttachedContainer Locker()
        {
            GameObject go = new("Locker");
            _objects.Add(go);
            AttachedContainer locker = go.AddComponent<AttachedContainer>();
            locker.Init(new Vector2Int(4, 4), null);
            return locker;
        }

        private Item Put(AttachedContainer container, string path)
        {
            Item item = Spawn(path).GetComponent<Item>();
            Assert.IsTrue(container.AddItem(item), path);
            return item;
        }

        /// <summary>A copy with its traits filled in, as a server does when it starts one: the slots' filters read them.</summary>
        private GameObject Spawn(string path)
        {
            GameObject prefab = DB.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, path);
            GameObject go = Object.Instantiate(prefab);
            _objects.Add(go);
            if (go.TryGetComponent(out Item item))
            {
                SyncList<Trait> traits = (SyncList<Trait>)PrivateFields.Get(item, "_traits");
                traits.Collection.AddRange((List<Trait>)PrivateFields.Get(item, "_startingTraits"));
            }

            return go;
        }
    }
}
