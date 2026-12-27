using NUnit.Framework;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.FloorVisuals;
using SS3D.Utils;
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

        // Where the lid lies over the tile: the device's placementYOffset and the lid's own height on its prefab.
        private const float LidHeight = 0.009f;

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
        public void EveryFloor_IsDrawnAfterTheLid_AndLiesUnderIt()
        {
            (TileObjectSo Tile, GameObject Prefab)[] floors = Tiles(TileLayer.Turf, "Structures")
                .Where(floor => floor.Tile.genericType == TileObjectGenericType.Floor).ToArray();
            Assert.IsNotEmpty(floors);
            foreach ((TileObjectSo tile, GameObject prefab) in floors)
            {
                foreach (MeshRenderer part in prefab.GetComponentsInChildren<MeshRenderer>(true))
                {
                    foreach (Material material in part.sharedMaterials)
                        Assert.Greater(material.renderQueue, LidQueue, $"{tile.name}'s {material.name} is drawn before the lid and covers a vent");

                    Assert.AreEqual(TopOf(part) > LidHeight, tile.naturalGround,
                        $"{tile.name} is {TopOf(part)} m high and the lid lies at {LidHeight}: only a floor that buries a vent is {nameof(TileObjectSo.naturalGround)}");
                }
            }
        }

        [Test]
        public void AnIcon_IsMadeWithoutTheLid()
        {
            foreach ((TileObjectSo tile, GameObject prefab) in Tiles(TileLayer.FurnitureBase, "Furniture").Where(device => device.Tile.sitsInFloor))
            {
                GameObject device = Object.Instantiate(prefab);
                try
                {
                    MeshRenderer lid = device.GetComponentInChildren<FloorInsetLid>().GetComponent<MeshRenderer>();
                    using (IconPreviewGenerator.SwapMaterials(device.transform, Shader.Find(IconPreviewGenerator.ObjectIconShaderName)))
                        Assert.IsEmpty(lid.sharedMaterials, $"{tile.name}: the lid covers the icon");

                    Assert.AreEqual(LidQueue, lid.sharedMaterial.renderQueue, $"{tile.name}: the lid is put back");
                }
                finally
                {
                    Object.DestroyImmediate(device);
                }
            }
        }

        [Test]
        public void WhatHasALid_IsKeptOffNaturalGround()
        {
            (TileObjectSo Tile, GameObject Prefab)[] inset = Tiles(TileLayer.FurnitureBase, "Furniture")
                .Where(device => device.Tile.sitsInFloor || device.Prefab.GetComponentInChildren<FloorInsetLid>(true) != null).ToArray();

            Assert.AreEqual(3, inset.Length, string.Join(", ", inset.Select(device => device.Tile.name)));
            foreach ((TileObjectSo tile, GameObject prefab) in inset)
            {
                Assert.IsTrue(tile.sitsInFloor, tile.name);
                Assert.IsNotNull(prefab.GetComponentInChildren<FloorInsetLid>(true), tile.name);
                Assert.AreEqual(LidHeight, tile.placementYOffset + prefab.GetComponentInChildren<FloorInsetLid>(true).transform.localPosition.y, 0.0001f, tile.name);
            }
        }

        private static (TileObjectSo Tile, GameObject Prefab)[] Tiles(TileLayer layer, string folder)
        {
            var prefabs = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Content/WorldObjects/" + folder })
                .Select(AssetDatabase.GUIDToAssetPath).ToLookup(Path.GetFileNameWithoutExtension);
            return AssetDatabase.FindAssets("t:TileObjectSo")
                .Select(guid => AssetDatabase.LoadAssetAtPath<TileObjectSo>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(tile => tile != null && tile.layer == layer && tile.PrefabAsset != null && prefabs.Contains(tile.NameString))
                .Select(tile => (tile, AssetDatabase.LoadAssetAtPath<GameObject>(prefabs[tile.NameString].First()))).ToArray();
        }

        private static float TopOf(MeshRenderer part)
        {
            Bounds mesh = part.GetComponent<MeshFilter>().sharedMesh.bounds;
            float top = float.MinValue;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 side = new((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f);
                top = Mathf.Max(top, part.transform.TransformPoint(mesh.center + Vector3.Scale(mesh.extents, side)).y);
            }

            return top;
        }
    }
}
