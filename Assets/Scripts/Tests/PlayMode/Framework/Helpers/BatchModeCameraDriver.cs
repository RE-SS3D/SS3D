using System.Linq;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

namespace SS3D.Tests
{
    /// <summary>
    /// Renders the player camera every frame in a batchmode editor, for a scenario that hovers or clicks the world.
    /// Batchmode never repaints the Game view, so in Play Mode no camera renders on its own and the selection pick
    /// never runs. Opt-in (<c>using (BatchModeCameraDriver.Render())</c>): rendering every scenario made frames slow
    /// enough to fail the timing checks of others. In a windowed editor the Game view already renders and it stays off.
    /// </summary>
    public sealed class BatchModeCameraDriver : MonoBehaviour
    {
        private struct RenderStep
        {
        }

        private sealed class Session : System.IDisposable
        {
            public void Dispose()
            {
                if (Instance != null)
                {
                    DestroyImmediate(Instance.gameObject);
                    Instance = null;
                }
            }
        }

        private static BatchModeCameraDriver Instance;

        private RenderTexture _target;

        /// <summary>
        /// Renders the main camera until disposed; does nothing outside batchmode or without a graphics device.
        /// </summary>
        public static System.IDisposable Render()
        {
            if (Instance == null && UnityEngine.Application.isBatchMode
                && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                GameObject host = new("BatchModeCameraDriver") { hideFlags = HideFlags.HideAndDontSave };
                DontDestroyOnLoad(host);
                Instance = host.AddComponent<BatchModeCameraDriver>();
            }

            return new Session();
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
