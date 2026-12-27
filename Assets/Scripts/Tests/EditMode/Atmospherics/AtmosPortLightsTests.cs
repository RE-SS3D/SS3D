using NUnit.Framework;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Tile.TileMapCreator;
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Atmospherics
{
    /// <summary>
    /// The vent's and scrubbers' prefabs have a look for every state they can be in, and a scrubber's wave disc, its last slot,
    /// is drawn only while it siphons.
    /// </summary>
    public sealed class AtmosPortLightsTests
    {
        private const string Folder = "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/";
        private static readonly PortLightState[] VentStates =
        {
            PortLightState.Off, PortLightState.On, PortLightState.Overclocked, PortLightState.Broken,
        };

        private static readonly PortLightState[] ScrubberStates =
        {
            PortLightState.Off, PortLightState.On, PortLightState.Wide, PortLightState.Siphon, PortLightState.SiphonWide,
        };

        [Test]
        public void TheVent_ShowsEachOfItsStatesDifferently() => AssertShows("Vent/Vent.prefab", VentStates, _ => true);

        [TestCase("Scrubber/Scrubber.prefab")]
        [TestCase("Scrubber/ScrubberIntake.prefab")]
        public void AScrubber_ShowsEachOfItsStatesDifferently_AndItsWaveOnlyWhileItSiphons(string path) =>
            AssertShows(path, ScrubberStates, state => state is PortLightState.Siphon or PortLightState.SiphonWide);

        // A siphoning scrubber draws one slot more than one that is off.
        [TestCase("Vent/Vent.prefab", PortLightState.Broken)]
        [TestCase("Scrubber/Scrubber.prefab", PortLightState.Siphon)]
        public void LightsThatChangeWhileFurnitureIsHidden_ShowOnceItIsBack(string path, PortLightState next)
        {
            GameObject device = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Folder + path));
            MeshRenderer body = device.GetComponent<MeshRenderer>();
            AtmosPortLights lights = device.GetComponent<AtmosPortLights>();
            try
            {
                lights.Show(next);
                Material[] expected = body.sharedMaterials;
                lights.Show(PortLightState.Off);
                CollectionAssert.AreNotEqual(expected, body.sharedMaterials);

                InMapEditor("DimRenderer", body);
                Material[] dimmed = body.sharedMaterials;
                lights.Show(next);
                CollectionAssert.AreEqual(dimmed, body.sharedMaterials, "still dimmed");

                InMapEditor("RestoreRenderer", body);
                CollectionAssert.AreEqual(expected, body.sharedMaterials);
            }
            finally
            {
                InMapEditor("RestoreRenderer", body);
                Object.DestroyImmediate(device);
            }
        }

        private static void InMapEditor(string method, Renderer body) => typeof(TileLayerVisibilityService)
            .GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { body });

        private static void AssertShows(string path, PortLightState[] states, Predicate<PortLightState> fillsEverySlot)
        {
            GameObject device = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Folder + path));
            try
            {
                MeshRenderer body = device.GetComponent<MeshRenderer>();
                int slots = device.GetComponent<MeshFilter>().sharedMesh.subMeshCount;
                Material casing = body.sharedMaterials[0];
                Material[] before = null;
                foreach (PortLightState state in states)
                {
                    device.GetComponent<AtmosPortLights>().Show(state);
                    Material[] shown = body.sharedMaterials;
                    CollectionAssert.AllItemsAreNotNull(shown, state.ToString());
                    Assert.AreEqual(casing, shown[0], "the casing isn't a light");
                    Assert.AreEqual(fillsEverySlot(state) ? slots : slots - 1, shown.Length, $"slots drawn while {state}");
                    if (before != null)
                        CollectionAssert.AreNotEqual(before, shown, $"{state} looks like the one before it");

                    before = shown;
                }
            }
            finally
            {
                Object.DestroyImmediate(device);
            }
        }
    }
}
