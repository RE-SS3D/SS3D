#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections;
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// Client: draws canvas sides into textures, one at a time, through one offscreen UI Toolkit panel. A request
    /// fills the panel with the side's elements (<see cref="CanvasVisuals"/>), the panel renders that frame, and the
    /// result is copied into the side's own texture at the end of the frame. Guard rails: at most
    /// <see cref="CanvasLimits.MaxBakesPerFrame"/> sides a frame, a side queued twice is drawn once, and only
    /// <see cref="CanvasLimits.MaxBakedTextures"/> side textures live at once (<see cref="CanvasTexturePool"/>).
    /// </summary>
    [ProcessScoped("render-texture baker reused across sessions")]
    public sealed class CanvasBaker : MonoBehaviour
    {
        public const int TextureWidth = 400;

        private sealed class Request
        {
            public NetworkedCanvas Canvas;
            public int Side;
            public RenderTexture Target;
        }

        private static CanvasBaker Instance;

        private readonly List<Request> _queue = new();
        private UIDocument _document;
        private PanelSettings _panelSettings;
        private RenderTexture _work;
        private bool _busy;

        /// <summary>Queues <paramref name="side"/> of <paramref name="canvas"/> to be drawn into <paramref name="target"/>. A side already queued only updates its target.</summary>
        public static void Enqueue(NetworkedCanvas canvas, int side, RenderTexture target)
        {
            if (canvas == null || target == null || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                return;
            }

            CanvasBaker baker = Ensure();
            foreach (Request queued in baker._queue)
            {
                if (queued.Canvas == canvas && queued.Side == side)
                {
                    queued.Target = target;
                    return;
                }
            }

            baker._queue.Add(new Request { Canvas = canvas, Side = side, Target = target });
        }

        /// <summary>The texture height for a canvas drawn <see cref="TextureWidth"/> wide.</summary>
        public static int TextureHeightFor(NetworkedCanvas canvas) =>
            Mathf.Max(1, Mathf.RoundToInt(TextureWidth * (canvas.PageHeight / (float)canvas.PageWidth)));

        private static CanvasBaker Ensure()
        {
            if (Instance != null)
            {
                return Instance;
            }

            GameObject host = new(nameof(CanvasBaker));
            SessionScope.KeepAcrossScenes(host, typeof(CanvasBaker));
            host.hideFlags = HideFlags.DontSave;
            Instance = host.AddComponent<CanvasBaker>();
            return Instance;
        }

        private void Update()
        {
            if (_busy || _queue.Count == 0)
            {
                return;
            }

            for (int baked = 0; baked < CanvasLimits.MaxBakesPerFrame && _queue.Count > 0; baked++)
            {
                Request request = _queue[0];
                _queue.RemoveAt(0);
                if (request.Canvas == null || request.Target == null)
                {
                    continue;
                }

                StartCoroutine(Bake(request));
                break;
            }
        }

        private IEnumerator Bake(Request request)
        {
            _busy = true;
            int height = TextureHeightFor(request.Canvas);
            if (!EnsurePanel(TextureWidth, height))
            {
                _busy = false;
                yield break;
            }

            VisualElement root = _document.rootVisualElement;
            root.Clear();
            VisualElement page = CanvasVisuals.CreatePage(
                request.Canvas.PageWidth,
                request.Canvas.PageHeight,
                request.Canvas.PaperColor,
                TextureWidth / (float)request.Canvas.PageWidth);
            CanvasVisuals.AddOps(page, request.Canvas.GetOps(request.Side));
            root.Add(page);

            // The panel lays out and renders into _work during this frame's UI update; copy once it has.
            // A batchmode editor never reaches the end of a frame, so there wait a frame instead; otherwise the
            // bake never finishes and _busy blocks every later one.
            yield return UnityEngine.Application.isBatchMode ? null : new WaitForEndOfFrame();

            if (request.Target != null)
            {
                Graphics.Blit(_work, request.Target);
            }

            root.Clear();
            _busy = false;
        }

        private bool EnsurePanel(int width, int height)
        {
            if (_work == null || _work.width != width || _work.height != height)
            {
                if (_work != null)
                {
                    _work.Release();
                    Destroy(_work);
                }

                _work = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32) { name = "CanvasBakerWork", hideFlags = HideFlags.DontSave };
                _work.Create();
            }

            if (_panelSettings == null)
            {
                _panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
                _panelSettings.hideFlags = HideFlags.DontSave;
                _panelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;
                _panelSettings.scale = 1f;
                _panelSettings.clearColor = true;
                _panelSettings.colorClearValue = Color.clear;
                if (SubSystems.TryGet(out UiShellSubSystem shell) && shell.Document != null && shell.Document.panelSettings != null)
                {
                    _panelSettings.themeStyleSheet = shell.Document.panelSettings.themeStyleSheet;
                }
            }

            _panelSettings.targetTexture = _work;

            if (_document == null)
            {
                _document = gameObject.AddComponent<UIDocument>();
                _document.panelSettings = _panelSettings;
            }

            if (_document.rootVisualElement == null)
            {
                return false;
            }

            _document.rootVisualElement.pickingMode = PickingMode.Ignore;
            return true;
        }

        private void OnDestroy()
        {
            if (_work != null)
            {
                _work.Release();
                Destroy(_work);
            }

            if (_panelSettings != null)
            {
                Destroy(_panelSettings);
            }

            if (Instance == this)
            {
                Instance = null;
            }
        }
    }
}
