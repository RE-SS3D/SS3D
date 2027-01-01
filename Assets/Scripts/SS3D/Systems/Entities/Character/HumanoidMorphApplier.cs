using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Character
{
    /// <summary>
    /// Applies Human FBX body shape keys (blend shapes) across a humanoid hierarchy.
    /// Shape names match <c>Assets/Art/Models/Entities/Humanoids/Human/Human.fbx</c>.
    /// </summary>
    public static class HumanoidMorphApplier
    {
        public const string Female = "Female";
        public const string Breasts = "Breasts";
        public const string Fat = "Fat";
        public const string Muscle = "Muscle";
        public const string Jaw = "Jaw";
        public const string JawWide = "Jaw Wide";
        public const string JawThin = "Jaw Thin";

        /// <summary>UI / draft key → blend-shape name for 0–1 weights (excludes bipolar jaw + height).</summary>
        public static readonly IReadOnlyDictionary<string, string> DirectMorphKeys =
            new Dictionary<string, string>
            {
                ["female"] = Female,
                ["breasts"] = Breasts,
                ["fat"] = Fat,
                ["muscle"] = Muscle,
            };

        private static readonly IReadOnlyList<string> SliderShapes =
            new[] { Female, Breasts, Fat, Muscle, Jaw, JawWide, JawThin };

        /// <summary>
        /// Applies body morphs. Values are 0–1. Jaw is bipolar (0 = thin, 0.5 = neutral, 1 = wide).
        /// Height scales <paramref name="heightTarget"/> (default: the root) uniformly; there is no
        /// Height blend shape on the mesh. Networked bodies pass their armature so colliders and the
        /// replicated root keep their size.
        /// </summary>
        public static void Apply(
            GameObject root,
            float female,
            float breasts,
            float fat,
            float muscle,
            float jaw,
            float height,
            Transform heightTarget = null)
        {
            if (root == null)
            {
                return;
            }

            float heightScale = Mathf.Lerp(0.88f, 1.12f, Mathf.Clamp01(height));
            (heightTarget != null ? heightTarget : root.transform).localScale = Vector3.one * heightScale;

            float jawWide = Mathf.Clamp01((jaw - 0.5f) * 2f);
            float jawThin = Mathf.Clamp01((0.5f - jaw) * 2f);

            SkinnedMeshRenderer[] renderers = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                SkinnedMeshRenderer renderer = renderers[i];
                if (renderer == null || renderer.sharedMesh == null || renderer.sharedMesh.blendShapeCount == 0)
                {
                    continue;
                }

                SetWeight(renderer, Female, female);
                SetWeight(renderer, Breasts, breasts);
                SetWeight(renderer, Fat, fat);
                SetWeight(renderer, Muscle, muscle);
                SetWeight(renderer, Jaw, jaw);
                SetWeight(renderer, JawWide, jawWide);
                SetWeight(renderer, JawThin, jawThin);
            }
        }

        /// <summary>
        /// Gives <paramref name="style"/>, hair or a beard just spawned on <paramref name="root"/>, the slider weights
        /// the body under <paramref name="root"/> already has. A style's other shapes (<c>Hat</c>, <c>Mask</c>) stay as its
        /// prefab has them, whatever the hair built into <c>Human.prefab</c> or a worn mesh has.
        /// </summary>
        public static void CopyWeights(GameObject root, GameObject style)
        {
            SkinnedMeshRenderer[] body = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            foreach (SkinnedMeshRenderer renderer in style.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (renderer.sharedMesh == null) continue;
                foreach (string shapeName in SliderShapes)
                {
                    int index = renderer.sharedMesh.GetBlendShapeIndex(shapeName);
                    if (index >= 0) renderer.SetBlendShapeWeight(index, BodyWeight(body, shapeName));
                }
            }
        }

        // Every part of the body has the same weights; the other styles don't count, the new one is among them.
        private static float BodyWeight(SkinnedMeshRenderer[] body, string shapeName)
        {
            foreach (SkinnedMeshRenderer renderer in body)
            {
                int index = renderer.sharedMesh != null ? renderer.sharedMesh.GetBlendShapeIndex(shapeName) : -1;
                if (index >= 0 && !HumanoidStyleApplier.IsHeadHair(renderer.transform)
                    && !HumanoidStyleApplier.IsFacialStyle(renderer.transform))
                {
                    return renderer.GetBlendShapeWeight(index);
                }
            }

            return 0f;
        }

        private static void SetWeight(SkinnedMeshRenderer renderer, string shapeName, float normalized01)
        {
            Mesh mesh = renderer.sharedMesh;
            int index = mesh.GetBlendShapeIndex(shapeName);
            if (index < 0)
            {
                return;
            }

            renderer.SetBlendShapeWeight(index, Mathf.Clamp01(normalized01) * 100f);
        }
    }
}
