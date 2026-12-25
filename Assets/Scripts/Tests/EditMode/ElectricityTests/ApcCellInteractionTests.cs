using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Electricity;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.StructuralDamage;
using SS3D.Tests;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The APC's cover and the gates on every cell action: a crowbar pries it, a hand shuts it, an open cover lets the cell
    /// out and a new one in, and a dead, downed or staggered actor can do none of it (electricity.md §4).
    /// </summary>
    public class ApcCellInteractionTests
    {
        private const string ApcPath = "Assets/Content/WorldObjects/Structures/WallMounts/APC.prefab";

        private readonly List<GameObject> _objects = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _objects)
            {
                Object.DestroyImmediate(go);
            }

            _objects.Clear();
        }

        // ---------- the pure gates ----------

        [Test]
        public void ActorCanAct_NeedsAWorkingArm_NotKnockedDown_NotGettingUp_AndABodyThatCanAct()
        {
            Assert.IsTrue(PowerCellRules.ActorCanAct(armsWork: true, knockedDown: false, gettingUp: false, bodyCanAct: true));
            Assert.IsFalse(PowerCellRules.ActorCanAct(armsWork: false, knockedDown: false, gettingUp: false, bodyCanAct: true), "no arm");
            Assert.IsFalse(PowerCellRules.ActorCanAct(armsWork: true, knockedDown: true, gettingUp: false, bodyCanAct: true), "knocked down");
            Assert.IsFalse(PowerCellRules.ActorCanAct(armsWork: true, knockedDown: false, gettingUp: true, bodyCanAct: true), "getting up");
            Assert.IsFalse(PowerCellRules.ActorCanAct(armsWork: true, knockedDown: false, gettingUp: false, bodyCanAct: false), "dead, stunned or staggered");
        }

        [Test]
        public void PryCover_NeedsAClosedCover_ACrowbar_AndAnActor()
        {
            Assert.IsTrue(PowerCellRules.CanPryCover(coverOpen: false, wirePanelOpen: false, holdingCrowbar: true, actorCanAct: true));
            Assert.IsFalse(PowerCellRules.CanPryCover(coverOpen: true, wirePanelOpen: false, holdingCrowbar: true, actorCanAct: true), "already open");
            Assert.IsFalse(PowerCellRules.CanPryCover(coverOpen: false, wirePanelOpen: true, holdingCrowbar: true, actorCanAct: true), "the wire panel is open");
            Assert.IsFalse(PowerCellRules.CanPryCover(coverOpen: false, wirePanelOpen: false, holdingCrowbar: false, actorCanAct: true), "no crowbar");
            Assert.IsFalse(PowerCellRules.CanPryCover(coverOpen: false, wirePanelOpen: false, holdingCrowbar: true, actorCanAct: false));
        }

        [Test]
        public void CloseCover_NeedsAnOpenCover_NotBroken_AndACrowbarOrAnEmptyHand()
        {
            Assert.IsTrue(PowerCellRules.CanCloseCover(coverOpen: true, broken: false, crowbarOrEmptyHand: true, actorCanAct: true));
            Assert.IsFalse(PowerCellRules.CanCloseCover(coverOpen: false, broken: false, crowbarOrEmptyHand: true, actorCanAct: true), "already shut");
            Assert.IsFalse(PowerCellRules.CanCloseCover(coverOpen: true, broken: true, crowbarOrEmptyHand: true, actorCanAct: true), "a smashed cover stays off");
            Assert.IsFalse(PowerCellRules.CanCloseCover(coverOpen: true, broken: false, crowbarOrEmptyHand: false, actorCanAct: true));
            Assert.IsFalse(PowerCellRules.CanCloseCover(coverOpen: true, broken: false, crowbarOrEmptyHand: true, actorCanAct: false));
        }

        [Test]
        public void TakeCell_NeedsAReachableCell_AnEmptyHand_AndAnActor()
        {
            Assert.IsTrue(PowerCellRules.CanTakeCell(slotReleasesCell: true, handEmpty: true, actorCanAct: true));
            Assert.IsFalse(PowerCellRules.CanTakeCell(slotReleasesCell: false, handEmpty: true, actorCanAct: true), "cover shut or slot empty");
            Assert.IsFalse(PowerCellRules.CanTakeCell(slotReleasesCell: true, handEmpty: false, actorCanAct: true), "hand full");
            Assert.IsFalse(PowerCellRules.CanTakeCell(slotReleasesCell: true, handEmpty: true, actorCanAct: false));
        }

        [Test]
        public void InsertCell_NeedsAFreeSlot_APowerCell_AndAnActor()
        {
            Assert.IsTrue(PowerCellRules.CanInsertCell(slotAcceptsCell: true, cellFitsSlot: true, actorCanAct: true));
            Assert.IsFalse(PowerCellRules.CanInsertCell(slotAcceptsCell: false, cellFitsSlot: true, actorCanAct: true), "cover shut, slot taken or APC broken");
            Assert.IsFalse(PowerCellRules.CanInsertCell(slotAcceptsCell: true, cellFitsSlot: false, actorCanAct: true), "only cells fit");
            Assert.IsFalse(PowerCellRules.CanInsertCell(slotAcceptsCell: true, cellFitsSlot: true, actorCanAct: false));
        }

        // ---------- the cover ----------

        [Test]
        public void Cover_StartsShut_ThenOpensAndShuts_AndGivesTheCellOnlyWhileOpen()
        {
            (_, ApcCover cover) = NewApcWithCover();
            PrivateFields.Set(cover, "_cell", NewCell());

            Assert.IsFalse(cover.IsOpen);
            Assert.IsFalse(cover.ReleasesCell, "shut, the cell can't be reached");

            cover.ServerSetOpen(true);
            Assert.IsTrue(cover.IsOpen);
            Assert.IsTrue(cover.ReleasesCell);
            Assert.IsFalse(cover.AcceptsCell, "the slot is taken");

            cover.ServerSetOpen(false);
            Assert.IsFalse(cover.IsOpen);
            Assert.IsFalse(cover.ReleasesCell);
        }

        [Test]
        public void Cover_OnABrokenApc_ReadsOpen_OffersTheCell_AndRefusesANewOne()
        {
            GameObject root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ApcPath));
            _objects.Add(root);
            // The recipe has already put a cover on the prefab; a bare APC gets one.
            if (!root.TryGetComponent(out ApcCover cover))
            {
                cover = root.AddComponent<ApcCover>();
            }

            PrivateFields.Set(cover, "_cell", NewCell());
            BreakableDevice device = root.GetComponent<BreakableDevice>();

            Assert.IsFalse(cover.IsOpen);
            device.ServerApplyDamage(12f, StructuralDamageSource.Melee);
            device.ServerApplyDamage(12f, StructuralDamageSource.Melee);

            Assert.IsTrue(device.IsBroken);
            Assert.IsTrue(cover.IsOpen, "a smashed APC's cover is knocked off");
            Assert.IsTrue(cover.ReleasesCell, "anyone can take the cell out of a dead panel");
            Assert.IsFalse(cover.AcceptsCell, "but a dead panel takes no new one");
        }

        [Test]
        public void Cover_Examine_SaysCoverAndCell()
        {
            (_, ApcCover cover) = NewApcWithCover();

            Assert.AreEqual("Its cover is closed and the power cell is missing.", ExamineLine(cover));

            PrivateFields.Set(cover, "_cell", NewCell());
            cover.ServerSetOpen(true);
            Assert.AreEqual("Its cover is open and the power cell is installed.", ExamineLine(cover));
        }

        [Test]
        public void Cover_OffersItsInteractions_OnceEach()
        {
            (_, ApcCover cover) = NewApcWithCover();

            IInteraction[] interactions = cover.CreateTargetInteractions(null);

            Assert.AreEqual(1, Count<PryApcCoverInteraction>(interactions));
            Assert.AreEqual(2, Count<CloseApcCoverInteraction>(interactions), "with a crowbar, and with an empty hand");
            Assert.AreEqual(1, Count<TakePowerCellInteraction>(interactions));
        }

        [Test]
        public void Pry_TakesTwoSeconds_AndWinsTheClickOverThePanel()
        {
            (_, ApcCover cover) = NewApcWithCover();
            PryApcCoverInteraction pry = new(cover);

            Assert.AreEqual(2f, pry.ClientDelay);
            Assert.Greater(pry.Priority, new OpenMachineInterfaceInteraction().Priority, "a click with a crowbar means prying");
            Assert.IsFalse(pry.CanInteract(null), "nobody holds a crowbar");
        }

        [Test]
        public void Interactions_RefuseWithoutAnEvent()
        {
            (_, ApcCover cover) = NewApcWithCover();

            Assert.IsFalse(new CloseApcCoverInteraction(cover, withCrowbar: true).CanInteract(null));
            Assert.IsFalse(new CloseApcCoverInteraction(cover, withCrowbar: false).CanInteract(null));
            Assert.IsFalse(new TakePowerCellInteraction().CanInteract(null));
            Assert.IsFalse(new InsertPowerCellInteraction().CanInteract(null));
        }

        // ---------- helpers ----------

        private (ApcController, ApcCover) NewApcWithCover()
        {
            GameObject go = new("ApcWithCoverTest");
            _objects.Add(go);
            return (go.AddComponent<ApcController>(), go.AddComponent<ApcCover>());
        }

        private PowerCellItem NewCell()
        {
            GameObject go = new("PowerCellTest");
            _objects.Add(go);
            // The sums below are for 5 kWh, whatever a standard cell holds.
            PowerCellItem cell = go.AddComponent<PowerCellItem>();
            PrivateFields.Set(cell, "_maxCapacityKwh", 5f);
            return cell;
        }

        private static string ExamineLine(IExamineContentProvider provider)
        {
            List<ExamineSection> sections = new();
            provider.AppendSections(null, sections);
            Assert.AreEqual(1, sections.Count);
            return sections[0].Text;
        }

        private static int Count<T>(IInteraction[] interactions)
        {
            int count = 0;
            foreach (IInteraction interaction in interactions)
            {
                if (interaction is T)
                {
                    count++;
                }
            }

            return count;
        }
    }
}
