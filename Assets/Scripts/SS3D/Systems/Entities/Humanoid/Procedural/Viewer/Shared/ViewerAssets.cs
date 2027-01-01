using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>Writing an asset the viewer changed to disk: that one, and no other unsaved asset of the project.</summary>
    internal static class ViewerAssets
    {
        internal static void Save(Object asset)
        {
            if (asset == null)
            {
                return;
            }

            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
        }
    }
}
