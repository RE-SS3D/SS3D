using NUnit.Framework;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.FloorVisuals;
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests
{
    /// <summary>
    /// Vents and scrubbers show in the floor by drawing order (<see cref="FloorInsetLid"/>): the device, then its lid, then the
    /// floors. A material on the wrong side of the lid and the floor covers the device, with nothing else to tell.
    /// </summary>
    public sealed class FloorInsetTests
    {
        private const string Atmospherics = "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/";

        private static int LidQueue => AssetDatabase.LoadAssetAtPath<Material>(Atmospherics + "FloorInsetLid.mat").renderQueue;

        [TestCase("Vent/Vent.prefab")]
        [TestCase("Scrubber/Scrubber.prefab")]
        [TestCase("Scrubber/ScrubberIntake.prefab")]
        public void ADevice_IsDrawnBeforeItsLid_InEveryLightState(string path)
        {
            GameObject device = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Atmospherics + path));
            try
            {
                FloorInsetLid lid = device.GetComponentsInChildren<FloorInsetLid>().Single();
                Assert.AreEqual(LidQueue, lid.GetComponent<MeshRenderer>().sharedMaterial.renderQueue);

                AtmosPortLights lights = device.GetComponent<AtmosPortLights>();
                foreach (PortLightState state in Enum.GetValues(typeof(PortLightState)))
                {
                    lights.Show(state);
                    foreach (MeshRenderer part in device.GetComponentsInChildren<MeshRenderer>())
                    {
                        if (part.gameObject == lid.gameObject)
                            continue;

                        foreach (Material material in part.sharedMaterials)
                            Assert.Less(material.renderQueue, LidQueue, $"{part.name}'s {material.name}, {state}");
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(device);
            }
        }

        [Test]
        public void EveryFloor_IsDrawnAfterTheLid()
        {
            string[] floors = AssetDatabase.FindAssets("t:TileObjectSo")
                .Select(guid => AssetDatabase.LoadAssetAtPath<TileObjectSo>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(tile => tile != null && tile.genericType == TileObjectGenericType.Floor && tile.PrefabAsset != null)
                .Select(tile => tile.NameString).ToArray();
            string[] early = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Content/WorldObjects/Structures" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => floors.Contains(Path.GetFileNameWithoutExtension(path)))
                .SelectMany(path => AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<MeshRenderer>(true))
                .SelectMany(part => part.sharedMaterials)
                .Where(material => material != null && material.renderQueue <= LidQueue)
                .Select(material => material.name).Distinct().ToArray();

            Assert.IsNotEmpty(floors);
            Assert.IsEmpty(early, "floors drawn before the lid cover a vent");
        }
    }
}
