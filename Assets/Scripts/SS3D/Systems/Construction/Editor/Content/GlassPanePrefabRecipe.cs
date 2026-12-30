#if UNITY_EDITOR
using FishNet.Managing.Object;
using FishNet.Object;
using SS3D.Data.AssetDatabases;
using SS3D.Editor.PrefabKit;
using SS3D.Systems.Assembly;
using SS3D.Systems.Examine;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections.DualGrid;
using SS3D.Systems.Tile.TileMapCreator;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Construction.Editor
{
    /// <summary>
    /// Tier-B recipe for the glass pane (<see cref="GlassPaneRules"/>, owner 2026-12-24). From <c>GlassPane.fbx</c>
    /// (<c>Tools/export_glass_pane.py</c>) it copies the grille's prefab, gives it the pane's four cuts
    /// (<see cref="GlassPaneShape"/>) and a box as thin as the glass on the tile's north side, and registers it as a tile on
    /// <see cref="TileLayer.GlassPane"/>. Idempotent; runs from <b>SS3D → Construction → Run Content Prefab Recipes</b>.
    /// </summary>
    public static class GlassPanePrefabRecipe
    {
        public const string Model = "Assets/Art/Models/Structures/Walls/GlassPane.fbx";
        public const string PrefabPath = DualGridWallPrefabRecipe.PrefabFolder + GlassPaneRules.AssetName + ".prefab";
        public const string TilePath = DualGridWallPrefabRecipe.TileFolder + GlassPaneRules.AssetName + ".asset";

        private const string SourcePrefab = DualGridWallPrefabRecipe.PrefabFolder + GlassPanelRules.Grille + ".prefab";
        private const string GlassPrefab = DualGridWallPrefabRecipe.PrefabFolder + GlassPanelRules.GlassPanel + ".prefab";

        /// <summary>Mesh names in <see cref="GlassPanePiece"/> order.</summary>
        private static readonly string[] MeshNames =
        {
            "GlassPane", "GlassPaneCornerRight", "GlassPaneCornerLeft", "GlassPaneCornerBoth",
        };

        public static int SetupAll()
        {
            int changed = EnsureModelImport() ? 1 : 0;
            Mesh[] pieces = LoadPieces();
            if (pieces == null)
                return changed;

            bool copied = false;
            if (DB.LoadAssetAtPath<GameObject>(PrefabPath) == null)
            {
                if (!DB.CopyAsset(SourcePrefab, PrefabPath))
                {
                    Debug.LogError($"[GlassPanePrefabRecipe] Could not copy {SourcePrefab} to {PrefabPath}");
                    return changed;
                }

                copied = true;
                changed++;
            }

            TileObjectSo tile = RegisterTile();
            changed += WirePrefab(pieces, tile, copied) ? 1 : 0;
            changed += DualGridWallPrefabRecipe.RegisterFishNetPrefab(PrefabPath) ? 1 : 0;
            DualGridWallPrefabRecipe.Save(tile, tile.PrefabAsset);
            DualGridWallPrefabRecipe.RegenerateMapEditorCatalog();
            return changed;
        }

        /// <summary>Read/Write on: damage finds the pane a shot meets by its mesh.</summary>
        private static bool EnsureModelImport()
        {
            if (AssetImporter.GetAtPath(Model) is not ModelImporter importer
                || (importer.isReadable && importer.materialImportMode == ModelImporterMaterialImportMode.None
                    && importer.importNormals == ModelImporterNormals.Import))
                return false;

            importer.isReadable = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.SaveAndReimport();
            return true;
        }

        private static Mesh[] LoadPieces()
        {
            Mesh[] pieces = new Mesh[MeshNames.Length];
            foreach (Object asset in DB.LoadAllAssetsAtPath(Model))
            {
                int index = asset is Mesh ? System.Array.IndexOf(MeshNames, asset.name) : -1;
                if (index >= 0)
                    pieces[index] = (Mesh)asset;
            }

            for (int i = 0; i < pieces.Length; i++)
            {
                if (pieces[i] != null && pieces[i].subMeshCount == 2)
                    continue;

                Debug.LogError($"[GlassPanePrefabRecipe] {Model} lacks {MeshNames[i]} with its glass and its pins; export it with Tools/export_glass_pane.py");
                return null;
            }

            return pieces;
        }

        private static TileObjectSo RegisterTile()
        {
            SS3D.Data.AssetDatabases.AssetDatabase database =
                DB.LoadAssetAtPath<SS3D.Data.AssetDatabases.AssetDatabase>(GirderStageRecipe.ItemsDatabase);

            ObjectAssetReference reference = DualGridWallPrefabRecipe.EnsureAsset<ObjectAssetReference>(
                GirderStageRecipe.ReferenceFolder + GlassPaneRules.AssetName + ".asset");
            reference.Id = DB.AssetPathToGUID(PrefabPath);
            reference.Database = database.DatabaseID;
            EditorUtility.SetDirty(reference);

            TileObjectSo tile = DualGridWallPrefabRecipe.EnsureAsset<TileObjectSo>(TilePath);
            tile.PrefabAsset = reference;
            tile.layer = TileLayer.GlassPane;
            tile.genericType = TileObjectGenericType.None;
            tile.specificType = TileObjectSpecificType.None;
            tile.impactMaterial = StructuralMaterialOverride.Glass;
            tile.blocksVision = false;
            EditorUtility.SetDirty(tile);

            DualGridWallPrefabRecipe.RegisterInItems(database, PrefabPath);
            return tile;
        }

        private static bool WirePrefab(Mesh[] pieces, TileObjectSo tile, bool copied)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                root.name = GlassPaneRules.AssetName;
                DualGridWallPrefabRecipe.Remove<DualGridGrilleConnector>(root);
                DualGridWallPrefabRecipe.Remove<SS3D.Systems.Atmospherics.WindPassable>(root);

                Mesh alone = pieces[(int)GlassPanePiece.Alone];
                MeshFilter filter = root.GetComponent<MeshFilter>();
                filter.sharedMesh = alone;

                MeshRenderer renderer = root.GetComponent<MeshRenderer>();
                renderer.sharedMaterials = new Material[]
                {
                    DB.LoadAssetAtPath<Material>(DualGridWallPrefabRecipe.PaletteGlass),
                    DB.LoadAssetAtPath<Material>(DualGridWallPrefabRecipe.Palette),
                };
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                BoxCollider box = root.GetComponent<BoxCollider>();
                box.center = alone.bounds.center;
                box.size = alone.bounds.size;

                if (!root.TryGetComponent(out GlassPaneShape shape))
                    shape = root.AddComponent<GlassPaneShape>();

                // The crew takes a pane out again with a crowbar.
                if (!root.TryGetComponent(out FurnitureAssembly _))
                    root.AddComponent<FurnitureAssembly>();

                SerializedObject shapeSo = new(shape);
                SetArray(shapeSo.FindProperty("_pieces"), pieces);
                DualGridWallPrefabRecipe.SetReference(shapeSo, "_filter", filter);
                shapeSo.ApplyModifiedPropertiesWithoutUndo();

                AllowEverySide(root.GetComponent<CustomGhostTileObjectRotation>());

                // The glass panel's words when examined, not the grille's.
                if (root.TryGetComponent(out StructuralIntegrityExaminable examinable)
                    && DB.LoadAssetAtPath<GameObject>(GlassPrefab).TryGetComponent(out StructuralIntegrityExaminable glass))
                    EditorUtility.CopySerialized(glass, examinable);

                SerializedObject placedSo = new(root.GetComponent<PlacedTileObject>());
                DualGridWallPrefabRecipe.SetReference(placedSo, "_asset", tile.PrefabAsset);
                DualGridWallPrefabRecipe.SetReference(placedSo, "_tileObjectSo", tile);
                placedSo.ApplyModifiedPropertiesWithoutUndo();

                NetworkObject networkObject = root.GetComponent<NetworkObject>();
                NetworkPrefabBehaviours.Rebuild(networkObject);
                if (copied)
                {
                    // A copy carries the source's prefab id; let FishNet assign the copy its own.
                    ManagedObjects.InitializePrefab(networkObject, -1);
                }

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void SetArray(SerializedProperty array, Mesh[] values)
        {
            array.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
                array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }

        private static void AllowEverySide(CustomGhostTileObjectRotation turning)
        {
            SerializedObject turningSo = new(turning);
            SerializedProperty allowed = turningSo.FindProperty("_allowedDirections");
            allowed.arraySize = GlassPaneRules.Sides.Count;
            for (int i = 0; i < GlassPaneRules.Sides.Count; i++)
                allowed.GetArrayElementAtIndex(i).intValue = (int)GlassPaneRules.Sides[i];
            turningSo.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
#endif
