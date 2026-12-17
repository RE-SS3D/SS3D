using NUnit.Framework;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Substances;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>Soda cans: sealed until opened, spilt like a bucket once open, and drunk with their own clip or the one they share.</summary>
    public sealed class DrinkableContainerTests
    {
        private const string Soda = "Assets/Content/WorldObjects/Items/Consumable/Food/Drinks/Soda/";
        private const string Functional = "Assets/Content/WorldObjects/Items/Functional/";

        [TestCase("SodaCanGeneric")]
        [TestCase("SodaCanBeepsSoda")]
        public void SodaCan_StartsSealed_IsDrunkFrom_AndSpills(string prefabName)
        {
            GameObject can = AssetDatabase.LoadAssetAtPath<GameObject>(Soda + prefabName + ".prefab");

            Assert.That(can, Is.Not.Null, prefabName);
            Assert.That(can.TryGetComponent(out DrinkableContainer _), Is.True);
            Assert.That(can.TryGetComponent(out Spillable _), Is.True);
            Assert.That(new SerializedObject(can.GetComponent<SubstanceContainer>()).FindProperty("_startsSealed").boolValue, Is.True);
        }

        [TestCase("Storage/Substances/Mug")]
        [TestCase("Storage/Substances/Bucket")]
        [TestCase("Generic/Tanks/OxygenTank")]
        [TestCase("Generic/Tanks/EmergencyOxygenTank")]
        [TestCase("Generic/Tanks/PlasmaTank")]
        public void HeldVessel_IsDrunkFrom(string prefabPath)
        {
            GameObject vessel = AssetDatabase.LoadAssetAtPath<GameObject>(Functional + prefabPath + ".prefab");

            Assert.That(vessel, Is.Not.Null, prefabPath);
            Assert.That(vessel.TryGetComponent(out DrinkableContainer _), Is.True);
        }

        [TestCase(InteractionAnimation.Drink, "SodaCanCola", "Interact Drink", "Interact Drink SodaCanCola")]
        [TestCase(InteractionAnimation.Drink, "Mug", "Interact Drink Mug", "Interact Drink Mug")]
        [TestCase(InteractionAnimation.OpenCan, "SodaCanCola", "Interact Open Can", "Interact Open Can SodaCanCola")]
        public void Clip_IsTheSharedOne_UntilTheItemHasItsOwn(int interaction, string item, string shared, string own)
        {
            Assert.That(ItemActionClips.Shared(interaction, item), Is.EqualTo(shared));
            Assert.That(ItemActionClips.Own(interaction, item), Is.EqualTo(own));
            Assert.That(ItemActionClips.For(null, interaction, item + "(Clone)"), Is.EqualTo(shared));
        }

        [Test]
        public void TheEffect_WaitsForTheSip_AndTheTab()
        {
            Assert.That(InteractionAnimation.ContactSeconds(InteractionAnimation.ChooseClip("Drink")), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(InteractionAnimation.ContactSeconds(InteractionAnimation.ChooseClip("OpenCan")), Is.EqualTo(0.9f).Within(1e-4f));
        }
    }
}
