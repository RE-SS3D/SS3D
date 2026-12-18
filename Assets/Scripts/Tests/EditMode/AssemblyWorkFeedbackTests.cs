using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Rendering.URP;
using SS3D.Systems.Assembly;
using SS3D.Systems.Construction;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.StructuralDamage;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// Guards assembly/construction work feedback: consumable held items hide during timed steps
    /// (tools never hide), every recipe resolves a material VFX flavor, and work smoke/sprite helpers
    /// use <see cref="RendererHiding.Reason.InUse"/> cleanly without colliding with other hiding reasons.
    /// </summary>
    public sealed class AssemblyWorkFeedbackTests
    {
        [Test]
        public void ShouldHideHeldItem_HidesTimedConsumablesAndNeverTools_OrWhatNothingHolds()
        {
            int toolCount = 0;
            int hiddenCount = 0;

            foreach (AssemblyStepRule step in AssemblyRecipes.Steps)
            {
                bool hidden = AssemblyWorkCueClassifier.ShouldHideHeldItem(step);
                if (step.Requirement == AssemblyRequirementKind.Tool)
                {
                    toolCount++;
                    Assert.IsFalse(hidden, $"Tool step '{step.GenericName}' ({step.Tool}) must never hide the held tool");
                }
                else if (step.Requirement == AssemblyRequirementKind.Nearby)
                {
                    Assert.IsFalse(hidden, $"Step '{step.GenericName}' holds nothing, so it hides nothing");
                }
                else if (step.Seconds > 0f)
                {
                    hiddenCount++;
                    Assert.IsTrue(hidden, $"Timed consumable step '{step.GenericName}' should hide its held material");
                }
                else
                {
                    Assert.IsFalse(hidden, $"Instant step '{step.GenericName}' has no duration to hide its item");
                }
            }

            Assert.Greater(toolCount, 0);
            Assert.Greater(hiddenCount, 0);
        }

        [Test]
        public void ClassifyVfx_CoversEveryStepAndPicksExpectedMaterialFlavor()
        {
            foreach (AssemblyStepRule step in AssemblyRecipes.Steps)
            {
                AssemblyWorkVfxKind vfx = AssemblyWorkCueClassifier.ClassifyVfx(step);
                Assert.AreNotEqual(AssemblyWorkVfxKind.None, vfx, $"Step '{step.GenericName}' should pick a VFX flavor");
            }

            Assert.AreEqual(AssemblyWorkVfxKind.Machinery,
                AssemblyWorkCueClassifier.ClassifyVfx(AssemblyRecipes.GetByGenericName("ConstructionBuildMachineFrame")));
            Assert.AreEqual(AssemblyWorkVfxKind.Machinery,
                AssemblyWorkCueClassifier.ClassifyVfx(AssemblyRecipes.GetByGenericName("ConstructionWeldMachineFrame")));
            foreach (string plainSteel in new[]
                     {
                         "ConstructionPlaceGirder", "ConstructionPlateGirder", "ConstructionCutSeams",
                         "ConstructionDismantleGirder", "AssemblyDismantleSteelTable",
                     })
            {
                Assert.AreEqual(AssemblyWorkVfxKind.Metal,
                    AssemblyWorkCueClassifier.ClassifyVfx(AssemblyRecipes.GetByGenericName(plainSteel)), plainSteel);
            }

            // The same repair on a door or a machine throws its hardware.
            AssemblyStepRule repair = AssemblyRecipes.GetByGenericName("ConstructionRepairStructure");
            Assert.AreEqual(AssemblyWorkVfxKind.Metal, AssemblyWorkCueClassifier.ClassifyVfx(repair));
            Assert.AreEqual(AssemblyWorkVfxKind.Machinery,
                AssemblyWorkCueClassifier.ClassifyVfx(repair, mechanism: true));

            Assert.AreEqual(AssemblyWorkVfxKind.Glass,
                AssemblyWorkCueClassifier.ClassifyVfx(AssemblyRecipes.GetByGenericName("ConstructionGlazeGirder")));
            Assert.AreEqual(AssemblyWorkVfxKind.Glass,
                AssemblyWorkCueClassifier.ClassifyVfx(AssemblyRecipes.GetByGenericName("AssemblyAttachSpearHead")));
            Assert.AreEqual(AssemblyWorkVfxKind.Wiring,
                AssemblyWorkCueClassifier.ClassifyVfx(AssemblyRecipes.GetByGenericName("AssemblyWireFrame")));
            Assert.AreEqual(AssemblyWorkVfxKind.Wiring,
                AssemblyWorkCueClassifier.ClassifyVfx(AssemblyRecipes.GetByGenericName("AssemblyUnwireFrame")));
            Assert.AreEqual(AssemblyWorkVfxKind.Wiring,
                AssemblyWorkCueClassifier.ClassifyVfx(AssemblyRecipes.GetByGenericName("AssemblyWireRod")));
            Assert.AreEqual(AssemblyWorkVfxKind.Electronics,
                AssemblyWorkCueClassifier.ClassifyVfx(AssemblyRecipes.GetByGenericName("AssemblyInstallBoard")));
            Assert.AreEqual(AssemblyWorkVfxKind.Electronics,
                AssemblyWorkCueClassifier.ClassifyVfx(AssemblyRecipes.GetByGenericName("AssemblyFinishFrame")));
            Assert.AreEqual(AssemblyWorkVfxKind.Electronics,
                AssemblyWorkCueClassifier.ClassifyVfx(AssemblyRecipes.GetByGenericName("AssemblyTeardownMachine")));

            AssemblyStepRule insertPart = AssemblyRecipes.GetByGenericName("AssemblyInsertPart");
            Assert.AreEqual(AssemblyWorkVfxKind.Electronics,
                AssemblyWorkCueClassifier.ClassifyVfx(insertPart, AssemblyNames.Capacitor));
            Assert.AreEqual(AssemblyWorkVfxKind.Glass,
                AssemblyWorkCueClassifier.ClassifyVfx(insertPart, AssemblyNames.GlassSheet));
            Assert.AreEqual(AssemblyWorkVfxKind.Wiring,
                AssemblyWorkCueClassifier.ClassifyVfx(insertPart, AssemblyNames.ElectricalCable));

            AssemblyStepRule layFloor = AssemblyRecipes.GetByGenericName("ConstructionPlaceFloorTile");
            Assert.AreEqual(AssemblyWorkVfxKind.Wood, AssemblyWorkCueClassifier.ClassifyVfx(layFloor, "FloorTileWood"));
            Assert.AreEqual(AssemblyWorkVfxKind.Metal, AssemblyWorkCueClassifier.ClassifyVfx(layFloor, "FloorTileGrey"));

            AssemblyStepRule pryFloor = AssemblyRecipes.GetByGenericName("ConstructionPryTile");
            Assert.AreEqual(AssemblyWorkVfxKind.Wood, AssemblyWorkCueClassifier.ClassifyVfx(pryFloor, null, "FloorWood"));
            Assert.AreEqual(AssemblyWorkVfxKind.Metal, AssemblyWorkCueClassifier.ClassifyVfx(pryFloor, null, "TileGrey"));
        }

        [Test]
        public void ElectronicsWireStart_PointsToFirstWireSpriteInAtlas()
        {
            string[] row = DebrisSpriteVfx.Sprites[(int)DebrisKind.Electronics];
            Assert.Less(DebrisSpriteVfx.ElectronicsWireStart, row.Length);
            StringAssert.StartsWith("ParticleElectronicsWire", row[DebrisSpriteVfx.ElectronicsWireStart]);
        }

        [Test]
        public void HideHeldItem_UsesInUseReasonAndPreservesOtherHidingReasons()
        {
            GameObject root = new("TestConsumableItem");
            try
            {
                Item item = root.AddComponent<Item>();
                MeshRenderer mesh = root.AddComponent<MeshRenderer>();
                GameObject child = new("SubMesh");
                child.transform.SetParent(root.transform, false);
                MeshRenderer childMesh = child.AddComponent<MeshRenderer>();

                List<Renderer> tracked = new();
                ConstructionWorkVfx.HideHeldItem(item, tracked);

                Assert.AreEqual(2, tracked.Count);
                Assert.IsTrue(mesh.forceRenderingOff);
                Assert.IsTrue(childMesh.forceRenderingOff);
                Assert.IsTrue(RendererHiding.IsHidden(mesh, RendererHiding.Reason.InUse));
                Assert.IsFalse(RendererHiding.IsHidden(mesh, RendererHiding.Reason.Stored));

                // Overlapping Stored reason must survive UnhideRenderers.
                RendererHiding.Set(mesh, RendererHiding.Reason.Stored, true);
                ConstructionWorkVfx.UnhideRenderers(tracked);

                Assert.AreEqual(0, tracked.Count);
                Assert.IsFalse(RendererHiding.IsHidden(mesh, RendererHiding.Reason.InUse));
                Assert.IsTrue(RendererHiding.IsHidden(mesh, RendererHiding.Reason.Stored));
                Assert.IsTrue(mesh.forceRenderingOff, "Stored reason keeps renderer hidden after InUse clears");
                Assert.IsFalse(childMesh.forceRenderingOff, "Child with no other reason becomes visible again");

                RendererHiding.Set(mesh, RendererHiding.Reason.Stored, false);
                Assert.IsFalse(mesh.forceRenderingOff);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void PlainSteelWork_ThrowsNoBoltsOrMechanicParts()
        {
            HashSet<ParticleSystem> before = new(Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None));
            ConstructionWorkVfx.EmitWorkPulse(Vector3.zero, Vector3.forward, AssemblyWorkVfxKind.Metal);
            ConstructionWorkVfx.EmitCompleteBurst(Vector3.zero, Vector3.forward, AssemblyWorkVfxKind.Metal);
            List<ParticleSystem> spawned = new(Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None));
            spawned.RemoveAll(before.Contains);
            try
            {
                List<ParticleSystem> debris = spawned.FindAll(p => p.textureSheetAnimation.enabled);
                if (debris.Count == 0)
                {
                    Assert.Ignore("No graphics device: work VFX is client presentation only.");
                }

                foreach (ParticleSystem emitter in debris)
                {
                    ParticleSystem.MinMaxCurve frames = emitter.textureSheetAnimation.frameOverTime;
                    int first = Mathf.FloorToInt(frames.constantMin * DebrisSpriteVfx.Columns);
                    int last = Mathf.FloorToInt(frames.constantMax * DebrisSpriteVfx.Columns);
                    for (int i = first; i <= last; i++)
                    {
                        StringAssert.StartsWith("ParticleMechanicalPlate",
                            DebrisSpriteVfx.Sprites[(int)DebrisKind.Metal][i]);
                    }

                    Assert.Less(last, DebrisSpriteVfx.MetalPlateCount, "the bolted machine panel is left out");
                }
            }
            finally
            {
                foreach (ParticleSystem particles in spawned)
                {
                    Object.DestroyImmediate(particles.gameObject);
                }
            }
        }

        [TestCase(AssemblyWorkVfxKind.Metal)]
        [TestCase(AssemblyWorkVfxKind.Machinery)]
        [TestCase(AssemblyWorkVfxKind.Glass)]
        [TestCase(AssemblyWorkVfxKind.Wood)]
        [TestCase(AssemblyWorkVfxKind.Electronics)]
        [TestCase(AssemblyWorkVfxKind.Wiring)]
        public void EmitWorkPulseAndCompleteBurst_SpawnSmokeWhenGraphicsAvailable(AssemblyWorkVfxKind kind)
        {
            ParticleSystem pulse = ConstructionWorkVfx.EmitWorkPulse(Vector3.zero, Vector3.forward, kind);
            ParticleSystem burst = ConstructionWorkVfx.EmitCompleteBurst(Vector3.zero, Vector3.forward, kind);
            if (pulse == null || burst == null)
            {
                Assert.Ignore("No graphics device: work VFX is client presentation only.");
            }

            try
            {
                Assert.GreaterOrEqual(pulse.transform.position.y, 0.22f, "Floor work smoke lifts above floor collider");
                Assert.GreaterOrEqual(burst.transform.position.y, 0.22f);
                Assert.Greater(burst.main.maxParticles, pulse.main.maxParticles, "Completion burst is fuller than a mid-work pulse");
            }
            finally
            {
                Object.DestroyImmediate(pulse.gameObject);
                Object.DestroyImmediate(burst.gameObject);
            }
        }
    }
}
