using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// URP fog-of-war for the player camera (fov.md §3): a visibility mask from the polar raycast map and
    /// seen-wall tiles produced by <c>VisionSubSystem</c>, softened inward and composited. Unseen areas are
    /// fully opaque black - a mask, not a soft fog.
    /// </summary>
    public sealed class VisionRendererFeature : ScriptableRendererFeature
    {
        /// <summary>Resources path of the meson picture's material.</summary>
        public const string MesonMaterialPath = "Vision/VisionMeson";

        /// <summary>Resources path of the T-ray picture's material.</summary>
        public const string TRayMaterialPath = "Vision/VisionTRay";

        [SerializeField] private Shader _visionMaskShader;
        [SerializeField] private Shader _visionCompositeShader;
        [SerializeField] [Tooltip("Output the raw visibility mask to the screen and skip the composite (diagnostic).")] private bool _debugMask;

        VisionMaskRenderPass _maskPass;
        VisionCompositeRenderPass _compositePass;
        VisionMesonRenderPass _mesonPass;
        VisionTRayRenderPass _tRayPass;
        Material _maskMaterial;
        Material _compositeMaterial;
        Material _mesonMaterial;
        Material _tRayMaterial;

        internal TextureHandle MaskTexture { get; set; }

        /// <summary>This frame's meson scanner picture (fov.md §6a), or null while no meson goggles are worn.</summary>
        internal TextureHandle MesonTexture { get; set; }

        public override void Create()
        {
            _visionMaskShader ??= Shader.Find("Vision/VisionMask");
            _visionCompositeShader ??= Shader.Find("Vision/VisionComposite");

            if (_visionMaskShader != null && _maskMaterial == null)
                _maskMaterial = CoreUtils.CreateEngineMaterial(_visionMaskShader);

            if (_visionCompositeShader != null && _compositeMaterial == null)
                _compositeMaterial = CoreUtils.CreateEngineMaterial(_visionCompositeShader);

            // fov.md §6a-§6b
            if (_mesonMaterial == null)
                _mesonMaterial = CopyInstancedMaterial(MesonMaterialPath);

            if (_tRayMaterial == null)
                _tRayMaterial = CopyInstancedMaterial(TRayMaterialPath);

            _maskPass = new VisionMaskRenderPass(_maskMaterial);
            _compositePass = new VisionCompositeRenderPass(_compositeMaterial);
            _mesonPass = new VisionMesonRenderPass(_mesonMaterial);
            _tRayPass = new VisionTRayRenderPass(_tRayMaterial);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            MesonTexture = TextureHandle.nullHandle;
            if (_maskMaterial == null || _compositeMaterial == null || !VisionRenderContext.Enabled)
                return;

            Camera camera = renderingData.cameraData.camera;
            if (camera == null || camera.cameraType != CameraType.Game)
                return;

            // Inventory icons use RuntimePreviewGenerator (CameraType.Game + targetTexture).
            // FOV globals are world-space for the player camera, so applying the mask here
            // paints every preview pixel black.
            if (camera.targetTexture != null)
                return;

            if (renderingData.cameraData.renderType != CameraRenderType.Base)
                return;

            _maskPass.Setup(this, _debugMask);
            renderer.EnqueuePass(_maskPass);

            if (_debugMask)
                return;

            // Only while the local body wears mesons or carries a switched-on T-ray scanner (fov.md §6a-§6b).
            if (VisionAidsRenderContext.TRayActive && _tRayMaterial != null)
                renderer.EnqueuePass(_tRayPass);

            if (VisionAidsRenderContext.MesonActive && _mesonMaterial != null)
            {
                _mesonPass.Setup(this);
                renderer.EnqueuePass(_mesonPass);
            }

            _compositePass.Setup(this);
            renderer.EnqueuePass(_compositePass);
        }

        /// <summary>
        /// A copy of a saved material with GPU instancing on. The passes draw instanced, and a player build keeps a shader's
        /// instancing variants only for a saved material that asks for them, never for one made here from the shader.
        /// </summary>
        private static Material CopyInstancedMaterial(string path)
        {
            Material source = Resources.Load<Material>(path);
            return source != null ? new Material(source) { hideFlags = HideFlags.HideAndDontSave } : null;
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(_maskMaterial);
            CoreUtils.Destroy(_compositeMaterial);
            CoreUtils.Destroy(_mesonMaterial);
            CoreUtils.Destroy(_tRayMaterial);
            _maskMaterial = null;
            _compositeMaterial = null;
            _mesonMaterial = null;
            _tRayMaterial = null;
        }
    }
}
