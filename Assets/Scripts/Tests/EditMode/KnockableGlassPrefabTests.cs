using NUnit.Framework;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.StructuralDamage;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>Every window can be knocked on (construction.md §7); the frame it breaks into has no glass to knock on.</summary>
    public class KnockableGlassPrefabTests
    {
        private const string Walls = "Assets/Content/WorldObjects/Structures/Walls/";

        [TestCase("DualGridGlassPanelWindow", true)]
        [TestCase("DualGridShuttleWindow", true)]
        [TestCase("DualGridSteelWindow", true)]
        [TestCase("DualGridSteelWindowReinforced", true)]
        [TestCase("GlassPane", true)]
        [TestCase("SteelWindow", true)]
        [TestCase("SteelWindowReinforced", true)]
        [TestCase("DualGridSteelWindowFrame", false)]
        public void AWindow_HasGlassToKnockOn(string name, bool knockable)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Walls + name + ".prefab");
            Assert.IsNotNull(prefab, name);
            Assert.AreEqual(knockable, prefab.GetComponent<KnockableGlass>() != null, name);
            Assert.AreEqual(knockable, prefab.GetComponent<IUseTarget>() != null, name + ": the cursor shows the pressing finger only over one of these");
        }
    }
}
