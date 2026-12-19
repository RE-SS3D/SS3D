#if UNITY_EDITOR
using System.Linq;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Furniture;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Atmospherics.Editor
{
    /// <summary>
    /// Gives every plain and heat-exchange pipe what it needs to burst, be welded shut and be wrenched out (atmospherics.md §8): its torn stubs
    /// from <c>AtmosphericPipes.fbx</c>, <see cref="RupturablePipe"/>, <see cref="PipeRepair"/> and the
    /// <see cref="PipeWrench"/> that takes it out. Tier B recipe — no MenuItem.
    /// </summary>
    public static class PipeRuptureSetup
    {
        private const string Model = "Assets/Art/Models/Structures/Pipes/AtmosphericPipes.fbx";
        private const string PipeFolder = "Assets/Content/WorldObjects/Structures/Pipes/Atmospherics/";

        // Lines off the tile's centre have a stub for each end. Heat-exchange pipes have no torn model yet (wishlist) and
        // borrow the Surface pipe's.
        private static readonly (string Prefab, string Stub, string FarStub)[] Pipes =
        {
            ("AtmosPipesSupply", "PipesLayer1Broken1", "PipesLayer1Broken2"),
            ("AtmosPipesMixed", "PipesLayer2Broken", null),
            ("AtmosPipesWaste", "PipesLayer3Broken1", "PipesLayer3Broken2"),
            ("AtmosPipesSurface", "PipesLayer4Broken", null),
            ("AtmosPipesHeatExchange", "PipesLayer4Broken", null),
        };

        /// <summary>The grey and heat-exchange pipes, then the painted ones, whose stubs take the paint.</summary>
        public static void SetupAll()
        {
            foreach ((string prefab, string stub, string farStub) in Pipes)
                WirePrefab(PipeFolder + prefab + ".prefab", FindStub(stub), farStub == null ? null : FindStub(farStub));

            SurfacePipePaintSetup.WireStubs();
        }

        internal static void WirePrefab(string path, Mesh stub, Mesh farStub)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                Wire(root, stub, farStub);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>The torn stub a wired pipe prefab draws.</summary>
        internal static Mesh Stub(GameObject prefab) =>
            (Mesh)new SerializedObject(prefab.GetComponent<RupturablePipe>()).FindProperty("_stub").objectReferenceValue;

        internal static void Wire(GameObject root, Mesh stub, Mesh farStub)
        {
            if (!root.TryGetComponent(out RupturablePipe pipe))
                pipe = root.AddComponent<RupturablePipe>();
            if (!root.TryGetComponent(out PipeRepair _))
                root.AddComponent<PipeRepair>();
            if (!root.TryGetComponent(out PipeWrench _))
                root.AddComponent<PipeWrench>();

            var serialized = new SerializedObject(pipe);
            serialized.FindProperty("_stub").objectReferenceValue = stub;
            serialized.FindProperty("_farStub").objectReferenceValue = farStub;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Mesh FindStub(string name) => DB.LoadAllAssetsAtPath(Model).OfType<Mesh>().First(mesh => mesh.name == name);
    }
}
#endif
