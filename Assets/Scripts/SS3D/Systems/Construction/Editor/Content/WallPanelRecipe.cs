using System.Collections.Generic;
using System.IO;
using FishNet.Object;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Construction.Editor
{
    /// <summary>
    /// Wall panels (<see cref="WallPanels"/>): builds the <see cref="WallPanelPieces"/> set from WallPanels.fbx (the
    /// 2021 classic metal wall panels) and WoodWallPanels.fbx (every wood shape, from wood planks.blend) and puts the component on the plain wall and window. Reinforced walls and windows
    /// don't take panels: their ribs stand proud of where a panel would sit. Every wall mount gets a
    /// <see cref="WallMountStandoff"/> so it stands out over panelling. Rerun after re-exporting the panels. The examine line's key is seeded with the other construction keys
    /// (<c>StructuralIntegrityPrefabSetup.SetupFloors</c>).
    /// </summary>
    public static class WallPanelRecipe
    {
        public const string ModelPath = "Assets/Art/Models/Structures/Walls/WallPanels.fbx";
        public const string WoodModelPath = "Assets/Art/Models/Structures/Walls/WoodWallPanels.fbx";
        public const string PiecesPath = "Assets/Content/Data/Construction/WallPanelPieces.asset";
        public const string PalettePath = "Assets/Content/WorldObjects/World/Materials/Palette.mat";
        private const string Walls = "Assets/Content/WorldObjects/Structures/Walls/";

        public static int SetupAll()
        {
            WallPanelPieces pieces = EnsurePieces();
            int updated = 0;
            updated += Setup(Walls + "SteelWall.prefab", pieces, window: false) ? 1 : 0;
            updated += Setup(Walls + "SteelWindow.prefab", pieces, window: true) ? 1 : 0;
            updated += SetupMounts();
            AssetDatabase.SaveAssets();
            return updated;
        }

        public static WallPanelPieces EnsurePieces()
        {
            // WallPanels.fbx still carries the 2021 flat wood sheets; the wood set comes from its own file.
            List<Mesh> meshes = new();
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(ModelPath))
            {
                if (asset is Mesh mesh && !mesh.name.StartsWith("Wood", System.StringComparison.Ordinal))
                {
                    meshes.Add(mesh);
                }
            }

            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(WoodModelPath))
            {
                if (asset is Mesh mesh)
                {
                    meshes.Add(mesh);
                }
            }

            meshes.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            WallPanelPieces pieces = AssetDatabase.LoadAssetAtPath<WallPanelPieces>(PiecesPath);
            if (pieces == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PiecesPath));
                pieces = ScriptableObject.CreateInstance<WallPanelPieces>();
                AssetDatabase.CreateAsset(pieces, PiecesPath);
            }

            pieces.EditorSet(meshes.ToArray(), AssetDatabase.LoadAssetAtPath<Material>(PalettePath));
            EditorUtility.SetDirty(pieces);
            return pieces;
        }

        /// <summary>Puts a <see cref="WallMountStandoff"/> on the prefab of every tile object on a wall mount layer.</summary>
        public static int SetupMounts()
        {
            int added = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:TileObjectSo"))
            {
                TileObjectSo tile = AssetDatabase.LoadAssetAtPath<TileObjectSo>(AssetDatabase.GUIDToAssetPath(guid));
                if (tile == null || tile.layer is not (TileLayer.WallMountHigh or TileLayer.WallMountLow) || tile.PrefabAsset == null)
                {
                    continue;
                }

                string path = PrefabPath(tile.NameString);
                if (path == null)
                {
                    Debug.LogWarning($"[WallPanelRecipe] no prefab for wall mount {tile.name}");
                    continue;
                }

                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (root.GetComponent<WallMountStandoff>() == null)
                    {
                        root.AddComponent<WallMountStandoff>();
                        PrefabUtility.SaveAsPrefabAsset(root, path);
                        added++;
                    }
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            return added;
        }

        /// <summary>The tile prefab named <paramref name="name"/> (the one carrying a PlacedTileObject).</summary>
        private static string PrefabPath(string name)
        {
            foreach (string guid in AssetDatabase.FindAssets(name + " t:Prefab"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) == name
                    && AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<PlacedTileObject>() != null)
                {
                    return path;
                }
            }

            return null;
        }

        private static bool Setup(string path, WallPanelPieces pieces, bool window)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                WallPanels panels = root.GetComponent<WallPanels>();
                bool added = panels == null;
                if (added)
                {
                    panels = root.AddComponent<WallPanels>();
                }

                panels.EditorSet(pieces, window);
                if (added && root.TryGetComponent(out NetworkObject networkObject))
                {
                    // A new NetworkBehaviour: let FishNet rebuild the object's behaviour cache.
                    FishNet.Managing.Object.ManagedObjects.InitializePrefab(networkObject, -1);
                }

                PrefabUtility.SaveAsPrefabAsset(root, path);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
