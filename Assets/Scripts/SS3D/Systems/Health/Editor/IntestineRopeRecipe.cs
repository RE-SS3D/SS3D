using System.Collections.Generic;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Health.Editor
{
    /// <summary>
    /// Makes the intestine items ropes of gut (tier B, rerunnable): drops each one's static organ mesh, makes its own
    /// body the middle link (a capsule, held by its centre) and gives it <see cref="GutRope"/>, which hangs the rest of the
    /// links off both ends at runtime. The small intestine is long and thin, the large one short and fat, each in its
    /// organ's colour on the organs' palette.
    /// </summary>
    public static class IntestineRopeRecipe
    {
        private const string OrgansFolder = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanOrgans/";
        private const float LinkMass = 0.06f;

        private static readonly (string Prefab, int Links, Vector2 Link, Vector2 Swatch)[] Guts =
        {
            ("HumanIntestineSmall", 23, new Vector2(0.075f, 0.032f), new Vector2(0.4169f, 0.7788f)),
            ("HumanIntestineLarge", 13, new Vector2(0.085f, 0.05f), new Vector2(0.5984f, 0.775f)),
        };

        /// <summary>Ropes both intestines; returns what it did.</summary>
        public static string Apply()
        {
            List<string> done = new();
            foreach ((string prefab, int links, Vector2 link, Vector2 swatch) in Guts)
            {
                string path = OrgansFolder + prefab + ".prefab";
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    Rope(root, links, link, swatch);
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    done.Add($"{prefab} ({links} links)");
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            return string.Join(", ", done);
        }

        private static void Rope(GameObject root, int links, Vector2 link, Vector2 swatch)
        {
            // The organ's coiled mesh goes; its material is the rope's.
            Material material = null;
            Transform organ = root.transform.Find("Organ");
            if (organ != null)
            {
                if (organ.TryGetComponent(out MeshRenderer organRenderer))
                {
                    material = organRenderer.sharedMaterial;
                }

                Object.DestroyImmediate(organ.gameObject);
            }

            // The item's own body is the middle link.
            if (!root.TryGetComponent(out CapsuleCollider capsule))
            {
                capsule = root.AddComponent<CapsuleCollider>();
            }

            capsule.direction = 2;
            capsule.radius = link.y * 0.5f;
            capsule.height = link.x + link.y * 0.5f;
            capsule.center = Vector3.zero;
            root.GetComponent<Rigidbody>().mass = LinkMass;

            // Held by the middle, so both halves hang.
            Transform grip = root.transform.Find("AttachmentPoint");
            if (grip == null)
            {
                grip = new GameObject("AttachmentPoint").transform;
                grip.SetParent(root.transform, false);
            }

            grip.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            SerializedObject item = new(root.GetComponent<Item>());
            item.FindProperty(nameof(Item.AttachmentPoint)).objectReferenceValue = grip;
            item.ApplyModifiedPropertiesWithoutUndo();

            if (!root.TryGetComponent(out GutRope rope))
            {
                rope = root.AddComponent<GutRope>();
            }

            SerializedObject serialized = new(rope);
            serialized.FindProperty("_links").intValue = links;
            serialized.FindProperty("_link").vector2Value = link;
            serialized.FindProperty("_linkMass").floatValue = LinkMass;
            serialized.FindProperty("_swatch").vector2Value = swatch;
            if (material != null)
            {
                serialized.FindProperty("_material").objectReferenceValue = material;
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
