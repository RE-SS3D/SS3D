using System.Linq;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

namespace SS3D.Tests
{
    /// <summary>
    /// Renders the player camera every frame in a batchmode editor. Batchmode never repaints the Game view, so in
    /// Play Mode no camera renders on its own: the selection pick (hover, clicks on the world) never runs and
    /// WaitForEndOfFrame never resumes. The nightly runs PlayMode tests in batchmode on a real GPU, so scenarios
    /// that hover or click the world need this; in a windowed editor the Game view already renders and it stays off.
    /// </summary>
    public sealed class BatchModeCameraDriver : MonoBehaviour
    {
        private struct RenderStep
        {
        }

        private static BatchModeCameraDriver Instance;

        private RenderTexture _target;

        /// <summary>Starts the driver once per Play session; does nothing outside batchmode or without a graphics device.</summary>
        public static void EnsureRunning()
        {
            if (Instance != null || !UnityEngine.Application.isBatchMode
                || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                return;
            }

            GameObject host = new("BatchModeCameraDriver") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(host);
            Instance = host.AddComponent<BatchModeCameraDriver>();
        }

        // Last in PostLateUpdate, where a frame renders: after LateUpdate camera moves and after skinned meshes are
        // updated (rendering in LateUpdate drew a just-swapped clothing mesh with stale skinning data).
        private void Awake() => SetRenderStep(true);

        private void OnDestroy()
        {
            SetRenderStep(false);
            if (Instance == this)
            {
                Instance = null;
            }

            if (_target != null)
            {
                _target.Release();
                Destroy(_target);
            }
        }

        private static void SetRenderStep(bool add)
        {
            PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
            for (int i = 0; i < loop.subSystemList.Length; i++)
            {
                if (loop.subSystemList[i].type != typeof(PostLateUpdate))
                {
                    continue;
                }

                PlayerLoopSystem[] steps = loop.subSystemList[i].subSystemList
                    .Where(step => step.type != typeof(RenderStep))
                    .ToArray();
                if (add)
                {
                    steps = steps.Append(new PlayerLoopSystem { type = typeof(RenderStep), updateDelegate = RenderMainCamera })
                        .ToArray();
                }

                loop.subSystemList[i].subSystemList = steps;
                PlayerLoop.SetPlayerLoop(loop);
                return;
            }
        }

        // Batchmode has no backbuffer to draw into (Vulkan crashes on it), so the camera renders offscreen at its own
        // screen size; its pixel rect, and with it the pick and every screen-space lookup, stays the same.
        private static void RenderMainCamera()
        {
            Camera camera = Camera.main;
            if (Instance == null || camera == null || !camera.isActiveAndEnabled || camera.targetTexture != null)
            {
                return;
            }

            int width = Mathf.Max(1, camera.pixelWidth);
            int height = Mathf.Max(1, camera.pixelHeight);
            RenderTexture target = Instance._target;
            if (target == null || target.width != width || target.height != height)
            {
                if (target != null)
                {
                    target.Release();
                    Destroy(target);
                }

                target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { name = "BatchModeCameraTarget" };
                Instance._target = target;
            }

            camera.targetTexture = target;
            try
            {
                camera.Render();
            }
            finally
            {
                camera.targetTexture = null;
            }
        }
    }
}
