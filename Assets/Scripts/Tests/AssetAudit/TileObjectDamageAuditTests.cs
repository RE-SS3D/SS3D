using System.Collections.Generic;
using System.Linq;
using AssetAudit;
using NUnit.Framework;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.AssetAudit
{
    /// <summary>
    /// Every tile object can be damaged, or its asset says <see cref="TileObjectSo.indestructible"/> (systems/structural-destruction.md).
    /// A chair you cannot break is a missing feature, not a choice; indestructible has to be written down. Fix furniture drift with
    /// SS3D → Structural Damage → Run Content Prefab Recipes.
    /// </summary>
    public sealed class TileObjectDamageAuditTests
    {
        /// <summary>
        /// Ratchet: tile objects on layers structural damage does not reach yet (atmos pipes, cables, wall mounts other than
        /// the APC). Delete an entry when its object becomes damageable; never add one; mark a new object indestructible or give it a damage path.
        /// </summary>
        private static readonly HashSet<string> KnownUndamageable = new()
        {
            // Wire
            "Cables",
            // PipeLeft / PipeMiddle / PipeRight / PipeManifold
            "AtmosphericsPipesSupply", "AtmosphericsPipesMixed", "AtmosphericsPipesWaste", "AtmosManifold3", "AtmosManifold4",
            // PipeSurface
            "GasPump", "AtmosPumpVolume", "AtmosValveDigital", "AtmosValveManual",
            "AtmosFilterL", "AtmosFilterR", "AtmosFilterL2", "AtmosFilterR2", "AtmosMixerL", "AtmosMixerR",
            "AtmosphericsPipesSurface", "AtmosPipesSurfaceBlue", "AtmosPipesSurfaceCyan", "AtmosPipesSurfaceGreen",
            "AtmosPipesSurfaceOrange", "AtmosPipesSurfacePurple", "AtmosPipesSurfaceRed", "AtmosPipesSurfaceYellow",
            // WallMountHigh / WallMountLow without a BreakableDevice
            "LightBulbFixture", "LightTubeFixture", "AirAlarm", "FireAlarm", "LightSwitch", "Mirror",
            "PosterHorizontal", "PosterVertical", "PosterVerticalRipped", "PosterHorizontalRipped",
        };

        private static GameObject PrefabOf(TileObjectSo so)
        {
            string path = so.PrefabAsset != null ? AssetDatabase.GUIDToAssetPath(so.PrefabAsset.Id) : null;
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        private static bool HasBreakableDevice(GameObject prefab) =>
            prefab != null && prefab.GetComponentInChildren<BreakableDevice>(true) != null;

        [Test]
        public void EveryTileObject_IsDamageableOrMarkedIndestructible()
        {
            TileObjectSo[] all = AssetAuditUtilities.AllTileObjectSo();
            Assert.IsNotEmpty(all);
            var problems = new List<string>();
            foreach (TileObjectSo so in all)
            {
                GameObject prefab = PrefabOf(so);
                // IsStructural and IsBlastFloor already answer false for indestructible assets; a BreakableDevice does not ask.
                bool damageable = StructuralIntegrityRules.IsStructural(so) || StructuralIntegrityRules.IsBlastFloor(so)
                    || HasBreakableDevice(prefab);
                bool known = KnownUndamageable.Contains(so.name);
                string path = AssetDatabase.GetAssetPath(so);

                if (so.indestructible && damageable)
                    problems.Add($"{path}: marked indestructible but its prefab has a BreakableDevice");
                else if (so.indestructible && known)
                    problems.Add($"{path}: marked indestructible; delete it from KnownUndamageable");
                else if (!so.indestructible && !damageable && !known)
                    problems.Add($"{path} ({so.layer}): no damage path. Run the structural damage recipes for furniture, "
                        + "or set indestructible on the asset if nothing should ever break it");
                else if (damageable && known)
                    problems.Add($"{path}: damageable now; delete it from KnownUndamageable");
            }

            IEnumerable<string> stale = KnownUndamageable.Except(all.Select(so => so.name));
            problems.AddRange(stale.Select(name => $"KnownUndamageable lists {name}, which no tile object is called"));
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [TestCase("NukeCart")]
        [TestCase("SupermatterCrystal")]
        public void RoundCriticalMachines_SurviveEveryBlast(string assetName)
        {
            TileObjectSo so = AssetAuditUtilities.AllTileObjectSo().Single(asset => asset.name == assetName);
            Assert.IsTrue(so.indestructible, "takes no direct damage");
            Assert.IsTrue(so.holdsPlating, "a hull hole under it would clear it");
        }

        [Test]
        public void DamageableFurniturePrefabs_ShowTheirDamage()
        {
            var missing = new List<string>();
            foreach (TileObjectSo so in AssetAuditUtilities.AllTileObjectSo())
            {
                if (!StructuralIntegrityRules.IsStructural(so) || !FurnitureStacking.IsFurnitureLayer(so.layer))
                    continue;
                GameObject prefab = PrefabOf(so);
                if (prefab == null || prefab.GetComponent<StructuralIntegrityPresenter>() == null)
                    missing.Add(AssetDatabase.GetAssetPath(so));
            }

            Assert.IsEmpty(missing, "Run SS3D → Structural Damage → Run Content Prefab Recipes; these furniture prefabs lack "
                + "a StructuralIntegrityPresenter:\n" + string.Join("\n", missing));
        }
    }
}
