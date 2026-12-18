#if UNITY_EDITOR
using System;
using System.Linq;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using SS3D.Systems.Tile.MapImport;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Tier-B recipe for the disposal junctions, sorting junctions and rotators (design disposal.md §3): each a copy of the
    /// pipe prefab with the T or cross mesh and the marking /tg/ draws on that piece over it. Idempotent. No MenuItem: call
    /// <see cref="SetupAll"/>, or <c>-executeMethod SS3D.Systems.Inventory.Containers.Editor.DisposalPipePrefabSetup.SetupAll</c>.
    /// </summary>
    public static class DisposalPipePrefabSetup
    {
        private const string Folder = "Assets/Content/WorldObjects/Structures/Pipes/Disposals/";
        private const string Template = Folder + "DisposalPipes.prefab";
        private const string TileFolder = "Assets/Content/Data/TileMap/Resources/Structures/Pipes/Disposals/";
        private const string Model = "Assets/Art/Models/Structures/Pipes/DisposalPipes.fbx";
        private const string ArrowChild = "Arrow";

        public static void SetupAll()
        {
            // A plain junction's arrow points the way it sends things on: ahead, or down the stem of the Y.
            Build(MapImportDisposalResolver.Junction, DisposalPipeKind.Junction, "DisposalPipeT", "DisposalPipeArrowSimple", 0f);
            Build(MapImportDisposalResolver.JunctionFlipped, DisposalPipeKind.JunctionFlipped, "DisposalPipeT",
                "DisposalPipeArrowSimple", 180f);
            Build(MapImportDisposalResolver.YJunction, DisposalPipeKind.YJunction, "DisposalPipeT", "DisposalPipeArrowSimple", 90f);
            Build(MapImportDisposalResolver.Sorting, DisposalPipeKind.Sorting, "DisposalPipeT", "DisposalPipeTArrowEastSorting", 0f);
            Build(MapImportDisposalResolver.SortingFlipped, DisposalPipeKind.SortingFlipped, "DisposalPipeT",
                "DisposalPipeTArrowWestSorting", 0f);
            Build(MapImportDisposalResolver.Rotator, DisposalPipeKind.Rotator, "DisposalPipeX", "DisposalPipeArrowRotatorSimple", 0f);
            Build(MapImportDisposalResolver.RotatorFlipped, DisposalPipeKind.RotatorFlipped, "DisposalPipeX",
                "DisposalPipeArrowRotatorSimpleInverted", 0f);
            BuildTrunk();
            ImportedItemPrefab.RegisterSound("Assets/Art/Sound/Furniture/Disposal/TG/DisposalTaggerBeep.ogg");
            DB.SaveAssets();
        }

        private static void Build(string name, DisposalPipeKind kind, string body, string arrow, float arrowYaw)
        {
            string path = Folder + name + ".prefab";
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Template, path, name);

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                root.GetComponent<MeshFilter>().sharedMesh = MeshNamed(body);

                SerializedObject connector = new(root.GetComponent<DisposalPipeAdjacencyConnector>());
                connector.FindProperty("_kind").enumValueIndex = (int)kind;
                connector.ApplyModifiedPropertiesWithoutUndo();

                Transform child = ImportedItemPrefab.EnsureChild(root, ArrowChild);
                child.gameObject.layer = root.layer;
                child.localRotation = Quaternion.Euler(0f, arrowYaw, 0f);
                if (!child.TryGetComponent(out MeshFilter filter))
                {
                    filter = child.gameObject.AddComponent<MeshFilter>();
                }

                if (!child.TryGetComponent(out MeshRenderer renderer))
                {
                    renderer = child.gameObject.AddComponent<MeshRenderer>();
                }

                filter.sharedMesh = MeshNamed(arrow);
                MeshRenderer pipe = root.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = pipe.sharedMaterial;
                renderer.lightProbeUsage = pipe.lightProbeUsage;
                renderer.reflectionProbeUsage = pipe.reflectionProbeUsage;
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            RegisterTile(reference, path, name, TileFolder + "DisposalPipes.asset", TileFolder + name + ".asset");
        }

        /// <summary>The bend up into a machine, which a pipe under one already wears.</summary>
        internal static Mesh TrunkMesh(DisposalPipeAdjacencyConnector segment)
        {
            Mesh mesh = new SerializedObject(segment).FindProperty("_pipeAdjacency.verticalMesh").objectReferenceValue as Mesh;
            return mesh != null ? mesh : throw new InvalidOperationException("The disposal pipe has no vertical mesh");
        }

        private static void BuildTrunk()
        {
            const string name = MapImportDisposalResolver.Trunk;
            string path = Folder + name + ".prefab";
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Template, path, name);

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                DisposalPipeAdjacencyConnector pipe = root.GetComponent<DisposalPipeAdjacencyConnector>();
                root.GetComponent<MeshFilter>().sharedMesh = TrunkMesh(pipe);
                SerializedObject connector = new(pipe);
                connector.FindProperty("_kind").enumValueIndex = (int)DisposalPipeKind.Trunk;
                connector.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            RegisterTile(reference, path, name, TileFolder + "DisposalPipes.asset", TileFolder + name + ".asset");
        }

        /// <summary>
        /// As <see cref="ImportedItemPrefab.Register"/>, with a tile object in place of an item's: the prefab goes into the
        /// Items database and gets a <see cref="TileObjectSo"/> copied from <paramref name="templateTile"/>.
        /// </summary>
        internal static TileObjectSo RegisterTile(ObjectAssetReference reference, string path, string name, string templateTile,
            string tilePath)
        {
            SS3D.Data.AssetDatabases.AssetDatabase items =
                DB.LoadAssetAtPath<SS3D.Data.AssetDatabases.AssetDatabase>("Assets/Content/Data/Databases/Items.asset");
            AddressableAssetSettingsDefaultObject.Settings.CreateOrMoveEntry(reference.Id, items.AssetGroup).address = name;
            items.Assets[reference.Id] = DB.LoadAssetAtPath<GameObject>(path);
            EditorUtility.SetDirty(items);

            if (DB.LoadAssetAtPath<TileObjectSo>(tilePath) == null && !DB.CopyAsset(templateTile, tilePath))
            {
                throw new InvalidOperationException("Cannot create " + tilePath);
            }

            TileObjectSo tile = DB.LoadAssetAtPath<TileObjectSo>(tilePath);
            tile.name = name;
            tile.PrefabAsset = reference;
            EditorUtility.SetDirty(tile);
            return tile;
        }

        private static Mesh MeshNamed(string name)
        {
            Mesh found = DB.LoadAllAssetsAtPath(Model).OfType<Mesh>().FirstOrDefault(mesh => mesh.name == name);
            return found != null ? found : throw new InvalidOperationException("No mesh " + name + " in " + Model);
        }
    }
}
#endif
