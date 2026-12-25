#if UNITY_EDITOR
using System.Collections.Generic;
using FishNet.Managing.Object;
using FishNet.Object;
using SS3D.Editor.PrefabKit;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using SS3D.Systems.Tile.Connections.DualGrid;
using SS3D.Systems.Tile.Editor;
using SS3D.Systems.Tile.MapEditor;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Construction.Editor
{
    /// <summary>
    /// Tier-B recipe for the experimental dual-grid walls (<see cref="DualGridWallConnector"/>, owner 2026-12-02). From
    /// <c>DualGridWalls.fbx</c> (<c>Tools/export_dual_grid_walls.py</c>) it fills a <see cref="DualGridWallKit"/> per kind,
    /// copies the classic prefab (SteelWall, SteelWindow and their reinforced versions) and swaps its connector for the
    /// dual-grid one (the grille, a FurnitureBase piece, takes <see cref="DualGridGrilleConnector"/>), gives glass a <c>Pane</c> child and the panelled kinds a <c>PanelShell</c> child for their panelling
    /// (<see cref="WallPanels"/>, drawn as shells over the quarters; the reinforced kinds take no panels, like the classic
    /// ones), and registers each as a tile: reference, tile asset, Addressables entry,
    /// Items database row and FishNet prefab. Then it sizes the steel wall's sight blocker (<see cref="VisionOccluderRecipe"/>)
    /// and regenerates the map editor catalog. Only maps tagged <see cref="ExperimentalWallRules.MapTag"/> take them.
    /// Idempotent; runs from <b>SS3D → Construction → Run Content Prefab Recipes</b>.
    /// </summary>
    public static class DualGridWallPrefabRecipe
    {
        public const string Model = "Assets/Art/Models/Structures/Walls/DualGridWalls.fbx";
        public const string KitFolder = "Assets/Content/Data/TileMap/DualGridWallKits/";
        public const string PrefabFolder = "Assets/Content/WorldObjects/Structures/Walls/";
        public const string TileFolder = "Assets/Content/Data/TileMap/Resources/Structures/Walls/";
        public const string PaneChild = "Pane";
        public const string PanelChild = "PanelShell";
        public const string CharacterBufferChild = "CharacterBuffer";

        internal const string Palette = "Assets/Content/WorldObjects/World/Materials/Palette.mat";
        internal const string PaletteGlass = "Assets/Content/WorldObjects/World/Materials/PaletteGlass.mat";
        private const string FishNetPrefabs = "Assets/DefaultPrefabObjects.asset";

        private static readonly Kind[] Kinds =
        {
            new("DualGridSteelWall", "Steel_", "SteelWall", false, true),
            new("DualGridSteelWindow", "Glass_", "SteelWindow", true, true),
            new("DualGridSteelWallReinforced", "ReinforcedSteel_", "SteelWallReinforced", false, false),
            new("DualGridSteelWindowReinforced", "ReinforcedGlass_", "SteelWindowReinforced", true, false),

            // The glass panel (owner, 2026-12-03): the steel wall's shape without its top lip, all of it in glass (its
            // pane). Tools/split_wall_quarters.py cuts the glass into the blend, where the owner edits it ("the blend
            // file is the single source here"). Its frame is only a floor, one per tile: it hides the plating under it
            // like any airtight wall. Other walls cap themselves where they meet one (DualGridWallKit.CapsAgainst).
            // "Window" in the name: sight and mounts go by name.
            new("DualGridGlassPanelWindow", "GlassPanel_", "SteelWindow", true, false, true, "GlassPanel_Floor"),

            // The grille (owner, 2026-12-04: "the glass can stand on its own and the grille too"): the artist's
            // whole-tile pieces (DualGridTilePiece) on FurnitureBase, under the glass panel or alone (GlassPanelRules).
            new("DualGridGrille", null, "SteelWindow", false, false, true, "Grille_Tile_{0}", grille: true),

            // The map editor's glass + grille set: the glass over the grille, as one library entry and ghost. Placing
            // it places the two pieces (MapEditorCommandFactory).
            new(GlassPanelRules.Set, "GlassPanel_", "SteelWindow", true, false, true, "Grille_Tile_{0}"),

            // The shuttle hull (owner, 2026-12-24): a wall, and a window that is a hull-coloured frame and its glass in
            // one piece, standing over the grille like the glass panel. Both are reinforced like their sources, since
            // neither comes apart yet. The window draws the glass panel's floor under its frame, for the same reason. It
            // breaks whole: no empty frame, so no WindowFrameRules pair.
            new("DualGridShuttleWall", "ShuttleWall_", "SteelWallReinforced", false, false),
            new(GlassPanelRules.ShuttleWindow, "ShuttleWindow_", "SteelWindowReinforced", true, false, true, "GlassPanel_Floor"),
            new(GlassPanelRules.ShuttleSet, "ShuttleWindow_", "SteelWindowReinforced", true, false, true, "Grille_Tile_{0}"),

            // The empty frames a dual-grid window leaves when its glass breaks (owner, 2026-12-05; WindowFrameRules):
            // the window's own kit with no pane, so a broken window in a run keeps its neighbours' shape. Air passes.
            // After the windows, whose kits they share.
            new(WindowFrameRules.Frame, "Glass_", "SteelWindow", false, true, kitOf: "DualGridSteelWindow"),
            new(WindowFrameRules.FrameReinforced, "ReinforcedGlass_", "SteelWindowReinforced", false, false,
                kitOf: "DualGridSteelWindowReinforced"),
        };

        public static int SetupAll()
        {
            int changed = EnsureModelImport() ? 1 : 0;
            Dictionary<string, Mesh> meshes = ModelMeshes();
            if (meshes.Count == 0)
            {
                Debug.LogError($"[DualGridWallPrefabRecipe] No meshes in {Model}; export it with Tools/export_dual_grid_walls.py");
                return changed;
            }

            foreach (Kind kind in Kinds)
            {
                TileObjectSo source = DB.LoadAssetAtPath<TileObjectSo>(TileFolder + kind.Source + ".asset");
                if (source == null)
                {
                    Debug.LogError($"[DualGridWallPrefabRecipe] Missing {TileFolder}{kind.Source}.asset");
                    continue;
                }

                DualGridWallKit kit = FillKit(kind, meshes);
                bool copied = false;
                if (DB.LoadAssetAtPath<GameObject>(kind.PrefabPath) == null)
                {
                    if (!DB.CopyAsset(PrefabFolder + kind.Source + ".prefab", kind.PrefabPath))
                    {
                        Debug.LogError($"[DualGridWallPrefabRecipe] Could not copy {kind.Source}.prefab to {kind.PrefabPath}");
                        continue;
                    }

                    copied = true;
                    changed++;
                }

                TileObjectSo tile = RegisterTile(kind, source);
                changed += WirePrefab(kind, kit, tile, copied) ? 1 : 0;
                changed += RegisterFishNetPrefab(kind.PrefabPath) ? 1 : 0;
                Save(kit, tile, tile.PrefabAsset);
            }

            // Once every frame tile exists: each glazed window learns the frame its glass breaks to.
            foreach (Kind kind in Kinds)
                changed += WireWindowFrame(kind) ? 1 : 0;

            changed += VisionOccluderRecipe.SetupAll();
            RegenerateMapEditorCatalog();
            return changed;
        }

        /// <summary>Read/Write on (the quarters are merged at runtime), no materials, the file's normals.</summary>
        private static bool EnsureModelImport()
        {
            if (AssetImporter.GetAtPath(Model) is not ModelImporter importer)
                return false;

            bool changed = !importer.isReadable
                || importer.materialImportMode != ModelImporterMaterialImportMode.None
                || importer.importNormals != ModelImporterNormals.Import
                || importer.meshCompression != ModelImporterMeshCompression.Off;
            if (!changed)
                return false;

            importer.isReadable = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importNormals = ModelImporterNormals.Import;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.SaveAndReimport();
            return true;
        }

        private static Dictionary<string, Mesh> ModelMeshes()
        {
            Dictionary<string, Mesh> meshes = new();
            foreach (Object asset in DB.LoadAllAssetsAtPath(Model))
            {
                if (asset is Mesh mesh)
                    meshes[mesh.name] = mesh;
            }

            return meshes;
        }

        private static DualGridWallKit FillKit(Kind kind, Dictionary<string, Mesh> meshes)
        {
            if (!DB.IsValidFolder(KitFolder.TrimEnd('/')))
                DB.CreateFolder("Assets/Content/Data/TileMap", "DualGridWallKits");

            // An empty frame draws its window's kit: same kind to its neighbours, so a run keeps its shape.
            if (kind.KitOf != null)
                return DB.LoadAssetAtPath<DualGridWallKit>(KitFolder + kind.KitOf + "Kit.asset");

            DualGridWallKit kit = EnsureAsset<DualGridWallKit>(KitFolder + kind.Name + "Kit.asset");
            kit.EditorSetClear(kind.Clear);
            for (int i = 0; i < DualGridWallKit.QuarterCount; i++)
            {
                DualGridQuarter quarter = (DualGridQuarter)i;
                Mesh frame = null;
                Mesh pane = null;
                Mesh outside = null;
                if (kind.MeshPrefix != null)
                {
                    string name = kind.MeshPrefix + "Q_" + MeshName(quarter);
                    meshes.TryGetValue(name, out frame);
                    meshes.TryGetValue(name + "_Pane", out pane);
                    meshes.TryGetValue(name + "_Outside", out outside);
                }

                kit.EditorSet(quarter, frame, kind.HasPane ? pane : null);
                kit.EditorSetOutside(quarter, outside);
            }

            Mesh doorCapEast = null;
            Mesh doorCapNorth = null;
            if (kind.MeshPrefix != null)
            {
                meshes.TryGetValue(kind.MeshPrefix + "Q_DoorCapE", out doorCapEast);
                meshes.TryGetValue(kind.MeshPrefix + "Q_DoorCapN", out doorCapNorth);
            }

            kit.EditorSetDoorCaps(doorCapEast, doorCapNorth);

            // Whole-tile frames, where the kind has them: the grille's Tile_I, Tile_L, Tile_T and Tile_X, or the glass
            // panel's floor for all four.
            for (int i = 0; i < DualGridWallKit.TilePieceCount; i++)
            {
                DualGridTilePiece piece = (DualGridTilePiece)i;
                Mesh frame = null;
                if (kind.TileFrames != null)
                    meshes.TryGetValue(string.Format(kind.TileFrames, TileMeshName(piece)), out frame);

                kit.EditorSetTileFrame(piece, frame);
            }

            foreach (DualGridPanelStyle style in new DualGridPanelStyle[] { DualGridPanelStyle.Steel, DualGridPanelStyle.Wood })
            {
                for (int i = 0; i < DualGridWallKit.QuarterCount; i++)
                {
                    DualGridQuarter quarter = (DualGridQuarter)i;
                    string name = $"{kind.MeshPrefix}Panel{style}_Q_{MeshName(quarter)}";
                    Mesh north = null;
                    Mesh east = null;
                    if (kind.HasPanels)
                    {
                        meshes.TryGetValue(name + "_N", out north);
                        meshes.TryGetValue(name + "_E", out east);
                    }

                    kit.EditorSetPanel(style, quarter, north, east);
                }
            }

            // A lone wall facing north: a short north–south wall capped at both ends. A lone grille facing north: its
            // straight piece turned north–south, as DualGridGrilleConnector draws it.
            uint lone = DualGridWallMeshes.ShapeOf(kit, 0, 0, 0);
            Mesh loneFrame = StoreSubMesh(kit, "Lone Frame", kind.Grille
                ? DualGridWallMeshes.BuildTileFrame(kit, DualGridTilePiece.Straight, 1)
                : DualGridWallMeshes.Build(kit, lone, false));
            Mesh lonePane = kind.HasPane ? StoreSubMesh(kit, "Lone Pane", DualGridWallMeshes.Build(kit, lone, true)) : null;
            kit.EditorSetLone(loneFrame, lonePane);
            kit.EditorSetFaceDepth(kind.Grille ? 0f : MeasureFaceDepth(loneFrame, lonePane));
            kit.EditorSetOutsideFaceDepth(MeasureOutside(kit, lone));
            EditorUtility.SetDirty(kit);
            return kit;
        }

        /// <summary>The face depth of a lone wall with every corner facing outside; 0 for a kit with no outside pieces.</summary>
        private static float MeasureOutside(DualGridWallKit kit, uint lone)
        {
            if (!kit.HasOutside)
                return 0f;

            Mesh outside = DualGridWallMeshes.Build(kit, lone, false, 0b1111);
            float depth = MeasureFaceDepth(outside);
            Object.DestroyImmediate(outside);
            return depth;
        }

        /// <summary>Height a wall mount's face is measured at: where lights sit on a classic-height wall.</summary>
        private const float FaceMeasureHeight = 1.6f;

        /// <summary>
        /// How far the lone wall's face stands from its centre at <see cref="FaceMeasureHeight"/>: a lone wall runs
        /// north–south, so a ray along +x across it meets the west face first. 0 when it meets nothing.
        /// </summary>
        private static float MeasureFaceDepth(params Mesh[] meshes)
        {
            Vector3 origin = new(-1f, FaceMeasureHeight, 0.2f); // Off the seam between two quarters.
            float nearest = float.PositiveInfinity;
            foreach (Mesh mesh in meshes)
            {
                if (mesh == null || !mesh.isReadable)
                    continue;

                Vector3[] vertices = mesh.vertices;
                int[] triangles = mesh.triangles;
                for (int i = 0; i + 2 < triangles.Length; i += 3)
                {
                    if (TryHitAlongX(origin, vertices[triangles[i]], vertices[triangles[i + 1]], vertices[triangles[i + 2]], out float distance)
                        && distance <= 2f)
                        nearest = Mathf.Min(nearest, distance);
                }
            }

            return float.IsPositiveInfinity(nearest) ? 0f : 1f - nearest;
        }

        /// <summary>
        /// How far along +x from <paramref name="origin"/> a ray meets triangle a-b-c, either face (Möller–Trumbore with the
        /// direction fixed to +x). The recipe's own, so the walls don't lean on the damage code's raycasts.
        /// </summary>
        private static bool TryHitAlongX(Vector3 origin, Vector3 a, Vector3 b, Vector3 c, out float distance)
        {
            distance = 0f;
            Vector3 ab = b - a;
            Vector3 ac = c - a;
            Vector3 p = Vector3.Cross(Vector3.right, ac);
            float det = Vector3.Dot(ab, p);
            if (Mathf.Abs(det) < 1e-10f)
                return false;

            float inverse = 1f / det;
            Vector3 s = origin - a;
            float u = Vector3.Dot(s, p) * inverse;
            if (u < 0f || u > 1f)
                return false;

            Vector3 q = Vector3.Cross(s, ab);
            float v = Vector3.Dot(Vector3.right, q) * inverse;
            if (v < 0f || u + v > 1f)
                return false;

            distance = Vector3.Dot(ac, q) * inverse;
            return distance >= 0f;
        }

        /// <summary>The quarter's mesh name in the model, as Tools/split_wall_quarters.py names it.</summary>
        private static string MeshName(DualGridQuarter quarter) =>
            quarter switch
            {
                DualGridQuarter.InnerPostE => "Inner_PostE",
                DualGridQuarter.InnerPostN => "Inner_PostN",
                DualGridQuarter.InnerPostNE => "Inner_PostNE",
                _ => quarter.ToString(),
            };

        /// <summary>The whole-tile piece's mesh name in the model, after its letter shape.</summary>
        private static string TileMeshName(DualGridTilePiece piece) =>
            piece switch
            {
                DualGridTilePiece.Straight => "I",
                DualGridTilePiece.Corner => "L",
                DualGridTilePiece.Junction => "T",
                _ => "X",
            };

        /// <summary>Keeps <paramref name="built"/> as a sub-asset of the kit under a stable name, so prefab references survive reruns.</summary>
        private static Mesh StoreSubMesh(DualGridWallKit kit, string label, Mesh built)
        {
            if (built == null)
                return null;

            string name = $"{kit.name} {label}";
            foreach (Object existing in DB.LoadAllAssetsAtPath(DB.GetAssetPath(kit)))
            {
                if (existing is Mesh mesh && mesh.name == name)
                {
                    EditorUtility.CopySerialized(built, mesh);
                    mesh.name = name;
                    Object.DestroyImmediate(built);
                    EditorUtility.SetDirty(mesh);
                    return mesh;
                }
            }

            built.name = name;
            DB.AddObjectToAsset(built, kit);
            return built;
        }

        /// <summary>Reference, tile asset, Addressables entry and Items database row (as GirderStageRecipe does for the plated girder).</summary>
        private static TileObjectSo RegisterTile(Kind kind, TileObjectSo source)
        {
            string guid = DB.AssetPathToGUID(kind.PrefabPath);
            SS3D.Data.AssetDatabases.AssetDatabase database =
                DB.LoadAssetAtPath<SS3D.Data.AssetDatabases.AssetDatabase>(GirderStageRecipe.ItemsDatabase);

            ObjectAssetReference reference = EnsureAsset<ObjectAssetReference>(GirderStageRecipe.ReferenceFolder + kind.Name + ".asset");
            reference.Id = guid;
            reference.Database = source.PrefabAsset != null ? source.PrefabAsset.Database : database.DatabaseID;
            EditorUtility.SetDirty(reference);

            TileObjectSo tile = EnsureAsset<TileObjectSo>(TileFolder + kind.Name + ".asset");
            tile.PrefabAsset = reference;
            tile.icon = null;
            tile.layer = source.layer;
            tile.genericType = source.genericType;
            tile.specificType = source.specificType;
            tile.width = source.width;
            tile.height = source.height;
            tile.structuralMaxIntegrity = source.structuralMaxIntegrity;
            tile.impactMaterial = source.impactMaterial;
            tile.airtight = source.airtight;
            tile.blocksVision = source.blocksVision;
            tile.reinforced = source.reinforced;
            if (kind.Grille)
            {
                // Furniture, so it can stand under the glass: air and sight pass it (occupancy reads Turf only), its
                // collider still blocks walking, and damage reaches it once the glass on Turf is gone.
                tile.layer = TileLayer.FurnitureBase;
                tile.genericType = TileObjectGenericType.None;
                tile.specificType = TileObjectSpecificType.None;
                tile.structuralDamageEnabled = true;
                tile.impactMaterial = StructuralMaterialOverride.Metal;
                tile.airtight = false;
                tile.blocksVision = false;
                tile.reinforced = false;
            }

            // The glass + grille set is glass with no "Window" in its name: sight goes by name, so it would be taken for
            // solid steel (tile.md Pitfalls) and given a sight blocker it has no straight wall to size from.
            if (GlassPanelRules.IsSet(kind.Name))
                tile.blocksVision = false;

            if (kind.EmptyFrame)
            {
                // The glass is gone: air passes and a hit rings on steel (WindowFrameRules).
                tile.airtight = false;
                tile.impactMaterial = StructuralMaterialOverride.Metal;
                tile.structuralMaxIntegrity = 0f;
            }

            EditorUtility.SetDirty(tile);

            RegisterInItems(database, kind.PrefabPath);
            return tile;
        }

        /// <summary>The prefab's Addressables entry and its row in the Items <paramref name="database"/>.</summary>
        internal static void RegisterInItems(SS3D.Data.AssetDatabases.AssetDatabase database, string prefabPath)
        {
            if (database == null || database.AssetGroup == null)
            {
                Debug.LogError($"[DualGridWallPrefabRecipe] Missing {GirderStageRecipe.ItemsDatabase} or its Addressables group");
                return;
            }

            string guid = DB.AssetPathToGUID(prefabPath);
            AddressableAssetSettingsDefaultObject.Settings.CreateOrMoveEntry(guid, database.AssetGroup).address = prefabPath;
            database.Assets[guid] = DB.LoadAssetAtPath<GameObject>(prefabPath);
            EditorUtility.SetDirty(database);
            DB.SaveAssetIfDirty(database);
            DB.SaveAssetIfDirty(database.AssetGroup);
        }

        /// <summary>Swaps the classic connector for the dual-grid one and points the prefab at its kit and tile.</summary>
        private static bool WirePrefab(Kind kind, DualGridWallKit kit, TileObjectSo tile, bool copied)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(kind.PrefabPath);
            try
            {
                bool changed = copied;
                if (root.name != kind.Name)
                {
                    root.name = kind.Name;
                    changed = true;
                }

                // The classic shapes: its connector and the classic-height squash (these meshes are already 2 m).
                changed |= Remove<WallAdjacencyConnector>(root);
                changed |= Remove<ClassicWallHeight>(root);

                // The panelling gameplay stays (fit, pry, sync, save per side); the shells come from the kit, so it
                // gets no classic pieces. Kinds without panels (reinforced) have none, like their classic prefabs.
                if (kind.HasPanels)
                {
                    if (!root.TryGetComponent(out WallPanels panelling))
                    {
                        panelling = root.AddComponent<WallPanels>();
                        changed = true;
                    }

                    SerializedObject panellingSo = new(panelling);
                    changed |= SetReference(panellingSo, "_pieces", null);
                    SerializedProperty window = panellingSo.FindProperty("_window");
                    bool windowShape = kind.HasPane || kind.EmptyFrame;
                    if (window.boolValue != windowShape)
                    {
                        window.boolValue = windowShape;
                        changed = true;
                    }

                    panellingSo.ApplyModifiedPropertiesWithoutUndo();
                }
                else
                {
                    changed |= Remove<WallPanels>(root);
                }

                // What a broken window leaves (an empty frame, the grille under a glass panel) blocks walking but lets
                // decompression carry bodies and loose items through it.
                if (kind.EmptyFrame || kind.Grille)
                {
                    if (!root.TryGetComponent(out SS3D.Systems.Atmospherics.WindPassable _))
                    {
                        root.AddComponent<SS3D.Systems.Atmospherics.WindPassable>();
                        changed = true;
                    }
                }
                else
                {
                    changed |= Remove<SS3D.Systems.Atmospherics.WindPassable>(root);
                }

                // The grille draws its whole-tile pieces with its own connector; every other kind is a dual-grid wall.
                Component connector = kind.Grille
                    ? Swap<DualGridGrilleConnector, DualGridWallConnector>(root, ref changed)
                    : Swap<DualGridWallConnector, DualGridGrilleConnector>(root, ref changed);

                // Every pane, the glass panel's too, is the palette glass: the blend's UVs give it its colour (owner,
                // 2026-12-03: "keep the palette").
                MeshFilter pane = kind.HasPane
                    ? EnsureChild(root, PaneChild, kit.LonePane, PaletteGlass, ref changed)
                    : null;

                // Light passes through the glass panel; its grille still casts.
                if (kind.Clear && pane != null && pane.TryGetComponent(out MeshRenderer paneRenderer)
                    && paneRenderer.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off)
                {
                    paneRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    changed = true;
                }

                MeshFilter shell = kind.HasPanels ? EnsureChild(root, PanelChild, null, Palette, ref changed) : null;
                changed |= RemoveStrayChild(root, PaneChild, kind.HasPane);
                changed |= RemoveStrayChild(root, PanelChild, kind.HasPanels);

                // A lone wall runs along its facing, so walls turn between north–south and east–west.
                if (root.TryGetComponent(out SS3D.Systems.Tile.TileMapCreator.CustomGhostTileObjectRotation turning))
                {
                    SerializedObject turningSo = new(turning);
                    SerializedProperty allowed = turningSo.FindProperty("_allowedDirections");
                    if (allowed.arraySize != 2 || allowed.GetArrayElementAtIndex(0).intValue != (int)Direction.North
                        || allowed.GetArrayElementAtIndex(1).intValue != (int)Direction.East)
                    {
                        allowed.arraySize = 2;
                        allowed.GetArrayElementAtIndex(0).intValue = (int)Direction.North;
                        allowed.GetArrayElementAtIndex(1).intValue = (int)Direction.East;
                        turningSo.ApplyModifiedPropertiesWithoutUndo();
                        changed = true;
                    }
                }

                SerializedObject connectorSo = new(connector);
                changed |= SetReference(connectorSo, "_kit", kit);
                changed |= SetReference(connectorSo, "_pane", pane);
                changed |= SetReference(connectorSo, "_panels", shell);
                connectorSo.ApplyModifiedPropertiesWithoutUndo();

                if (root.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != kit.LoneFrame)
                {
                    filter.sharedMesh = kit.LoneFrame;
                    changed = true;
                }

                Material palette = DB.LoadAssetAtPath<Material>(Palette);
                if (root.TryGetComponent(out MeshRenderer renderer)
                    && (renderer.sharedMaterials.Length != 1 || renderer.sharedMaterial != palette))
                {
                    renderer.sharedMaterials = new Material[] { palette };
                    changed = true;
                }

                float height = Mathf.Max(kit.LoneFrame != null ? kit.LoneFrame.bounds.max.y : 0f,
                    kit.LonePane != null ? kit.LonePane.bounds.max.y : 0f);
                if (height <= 0f)
                    height = 2f;

                if (!kind.Grille && !kind.EmptyFrame)
                    changed |= EnsureDrawnSurface(root, height);

                if (root.TryGetComponent(out BoxCollider box)
                    && (box.size != new Vector3(1f, height, 1f) || box.center != new Vector3(0f, height / 2f, 0f)))
                {
                    box.size = new Vector3(1f, height, 1f);
                    box.center = new Vector3(0f, height / 2f, 0f);
                    changed = true;
                }

                if (root.TryGetComponent(out PlacedTileObject placed))
                {
                    SerializedObject placedSo = new(placed);
                    changed |= SetReference(placedSo, "_asset", tile.PrefabAsset);
                    changed |= SetReference(placedSo, "_tileObjectSo", tile);
                    placedSo.ApplyModifiedPropertiesWithoutUndo();
                }

                if (!changed)
                    return false;

                if (root.TryGetComponent(out NetworkObject networkObject))
                {
                    NetworkPrefabBehaviours.Rebuild(networkObject);
                    if (copied)
                    {
                        // A copy carries the source's prefab id; let FishNet assign the copy its own.
                        ManagedObjects.InitializePrefab(networkObject, -1);
                    }
                }

                PrefabUtility.SaveAsPrefabAsset(root, kind.PrefabPath);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// A solid or glazed wall collides as drawn: its box becomes a mesh collider the connector fills, and a box only
        /// characters meet keeps them a tile's half-width off it (<c>DualGridWallColliderTests</c>).
        /// </summary>
        private static bool EnsureDrawnSurface(GameObject root, float height)
        {
            bool changed = Remove<BoxCollider>(root);
            if (!root.TryGetComponent(out MeshCollider _))
            {
                root.AddComponent<MeshCollider>().sharedMesh = null;
                changed = true;
            }

            if (root.transform.Find(CharacterBufferChild) != null)
                return changed;

            GameObject buffer = new(CharacterBufferChild) { layer = LayerMask.NameToLayer("Ignore Raycast") };
            buffer.transform.SetParent(root.transform, false);
            BoxCollider box = buffer.AddComponent<BoxCollider>();
            box.size = new Vector3(1f, height, 1f);
            box.center = new Vector3(0f, height / 2f, 0f);
            box.excludeLayers = ~(1 << LayerMask.NameToLayer("Characters"));
            return true;
        }

        /// <summary>
        /// A glazed dual-grid window's frame pool (<see cref="SS3D.Systems.StructuralDamage.WindowFrameIntegrity"/>),
        /// pointing at the empty frame its glass breaks to; none on any other kind.
        /// </summary>
        private static bool WireWindowFrame(Kind kind)
        {
            string frameName = WindowFrameRules.FrameOf(kind.Name);
            GameObject root = PrefabUtility.LoadPrefabContents(kind.PrefabPath);
            try
            {
                bool changed;
                if (frameName == null)
                {
                    changed = Remove<SS3D.Systems.StructuralDamage.WindowFrameIntegrity>(root);
                }
                else
                {
                    TileObjectSo frameTile = DB.LoadAssetAtPath<TileObjectSo>(TileFolder + frameName + ".asset");
                    if (frameTile == null)
                    {
                        Debug.LogError($"[DualGridWallPrefabRecipe] Missing {TileFolder}{frameName}.asset for {kind.Name}");
                        return false;
                    }

                    changed = false;
                    if (!root.TryGetComponent(out SS3D.Systems.StructuralDamage.WindowFrameIntegrity frame))
                    {
                        frame = root.AddComponent<SS3D.Systems.StructuralDamage.WindowFrameIntegrity>();
                        changed = true;
                    }
                    if (frame.EmptyFrame != frameTile)
                    {
                        frame.EditorSet(frameTile);
                        EditorUtility.SetDirty(frame);
                        changed = true;
                    }
                }

                if (!changed)
                    return false;

                if (root.TryGetComponent(out NetworkObject networkObject))
                    NetworkPrefabBehaviours.Rebuild(networkObject);

                PrefabUtility.SaveAsPrefabAsset(root, kind.PrefabPath);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>A child that draws one more mesh of the wall (its glass, its panel shells) in <paramref name="materialPath"/>.</summary>
        private static MeshFilter EnsureChild(GameObject root, string name, Mesh mesh, string materialPath, ref bool changed)
        {
            Transform child = root.transform.Find(name);
            if (child == null)
            {
                child = new GameObject(name).transform;
                child.SetParent(root.transform, false);
                child.gameObject.layer = root.layer;
                changed = true;
            }

            if (!child.TryGetComponent(out MeshFilter filter))
            {
                filter = child.gameObject.AddComponent<MeshFilter>();
                changed = true;
            }

            if (!child.TryGetComponent(out MeshRenderer renderer))
            {
                renderer = child.gameObject.AddComponent<MeshRenderer>();
                changed = true;
            }

            if (filter.sharedMesh != mesh)
            {
                filter.sharedMesh = mesh;
                changed = true;
            }

            Material material = DB.LoadAssetAtPath<Material>(materialPath);
            if (renderer.sharedMaterials.Length != 1 || renderer.sharedMaterial != material)
            {
                renderer.sharedMaterials = new Material[] { material };
                changed = true;
            }

            // Like every station structure renderer (SrpBatcherInstancingTests).
            if (renderer.lightProbeUsage != UnityEngine.Rendering.LightProbeUsage.Off
                || renderer.reflectionProbeUsage != UnityEngine.Rendering.ReflectionProbeUsage.Off)
            {
                renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                changed = true;
            }

            return filter;
        }

        internal static bool RegisterFishNetPrefab(string prefabPath)
        {
            DefaultPrefabObjects prefabs = DB.LoadAssetAtPath<DefaultPrefabObjects>(FishNetPrefabs);
            GameObject prefab = DB.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefabs == null || prefab == null || !prefab.TryGetComponent(out NetworkObject networkObject))
            {
                Debug.LogError($"[DualGridWallPrefabRecipe] Could not add {prefabPath} to {FishNetPrefabs}");
                return false;
            }

            for (int i = 0; i < prefabs.GetObjectCount(); i++)
            {
                if (prefabs.GetObject(true, i) == networkObject)
                    return false;
            }

            prefabs.AddObject(networkObject, true);
            EditorUtility.SetDirty(prefabs);
            DB.SaveAssetIfDirty(prefabs);
            return true;
        }

        /// <summary>Removes the child named <paramref name="name"/> unless the kind <paramref name="wanted"/> it.</summary>
        private static bool RemoveStrayChild(GameObject root, string name, bool wanted)
        {
            Transform stray = wanted ? null : root.transform.Find(name);
            if (stray == null)
                return false;

            Object.DestroyImmediate(stray.gameObject);
            return true;
        }

        /// <summary>Removes any <typeparamref name="TOld"/> and returns the root's <typeparamref name="TNew"/>, added if missing.</summary>
        private static TNew Swap<TNew, TOld>(GameObject root, ref bool changed)
            where TNew : Component
            where TOld : Component
        {
            changed |= Remove<TOld>(root);
            if (root.TryGetComponent(out TNew component))
                return component;

            changed = true;
            return root.AddComponent<TNew>();
        }

        internal static bool Remove<T>(GameObject root) where T : Component
        {
            bool removed = false;
            while (root.TryGetComponent(out T component))
            {
                Object.DestroyImmediate(component, true);
                removed = true;
            }

            return removed;
        }

        internal static bool SetReference(SerializedObject so, string property, Object value)
        {
            SerializedProperty field = so.FindProperty(property);
            if (field == null || field.objectReferenceValue == value)
                return false;

            field.objectReferenceValue = value;
            return true;
        }

        internal static void Save(params Object[] assets)
        {
            foreach (Object asset in assets)
            {
                if (asset != null)
                    DB.SaveAssetIfDirty(asset);
            }
        }

        internal static T EnsureAsset<T>(string path) where T : ScriptableObject
        {
            T asset = DB.LoadAssetAtPath<T>(path);
            if (asset != null)
                return asset;

            asset = ScriptableObject.CreateInstance<T>();
            DB.CreateAsset(asset, path);
            return asset;
        }

        internal static void RegenerateMapEditorCatalog()
        {
            MapEditorCatalogSo catalog = DB.LoadAssetAtPath<MapEditorCatalogSo>(MapEditorCatalogGeneration.CatalogPath);
            if (catalog == null)
            {
                Debug.LogWarning("[DualGridWallPrefabRecipe] Map editor catalog missing; run SS3D → Map Editor → Regenerate Catalog.");
                return;
            }

            catalog.Entries = MapEditorCatalogGeneration.BuildEntries();
            EditorUtility.SetDirty(catalog);
            DB.SaveAssetIfDirty(catalog);
        }

        private readonly struct Kind
        {
            public readonly string Name;
            public readonly string MeshPrefix;
            public readonly string Source;
            public readonly bool HasPane;
            public readonly bool HasPanels;

            /// <summary>
            /// See-through as a whole (<see cref="DualGridWallKit.Clear"/>), like the glass panel and the shuttle window: its
            /// pane casts no shadow, other walls cap themselves against it, and the kit sinks it under them.
            /// </summary>
            public readonly bool Clear;

            /// <summary>
            /// The model's whole-tile frames, <c>{0}</c> standing for the piece's letter (I, L, T, X); a name without
            /// <c>{0}</c> is one mesh for all four. Drawn with the quarters' own frames; null for kinds with quarters alone.
            /// </summary>
            public readonly string TileFrames;

            /// <summary>The grille: a FurnitureBase piece drawn by <see cref="DualGridGrilleConnector"/>, with no quarters.</summary>
            public readonly bool Grille;

            /// <summary>The kind whose kit this one draws (an empty frame draws its window's); null to fill its own.</summary>
            public readonly string KitOf;

            /// <summary>A window's empty frame (<see cref="WindowFrameRules"/>): not airtight, steel to hit.</summary>
            public bool EmptyFrame => KitOf != null;

            public Kind(string name, string meshPrefix, string source, bool hasPane, bool hasPanels, bool clear = false,
                string tileFrames = null, bool grille = false, string kitOf = null)
            {
                KitOf = kitOf;
                Name = name;
                MeshPrefix = meshPrefix;
                Source = source;
                HasPane = hasPane;
                HasPanels = hasPanels;
                Clear = clear;
                TileFrames = tileFrames;
                Grille = grille;
            }

            public string PrefabPath => PrefabFolder + Name + ".prefab";
        }
    }
}
#endif
