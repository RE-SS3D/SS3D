#if UNITY_EDITOR
using System.IO;
using SS3D.Systems.Audio;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Inventory.Containers.Editor;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Footstep content (tier B): registers the footfall clips in the Sounds database and puts <see cref="FootstepAudio"/>
    /// and <see cref="BodySoles"/> on <c>Human.prefab</c>. Idempotent; both run from <see cref="HumanPrefabRecipes"/>. What a floor sounds like is its
    /// own asset's <c>TileObjectSo.footstepSurface</c>, set in the inspector. It lives in this editor assembly, not under
    /// <c>Audio/Editor</c>, because registering a clip needs the Addressables editor API
    /// (<see cref="ImportedItemPrefab.RegisterSound"/>), which the runtime <c>SS3D.Systems</c> assembly that compiles
    /// <c>Audio/Editor</c> does not reference.
    /// </summary>
    public static class FootstepContentSetup
    {
        public const string ClipFolder = "Assets/Art/Sound/Entities/Humanoid/Footsteps";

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

        /// <summary>
        /// Adds <see cref="FootstepAudio"/> and <see cref="BodySoles"/> to <c>Human.prefab</c>'s root. True when one was added.
        /// </summary>
        public static bool WireHuman()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(SyndicateHardsuitSetup.HumanPath);
            try
            {
                bool hasAudio = root.TryGetComponent(out FootstepAudio _);
                bool hasSoles = root.TryGetComponent(out BodySoles _);
                if (hasAudio && hasSoles)
                {
                    return false;
                }

                if (!hasAudio)
                {
                    root.AddComponent<FootstepAudio>();
                }

                if (!hasSoles)
                {
                    root.AddComponent<BodySoles>();
                }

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
