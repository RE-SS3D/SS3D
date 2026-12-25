using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// The trip (chemistry.md §8b): melts, swirls and recolours the finished world view under the UI, with trails that feed on the
    /// frame before. Costs nothing while <see cref="TripVolume"/> is 0.
    /// </summary>
    public sealed class TripRendererFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader _shader;

        private Material _material;
        private TripRenderPass _pass;

        public override void Create()
        {
            _shader = _shader != null ? _shader : Shader.Find("SS3D/ScreenEffects/Trip");
            if (_material == null && _shader != null)
            {
                _material = CoreUtils.CreateEngineMaterial(_shader);
            }

            _pass?.Dispose();
            _pass = new TripRenderPass(_material);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            Camera camera = renderingData.cameraData.camera;
            if (_material != null && TripVolume.Current > 0.001f && camera.cameraType == CameraType.Game && camera.targetTexture == null
                && renderingData.cameraData.renderType == CameraRenderType.Base)
            {
                renderer.EnqueuePass(_pass);
            }
        }

        protected override void Dispose(bool disposing)
        {
            _pass?.Dispose();
            _pass = null;
            CoreUtils.Destroy(_material);
            _material = null;
        }
    }
}
