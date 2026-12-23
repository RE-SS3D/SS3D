using SS3D.Rendering.URP;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Granular anatomy node in the body-part tree. Severance hides this subtree on the character
    /// and spawns a world item copy via <see cref="HumanAnatomyController"/>.
    /// </summary>
    public class AnatomyNode : MonoBehaviour
    {
        [SerializeField] private BodyZone _primaryZone;
        [SerializeField] private bool _isDetachable;
        [SerializeField] private SkinnedMeshRenderer _skinnedMeshRenderer;
        [SerializeField] private Transform _severAnchor;
        [SerializeField] private Item _severedDropPrefab;

        private bool _isSevered;

        public BodyZone PrimaryZone => _primaryZone;
        public bool IsDetachable => _isDetachable;
        public bool IsSevered => _isSevered;

        public Transform SeverAnchor => _severAnchor != null ? _severAnchor : transform;

        public Item ResolveSeveredDropPrefab()
        {
            if (_severedDropPrefab != null)
            {
                return _severedDropPrefab;
            }

            return GetComponent<Item>();
        }

        /// <summary>Hides the part and takes its colliders off <paramref name="physics"/>, the body's.</summary>
        public void ApplySeveredVisuals(BodyPhysics physics)
        {
            _isSevered = true;

            // A reason, not Renderer.enabled: FishNet writes enabled back when it shows the body on a host.
            RendererHiding.Set(_skinnedMeshRenderer, RendererHiding.Reason.Severed, true);
            SkinnedMeshRenderer[] renderers = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                RendererHiding.Set(renderers[i], RendererHiding.Reason.Severed, true);
            }

            MeshRenderer[] staticRenderers = GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < staticRenderers.Length; i++)
            {
                RendererHiding.Set(staticRenderers[i], RendererHiding.Reason.Severed, true);
            }

            Collider[] colliders = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                physics.Sever(colliders[i]);
            }
        }
    }
}
