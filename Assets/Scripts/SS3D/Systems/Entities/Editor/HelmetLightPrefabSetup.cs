#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers.Editor;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="HumanPrefabRecipes"/>): puts <see cref="HelmetLightVisuals"/> and the
    /// jetpack's <see cref="Humanoid.JetpackVisuals"/> on Human.prefab's root and sets where the lamp sits, in the head bone's space, from where the Syndicate helmet model has its lamp. The
    /// model's lamp is the smallest island of the faces on the helmet's emission slot (the visor trim is the other); the pose
    /// is read from the mesh, so a re-export that moves the lamp only needs this run again. Idempotent: a second run changes
    /// nothing.
    /// </summary>
    public static class HelmetLightPrefabSetup
    {
        public const string HelmetMeshPath = "Assets/Art/Models/Items/Clothing/Syndicate/SyndicateHardsuitHelmetWorn.asset";

        /// <summary>The helmet mesh's slot with the emission material: the lamp's glow is faces on it.</summary>
        private const int EmissionSubMesh = 1;

        /// <summary>The light starts this far ahead of the lamp's model, metres, so it is never inside the shell.</summary>
        private const float NudgeForward = 0.03f;

        private const float WeldEpsilon = 0.0001f;

        /// <summary>True when it changed the prefab.</summary>
        public static bool Wire()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(SyndicateHardsuitSetup.HumanPath);
            try
            {
                if (!root.TryGetComponent(out EvaGearController _))
                    return false;

                bool changed = false;
                if (!root.TryGetComponent(out HelmetLightVisuals visuals))
                {
                    visuals = root.AddComponent<HelmetLightVisuals>();
                    changed = true;
                }

                // The jetpack's lean, gas and hiss ride on the same root (Humanoid.JetpackVisuals).
                if (!root.TryGetComponent(out Humanoid.JetpackVisuals _))
                {
                    root.AddComponent<Humanoid.JetpackVisuals>();
                    changed = true;
                }

                if (TryLampPose(root, out Vector3 position)
                    && !Approximately(visuals.LocalPosition, position))
                {
                    visuals.SetPose(position);
                    changed = true;
                }

                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, SyndicateHardsuitSetup.HumanPath);
                    UnityEngine.Debug.Log("[HelmetLightPrefabSetup] HelmetLightVisuals wired on Human.prefab");
                }

                return changed;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>Where the lamp sits in the head bone's space: at the model's lamp, nudged forward out of the shell.</summary>
        internal static bool TryLampPose(GameObject human, out Vector3 position)
        {
            position = default;
            Mesh helmet = AssetDatabase.LoadAssetAtPath<Mesh>(HelmetMeshPath);
            Animator animator = human.GetComponent<Animator>() != null ? human.GetComponent<Animator>() : human.GetComponentInChildren<Animator>();
            SkinnedMeshRenderer body = Array.Find(human.GetComponentsInChildren<SkinnedMeshRenderer>(true), r => r.name == "HumanTorso");
            Transform head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (helmet == null || helmet.subMeshCount <= EmissionSubMesh || body == null || head == null)
            {
                UnityEngine.Debug.LogWarning("[HelmetLightPrefabSetup] No helmet mesh, torso renderer or head bone: the lamp keeps its pose.");
                return false;
            }

            int boneIndex = Array.IndexOf(body.bones, head);
            if (boneIndex < 0)
            {
                UnityEngine.Debug.LogWarning("[HelmetLightPrefabSetup] The torso renderer does not skin the head bone: the lamp keeps its pose.");
                return false;
            }

            // Mesh space is the torso renderer's. A worn mesh is adapted onto its bind poses, so a bind pose takes a point, or a
            // direction, of the mesh into the bone's own space.
            Matrix4x4 bind = body.sharedMesh.bindposes[boneIndex];
            Vector3 forward = body.transform.InverseTransformDirection(human.transform.forward);
            Vector3 up = body.transform.InverseTransformDirection(human.transform.up);
            Vector3 lamp = LampCentre(helmet, up);

            position = bind.MultiplyPoint3x4(lamp) + (bind.MultiplyVector(forward).normalized * NudgeForward);
            return true;
        }

        /// <summary>
        /// The middle of the smallest island of faces on the emission slot (an island: faces sharing corners). A tie goes to
        /// the higher one along <paramref name="up"/>.
        /// </summary>
        internal static Vector3 LampCentre(Mesh helmet, Vector3 up)
        {
            Vector3[] vertices = helmet.vertices;
            int[] triangles = helmet.GetTriangles(EmissionSubMesh);

            // Weld corners that sit in one place: a seam splits a vertex, and a seam is not the edge of an island.
            Dictionary<Vector3Int, int> welded = new Dictionary<Vector3Int, int>();
            int[] weld = new int[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3Int cell = new Vector3Int(Mathf.RoundToInt(vertices[i].x / WeldEpsilon), Mathf.RoundToInt(vertices[i].y / WeldEpsilon),
                    Mathf.RoundToInt(vertices[i].z / WeldEpsilon));
                if (!welded.TryGetValue(cell, out int id))
                {
                    id = welded.Count;
                    welded[cell] = id;
                }

                weld[i] = id;
            }

            int[] parent = Enumerable.Range(0, welded.Count).ToArray();
            int Find(int a)
            {
                while (parent[a] != a)
                {
                    parent[a] = parent[parent[a]];
                    a = parent[a];
                }

                return a;
            }

            for (int t = 0; t < triangles.Length; t += 3)
            {
                int a = Find(weld[triangles[t]]);
                parent[Find(weld[triangles[t + 1]])] = a;
                parent[Find(weld[triangles[t + 2]])] = a;
            }

            Dictionary<int, (int Faces, Vector3 Sum, int Corners)> islands = new Dictionary<int, (int Faces, Vector3 Sum, int Corners)>();
            for (int t = 0; t < triangles.Length; t += 3)
            {
                int root = Find(weld[triangles[t]]);
                islands.TryGetValue(root, out (int Faces, Vector3 Sum, int Corners) island);
                island.Faces++;
                for (int c = 0; c < 3; c++)
                {
                    island.Sum += vertices[triangles[t + c]];
                    island.Corners++;
                }

                islands[root] = island;
            }

            if (islands.Count == 0)
                return helmet.bounds.center;

            List<(int Faces, Vector3 Centre)> centres = islands.Values.Select(i => (i.Faces, Centre: i.Sum / i.Corners)).ToList();
            foreach ((int Faces, Vector3 Centre) found in centres)
                UnityEngine.Debug.Log($"[HelmetLightPrefabSetup] emission island: {found.Faces} faces at {found.Centre}");

            return centres.OrderBy(i => i.Faces).ThenByDescending(i => Vector3.Dot(i.Centre, up)).First().Centre;
        }

        private static bool Approximately(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 1e-8f;
    }
}
#endif
