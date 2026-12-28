using NUnit.Framework;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.UI.MachineInterface;
using System.Linq;
using UnityEngine;

namespace EditorTests
{
    /// <summary>The APC's lock works as /tg/'s: an ID swipe flips it, and locking takes the same access as unlocking.</summary>
    public sealed class ApcLockTests
    {
        private IdAccessSubSystem _idAccess;
        private GameObject _subsystemObject;
        private ApcController _apc;

        [SetUp]
        public void SetUp()
        {
            _idAccess = IdAccessTestFixtures.CreateRegisteredIdAccess(out _subsystemObject);
            _apc = new GameObject("ApcLockTest").AddComponent<ApcController>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_apc.gameObject);
            IdAccessTestFixtures.DestroyRegistered(_idAccess, _subsystemObject);
        }

        [Test]
        public void AnEngineersSwipe_Unlocks_ThenLocks()
        {
            IDCard card = IdAccessTestFixtures.CreateBoundCard(IdAccessTestFixtures.CreateEngineerRecord(_idAccess));
            HumanInventory engineer = Wearing(card, out AttachedContainer slot);

            Assert.IsTrue(_apc.ServerSwipeId(engineer));
            Assert.IsTrue(_apc.IsUnlocked);
            Assert.IsTrue(_apc.ServerSwipeId(engineer));
            Assert.IsFalse(_apc.IsUnlocked);

            IdAccessTestFixtures.DestroyObjects(engineer.gameObject, slot.gameObject, card.gameObject);
        }

        [Test]
        public void WithoutAccess_ASwipeNeitherUnlocks_NorLocks()
        {
            IDCard engineerCard = IdAccessTestFixtures.CreateBoundCard(IdAccessTestFixtures.CreateEngineerRecord(_idAccess));
            IDCard crewCard = IdAccessTestFixtures.CreateBoundCard(IdAccessTestFixtures.CreateCivilianRecord(_idAccess));
            HumanInventory engineer = Wearing(engineerCard, out AttachedContainer engineerSlot);
            HumanInventory assistant = Wearing(crewCard, out AttachedContainer crewSlot);

            Assert.IsFalse(_apc.ServerSwipeId(assistant));
            Assert.IsFalse(_apc.IsUnlocked);

            _apc.ServerSwipeId(engineer);
            Assert.IsFalse(_apc.ServerSwipeId(assistant));
            Assert.IsTrue(_apc.IsUnlocked, "it stays as the engineer left it");
            Assert.IsFalse(_apc.ServerSwipeId(null), "nobody");

            IdAccessTestFixtures.DestroyObjects(engineer.gameObject, engineerSlot.gameObject, engineerCard.gameObject,
                assistant.gameObject, crewSlot.gameObject, crewCard.gameObject);
        }

        [Test]
        public void ACardOnItsOwn_IsCheckedByItsOwnRecord()
        {
            IDCard engineerCard = IdAccessTestFixtures.CreateBoundCard(IdAccessTestFixtures.CreateEngineerRecord(_idAccess));
            IDCard crewCard = IdAccessTestFixtures.CreateBoundCard(IdAccessTestFixtures.CreateCivilianRecord(_idAccess));
            AccessMask engineering = AccessMask.FromLevels(AccessLevel.Engineering);

            Assert.IsTrue(_idAccess.CheckCard(engineerCard, engineering, null).Passed);
            Assert.IsFalse(_idAccess.CheckCard(crewCard, engineering, null).Passed);
            Assert.IsFalse(_idAccess.CheckCard(null, engineering, null).Passed);

            IdAccessTestFixtures.DestroyObjects(engineerCard.gameObject, crewCard.gameObject);
        }

        [Test]
        public void AHeldId_WinsTheClickOverThePanel_AndABareHandDoesNot()
        {
            IInteraction[] interactions = _apc.CreateTargetInteractions(null);
            int panel = interactions.OfType<OpenMachineInterfaceInteraction>().Single().Priority;
            int[] swipes = interactions.OfType<SwipeApcLockInteraction>().Select(swipe => swipe.Priority).ToArray();

            Assert.AreEqual(2, swipes.Length);
            Assert.Greater(swipes[0], panel);
            Assert.Less(swipes[1], panel);
            Assert.AreNotEqual(((IInteraction)interactions[1]).Id, ((IInteraction)interactions[2]).Id);
            Assert.IsFalse(interactions[1].CanInteract(null));
        }

        private static HumanInventory Wearing(IDCard card, out AttachedContainer slot)
        {
            slot = IdAccessTestFixtures.CreateContainer(ContainerType.Identification);
            slot.AddItem(card);
            return IdAccessTestFixtures.CreateInventory(new[] { slot });
        }
    }
}
