using NUnit.Framework;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// The lab and bar vessels as <c>VesselPrefabSetup</c> and <c>SubstancesContentPrefabSetup</c> build them (liquid-transfer plan,
    /// <c>vessels</c>, owner questions a and e): each is an open item that takes in and gives out, holds its size, pours by its own
    /// amounts from its default, is drunk from only if it's a drink vessel, and shows what it holds once it holds something, unless it's closed.
    /// Each spills when knocked about and pours out rather than throwing out; only the drinking glass breaks on a hard hit
    /// (chemistry.md §3; owner, 2026-12-19).
    /// </summary>
    public sealed class VesselPrefabTests
    {
        private const string Folder = "Assets/Content/WorldObjects/Items/Functional/Storage/Substances/";
        private const string DropperPath = "Assets/Content/WorldObjects/Items/Functional/Tools/Medical/Dropper.prefab";
        private const string SyringePath = "Assets/Content/WorldObjects/Items/Functional/Tools/Medical/Syringe.prefab";

        [TestCase("Beaker", 50f, new[] { 5, 10, 15, 20, 25, 30, 50 }, 10, 5f, true)]
        [TestCase("BeakerLarge", 250f, new[] { 5, 10, 15, 20, 25, 30, 50, 100, 250 }, 10, 5f, true)]
        [TestCase("DrinkingGlass", 250f, new[] { 10, 25, 50, 100, 250 }, 50, 25f, true)]
        [TestCase("CocktailShaker", 500f, new[] { 10, 25, 50, 100, 250 }, 50, 25f, false)]
        [TestCase("Mug", 300f, new[] { 25, 50, 100, 300 }, 300, 25f, true)]
        public void Vessel_IsAnOpenItemWithItsSizeAndAmounts(string name, float capacityMl, int[] stepsMl, int defaultMl, float gulpMl,
            bool showsLiquid)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + name + ".prefab");
            Assert.That(prefab, Is.Not.Null, name);
            Assert.That(prefab.TryGetComponent(out Item _), Is.True, "it's carried");

            SubstanceContainer container = prefab.GetComponent<SubstanceContainer>();
            Assert.That(container, Is.Not.Null);
            SerializedObject data = new(container);
            Assert.That(data.FindProperty("_defaultVolumeMl").floatValue, Is.EqualTo(capacityMl));
            Assert.That(container.Refillable && container.Drainable && container.StartsOpen, Is.True, "poured into and out of, no lid");
            Assert.That(container.TransferStepsMl, Is.EqualTo(stepsMl));
            int defaultIndex = data.FindProperty("_defaultStepIndex").intValue;
            Assert.That(stepsMl[defaultIndex], Is.EqualTo(defaultMl));
            Assert.That(container.DrinkGulpMl, Is.EqualTo(gulpMl), "any open vessel is drunk from (chemistry.md §3)");
            Assert.That(prefab.TryGetComponent(out SubstanceContainerExaminable _), Is.True);

            LiquidSurface surface = prefab.GetComponent<LiquidSurface>();
            if (!showsLiquid)
            {
                Assert.That(surface, Is.Null, "a closed shaker doesn't show what's in it");
                return;
            }

            Assert.That(surface, Is.Not.Null);
            foreach (Renderer drawn in prefab.GetComponentsInChildren<Renderer>(true))
            {
                Assert.That(drawn.sharedMaterial.name, Is.Not.EqualTo("SubstanceMaterial"), "no always-full liquid covers the surface");
            }

            Renderer liquid = (Renderer)new SerializedObject(surface).FindProperty("_surface").objectReferenceValue;
            Assert.That(liquid, Is.Not.Null);
            Assert.That(liquid.gameObject.activeSelf, Is.False, "or it is in the empty vessel's icon");
        }

        [TestCase("ReagentBottle")]
        [TestCase("BottleEZNutriment")]
        [TestCase("BottleLeft4Zed")]
        [TestCase("BottleRobustHarvest")]
        [TestCase("BottleWeedKiller")]
        [TestCase("BottlePestKiller")]
        public void Bottle_IsDrunkFrom_WhateverIsInIt(string name)
        {
            SubstanceContainer container = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + name + ".prefab").GetComponent<SubstanceContainer>();
            Assert.That(container.StartsOpen && container.Drainable, Is.True, "it has no cap to take off");
            Assert.That(container.DrinkGulpMl, Is.EqualTo(5f));
        }

        [TestCase("Beaker", false)]
        [TestCase("BeakerLarge", false)]
        [TestCase("DrinkingGlass", true)]
        [TestCase("CocktailShaker", false)]
        [TestCase("Mug", false)]
        public void Vessel_SpillsAndGlassBreaks(string name, bool breaks)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + name + ".prefab");
            Assert.That(prefab.TryGetComponent(out Spillable spillable), Is.True, "it spills when knocked over or thrown");
            float shatterSpeed = new SerializedObject(spillable).FindProperty("_shatterSpeed").floatValue;
            Assert.That(shatterSpeed, Is.EqualTo(breaks ? ShatterRules.GlassSpeed : 0f));
            Assert.That(new SerializedObject(spillable).FindProperty("_throwsOut").boolValue, Is.False, "it pours out; only a bucket throws out");
        }

        // /tg/'s dropper.dm: 5 units, 1 to 5 at a time, 5 by default; a plain click draws up when it's empty and squirts when it isn't.
        [Test]
        public void Dropper_DrawsUpAndSquirtsFiveMillilitres_AndNeverSpills()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DropperPath);
            Assert.That(prefab, Is.Not.Null);
            Assert.That(prefab.TryGetComponent(out Item _), Is.True, "it's carried");
            Assert.That(prefab.TryGetComponent(out Dropper _), Is.True, "a plain click draws it up");

            SubstanceContainer container = prefab.GetComponent<SubstanceContainer>();
            SerializedObject data = new(container);
            Assert.That(data.FindProperty("_defaultVolumeMl").floatValue, Is.EqualTo(5f));
            Assert.That(container.Refillable && container.Drainable && container.StartsOpen, Is.True);
            Assert.That(container.TransferStepsMl, Is.EqualTo(new[] { 1, 2, 3, 4, 5 }));
            Assert.That(container.TransferStepsMl[data.FindProperty("_defaultStepIndex").intValue], Is.EqualTo(5));
            Assert.That(container.Drinkable, Is.False, "not a cup");
            Assert.That(prefab.TryGetComponent(out SubstanceContainerExaminable _), Is.True);

            Assert.That(prefab.TryGetComponent(out Spillable _), Is.False, "five millilitres in a bulb don't slosh out");
            Assert.That(prefab.TryGetComponent(out SS3D.Systems.Liquids.PourOutExtension _), Is.False, "it only squirts into a vessel");
            Assert.That(prefab.GetComponent<LiquidSurface>(), Is.Null, "its tube is too narrow for a surface");
        }

        // /tg/'s syringes.dm: 15 units, 5, 10 or 15 at a time, 5 by default; it injects bodies and vessels and draws from vessels.
        [Test]
        public void Syringe_InjectsFiveToFifteenMillilitres_AndNeverSpills()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SyringePath);
            Assert.That(prefab, Is.Not.Null);
            Assert.That(prefab.TryGetComponent(out Item _), Is.True, "it's carried");
            Assert.That(prefab.TryGetComponent(out Syringe _), Is.True, "it offers Inject on a body");
            Assert.That(prefab.TryGetComponent(out Dropper _), Is.False);

            SubstanceContainer container = prefab.GetComponent<SubstanceContainer>();
            SerializedObject data = new(container);
            Assert.That(data.FindProperty("_defaultVolumeMl").floatValue, Is.EqualTo(15f));
            Assert.That(container.Refillable && container.Drainable && container.StartsOpen, Is.True);
            Assert.That(container.TransferStepsMl, Is.EqualTo(new[] { 5, 10, 15 }));
            Assert.That(container.TransferStepsMl[data.FindProperty("_defaultStepIndex").intValue], Is.EqualTo(5));
            Assert.That(container.Drinkable, Is.False);

            Assert.That(prefab.TryGetComponent(out Spillable _), Is.False);
            Assert.That(prefab.TryGetComponent(out SS3D.Systems.Liquids.PourOutExtension _), Is.False);
            Assert.That(prefab.GetComponent<LiquidSurface>(), Is.Null);
        }
    }
}
