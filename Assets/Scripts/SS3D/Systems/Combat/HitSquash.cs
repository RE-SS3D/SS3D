using System.Collections.Generic;
using Coimbra;
using SS3D.Rendering.URP;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// A struck item flattens along the blow and eases back, once, with no wobble. Only a look, on each client: most items draw
    /// their mesh on the root that also holds their collider and body, so for the squash a copy of the meshes is scaled in the
    /// item's place and the item's own are hidden (<see cref="RendererHiding.Reason.Squashed"/>).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HitSquash : MonoBehaviour
    {
        /// <summary>How flat the blow leaves it (0 untouched, 1 paper).</summary>
        private const float Amount = 0.45f;

        private const float Seconds = 0.2f;

        private readonly List<(MeshRenderer Source, MeshRenderer Copy)> _parts = new();

        /// <summary>The copies' parent: at the item's middle, its forward along the blow.</summary>
        private Transform _frame;
        private Vector3 _middle;
        private Quaternion _turn;
        private float _elapsed;

        public static void Play(GameObject item, Vector3 blow)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || blow.sqrMagnitude < 1e-4f)
            {
                return;
            }

            HitSquash squash = item.TryGetComponent(out HitSquash existing) ? existing : item.AddComponent<HitSquash>();
            squash.Begin(blow);
        }

        /// <summary>The length left along the blow at <paramref name="t"/> (0 to 1) of the squash: flattest at once, then easing back.</summary>
        public static float Length(float t)
        {
            float left = 1f - Mathf.Clamp01(t);
            return 1f - (Amount * left * left);
        }

        private void LateUpdate()
        {
            _elapsed += Time.deltaTime;
            if (_frame == null || _elapsed >= Seconds)
            {
                End();
                enabled = false;
                return;
            }

            Pose();
        }

        private void OnDisable() => End();

        private void Begin(Vector3 blow)
        {
            End();
            Bounds bounds = default;
            foreach (MeshRenderer source in GetComponentsInChildren<MeshRenderer>())
            {
                if (!source.enabled || source.forceRenderingOff || !source.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null)
                {
                    continue;
                }

                if (_parts.Count == 0)
                {
                    bounds = source.bounds;
                }
                else
                {
                    bounds.Encapsulate(source.bounds);
                }

                _parts.Add((source, Copy(source, filter.sharedMesh)));
            }

            if (_parts.Count == 0)
            {
                return;
            }

            _frame = new GameObject(nameof(HitSquash)).transform;
            _frame.SetPositionAndRotation(bounds.center, Quaternion.LookRotation(blow));
            _middle = transform.InverseTransformPoint(bounds.center);
            _turn = Quaternion.Inverse(transform.rotation) * _frame.rotation;
            foreach ((MeshRenderer source, MeshRenderer copy) in _parts)
            {
                copy.transform.SetParent(_frame, true);
                RendererHiding.Set(source, RendererHiding.Reason.Squashed, true);
            }

            _elapsed = 0f;
            enabled = true;
            Pose();
        }

        private void Pose()
        {
            float length = Length(_elapsed / Seconds);
            // What flattens one way spreads the other two: the volume stays.
            float spread = 1f / Mathf.Sqrt(length);
            _frame.SetPositionAndRotation(transform.TransformPoint(_middle), transform.rotation * _turn);
            _frame.localScale = new Vector3(spread, spread, length);
            foreach ((MeshRenderer source, MeshRenderer copy) in _parts)
            {
                // Picked up, or out of sight, meanwhile: the copy goes with it.
                bool shown = source != null && source.enabled && source.gameObject.activeInHierarchy
                    && !RendererHiding.IsHidden(source, ~RendererHiding.Reason.Squashed);
                copy.gameObject.SetActive(shown);
            }
        }

        private void End()
        {
            foreach ((MeshRenderer source, MeshRenderer copy) in _parts)
            {
                RendererHiding.Set(source, RendererHiding.Reason.Squashed, false);
                if (copy != null)
                {
                    copy.gameObject.Dispose(true);
                }
            }

            _parts.Clear();
            if (_frame != null)
            {
                _frame.gameObject.Dispose(true);
                _frame = null;
            }
        }

        private static MeshRenderer Copy(MeshRenderer source, Mesh mesh)
        {
            GameObject part = new(source.name) { layer = source.gameObject.layer };
            part.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            part.transform.localScale = source.transform.lossyScale;
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer copy = part.AddComponent<MeshRenderer>();
            copy.sharedMaterials = source.sharedMaterials;
            copy.shadowCastingMode = source.shadowCastingMode;
            copy.receiveShadows = source.receiveShadows;
            copy.renderingLayerMask = source.renderingLayerMask;
            MaterialPropertyBlock block = new();
            source.GetPropertyBlock(block);
            copy.SetPropertyBlock(block);
            for (int i = 0; i < copy.sharedMaterials.Length; i++)
            {
                source.GetPropertyBlock(block, i);
                if (!block.isEmpty)
                {
                    copy.SetPropertyBlock(block, i);
                }
            }

            return copy;
        }
    }
}
