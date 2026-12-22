using NUnit.Framework;
using SS3D.Rendering.URP;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Systems.Tile;
using SS3D.Systems.Vision;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The rules behind meson goggles and the T-ray scanner (<c>fov.md</c> §6a, §6b): which structure meson vision shows,
    /// where each is worn or carried for it to work, and how their draws batch. The live picture is the
    /// <c>scenarios:Meson</c> PlayMode category and VisionShots.
    /// </summary>
    public class MesonVisionTests
    {
        private GameObject _scanner;
        private Mesh _mesh;

        [TearDown]
        public void TearDown()
        {
            if (_scanner != null)
                Object.DestroyImmediate(_scanner);
            if (_mesh != null)
                Object.DestroyImmediate(_mesh);
        }

        [TestCase(TileObjectGenericType.Floor, true, false, MesonStructureSet.Part.Whole)]
        [TestCase(TileObjectGenericType.Plenum, false, false, MesonStructureSet.Part.Whole)]
        [TestCase(TileObjectGenericType.Wall, true, false, MesonStructureSet.Part.Whole)]
        public void Mesons_ShowFloorsPlatingAndWallsWhole(TileObjectGenericType type, bool blocksVision, bool isWindow, MesonStructureSet.Part expected)
        {
            Assert.AreEqual(expected, MesonStructureSet.Classify(type, blocksVision, isWindow));
        }

        [TestCase(TileObjectGenericType.Door, true, false)]
        [TestCase(TileObjectGenericType.Wall, true, true)]
        [TestCase(TileObjectGenericType.Wall, false, false)]
        public void Mesons_ShowOnlyTheFloorOfDoorsAndWindows(TileObjectGenericType type, bool blocksVision, bool isWindow)
        {
            // /tg/ SEE_TURFS: the floor under a door or a window, never the door or the pane, so an open door can't be told apart.
            Assert.AreEqual(MesonStructureSet.Part.FloorPartsOnly, MesonStructureSet.Classify(type, blocksVision, isWindow));
        }

        [TestCase(TileObjectGenericType.Table)]
        [TestCase(TileObjectGenericType.Pipe)]
        [TestCase(TileObjectGenericType.Cable)]
        [TestCase(TileObjectGenericType.None)]
        public void Mesons_NeverShowObjects(TileObjectGenericType type)
        {
            Assert.AreEqual(MesonStructureSet.Part.None, MesonStructureSet.Classify(type, true, false));
        }

        [Test]
        public void Mesons_ReachFifteenTilesAcross_TRayReachesThreeEachWay()
        {
            Assert.AreEqual(15, (MesonStructureSet.Reach * 2) + 1);
            Assert.AreEqual(3, TRayRevealSet.Reach);
        }

        [Test]
        public void TRay_ShowsCablePipesAndDisposal_NotThePlating()
        {
            CollectionAssert.AreEquivalent(
                new[] { TileLayer.Wire, TileLayer.Disposal, TileLayer.PipeLeft, TileLayer.PipeMiddle, TileLayer.PipeRight },
                TRayRevealSet.Layers);
        }

        [TestCase(ContainerType.Glasses, true, true)]
        [TestCase(ContainerType.Hand, true, false)]
        [TestCase(ContainerType.Pocket, true, false)]
        [TestCase(ContainerType.Head, true, false)]
        [TestCase(ContainerType.Glasses, false, false)]
        public void MesonGoggles_WorkOnlyWornOverTheEyes(ContainerType slot, bool isMesonGoggles, bool expected)
        {
            Assert.AreEqual(expected, VisionAids.GivesMesonVision(slot, isMesonGoggles));
        }

        [TestCase(ContainerType.Hand)]
        [TestCase(ContainerType.Pocket)]
        [TestCase(ContainerType.Belt)]
        [TestCase(ContainerType.SuitStorage)]
        public void TRayScanner_OffersItsSwitchAnywhereOnTheBody(ContainerType slot)
        {
            _scanner = new GameObject("TRayScanner");
            TRayScanner scanner = _scanner.AddComponent<TRayScanner>();

            Assert.IsTrue(scanner.OffersAbilityIn(slot));
            Assert.IsFalse(scanner.IsOn, "A scanner starts off (/tg/ t_scanner var/on = FALSE).");
        }

        [Test]
        public void DrawList_BatchesByMeshSubmeshAndMaterial()
        {
            _mesh = new Mesh { subMeshCount = 1 };
            var list = new VisionDrawList();
            var material = new Material(Shader.Find("Hidden/InternalErrorShader"));
            try
            {
                list.Add(_mesh, 0, Matrix4x4.identity);
                list.Add(_mesh, 0, Matrix4x4.Translate(Vector3.right));
                list.Add(_mesh, 0, Matrix4x4.identity, material);
                list.Add(_mesh, 1, Matrix4x4.identity);

                Assert.AreEqual(2, list.Batches.Count, "Same mesh and source share a batch; a missing submesh is skipped.");
                Assert.AreEqual(3, list.InstanceCount);
                Assert.AreEqual(2, list.Batches[0].Count);

                list.Clear();
                Assert.AreEqual(0, list.Batches.Count);
                Assert.AreEqual(0, list.InstanceCount);
            }
            finally
            {
                Object.DestroyImmediate(material);
            }
        }

        [TestCase(VisionRendererFeature.MesonMaterialPath, "Vision/VisionMeson")]
        [TestCase(VisionRendererFeature.TRayMaterialPath, "Vision/VisionTRay")]
        public void PassMaterials_AreSavedWithInstancing_SoPlayerBuildsKeepTheVariant(string path, string shader)
        {
            var material = Resources.Load<Material>(path);

            Assert.IsNotNull(material, $"No saved material at Resources/{path}: the pass never draws.");
            Assert.AreEqual(shader, material.shader.name);
            Assert.IsTrue(material.enableInstancing, $"{path} needs GPU Instancing on, or player builds strip the variant it draws with.");
        }
    }
}
