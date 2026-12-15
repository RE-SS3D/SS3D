#if UNITY_EDITOR
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Furniture;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="InventoryContentPrefabRecipes"/>): makes the chairs seats (catalog U23). Adds a
    /// <c>SitPoint</c> child on the seat's surface (the office chair rolls), facing the way the chair faces (+Z: the backrest is at -Z in
    /// <c>Chairs.fbx</c>), and a <see cref="SeatAnchor"/> on the root that turns the whole chair. The colour variants inherit
    /// both. Idempotent: an existing sit point keeps its place, so a hand-tuned one survives a rerun.
    /// </summary>
    public static class SeatPrefabSetup
    {
        private const string Chairs = "Assets/Content/WorldObjects/Furniture/Generic/Seats/Chairs/";
        private const string SitPointName = "SitPoint";
        private const string SeatPosesPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanSeatPoses.asset";

        /// <summary>Each base chair and its seat's surface: height, and how far toward the front, metres (from <c>Chairs.fbx</c>).</summary>
        private const string Booths = "Assets/Content/WorldObjects/Furniture/Generic/Seats/";

        /// <summary>
        /// Swivel: the child that turns on the base (the chair's top), or none; BaseTurn: how fast the base follows it, degrees
        /// a second (0: a plastic chair's legs stay put). Spins: the seat turns under its sitter (a booth holds still; its spot
        /// is on the cushion of every booth piece, which the booth's connector turns to face out).
        /// </summary>
        private static readonly (string Path, Vector3 Spot, string PoseId, bool Rolls, string Swivel, float BaseTurn, bool Spins)[] Seats =
        {
            (Chairs + "Office/OfficeChair.prefab", new Vector3(0f, 0.46f, -0.03f), "OfficeChair", true, "OfficeChair", 90f, true),
            (Chairs + "Plastic/PlasticChair.prefab", new Vector3(0f, 0.42f, -0.03f), "Chair", false, "PlasticChair", 0f, true),
            (Booths + "DinnerBooth.prefab", new Vector3(0f, 0.5f, -0.05f), "Booth", false, null, 0f, false),
        };

        /// <summary>BatchMode: <c>-executeMethod SS3D.Systems.Inventory.Containers.Editor.SeatPrefabSetup.RunBatch</c>.</summary>
        public static void RunBatch()
        {
            Debug.Log($"[SeatPrefabSetup] Seats: updated {SetupAll()} prefab(s); seat pose library {(EnsureSeatPoses() ? "added" : "already set")}.");
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Makes the seat pose library (<c>HumanSeatPoses.asset</c>, which the viewer's Objects tab saves into) and sets it on the
        /// procedural animation settings, unless they have one; true when it set one.
        /// </summary>
        public static bool EnsureSeatPoses()
        {
            string[] found = AssetDatabase.FindAssets("t:" + nameof(ProceduralAnimationSettings));
            if (found.Length == 0)
            {
                Debug.LogWarning("[SeatPrefabSetup] No ProceduralAnimationSettings asset: the seat pose library is not set.");
                return false;
            }

            ProceduralAnimationSettings settings = AssetDatabase.LoadAssetAtPath<ProceduralAnimationSettings>(AssetDatabase.GUIDToAssetPath(found[0]));
            if (settings == null || settings.SeatPoses != null)
            {
                return false;
            }

            SeatPoseLibrary library = AssetDatabase.LoadAssetAtPath<SeatPoseLibrary>(SeatPosesPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<SeatPoseLibrary>();
                AssetDatabase.CreateAsset(library, SeatPosesPath);
            }

            SerializedObject serialized = new(settings);
            serialized.FindProperty(nameof(ProceduralAnimationSettings.SeatPoses)).objectReferenceValue = library;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(settings);
            return true;
        }

        /// <summary>How many prefabs it changed.</summary>
        public static int SetupAll()
        {
            int changed = 0;
            foreach ((string path, Vector3 spot, string poseId, bool rolls, string swivelName, float baseTurn, bool spins) in Seats)
            {
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (!Apply(root, spot, poseId, rolls, swivelName, baseTurn, spins))
                    {
                        continue;
                    }

                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    changed++;
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            return changed;
        }

        /// <summary>
        /// Makes <paramref name="root"/> a seat with its spot at <paramref name="spot"/>, sitting in pose <paramref name="poseId"/>,
        /// rolling on the sitter's move keys when <paramref name="rolls"/>, its child <paramref name="swivelName"/> (when named)
        /// swivelling on the base with the sit point on it; false when it already was.
        /// </summary>
        public static bool Apply(GameObject root, Vector3 spot, string poseId, bool rolls, string swivelName, float baseTurn = 90f, bool spins = true)
        {
            bool changed = false;
            Transform swivel = string.IsNullOrEmpty(swivelName) ? null : root.transform.Find(swivelName);
            Transform sitPoint = root.transform.Find(SitPointName);
            if (sitPoint == null && swivel != null)
            {
                sitPoint = swivel.Find(SitPointName);
            }

            if (sitPoint == null)
            {
                sitPoint = new GameObject(SitPointName).transform;
                sitPoint.SetParent(root.transform, false);
                sitPoint.localPosition = spot;
                sitPoint.localRotation = Quaternion.identity;
                changed = true;
            }

            if (swivel != null && sitPoint.parent != swivel)
            {
                sitPoint.SetParent(swivel, true);
                changed = true;
            }

            if (!root.TryGetComponent(out SeatAnchor anchor))
            {
                anchor = root.AddComponent<SeatAnchor>();
                changed = true;
            }

            SerializedObject serialized = new(anchor);
            changed |= SetReference(serialized, "_sitTransform", sitPoint);
            changed |= SetReference(serialized, "_turns", root.transform);
            changed |= SetReference(serialized, "_swivel", swivel);
            SerializedProperty pose = serialized.FindProperty("_poseId");
            if (pose.stringValue != poseId)
            {
                pose.stringValue = poseId;
                changed = true;
            }

            SerializedProperty turnRate = serialized.FindProperty("_baseTurnRate");
            if (!Mathf.Approximately(turnRate.floatValue, baseTurn))
            {
                turnRate.floatValue = baseTurn;
                changed = true;
            }

            SerializedProperty turning = serialized.FindProperty("_spins");
            if (turning.boolValue != spins)
            {
                turning.boolValue = spins;
                changed = true;
            }

            SerializedProperty rolling = serialized.FindProperty("_rolls");
            if (rolling.boolValue != rolls)
            {
                rolling.boolValue = rolls;
                changed = true;
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
            return changed;
        }

        private static bool SetReference(SerializedObject serialized, string field, Object value)
        {
            SerializedProperty property = serialized.FindProperty(field);
            if (property.objectReferenceValue == value)
            {
                return false;
            }

            property.objectReferenceValue = value;
            return true;
        }
    }
}
#endif
