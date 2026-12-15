#if UNITY_EDITOR
using System.Text;
using FishNet.Managing.Object;
using FishNet.Object;
using UnityEditor;
using UnityEngine;

namespace SS3D.Editor.PrefabKit
{
    /// <summary>
    /// Lists a prefab in FishNet's spawnable prefabs (<c>DefaultPrefabObjects</c>) for the recipes that build networked prefabs,
    /// so they share one copy of FishNet's asset path hash rule.
    /// </summary>
    public static class NetworkPrefabRegistration
    {
        public const string DefaultPrefabObjectsPath = "Assets/DefaultPrefabObjects.asset";

        /// <summary>
        /// Gives <paramref name="networkObject"/> its asset path hash and adds it to the list if missing. False when the list
        /// asset is missing.
        /// </summary>
        public static bool Register(NetworkObject networkObject)
        {
            DefaultPrefabObjects prefabs = AssetDatabase.LoadAssetAtPath<DefaultPrefabObjects>(DefaultPrefabObjectsPath);
            if (prefabs == null)
            {
                return false;
            }

            SetAssetPathHash(networkObject);
            for (int i = 0; i < prefabs.GetObjectCount(); i++)
            {
                if (prefabs.GetObject(true, i) == networkObject)
                {
                    return true;
                }
            }

            prefabs.AddObject(networkObject, true);
            EditorUtility.SetDirty(prefabs);
            return true;
        }

        /// <summary>
        /// A rebuilt or copied prefab keeps no (or its template's) AssetPathHash until FishNet regenerates its prefab list, and
        /// until then a spawn fails. Same hash as <c>DefaultPrefabObjects.SetAssetPathHashes</c>: the lower-cased path and name,
        /// letters and digits only.
        /// </summary>
        public static void SetAssetPathHash(NetworkObject networkObject)
        {
            string pathAndName = $"{AssetDatabase.GetAssetPath(networkObject.gameObject)}{networkObject.gameObject.name}"
                .Trim().ToLowerInvariant();
            StringBuilder kept = new();
            foreach (char c in pathAndName)
            {
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
                {
                    kept.Append(c);
                }
            }

            ulong hash = GameKit.Dependencies.Utilities.Hashing.GetStableHashU64(kept.ToString());
            if (networkObject.AssetPathHash != hash)
            {
                networkObject.SetAssetPathHash(hash);
                EditorUtility.SetDirty(networkObject);
                PrefabUtility.SavePrefabAsset(networkObject.gameObject);
            }
        }
    }
}
#endif
