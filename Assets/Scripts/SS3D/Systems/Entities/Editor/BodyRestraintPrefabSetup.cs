#if UNITY_EDITOR
using FishNet.Object;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Inventory.Restraints;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="HumanPrefabRecipes"/>): puts <see cref="BodyRestraint"/> on Human.prefab's root,
    /// so a body can be handcuffed (main-hud.md §7), gives it the rings it wears from Handcuffs.fbx, and lists it last on the
    /// root NetworkObject: the other behaviours keep their indices. Idempotent.
    /// </summary>
    public static class BodyRestraintPrefabSetup
    {
        private const string Art = "Assets/Art/Models/Items/Functional/Tools/Security/";
        private const string Palette = "Assets/Content/WorldObjects/World/Materials/Palette.mat";

        /// <summary>How far the ring's middle sits from the mesh's, away from its stub of chain, metres (the two are mirrored).</summary>
        private const float RingOffset = 0.031f;

        /// <summary>True when it changed the prefab.</summary>
        public static bool Wire()
        {
            Mesh left = Ring("handcuffsSegmentL", "HandcuffLeftMesh", RingOffset);
            Mesh right = Ring("HandcuffsSegmentR", "HandcuffRightMesh", -RingOffset);
            GameObject root = PrefabUtility.LoadPrefabContents(BodyDraggablePrefabSetup.HumanPrefabPath);
            try
            {
                bool changed = !root.TryGetComponent(out BodyRestraint restraint);
                if (changed)
                {
                    restraint = root.AddComponent<BodyRestraint>();
                }

                SerializedObject look = new(restraint);
                look.FindProperty("_leftCuff").objectReferenceValue = left;
                look.FindProperty("_rightCuff").objectReferenceValue = right;
                look.FindProperty("_cuffMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(Palette);
                changed |= look.ApplyModifiedPropertiesWithoutUndo();
                changed |= FallDownActionPrefabSetup.List(root.GetComponent<NetworkObject>(), restraint);
                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, BodyDraggablePrefabSetup.HumanPrefabPath);
                }

                return changed;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>One cuff's mesh about the middle of its ring, whose hole is along the mesh's thin side: turned onto Z.</summary>
        private static Mesh Ring(string source, string name, float ringX)
        {
            string path = Art + name + ".asset";
            Mesh mesh = ImportedItemPrefab.BakeMesh(Art + "Handcuffs.fbx", source, path, true, out _, out _);
            Vector3 size = mesh.bounds.size;
            Vector3 hole = Vector3.forward;
            if (size.y < size.x && size.y < size.z)
            {
                hole = Vector3.up;
            }
            else if (size.x < size.y && size.x < size.z)
            {
                hole = Vector3.right;
            }

            Quaternion turn = Quaternion.FromToRotation(hole, Vector3.forward);
            Vector3 ring = new(ringX, 0f, 0f);
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = turn * (vertices[i] - ring);
                normals[i] = turn * normals[i];
            }

            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssetIfDirty(mesh);
            return mesh;
        }
    }
}
#endif
