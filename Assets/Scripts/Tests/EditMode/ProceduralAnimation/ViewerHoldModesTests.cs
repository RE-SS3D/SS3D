using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The Item holds mode's situations (<see cref="ViewerHoldModes"/>): which mode and stance an item gets by default in
    /// Help and in Harm, how a gun's hands are overridden, and what the game says about the modes it only offers in one
    /// intent; and the per-item picks that sit on those defaults (<see cref="ViewerHoldEdit"/>).
    /// </summary>
    public class ViewerHoldModesTests
    {
        private readonly List<GameObject> _spawned = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _spawned)
            {
                Object.DestroyImmediate(go);
            }

            _spawned.Clear();
        }

        // Defaults

        [TestCase(ViewerItemKind.Melee, ViewerHoldIntent.Help, ViewerHoldMode.Carry)]
        [TestCase(ViewerItemKind.Melee, ViewerHoldIntent.Harm, ViewerHoldMode.Carry)]
        [TestCase(ViewerItemKind.Rifle, ViewerHoldIntent.Help, ViewerHoldMode.Carry)]
        [TestCase(ViewerItemKind.Rifle, ViewerHoldIntent.Harm, ViewerHoldMode.Aim)]
        [TestCase(ViewerItemKind.Pistol, ViewerHoldIntent.Harm, ViewerHoldMode.Aim)]
        public void DefaultMode_AGunIsAimedInHarm_EverythingElseIsCarried(ViewerItemKind kind, ViewerHoldIntent intent, ViewerHoldMode expected)
        {
            Assert.AreEqual(expected, ViewerHoldModes.DefaultMode(kind, intent));
        }

        [Test]
        public void CanAim_OnlyAGun()
        {
            Assert.IsFalse(ViewerHoldModes.CanAim(ViewerItemKind.Melee));
            Assert.IsTrue(ViewerHoldModes.CanAim(ViewerItemKind.Rifle));
            Assert.IsTrue(ViewerHoldModes.CanAim(ViewerItemKind.Pistol));
        }

        [TestCase(ViewerItemKind.Rifle, ViewerHoldWield.One, true)]
        [TestCase(ViewerItemKind.Pistol, ViewerHoldWield.One, true)]
        [TestCase(ViewerItemKind.Rifle, ViewerHoldWield.Two, false)]
        [TestCase(ViewerItemKind.Pistol, ViewerHoldWield.Two, false)]
        [TestCase(ViewerItemKind.Melee, ViewerHoldWield.One, false)]
        public void OneHandedAim_AnyGunTheTesterPutInOneHand_PistolsAndTheRestAlike(ViewerItemKind kind, ViewerHoldWield wield, bool expected)
        {
            Assert.AreEqual(expected, ViewerHoldModes.OneHandedAim(kind, wield));
        }

        [Test]
        public void SituationOf_AGunFromTheHipHasASituationOfItsOwn()
        {
            Assert.AreEqual(HeldItemSituation.Aim, ViewerHoldModes.SituationOf(ViewerHoldContext.Combat));
            Assert.AreEqual(HeldItemSituation.AimOneHanded, ViewerHoldModes.SituationOf(ViewerHoldContext.Combat, true));
            Assert.AreEqual(HeldItemSituation.Point, ViewerHoldModes.SituationOf(ViewerHoldContext.Point, true), "only a combat hold has a hip");
        }

        // Stance

        [Test]
        public void StanceFor_HelpCarriesPeacefully_HarmTakesTheStanceOfTheItem()
        {
            Assert.AreEqual(ViewerStance.Peaceful, ViewerHoldModes.StanceFor(ViewerItemKind.Melee, ViewerHoldIntent.Help, ViewerHoldMode.Carry, ViewerHoldWield.Two));
            Assert.AreEqual(ViewerStance.Peaceful, ViewerHoldModes.StanceFor(ViewerItemKind.Rifle, ViewerHoldIntent.Help, ViewerHoldMode.Carry, ViewerHoldWield.Two));
            Assert.AreEqual(ViewerStance.Melee, ViewerHoldModes.StanceFor(ViewerItemKind.Melee, ViewerHoldIntent.Harm, ViewerHoldMode.Carry, ViewerHoldWield.Two));
            Assert.AreEqual(ViewerStance.Rifle, ViewerHoldModes.StanceFor(ViewerItemKind.Rifle, ViewerHoldIntent.Harm, ViewerHoldMode.Aim, ViewerHoldWield.Two));
            Assert.AreEqual(ViewerStance.Pistol, ViewerHoldModes.StanceFor(ViewerItemKind.Pistol, ViewerHoldIntent.Harm, ViewerHoldMode.Aim, ViewerHoldWield.Two));
        }

        [Test]
        public void AnAimedTool_IsCarriedAsAnyItem_AndTakesItsGunStanceOnlyAimed()
        {
            // The rapid pipe dispenser: the game holds it as a gun only while it is aimed.
            Assert.AreEqual(ViewerHoldMode.Carry, ViewerHoldModes.DefaultMode(ViewerItemKind.Pistol, ViewerHoldIntent.Harm, true));
            Assert.AreEqual(ViewerStance.Melee, ViewerHoldModes.StanceFor(ViewerItemKind.Pistol, ViewerHoldIntent.Harm, ViewerHoldMode.Carry, ViewerHoldWield.One, true));
            Assert.AreEqual(ViewerStance.Peaceful, ViewerHoldModes.StanceFor(ViewerItemKind.Rifle, ViewerHoldIntent.Help, ViewerHoldMode.Carry, ViewerHoldWield.One, true));
            Assert.AreEqual(ViewerStance.Pistol, ViewerHoldModes.StanceFor(ViewerItemKind.Pistol, ViewerHoldIntent.Harm, ViewerHoldMode.Aim, ViewerHoldWield.One, true));
            Assert.AreEqual(ViewerStance.Rifle, ViewerHoldModes.StanceFor(ViewerItemKind.Rifle, ViewerHoldIntent.Help, ViewerHoldMode.Aim, ViewerHoldWield.One, true));
        }

        [Test]
        public void StanceFor_AimingAGunInHelpStillRaisesIt()
        {
            Assert.AreEqual(ViewerStance.Rifle, ViewerHoldModes.StanceFor(ViewerItemKind.Rifle, ViewerHoldIntent.Help, ViewerHoldMode.Aim, ViewerHoldWield.Two));
        }

        [Test]
        public void StanceFor_AGunKeepsItsOwnKindsStanceInOneHandAndInTwo()
        {
            // A pistol is never shouldered: two hands on it is the pistol held out.
            Assert.AreEqual(ViewerStance.Pistol, ViewerHoldModes.StanceFor(ViewerItemKind.Pistol, ViewerHoldIntent.Harm, ViewerHoldMode.Aim, ViewerHoldWield.Two));
            Assert.AreEqual(ViewerStance.Rifle, ViewerHoldModes.StanceFor(ViewerItemKind.Rifle, ViewerHoldIntent.Harm, ViewerHoldMode.Aim, ViewerHoldWield.Two));
            // From the hip the rifle stays a rifle (the combat state says it is in one hand); a pistol stays a pistol.
            Assert.AreEqual(ViewerStance.Rifle, ViewerHoldModes.StanceFor(ViewerItemKind.Rifle, ViewerHoldIntent.Harm, ViewerHoldMode.Aim, ViewerHoldWield.One));
            Assert.AreEqual(ViewerStance.Pistol, ViewerHoldModes.StanceFor(ViewerItemKind.Pistol, ViewerHoldIntent.Harm, ViewerHoldMode.Aim, ViewerHoldWield.One));
        }

        [Test]
        public void StanceFor_ThrowingAndPointingKeepTheIntentsStance()
        {
            Assert.AreEqual(ViewerStance.Peaceful, ViewerHoldModes.StanceFor(ViewerItemKind.Melee, ViewerHoldIntent.Help, ViewerHoldMode.Throw, ViewerHoldWield.Two));
            Assert.AreEqual(ViewerStance.Peaceful, ViewerHoldModes.StanceFor(ViewerItemKind.Melee, ViewerHoldIntent.Help, ViewerHoldMode.Point, ViewerHoldWield.Two));
            Assert.AreEqual(ViewerStance.Melee, ViewerHoldModes.StanceFor(ViewerItemKind.Melee, ViewerHoldIntent.Harm, ViewerHoldMode.Throw, ViewerHoldWield.Two));
        }

        [Test]
        public void StanceFor_AnItemThatIsNotAGunCannotBeAimed_SoItStaysWhereTheIntentPutsIt()
        {
            Assert.AreEqual(ViewerStance.Peaceful, ViewerHoldModes.StanceFor(ViewerItemKind.Melee, ViewerHoldIntent.Help, ViewerHoldMode.Aim, ViewerHoldWield.Two));
            Assert.AreEqual(ViewerStance.Melee, ViewerHoldModes.StanceFor(ViewerItemKind.Melee, ViewerHoldIntent.Harm, ViewerHoldMode.Aim, ViewerHoldWield.Two));
        }

        // What the game does

        [Test]
        public void GameNote_SaysWhenTheGameOffersAModeInTheOtherIntentOnly()
        {
            Assert.IsNotNull(ViewerHoldModes.GameNote(ViewerHoldIntent.Help, ViewerHoldMode.Aim));
            Assert.IsNotNull(ViewerHoldModes.GameNote(ViewerHoldIntent.Harm, ViewerHoldMode.Point));
            Assert.IsNull(ViewerHoldModes.GameNote(ViewerHoldIntent.Harm, ViewerHoldMode.Aim));
            Assert.IsNull(ViewerHoldModes.GameNote(ViewerHoldIntent.Help, ViewerHoldMode.Point));
            Assert.IsNull(ViewerHoldModes.GameNote(ViewerHoldIntent.Help, ViewerHoldMode.Throw));
            Assert.IsNull(ViewerHoldModes.GameNote(ViewerHoldIntent.Harm, ViewerHoldMode.Throw));
        }

        [Test]
        public void ActionLabel_NamesWhatTheModeDoes()
        {
            Assert.AreEqual("FIRE", ViewerHoldModes.ActionLabel(ViewerItemKind.Rifle, ViewerHoldIntent.Harm, ViewerHoldMode.Aim));
            Assert.AreEqual("THROW", ViewerHoldModes.ActionLabel(ViewerItemKind.Melee, ViewerHoldIntent.Help, ViewerHoldMode.Throw));
            Assert.AreEqual("SWING", ViewerHoldModes.ActionLabel(ViewerItemKind.Melee, ViewerHoldIntent.Harm, ViewerHoldMode.Carry));
            Assert.IsNull(ViewerHoldModes.ActionLabel(ViewerItemKind.Melee, ViewerHoldIntent.Help, ViewerHoldMode.Carry));
            Assert.IsNull(ViewerHoldModes.ActionLabel(ViewerItemKind.Melee, ViewerHoldIntent.Help, ViewerHoldMode.Point));
        }

        // The per-item picks

        [Test]
        public void Edit_ModeIsTheDefaultUntilPicked_AndPickingTheDefaultClearsThePick()
        {
            ViewerHoldEdit edit = CreateEdit();

            Assert.AreEqual(ViewerHoldMode.Carry, edit.ModeFor(ViewerHoldIntent.Harm));
            Assert.IsTrue(edit.ModeIsDefault(ViewerHoldIntent.Harm));

            edit.SetMode(ViewerHoldIntent.Harm, ViewerHoldMode.Throw);

            Assert.AreEqual(ViewerHoldMode.Throw, edit.ModeFor(ViewerHoldIntent.Harm));
            Assert.IsFalse(edit.ModeIsDefault(ViewerHoldIntent.Harm));
            Assert.AreEqual(ViewerHoldMode.Carry, edit.ModeFor(ViewerHoldIntent.Help), "the other intent keeps its own mode");

            edit.SetMode(ViewerHoldIntent.Harm, ViewerHoldMode.Carry);

            Assert.IsTrue(edit.ModeIsDefault(ViewerHoldIntent.Harm));
        }

        [Test]
        public void Edit_ResetModes_GoesBackToTheDefaults_AndIsNotAnUnsavedEdit()
        {
            ViewerHoldEdit edit = CreateEdit();
            edit.SetMode(ViewerHoldIntent.Help, ViewerHoldMode.Point);
            edit.Wield = ViewerHoldWield.One;

            Assert.IsFalse(edit.Dirty, "modes are the tester's picks, not part of what is saved into the prefab");

            edit.ResetModes();

            Assert.IsTrue(edit.ModeIsDefault(ViewerHoldIntent.Help));
            Assert.AreEqual(ViewerHoldWield.Two, edit.Wield);
        }

        [Test]
        public void Edit_KindIsMeleeForAnItemWithNoGun()
        {
            Assert.AreEqual(ViewerItemKind.Melee, CreateEdit().Kind);
        }

        // Compare: what the saved hold is

        [Test]
        public void Edit_SavedGrip_StaysWhatThePrefabHadWhileTheLiveGripMoves()
        {
            ViewerHoldEdit edit = CreateEdit(new Vector3(0.1f, 0.2f, 0.3f));
            ItemGrip saved = edit.Right;

            edit.SetGrip(false, new ItemGrip(saved.Position + new Vector3(0.05f, 0f, 0f), saved.Rotation));

            Assert.IsFalse(edit.GripOf(false).Same(saved));
            Assert.IsTrue(edit.SavedGripOf(false).Same(saved));
            Assert.IsTrue(edit.SavedGripOf(true).Same(saved.Mirrored()), "the left hand's saved grip is the saved right one mirrored");
        }

        [Test]
        public void Edit_SavedStyle_IsTheOneTheItemHadBeforeThePick()
        {
            ViewerHoldEdit edit = CreateEdit();
            HoldStyleAssert(edit);
        }

        private static void HoldStyleAssert(ViewerHoldEdit edit)
        {
            HoldStyle before = edit.SavedResolvedStyle;
            edit.OwnStyle = before == HoldStyle.Soda
                ? HoldStyle.Platter
                : HoldStyle.Soda;

            Assert.AreNotEqual(before, edit.ResolvedStyle);
            Assert.AreEqual(before, edit.SavedResolvedStyle, "the saved hold does not follow the pick");
        }

        private ViewerHoldEdit CreateEdit(Vector3? grip = null)
        {
            GameObject go = new("ModeItem");
            _spawned.Add(go);
            Item item = go.AddComponent<Item>();
            item.Init("ModeItem", 1f, new List<Trait>());
            if (grip.HasValue)
            {
                Transform point = new GameObject("Grip").transform;
                point.SetParent(go.transform, false);
                point.localPosition = grip.Value;
                item.AttachmentPoint = point;
            }

            return new ViewerHoldEdit(go);
        }
    }
}
