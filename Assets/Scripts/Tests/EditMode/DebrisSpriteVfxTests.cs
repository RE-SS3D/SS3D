using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Atmospherics.Visualization;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>Debris sprite atlas wiring and the burst each material gets.</summary>
    public class DebrisSpriteVfxTests
    {
        [Test]
        public void EveryAtlasSpriteHasASourceFile()
        {
            Assert.AreEqual(DebrisSpriteVfx.Rows, DebrisSpriteVfx.Sprites.Length);
            foreach (string[] row in DebrisSpriteVfx.Sprites)
            {
                Assert.That(row.Length, Is.InRange(1, DebrisSpriteVfx.Columns));
                foreach (string sprite in row)
                    FileAssert.Exists(Path.Combine(DebrisSpriteVfx.SourceFolder, sprite + ".png"));
            }
        }

        [Test]
        public void CatalogPointsAtThePackedAtlas()
        {
            DebrisVfxCatalog catalog = DebrisVfxCatalog.Instance;
            Assert.IsNotNull(catalog, "Run SS3D → Structural Damage → Run Content Prefab Recipes");
            Assert.IsNotNull(catalog.Atlas);
            Assert.AreEqual(DebrisSpriteVfx.Columns * DebrisSpriteVfx.CellSize, catalog.Atlas.width);
            Assert.AreEqual(DebrisSpriteVfx.Rows * DebrisSpriteVfx.CellSize, catalog.Atlas.height);
        }

        [TestCase(StructuralMaterial.Metal, DebrisKind.Metal)]
        [TestCase(StructuralMaterial.Wood, DebrisKind.Wood)]
        [TestCase(StructuralMaterial.Glass, DebrisKind.Glass)]
        public void MaterialPicksItsRow(StructuralMaterial material, DebrisKind expected)
        {
            Assert.AreEqual(expected, DebrisSpriteVfx.ForMaterial(material));
        }

        [Test]
        public void StillAirLeavesDebrisAlone()
        {
            Assert.AreEqual(Vector3.zero, DebrisSpriteVfx.WindDrift(Vector2.zero));
        }

        [Test]
        public void WindCarriesDebrisDownstreamOnTheFloorPlane()
        {
            Vector2 flow = AtmosCellVisualEncoding.EncodeFlow(new Vector3(-3f, 0f, 0f));
            Vector3 drift = DebrisSpriteVfx.WindDrift(flow);
            Assert.Less(drift.x, 0f);
            Assert.AreEqual(0f, drift.y);
            Assert.AreEqual(0f, drift.z, 0.001f);
        }

        [Test]
        public void KnockdownWindIsCappedSoDebrisIsNotFlung()
        {
            Vector3 drift = DebrisSpriteVfx.WindDrift(new Vector2(0f, 1f));
            Assert.AreEqual(DebrisSpriteVfx.MaxCarriedWind * DebrisSpriteVfx.WindCarry, drift.magnitude, 0.001f);
        }

        // Plain steel, hit or brought down: sheet scraps only. A machine: hardware alone on a hit, everything on a break.
        [TestCase(false, true, 0, DebrisSpriteVfx.MetalPlateCount - 1)]
        [TestCase(false, false, 0, DebrisSpriteVfx.MetalPlateCount - 1)]
        [TestCase(true, true, DebrisSpriteVfx.MetalHardwareStart, DebrisSpriteVfx.Columns - 1)]
        [TestCase(true, false, 0, DebrisSpriteVfx.Columns - 1)]
        public void SteelThrowsHardwareOnlyWhereThereIsAMechanism(bool mechanism, bool small, int first, int last)
        {
            ParticleSystem burst = DebrisSpriteVfx.BurstSteel(Vector3.zero, Vector3.up, mechanism, 2, 2f, 0.08f,
                small: small);
            if (burst == null)
                Assert.Ignore("No graphics device: debris is client presentation only.");

            try
            {
                var frames = burst.textureSheetAnimation.frameOverTime;
                Assert.AreEqual(first, Mathf.FloorToInt(frames.constantMin * DebrisSpriteVfx.Columns + 0.001f));
                Assert.AreEqual(last, Mathf.FloorToInt(frames.constantMax * DebrisSpriteVfx.Columns));
            }
            finally
            {
                Object.DestroyImmediate(burst.gameObject);
            }
        }

        [Test]
        public void BlastDebris_KeepsPlainSteelApartFromMachines()
        {
            BlastDebrisPush.Clear();
            BlastDebrisPush.Begin(Vector3.zero, 10f);
            ParticleSystem plain = null;
            ParticleSystem machine = null;
            try
            {
                plain = DebrisSpriteVfx.BurstSteel(new Vector3(3f, 1f, 0f), Vector3.up, false, 3, 2f, 0.1f);
                if (plain == null)
                    Assert.Ignore("No graphics device: debris is client presentation only.");
                machine = DebrisSpriteVfx.BurstSteel(new Vector3(5f, 1f, 0f), Vector3.up, true, 3, 2f, 0.1f);

                Assert.AreNotSame(plain, machine);
                float top = plain.textureSheetAnimation.frameOverTime.constantMax * DebrisSpriteVfx.Columns;
                Assert.Less(top, DebrisSpriteVfx.MetalPlateCount, "A blast must not hand plain steel a machine's bolts");
            }
            finally
            {
                BlastDebrisPush.Clear();
                if (plain != null)
                    Object.DestroyImmediate(plain.gameObject);
                if (machine != null)
                    Object.DestroyImmediate(machine.gameObject);
            }
        }

        // A casing with no mechanism breaks as steel whatever its debris kind says; so does a metal one.
        [TestCase(true, DebrisKind.Electronics, DebrisKind.Electronics)]
        [TestCase(true, DebrisKind.Glass, DebrisKind.Glass)]
        [TestCase(true, DebrisKind.Metal, null)]
        [TestCase(false, DebrisKind.Electronics, null)]
        [TestCase(false, DebrisKind.Glass, null)]
        [TestCase(false, DebrisKind.Metal, null)]
        public void ABrokenDeviceThrowsItsKindOnlyWithAMechanism(bool throwsHardware, DebrisKind kind, DebrisKind? expected)
        {
            Assert.AreEqual(expected, BreakableDevice.BreakDebris(throwsHardware, kind));
        }

        [Test]
        public void EveryDamageableMachineIsMarkedAsHavingAMechanism()
        {
            const string machines = "Assets/Content/Data/TileMap/Resources/Furniture/Machines";
            // Machines filed outside that folder.
            const string jukebox = "Assets/Content/Data/TileMap/Resources/Furniture/Generic/JukeboxBlueGreen.asset";
            List<string> paths = AssetDatabase.FindAssets("t:TileObjectSo", new[] { machines })
                .Select(guid => AssetDatabase.GUIDToAssetPath(guid))
                .Append(jukebox)
                .ToList();

            int checkedCount = 0;
            foreach (string path in paths)
            {
                TileObjectSo tile = AssetDatabase.LoadAssetAtPath<TileObjectSo>(path);
                if (!tile.structuralDamageEnabled)
                    continue;

                checkedCount++;
                Assert.IsTrue(StructuralMaterials.HasMechanism(tile), $"Tick Has Mechanism on {path}");
            }

            Assert.Greater(checkedCount, 0);
        }

        [TestCase("Structures/Doors/AirlockVariants/Airlock", true)]
        [TestCase("Structures/Walls/SteelWall", false)]
        [TestCase("Furniture/Generic/Tables/TableSteel", false)]
        [TestCase("Furniture/Storage/Lockers/Locker", false)]
        public void DoorsHaveAMechanismAndPlainSteelDoesNot(string asset, bool expected)
        {
            TileObjectSo tile = AssetDatabase.LoadAssetAtPath<TileObjectSo>(
                $"Assets/Content/Data/TileMap/Resources/{asset}.asset");
            Assert.IsNotNull(tile, asset);
            Assert.AreEqual(expected, StructuralMaterials.HasMechanism(tile));
        }

        [Test]
        public void BlastDebris_SharesOneEmitterPerBlast_AndFliesOutward()
        {
            BlastDebrisPush.Clear();
            BlastDebrisPush.Begin(Vector3.zero, 10f);
            ParticleSystem first = null;
            try
            {
                first = DebrisSpriteVfx.Burst(new Vector3(3f, 1f, 0f), Vector3.up, DebrisKind.Metal, 5, 2f, 0.1f);
                if (first == null)
                    Assert.Ignore("No graphics device: debris is client presentation only.");
                ParticleSystem second = DebrisSpriteVfx.Burst(new Vector3(5f, 1f, 0f), Vector3.up, DebrisKind.Metal, 4, 2f, 0.1f);

                Assert.AreSame(first, second, "A blast's breaks share one emitter, not one each");
                Assert.AreEqual(DebrisSpriteVfx.MaxBlastParticles, first.main.maxParticles);
                var particles = new ParticleSystem.Particle[16];
                int count = first.GetParticles(particles);
                Assert.AreEqual(9, count, "Every fragment is kept");
                for (int i = 0; i < count; i++)
                    Assert.Greater(particles[i].velocity.x, 0f, "East of the epicenter, thrown east");
            }
            finally
            {
                BlastDebrisPush.Clear();
                if (first != null)
                    Object.DestroyImmediate(first.gameObject);
            }
        }

        [TestCase(DebrisKind.Glass)]
        [TestCase(DebrisKind.Electronics)]
        public void BurstDrawsOnlyFromItsKindsSprites(DebrisKind kind)
        {
            ParticleSystem burst = DebrisSpriteVfx.Burst(Vector3.zero, Vector3.up, kind, 6, 2f, 0.1f);
            if (burst == null)
                Assert.Ignore("No graphics device: debris is client presentation only.");

            try
            {
                var sheet = burst.textureSheetAnimation;
                Assert.AreEqual((int)kind, sheet.rowIndex);
                Assert.AreEqual(6, burst.main.maxParticles);
                // Frames are normalised across the row; the top must stay inside the sprites this row holds.
                float lastFrame = sheet.frameOverTime.constantMax * DebrisSpriteVfx.Columns;
                Assert.Less(lastFrame, DebrisSpriteVfx.Sprites[(int)kind].Length);
                Assert.Greater(lastFrame, DebrisSpriteVfx.Sprites[(int)kind].Length - 1);
            }
            finally
            {
                Object.DestroyImmediate(burst.gameObject);
            }
        }
    }
}
