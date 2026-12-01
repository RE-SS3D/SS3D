using FishNet.Object;
using NUnit.Framework;
using SS3D.Systems.Gamemodes;
using SS3D.UI.MainHud.Components;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace EditorTests
{
    /// <summary>
    /// The disk pinpointer's prefab wiring and HUD chip (MVP1 M14): the recipe-copied prefab must list
    /// <see cref="Pinpointer"/> at its own component index (inventory map Pitfall), and the chip's arrow turns
    /// with the camera.
    /// </summary>
    public class PinpointerContentTests
    {
        private const string PrefabPath = "Assets/Content/WorldObjects/Items/Functional/Tools/Generic/Pinpointer.prefab";

        [Test]
        public void Prefab_NetworkObjectListsThePinpointer_AtItsOwnIndex()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.IsNotNull(prefab, PrefabPath);
            Assert.IsTrue(prefab.TryGetComponent(out Pinpointer pinpointer), "Pinpointer on the root (Run Inventory Content Prefab Recipes)");

            NetworkObject networkObject = prefab.GetComponent<NetworkObject>();
            int index = System.Array.IndexOf(networkObject.NetworkBehaviours, pinpointer);
            Assert.GreaterOrEqual(index, 0, "Its NetworkObject lists the Pinpointer; without it the readings never arrive");
            Assert.AreEqual(index, (int)pinpointer.ComponentIndex, "The Pinpointer's component index matches its place in the list");
            CollectionAssert.AllItemsAreNotNull(networkObject.NetworkBehaviours, "No behaviour left over from the scanner template");
        }

        [TestCase(90f, 0f, 90f)]
        [TestCase(90f, 90f, 0f)]
        [TestCase(0f, 90f, -90f)]
        public void Chip_ArrowTurnsWithTheCamera(float worldYaw, float cameraYaw, float expectedAngle)
        {
            PinpointerChip chip = new();
            chip.Show(new PinpointerReading(PinpointerBand.Medium, worldYaw), cameraYaw);

            VisualElement arrow = chip.Q(className: "pinpointer-chip__arrow");
            Assert.AreEqual(DisplayStyle.Flex, chip.style.display.value, "Shown while held");
            Assert.AreEqual(DisplayStyle.Flex, arrow.style.display.value, "A band with a direction shows the arrow");
            Assert.AreEqual(expectedAngle, Mathf.DeltaAngle(0f, arrow.style.rotate.value.angle.ToDegrees()), 0.01f);
        }
    }
}
