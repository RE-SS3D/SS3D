#if UNITY_EDITOR
using FishNet.Object;
using SS3D.Data.AssetDatabases;
using SS3D.Editor.PrefabKit;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Assembly.Editor
{
    /// <summary>
    /// Tier-B recipe for <c>AssemblyFrame</c> (decision 17, 24, 27): a variant of <c>MachineFrame</c>
    /// with <see cref="FrameAssembly"/>, <see cref="AssemblyVisuals"/> (wired to <c>Wires</c> and <c>CircuitBoard</c>),
    /// <see cref="Draggable"/>, <see cref="FloorBolts"/> starting loose (<c>_boltedByDefault = false</c>), and a
    /// hidden persistent <see cref="AttachedContainer"/> for stored cable/board/parts. <c>MachineFrame</c>'s tile asset is retired out of
    /// <c>Resources</c>, so it is only this template; maps that place it load an <c>AssemblyFrame</c> (<see cref="RenamedTileObjects"/>).
    /// </summary>
    public static class AssemblyFrameRecipe
    {
        public const string SourceFramePrefab = "Assets/Content/WorldObjects/Furniture/Machines/MachineFrame.prefab";
        public const string AssemblyFramePrefab = "Assets/Content/WorldObjects/Furniture/Machines/AssemblyFrame.prefab";
        public const string SourceFrameTile = "Assets/Content/Data/TileMap/Retired/MachineFrame.asset";
        public const string AssemblyFrameTile = "Assets/Content/Data/TileMap/Resources/Furniture/Machines/General/AssemblyFrame.asset";
        public const string SourceFrameExamine = "Assets/Content/Data/Examine/String/Furniture/Machines/MachineFrame.asset";
        public const string AssemblyFrameExamine = "Assets/Content/Data/Examine/String/Furniture/Machines/AssemblyFrame.asset";

        private const string PartsContainerName = "PartsContainer";

        public static int SetupAll()
        {
            int changed = 0;
            if (AssemblyPrefabHelper.EnsureVariantPrefab(SourceFramePrefab, AssemblyFramePrefab, AssemblyNames.AssemblyFrame))
            {
                changed++;
            }

            TileObjectSo sourceTile = DB.LoadAssetAtPath<TileObjectSo>(SourceFrameTile);
            if (sourceTile == null)
            {
                Debug.LogError($"[AssemblyFrameRecipe] Missing {SourceFrameTile}");
                return changed;
            }

            ObjectAssetReference reference = AssemblyPrefabHelper.RegisterPrefab(AssemblyFramePrefab, AssemblyNames.AssemblyFrame);

            TileObjectSo tile = AssemblyPrefabHelper.EnsureAsset<TileObjectSo>(AssemblyFrameTile);
            tile.PrefabAsset = reference;
            tile.icon = sourceTile.icon;
            tile.layer = TileLayer.FurnitureBase;
            tile.genericType = sourceTile.genericType;
            tile.specificType = sourceTile.specificType;
            tile.width = sourceTile.width;
            tile.height = sourceTile.height;
            tile.isLarge = sourceTile.isLarge;
            tile.placementYOffset = sourceTile.placementYOffset;
            tile.freeRotation = true;
            tile.structuralDamageEnabled = true;
            tile.indestructible = false;
            tile.structuralMaxIntegrity = sourceTile.structuralMaxIntegrity;
            tile.airtight = false;
            tile.blocksVision = false;
            tile.blocksWalkers = true;
            tile.reinforced = false;
            tile.impactMaterial = sourceTile.impactMaterial;
            tile.hasMechanism = true;
            EditorUtility.SetDirty(tile);

            ExamineData examine = AssemblyPrefabHelper.EnsureExamineData(
                SourceFrameExamine,
                AssemblyFrameExamine,
                AssemblyExamineKeys.AssemblyFrameNameKey,
                AssemblyExamineKeys.AssemblyFrameDescKey);

            GameObject root = PrefabUtility.LoadPrefabContents(AssemblyFramePrefab);
            if (root == null)
            {
                Debug.LogError($"[AssemblyFrameRecipe] Could not load {AssemblyFramePrefab}");
                return changed;
            }

            try
            {
                root.name = AssemblyNames.AssemblyFrame;

                if (root.TryGetComponent(out PlacedTileObject placed))
                {
                    SerializedObject placedSo = new(placed);
                    placedSo.FindProperty("_asset").objectReferenceValue = reference;
                    placedSo.FindProperty("_tileObjectSo").objectReferenceValue = tile;
                    placedSo.ApplyModifiedPropertiesWithoutUndo();
                }

                AssemblyPrefabHelper.GetOrAdd<Draggable>(root);

                FloorBolts bolts = AssemblyPrefabHelper.GetOrAdd<FloorBolts>(root);
                SerializedObject boltsSo = new(bolts);
                boltsSo.FindProperty("_boltedByDefault").boolValue = false;
                boltsSo.ApplyModifiedPropertiesWithoutUndo();

                AttachedContainer container = EnsurePartsContainer(root.transform);

                FrameAssembly frame = AssemblyPrefabHelper.GetOrAdd<FrameAssembly>(root);
                SerializedObject frameSo = new(frame);
                frameSo.FindProperty("_partsContainer").objectReferenceValue = container;
                frameSo.ApplyModifiedPropertiesWithoutUndo();

                AssemblyVisuals visuals = AssemblyPrefabHelper.GetOrAdd<AssemblyVisuals>(root);
                WireFrameVisuals(visuals, frame, root.transform);

                AssemblyPrefabHelper.SetSimpleExaminable(root, examine);

                if (root.TryGetComponent(out NetworkObject networkObject))
                {
                    NetworkPrefabBehaviours.Rebuild(networkObject);
                }

                PrefabUtility.SaveAsPrefabAsset(root, AssemblyFramePrefab);
                changed++;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            DB.SaveAssets();
            return changed;
        }

        private static void WireFrameVisuals(AssemblyVisuals visuals, FrameAssembly frame, Transform root)
        {
            SerializedObject visualsSo = new(visuals);
            visualsSo.FindProperty("_frame").objectReferenceValue = frame;

            Transform wires = root.Find("Wires");
            Transform board = root.Find("CircuitBoard");
            SerializedProperty entries = visualsSo.FindProperty("_entries");
            entries.ClearArray();

            if (wires != null)
            {
                AddVisualEntry(entries, AssemblyVisuals.VisualMatchKind.Node,
                    $"{AssemblyNodes.FrameWired}|{AssemblyNodes.FrameBoarded}", 0, wires.gameObject);
            }
            else
            {
                Debug.LogWarning("[AssemblyFrameRecipe] AssemblyFrame is missing child 'Wires'");
            }

            if (board != null)
            {
                AddVisualEntry(entries, AssemblyVisuals.VisualMatchKind.Node,
                    AssemblyNodes.FrameBoarded, 0, board.gameObject);
            }
            else
            {
                Debug.LogWarning("[AssemblyFrameRecipe] AssemblyFrame is missing child 'CircuitBoard'");
            }

            visualsSo.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void AddVisualEntry(SerializedProperty entries, AssemblyVisuals.VisualMatchKind kind,
            string key, int minCount, GameObject target)
        {
            int index = entries.arraySize;
            entries.InsertArrayElementAtIndex(index);
            SerializedProperty elem = entries.GetArrayElementAtIndex(index);
            elem.FindPropertyRelative("Kind").enumValueIndex = (int)kind;
            elem.FindPropertyRelative("Key").stringValue = key;
            elem.FindPropertyRelative("MinCount").intValue = minCount;
            elem.FindPropertyRelative("Target").objectReferenceValue = target;
        }

        private static AttachedContainer EnsurePartsContainer(Transform parent)
        {
            Transform existing = parent.Find(PartsContainerName);
            GameObject holder = existing != null ? existing.gameObject : new GameObject(PartsContainerName);
            if (existing == null)
            {
                holder.transform.SetParent(parent, false);
            }

            AttachedContainer container = AssemblyPrefabHelper.GetOrAdd<AttachedContainer>(holder);
            SerializedObject so = new(container);
            so.FindProperty("_size").vector2IntValue = new Vector2Int(4, 3);
            so.FindProperty("_attachItems").boolValue = true;
            so.FindProperty("_hideItems").boolValue = true;
            so.FindProperty("_isInteractive").boolValue = false;
            so.FindProperty("_hasUi").boolValue = false;
            so.FindProperty("_hasCustomInteraction").boolValue = false;
            so.FindProperty("_hasCustomDisplay").boolValue = false;
            so.FindProperty("_isOpenable").boolValue = false;
            so.FindProperty("_saveContents").boolValue = true;
            so.FindProperty("_startFilter").objectReferenceValue = null;
            so.FindProperty("_type").intValue = (int)ContainerType.None;
            so.FindProperty("_maxSizeClass").enumValueIndex = (int)SizeClass.Huge;
            so.FindProperty("_maxWeight").floatValue = 100f;
            so.ApplyModifiedPropertiesWithoutUndo();
            return container;
        }
    }
}
#endif
