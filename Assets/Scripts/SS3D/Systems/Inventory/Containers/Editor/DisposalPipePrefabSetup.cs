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
    /// Tier-B recipe for the disposal junctions and sorting junctions (design disposal.md §3): each a copy of the pipe
    /// prefab with the T mesh and an arrow over it showing which way it sends things on. Idempotent. No MenuItem: call
    /// <see cref="SetupAll"/>, or <c>-executeMethod SS3D.Systems.Inventory.Containers.Editor.DisposalPipePrefabSetup.SetupAll</c>.
    /// </summary>
    public static class DisposalPipePrefabSetup
    {
        private const string Folder = "Assets/Content/WorldObjects/Structures/Pipes/Disposals/";
        private const string Template = Folder + "DisposalPipes.prefab";
        private const string TileFolder = "Assets/Content/Data/TileMap/Resources/Structures/Pipes/Disposals/";
        private const string Model = "Assets/Art/Models/Structures/Pipes/DisposalPipes.fbx";
        private const string SortArrowMaterial = Folder + "DisposalSortArrow.mat";
        private const string ArrowChild = "Arrow";

        public static void SetupAll()
        {
            Build(MapImportDisposalResolver.Junction, DisposalPipeKind.Junction, "DisposalPipeTArrowEast", false);
            Build(MapImportDisposalResolver.JunctionFlipped, DisposalPipeKind.JunctionFlipped, "DisposalPipeTArrowWest", false);
            Build(MapImportDisposalResolver.YJunction, DisposalPipeKind.YJunction, "DisposalPipeTArrowSouth", false);
            Build(MapImportDisposalResolver.Sorting, DisposalPipeKind.Sorting, "DisposalPipeTArrowEast", true);
            Build(MapImportDisposalResolver.SortingFlipped, DisposalPipeKind.SortingFlipped, "DisposalPipeTArrowWest", true);
            ImportedItemPrefab.RegisterSound("Assets/Art/Sound/Furniture/Disposal/TG/DisposalTaggerBeep.ogg");
            DB.SaveAssets();
        }

        private static void Build(string name, DisposalPipeKind kind, string arrow, bool sorting)
        {
            string path = Folder + name + ".prefab";
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Template, path, name);

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                root.GetComponent<MeshFilter>().sharedMesh = MeshNamed("DisposalPipeT");

                SerializedObject connector = new(root.GetComponent<DisposalPipeAdjacencyConnector>());
                connector.FindProperty("_kind").enumValueIndex = (int)kind;
                connector.ApplyModifiedPropertiesWithoutUndo();

                Transform child = ImportedItemPrefab.EnsureChild(root, ArrowChild);
                child.gameObject.layer = root.layer;
                if (!child.TryGetComponent(out MeshFilter filter))
                {
                    filter = child.gameObject.AddComponent<MeshFilter>();
                }

                if (!child.TryGetComponent(out MeshRenderer renderer))
                {
                    renderer = child.gameObject.AddComponent<MeshRenderer>();
                }

                filter.sharedMesh = MeshNamed(arrow);
                MeshRenderer body = root.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = sorting ? SortArrow(body.sharedMaterial) : body.sharedMaterial;
                renderer.lightProbeUsage = body.lightProbeUsage;
                renderer.reflectionProbeUsage = body.reflectionProbeUsage;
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

        /// <summary>A sorting junction has no art of its own: its arrow is coloured to tell it apart.</summary>
        private static Material SortArrow(Material from)
        {
            Material material = DB.LoadAssetAtPath<Material>(SortArrowMaterial);
            if (material == null)
            {
                material = new Material(from);
                DB.CreateAsset(material, SortArrowMaterial);
            }

            // The pipe's toon shader: a flat colour in place of the palette texture.
            material.SetTexture("_MainTex", null);
            material.SetColor("_Color", new Color(1f, 0.6f, 0.05f));
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
#endif
