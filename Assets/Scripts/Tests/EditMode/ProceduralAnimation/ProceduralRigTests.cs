using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    public class ProceduralRigTests
    {
        private const string HumanPrefabPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";

        [Test]
        public void HumanPrefab_BindsEveryCurlingFingerOnBothHands()
        {
            GameObject human = AssetDatabase.LoadAssetAtPath<GameObject>(HumanPrefabPath);
            Assert.IsNotNull(human, $"No prefab at {HumanPrefabPath}.");

            Assert.IsTrue(ProceduralRig.TryCreate(human.transform, out ProceduralRig rig, out string error), error);

            int fingers = HumanoidBoneNames.CurlingFingers.Length;
            Assert.AreEqual(fingers, rig.FingersLeft.Count, "A left-hand finger bone was not found by name.");
            Assert.AreEqual(fingers, rig.FingersRight.Count, "A right-hand finger bone was not found by name.");
        }
    }
}
