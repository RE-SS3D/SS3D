using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Electricity;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The department airlock skins from <c>SS13Airlocks.fbx</c> and the shuttle's from <c>ShuttleAirlock.fbx</c> (built by <c>AirlockSkinSetup</c>): each must work like
    /// the Civilian door, light its own door-light slot, and glass skins must show their glass and let sight through.
    /// Each skin is one palette family of a solid and a glass door, each also as a two-tile double door.
    /// </summary>
    public sealed class AirlockSkinTests
    {
        private const string DoorTiles = "Assets/Content/Data/TileMap/Resources/Structures/Doors";

        private static readonly Dictionary<string, AccessLevel> AccessBySkin = new()
        {
            { "Airlock", AccessLevel.None },
            { "CivillianAirlock", AccessLevel.Civilian },
            { "MaintenanceAirlock", AccessLevel.Maintenance },
            { "CommandAirlock", AccessLevel.Command },
            { "SecurityAirlock", AccessLevel.Security },
            { "EngineeringAirlock", AccessLevel.Engineering },
            { "AtmosphericsAirlock", AccessLevel.Engineering },
            { "MedicalAirlock", AccessLevel.Medical },
            { "ChemistryAirlock", AccessLevel.Medical },
            { "GeneticsAirlock", AccessLevel.Medical },
            { "VirologyAirlock", AccessLevel.Medical },
            { "SurgeryAirlock", AccessLevel.Medical },
            { "ScienceAirlock", AccessLevel.Science },
            { "SupplyAirlock", AccessLevel.Cargo },
            { "ShuttleAirlock", AccessLevel.None },
        };

        [Test]
        public void EverySkin_IsAWorkingDoorLikeTheCivilianAirlock()
        {
            TileObjectSo[] tiles = FamilyTiles();
            TileObjectSo civilian = tiles.Single(tile => tile.NameString == "CivillianAirlock");

            Assert.That(tiles.Length, Is.EqualTo(57), "14 skins, solid and glass, single and double, and the shuttle door");
            foreach (TileObjectSo tile in tiles)
            {
                string name = tile.NameString;
                bool glass = name.Contains("Glass");
                bool wide = name.Contains("Double");
                Assert.That((tile.width, tile.height), Is.EqualTo(wide ? (2, 1) : (1, 1)), name + ": doubles cover two tiles");
                Assert.That(tile.layer, Is.EqualTo(civilian.layer), name);
                Assert.That(tile.genericType, Is.EqualTo(TileObjectGenericType.Door), name);
                Assert.That(tile.airtight, Is.True, name);
                Assert.That(tile.blocksVision, Is.EqualTo(!glass), name + ": glass doors are see-through");

                GameObject prefab = PrefabOf(tile);
                Assert.That(prefab.GetComponent<AirLockOpener>(), Is.Not.Null, name);
                Assert.That(prefab.GetComponent<PlacedTileObject>(), Is.Not.Null, name);

                string skin = name.Replace("Glass", "").Replace("Double", "");
                Assert.That(AccessBySkin.ContainsKey(skin), Is.True, name + " has no expected access");
                SerializedObject gate = new(prefab.GetComponent<AirLockAccessGate>());
                Assert.That(gate.FindProperty("_fallbackRequiredAccessBits").ulongValue, Is.EqualTo((ulong)AccessBySkin[skin]), name);
            }
        }

        [Test]
        public void EverySkin_LightsTheDoorLightSlotAndShowsItsGlass()
        {
            foreach (TileObjectSo tile in FamilyTiles())
            {
                string name = tile.NameString;
                GameObject prefab = PrefabOf(tile);
                int slot = new SerializedObject(prefab.GetComponent<AirLockOpener>()).FindProperty("_doorLightMaterialIndex").intValue;
                SerializedProperty indicators = new SerializedObject(prefab.GetComponent<ConsumerPowerVisual>()).FindProperty("_panelIndicators");
                for (int i = 0; i < indicators.arraySize; i++)
                    Assert.That(indicators.GetArrayElementAtIndex(i).FindPropertyRelative("MaterialIndex").intValue, Is.EqualTo(slot), name + " power visual");

                foreach (string leafName in new[] { "LeftDoor", "RightDoor" })
                {
                    Transform leaf = prefab.transform.Find(leafName);
                    Mesh mesh = leaf.GetComponent<MeshFilter>().sharedMesh;
                    Material[] materials = leaf.GetComponent<MeshRenderer>().sharedMaterials;
                    string where = name + "/" + leafName;

                    Assert.That(materials.Length, Is.EqualTo(mesh.subMeshCount), where);
                    // The *Doorway copies: the leaves are drawn only inside the doorway (DoorwayClip).
                    Assert.That(materials[slot].name, Is.EqualTo("GenericShadelessDoorway"), where + " door light material");
                    Assert.That(LowestPoint(mesh, slot), Is.GreaterThan(1.8f), where + ": the light slot holds the lights above the door");
                    if (name.Contains("Glass"))
                    {
                        Assert.That(materials.Select(material => material.name), Does.Contain("PaletteGlassDoorway"), where);
                        int glassSlot = System.Array.FindIndex(materials, material => material.name == "PaletteGlassDoorway");
                        Assert.That(LowestPoint(mesh, glassSlot), Is.LessThan(0.5f), where + ": the glass slot holds the window");
                    }
                }
            }
        }

        [Test]
        public void EverySkin_HidesTheSharedWiresBehindItsHatchCovers()
        {
            Mesh shared = null;
            foreach (TileObjectSo tile in FamilyTiles())
            {
                string name = tile.NameString;
                GameObject prefab = PrefabOf(tile);
                SerializedObject hatch = new(prefab.GetComponent<SS3D.Systems.Engineering.MaintenancePanel>());
                SerializedProperty covers = hatch.FindProperty("_covers");
                SerializedProperty insides = hatch.FindProperty("_insides");
                Assert.That(covers.arraySize, Is.EqualTo(2), name);
                Assert.That(insides.arraySize, Is.EqualTo(2), name);
                for (int i = 0; i < insides.arraySize; i++)
                {
                    Transform cover = ((GameObject)covers.GetArrayElementAtIndex(i).objectReferenceValue).transform;
                    GameObject wires = (GameObject)insides.GetArrayElementAtIndex(i).objectReferenceValue;
                    Mesh mesh = wires.GetComponent<MeshFilter>().sharedMesh;
                    shared = shared != null ? shared : mesh;
                    Assert.That(mesh, Is.Not.Null.And.SameAs(shared), name + ": every door draws the one mesh");
                    Assert.That(wires.activeSelf, Is.False, name + ": off while the hatch is shut");
                    Assert.That(wires.transform.parent, Is.SameAs(cover.parent), name);
                    Assert.That(Vector3.Distance(wires.transform.localPosition, cover.localPosition), Is.LessThan(0.001f), name + ": behind its cover");
                    Assert.That(Quaternion.Angle(wires.transform.localRotation, cover.localRotation), Is.LessThan(0.1f), name);
                }
            }
        }

        [Test]
        public void EverySkin_IsOneFamilyOfSolidAndGlassSingleAndDoubleDoors()
        {
            foreach (IGrouping<string, string> family in FamilyTiles()
                         .Select(tile => AssetDatabase.GetAssetPath(tile))
                         .GroupBy(path => System.IO.Path.GetDirectoryName(path)))
            {
                string[] tiles = family.Select(path => AssetDatabase.LoadAssetAtPath<TileObjectSo>(path).NameString).OrderBy(name => name).ToArray();
                Assert.That(family.Key, Does.EndWith("AirlockVariants"), string.Join(", ", tiles));
                string standard = tiles[0];
                if (standard == "ShuttleAirlock")
                {
                    CollectionAssert.AreEqual(new[] { standard }, tiles, "the shuttle's hull airlock has no glass or double doors");
                    continue;
                }

                CollectionAssert.AreEqual(
                    new[] { standard, standard + "Double", standard + "DoubleGlass", standard + "Glass" }, tiles,
                    family.Key + ": the palette labels them Standard, Double, Double Glass and Glass");
            }
        }

        private static float LowestPoint(Mesh mesh, int subMesh)
        {
            Vector3[] vertices = mesh.vertices;
            int[] triangles = mesh.GetTriangles(subMesh);
            Assert.That(triangles.Length, Is.GreaterThan(0), mesh.name + " submesh " + subMesh + " is empty");
            return triangles.Min(index => vertices[index].y);
        }

        private static TileObjectSo[] FamilyTiles() =>
            AssetDatabase.FindAssets("t:TileObjectSo", new[] { DoorTiles })
                .Select(guid => AssetDatabase.GUIDToAssetPath(guid))
                .Where(path => System.IO.Path.GetDirectoryName(path).EndsWith("AirlockVariants"))
                .Select(path => AssetDatabase.LoadAssetAtPath<TileObjectSo>(path))
                .ToArray();

        private static GameObject PrefabOf(TileObjectSo tile) =>
            AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(tile.PrefabAsset.Id));
    }
}
