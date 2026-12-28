using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Examine;
using SS3D.Systems.Interactions;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// What bodies put on the floor (cleaning.md §2): vomit, urine and feces as floor liquids, a body that can make them, and
    /// liquid thrown through the air coming down where it falls.
    /// </summary>
    public sealed class BodyMessTests
    {
        private const string Human = "Assets/Content/WorldObjects/Entities/Humanoids/Human/";

        private readonly List<GameObject> _made = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject made in _made)
            {
                Object.DestroyImmediate(made);
            }

            _made.Clear();
        }

        [Test]
        public void TheNewLiquids_AreInTheRegistry()
        {
            ReagentRegistry registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>("Assets/Content/Systems/Substances/CoreReagentRegistry.asset");
            Assert.That(registry, Is.Not.Null);

            foreach (string id in new[] { ReagentIds.Vomit, ReagentIds.Urine, ReagentIds.Feces })
            {
                Assert.That(registry.Definitions, Has.Some.Matches<ReagentDefinition>(reagent => reagent.Id == id), id);
            }
        }

        [Test]
        public void VomitAndFeces_HaveBits_UrineRunsLikeWater_ButDoesNotSlip()
        {
            FloorLiquidTraits vomit = Reagent(ReagentIds.Vomit).Floor;
            FloorLiquidTraits urine = Reagent(ReagentIds.Urine).Floor;
            FloorLiquidTraits feces = Reagent(ReagentIds.Feces).Floor;

            Assert.That(vomit.Lumps, Is.GreaterThan(0.5f));
            Assert.That(feces.Lumps, Is.GreaterThan(0.5f));
            Assert.That(urine.Lumps, Is.Zero);
            Assert.That(urine.Slip, Is.EqualTo(FloorLiquidSlip.None), "only water slips, as in /tg/");
            Assert.That(feces.Slip, Is.EqualTo(FloorLiquidSlip.None));
            Assert.That(feces.Thickness, Is.GreaterThan(urine.Thickness), "a pile, not a puddle");
            Assert.That(urine.IsKnownBySight && feces.IsKnownBySight && vomit.IsKnownBySight, Is.True);
        }

        [Test]
        public void TheBody_CanMakeAMess_AndEitherHandOffersIt()
        {
            Assert.That(Load(Human + "Human.prefab").TryGetComponent(out BodyWaste _), Is.True);
            Assert.That(Load(Human + "HumanBodyParts/HumanHandLeft.prefab").TryGetComponent(out HandWasteExtension _), Is.True);
            Assert.That(Load(Human + "HumanBodyParts/HumanHandRight.prefab").TryGetComponent(out HandWasteExtension _), Is.True);
        }

        // Only the menu M opens shows them: never a plain click, never the right-click menu, and a hand holding something
        // still offers them.
        [Test]
        public void PeeAndPoop_AreOnlyInTheMenuMOpens()
        {
            PeeInteraction pee = new(null);
            PoopInteraction poop = new(null);
            Assert.That(pee, Is.InstanceOf<IMetabolismInteraction>());
            Assert.That(poop, Is.InstanceOf<IMetabolismInteraction>());
            Assert.That(pee, Is.InstanceOf<IMenuOnlyInteraction>());

            List<InteractionEntry> rightClick = InteractionDispatch.FilterRadialInteractions(new List<InteractionEntry>
            {
                InteractionEntry.SourceOnly(pee), InteractionEntry.SourceOnly(poop),
            });
            Assert.That(rightClick, Is.Empty);
            Assert.That(typeof(HandWasteExtension).GetInterfaces(), Does.Contain(typeof(IBodySourceExtension)));
        }

        [Test]
        public void ThrownLiquid_ComesDownWhereItFalls()
        {
            Floor(Vector3.zero);
            Vector3 from = new(0f, 1f, 0f);
            Vector3 velocity = new(2f, 0f, 0f);

            Assert.That(LiquidDrops.Land(from, velocity, out Vector3 landed, out float seconds), Is.True);

            float falling = Mathf.Sqrt(2f / -Physics.gravity.y);
            Assert.That(landed.y, Is.EqualTo(0f).Within(0.01f));
            Assert.That(landed.x, Is.EqualTo(velocity.x * falling).Within(0.08f));
            Assert.That(seconds, Is.EqualTo(falling).Within(0.05f));
        }

        [Test]
        public void ThrownLiquid_WithNothingUnderIt_LandsNowhere()
        {
            Assert.That(LiquidDrops.Land(new Vector3(5000f, 5000f, 5000f), Vector3.zero, out _, out _), Is.False);
        }

        private void Floor(Vector3 top)
        {
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.localScale = new Vector3(10f, 0.2f, 10f);
            floor.transform.position = top - new Vector3(0f, 0.1f, 0f);
            _made.Add(floor);
            Physics.SyncTransforms();
        }

        /// <summary>Liquids named by sight are written in the colour they lie on the floor in (examine.md §3).</summary>
        [TestCase("blood", "colour:red")]
        [TestCase("urine", "colour:yellow")]
        [TestCase("vomit", "colour:yellow")]
        [TestCase("feces", "colour:brown")]
        [TestCase("welding_fuel", "colour:orange")]
        [TestCase("oil", null)]
        public void ALiquidKnownBySight_IsNamedInItsFloorColour(string id, string tag)
        {
            ReagentDefinition reagent = Reagent(id);
            Assert.IsTrue(reagent.Floor.IsKnownBySight);
            Assert.AreEqual(tag, FloorLiquidExaminer.ColourTag(reagent.Floor.Deep(reagent.Color)));
            Assert.IsTrue(tag == null || ExamineKeywordFormatter.IsKnownTag(tag));
        }

        private static ReagentDefinition Reagent(string id)
        {
            ReagentDefinition reagent = AssetDatabase.LoadAssetAtPath<ReagentDefinition>($"Assets/Content/Systems/Substances/Reagents/Reagent_{id}.asset");
            Assert.That(reagent, Is.Not.Null, id);
            return reagent;
        }

        private static GameObject Load(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null, path);
            return prefab;
        }
    }
}
