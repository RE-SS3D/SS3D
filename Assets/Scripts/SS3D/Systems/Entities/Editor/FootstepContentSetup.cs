#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using SS3D.Systems.Audio;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Footstep content (tier B): registers the footfall clips in the Sounds database, gives each floor asset what it
    /// sounds like underfoot, and puts <see cref="FootstepAudio"/> on <c>Human.prefab</c>. Idempotent; all three run from
    /// <see cref="HumanPrefabRecipes"/>. It lives in this editor assembly, not under <c>Audio/Editor</c>, because
    /// registering a clip needs the Addressables editor API (<see cref="ImportedItemPrefab.RegisterSound"/>), which the
    /// runtime <c>SS3D.Systems</c> assembly that compiles <c>Audio/Editor</c> does not reference.
    /// </summary>
    public static class FootstepContentSetup
    {
        public const string ClipFolder = "Assets/Art/Sound/Entities/Humanoid/Footsteps";
        private const string FloorFolder = "Assets/Content/Data/TileMap/Resources/Structures/Floors/";

        /// <summary>Each floor asset's footstep surface, after the /tg/ turf it stands for. A new floor goes here.</summary>
        public static readonly IReadOnlyDictionary<string, FootstepSurface> FloorSurfaces = new Dictionary<string, FootstepSurface>
        {
            { "Tiles/TIleGrey.asset", FootstepSurface.Floor },
            { "Tiles/TileGreyDark.asset", FootstepSurface.Floor },
            { "Tiles/TileWhite.asset", FootstepSurface.Floor },
            { "Tiles/TileKitchen.asset", FootstepSurface.Floor },
            { "Tiles/TileBar.asset", FootstepSurface.Floor },
            { "Tiles/TileReinforced.asset", FootstepSurface.Floor },
            { "Tiles/TilePlating.asset", FootstepSurface.Plating },
            { "Tiles/TileWood.asset", FootstepSurface.Wood },
            { "Tiles/TileCarpet.asset", FootstepSurface.Carpet },
            { "Tiles/TileGrass.asset", FootstepSurface.Grass },
            { "Tiles/TileDirt.asset", FootstepSurface.Sand },
            { "Plenum.asset", FootstepSurface.Plating },
            { "Catwalk.asset", FootstepSurface.Catwalk },
            { "Lattice.asset", FootstepSurface.Catwalk },
        };

        public static string FloorPath(string relative) => FloorFolder + relative;

        /// <summary>Registers every <c>Footstep*.ogg</c> under <see cref="ClipFolder"/>. Returns how many.</summary>
        public static int RegisterSounds()
        {
            int count = 0;
            foreach (string file in Directory.GetFiles(ClipFolder, "Footstep*.ogg"))
            {
                ImportedItemPrefab.RegisterSound(file.Replace('\\', '/'));
                count++;
            }

            AssetDatabase.SaveAssets();
            return count;
        }

        /// <summary>Sets <see cref="TileObjectSo.footstepSurface"/> on the floors in <see cref="FloorSurfaces"/>. Returns how many changed.</summary>
        public static int SetFloorSurfaces()
        {
            int changed = 0;
            foreach (KeyValuePair<string, FootstepSurface> floor in FloorSurfaces)
            {
                TileObjectSo so = AssetDatabase.LoadAssetAtPath<TileObjectSo>(FloorPath(floor.Key));
                if (so == null)
                {
                    UnityEngine.Debug.LogWarning($"[FootstepContentSetup] Missing floor asset {FloorPath(floor.Key)}");
                    continue;
                }

                if (so.footstepSurface == floor.Value)
                {
                    continue;
                }

                so.footstepSurface = floor.Value;
                EditorUtility.SetDirty(so);
                changed++;
            }

            AssetDatabase.SaveAssets();
            return changed;
        }

        /// <summary>Adds <see cref="FootstepAudio"/> to <c>Human.prefab</c>'s root. True when it was added.</summary>
        public static bool WireHuman()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(SyndicateHardsuitSetup.HumanPath);
            try
            {
                if (root.TryGetComponent(out FootstepAudio _))
                {
                    return false;
                }

                root.AddComponent<FootstepAudio>();
                PrefabUtility.SaveAsPrefabAsset(root, SyndicateHardsuitSetup.HumanPath);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
#endif
