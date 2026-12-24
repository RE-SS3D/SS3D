using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Electricity;
using SS3D.Systems.Tile.Connections;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>The light floor is a light fixture laid as a floor tile, wired on its prefab.</summary>
    public class LightFloorTests
    {
        private const string Prefab = "Assets/Content/WorldObjects/Structures/Floors/Tiles/Light/TileLight.prefab";

        private static GameObject Floor()
        {
            GameObject floor = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            Assert.IsNotNull(floor, Prefab);
            return floor;
        }

        // Guards: the panel and its light take the room's light profile, on the room's Lighting channel
        [Test]
        public void LightFloor_LightsFromItsRoomsProfileAndLightingChannel()
        {
            GameObject floor = Floor();
            Assert.IsTrue(floor.TryGetComponent(out BasicPowerConsumer consumer));
            Assert.AreEqual(PowerChannel.Lighting, consumer.Channel);

            Assert.IsTrue(floor.TryGetComponent(out LightPower power));
            SerializedObject wired = new(power);
            Assert.IsTrue(wired.FindProperty("_followRoomLightProfile").boolValue);
            Assert.AreSame(consumer, wired.FindProperty("_consumer").objectReferenceValue);
            Assert.AreSame(floor.GetComponentInChildren<Light>(true), wired.FindProperty("_light").objectReferenceValue);

            SerializedProperty glowing = wired.FindProperty("_emissiveRenderers");
            Assert.AreEqual(1, glowing.arraySize);
            Assert.AreSame(floor.GetComponent<MeshRenderer>(), glowing.GetArrayElementAtIndex(0).objectReferenceValue);
        }

        // Guards: devices on one layer join circuits through their connectors, so a row of light floors with one would
        // carry power between rooms like a cable
        [Test]
        public void LightFloor_DoesNotJoinCircuits()
        {
            Assert.IsEmpty(Floor().GetComponentsInChildren<IAdjacencyConnector>(true));
        }

        // Guards: the panel in the source model stands 2 cm proud, which hid paper lying on it
        [Test]
        public void LightFloor_LiesFlatAndCollidesAtItsPanel()
        {
            GameObject floor = Floor();
            Bounds mesh = floor.GetComponent<MeshFilter>().sharedMesh.bounds;
            BoxCollider box = floor.GetComponent<BoxCollider>();
            Assert.AreEqual(0f, mesh.min.y, 0.001f);
            Assert.Less(mesh.max.y, 0.01f);
            Assert.AreEqual(mesh.max.y, box.center.y + box.size.y * 0.5f, 0.001f);
            Assert.AreEqual(2, floor.GetComponent<MeshRenderer>().sharedMaterials.Distinct().Count(), "frame and glowing panel");
        }
    }
}
