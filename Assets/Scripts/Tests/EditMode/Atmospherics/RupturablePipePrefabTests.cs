using NUnit.Framework;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Furniture;
using UnityEditor;
using UnityEngine;

namespace EditorTests.Atmospherics
{
    /// <summary>Which pipe prefabs can burst: plain, painted and heat-exchange ones, with a torn model to show for it.</summary>
    public sealed class RupturablePipePrefabTests
    {
        private const string Folder = "Assets/Content/WorldObjects/Structures/Pipes/Atmospherics/";

        [TestCase("AtmosPipesSupply", true)]
        [TestCase("AtmosPipesMixed", false)]
        [TestCase("AtmosPipesWaste", true)]
        [TestCase("AtmosPipesSurface", false)]
        [TestCase("AtmosPipesHeatExchange", false)]
        [TestCase("SurfacePaint/AtmosPipesSurfaceRed", false)]
        [TestCase("SurfacePaint/AtmosPipesSurfaceBlue", false)]
        [TestCase("SurfacePaint/AtmosPipesSurfaceCyan", false)]
        [TestCase("SurfacePaint/AtmosPipesSurfaceGreen", false)]
        [TestCase("SurfacePaint/AtmosPipesSurfaceOrange", false)]
        [TestCase("SurfacePaint/AtmosPipesSurfacePurple", false)]
        [TestCase("SurfacePaint/AtmosPipesSurfaceYellow", false)]
        public void Pipe_CanBurst_AndBeWelded(string prefabName, bool offCentre)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + prefabName + ".prefab");
            Assert.IsNotNull(prefab.GetComponent<PipeRepair>());
            var pipe = new SerializedObject(prefab.GetComponent<RupturablePipe>());
            Assert.IsNotNull(pipe.FindProperty("_stub").objectReferenceValue);
            Assert.That(pipe.FindProperty("_farStub").objectReferenceValue != null, Is.EqualTo(offCentre));
        }

        [Test]
        public void Junction_NeverBursts() =>
            Assert.IsNull(AssetDatabase.LoadAssetAtPath<GameObject>(FindPrefab("AtmosPipesHeatExchangeJunction")).GetComponent<RupturablePipe>());

        private static string FindPrefab(string name) =>
            AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets($"{name} t:Prefab", new[] { Folder.TrimEnd('/') })[0]);
    }
}
