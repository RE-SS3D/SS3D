#if UNITY_EDITOR
using System;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Smoking;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="HumanPrefabRecipes"/>): the mask slot of
    /// <c>HumanHead.prefab</c> carries a <see cref="MouthPresenter"/>, so a smoke in it sits between the lips. Idempotent: a slot
    /// that has one is left as it is, so where the lips are stays as tuned on the prefab.
    /// </summary>
    public static class MouthPresenterPrefabSetup
    {
        private const string HeadPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanBodyParts/HumanHead.prefab";

        /// <summary>Whether it added the component.</summary>
        public static bool Wire()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(HeadPath);
            try
            {
                AttachedContainer mask = Array.Find(root.GetComponentsInChildren<AttachedContainer>(true), slot => slot.Type == ContainerType.Mask);
                if (mask == null)
                {
                    Debug.LogError($"[MouthPresenterPrefabSetup] No mask slot in {HeadPath}.");
                    return false;
                }

                if (mask.TryGetComponent(out MouthPresenter _))
                {
                    return false;
                }

                mask.gameObject.AddComponent<MouthPresenter>();
                PrefabUtility.SaveAsPrefabAsset(root, HeadPath);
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
