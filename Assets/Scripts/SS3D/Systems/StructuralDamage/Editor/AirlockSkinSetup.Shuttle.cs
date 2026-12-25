#if UNITY_EDITOR
using SS3D.Systems.IdAccess;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.StructuralDamage.Editor
{
    /// <summary>
    /// The shuttle's hull airlock: one more skin, from <c>ShuttleAirlock.fbx</c> (<c>Tools/export_shuttle_parts.py</c>).
    /// It has the department doors' hatch, so it takes their panels and wires as they are. No double: /tg/ has none.
    /// </summary>
    public static partial class AirlockSkinSetup
    {
        private const string ShuttleFbx = "Assets/Art/Models/Structures/Doors/ShuttleAirlock.fbx";

        /// <summary>Open to all, like /tg/'s shuttle airlocks.</summary>
        public static readonly Skin Shuttle = new Skin("Shuttle", "Shuttle", AccessLevel.None, null,
            "A heavy airlock in a shuttle's hull. Check what's on the other side before you open it.", hasGlass: false);

        /// <summary>Only the shuttle's hull airlock; the department doors stay as they are.</summary>
        public static void RunShuttle()
        {
            TileObjectSo baseTile = DB.LoadAssetAtPath<TileObjectSo>(Skins[1].FamilyFolder + Skins[1].TileName(false) + ".asset");
            BuildShuttle(baseTile);
            FinishPrefabs();
        }

        private static void BuildShuttle(TileObjectSo baseTile)
        {
            EnsureFolder(Shuttle.FamilyFolder);
            BuildSingles(Shuttle, LoadFbxMeshes(ShuttleFbx), null, baseTile);
        }
    }
}
#endif
