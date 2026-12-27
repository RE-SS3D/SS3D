using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Utils
{
    /// <summary>
    /// Bright full-toon UI icons: swaps preview renderers to <c>Unlit/ObjectIcon</c>
    /// and renders via <see cref="RuntimePreviewGenerator"/>, framed by the object's <see cref="IconFraming"/>.
    /// </summary>
    public static class IconPreviewGenerator
    {
        public const string ObjectIconShaderName = "Unlit/ObjectIcon";

        /// <summary>The largest render a zoomed icon asks for; past it the zoom is clamped.</summary>
        private const int MaxFramedRender = 4096;

        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int ColIntenseId = Shader.PropertyToID("_ColIntense");
        private static readonly int ColBrightId = Shader.PropertyToID("_ColBright");
        private static readonly int EmissionMapId = Shader.PropertyToID("_EmissionMap");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        /// <summary>
        /// Renders <paramref name="model"/> as a bright ObjectIcon texture.
        /// When <paramref name="shouldCloneModel"/> is false, the caller owns the transform
        /// (materials are restored afterward). When true, a temporary clone is destroyed.
        /// </summary>
        public static Texture2D Generate(Transform model, int width = 128, int height = 128, bool shouldCloneModel = false)
        {
            if (model == null)
            {
                return null;
            }

            Shader shader = Shader.Find(ObjectIconShaderName);
            if (shader == null)
            {
                Debug.LogWarning(
                    $"{ObjectIconShaderName} missing (stripped?). Add it to Always Included Shaders. Falling back to lit preview.");
                return RenderFramed(model, width, height, shouldCloneModel);
            }

            Transform preview = model;
            bool ownsClone = false;
            if (shouldCloneModel)
            {
                preview = Object.Instantiate(model, null, false);
                preview.gameObject.hideFlags = HideFlags.HideAndDontSave;
                ownsClone = true;
            }

            Color previousBackground = RuntimePreviewGenerator.BackgroundColor;
            bool previousOrthographic = RuntimePreviewGenerator.OrthographicMode;

            try
            {
                using MaterialSwap swap = SwapMaterials(preview, shader);
                RuntimePreviewGenerator.BackgroundColor = new Color(0f, 0f, 0f, 0f);
                RuntimePreviewGenerator.OrthographicMode = true;

                return RenderFramed(preview, width, height, false);
            }
            finally
            {
                RuntimePreviewGenerator.BackgroundColor = previousBackground;
                RuntimePreviewGenerator.OrthographicMode = previousOrthographic;

                if (ownsClone && preview != null)
                {
                    Object.DestroyImmediate(preview.gameObject);
                }
            }
        }

        /// <summary>
        /// Swaps every renderer under <paramref name="root"/> (outline shells excepted) to a material of
        /// <paramref name="shader"/> carrying the icon properties of the one it replaces, until disposed. An
        /// <see cref="IHiddenInIcons"/> one is left out of the icon instead.
        /// The Item Icon Baker's studio uses it with its own shaders.
        /// </summary>
        public static MaterialSwap SwapMaterials(Transform root, Shader shader) => new(root, shader);

        /// <summary>
        /// One render at the icon's size, or, for an object with a non-default <see cref="IconFraming"/>, one through its
        /// lens (a temporary perspective camera) made zoom times as large and cropped back to the icon, moved by its offset.
        /// </summary>
        private static Texture2D RenderFramed(Transform model, int width, int height, bool shouldCloneModel)
        {
            IconFrame frame = model.TryGetComponent(out IconFraming framing) ? framing.Frame : IconFrame.Default;
            if (frame.IsDefault)
            {
                return RuntimePreviewGenerator.GenerateModelPreview(model, width, height, shouldCloneModel);
            }

            Camera previousCamera = RuntimePreviewGenerator.PreviewRenderCamera;
            bool previousOrthographic = RuntimePreviewGenerator.OrthographicMode;
            GameObject lens = null;
            if (!frame.Orthographic)
            {
                lens = new GameObject("IconPreviewGenerator Lens") { hideFlags = HideFlags.HideAndDontSave };
                Camera camera = lens.AddComponent<Camera>();
                camera.enabled = false;
                camera.fieldOfView = frame.FieldOfView;
                RuntimePreviewGenerator.PreviewRenderCamera = camera;
                RuntimePreviewGenerator.OrthographicMode = false;
            }

            try
            {
                return frame.Uncropped
                    ? RuntimePreviewGenerator.GenerateModelPreview(model, width, height, shouldCloneModel)
                    : RenderCropped(model, width, height, shouldCloneModel, frame);
            }
            finally
            {
                RuntimePreviewGenerator.PreviewRenderCamera = previousCamera;
                RuntimePreviewGenerator.OrthographicMode = previousOrthographic;
                if (lens != null)
                {
                    Object.DestroyImmediate(lens);
                }
            }
        }

        private static Texture2D RenderCropped(Transform model, int width, int height, bool shouldCloneModel, IconFrame frame)
        {
            float zoom = Mathf.Min(frame.Zoom, MaxFramedRender / (float)Mathf.Max(width, height));
            int renderWidth = Mathf.Max(1, Mathf.RoundToInt(width * zoom));
            int renderHeight = Mathf.Max(1, Mathf.RoundToInt(height * zoom));
            bool nonReadable = RuntimePreviewGenerator.MarkTextureNonReadable;
            RuntimePreviewGenerator.MarkTextureNonReadable = false;
            Texture2D render;
            try
            {
                render = RuntimePreviewGenerator.GenerateModelPreview(model, renderWidth, renderHeight, shouldCloneModel);
            }
            finally
            {
                RuntimePreviewGenerator.MarkTextureNonReadable = nonReadable;
            }

            if (render == null)
            {
                return null;
            }

            Color32[] pixels = IconFraming.Crop(render.GetPixels32(), render.width, render.height, width, height, frame.Offset);
            Texture2D result = new(width, height, render.format == TextureFormat.RGB24 ? TextureFormat.RGB24 : TextureFormat.RGBA32, false)
            {
                name = render.name,
                wrapMode = render.wrapMode,
                filterMode = render.filterMode,
            };
            result.SetPixels32(pixels);
            result.Apply(false, nonReadable);
            Object.DestroyImmediate(render);
            return result;
        }

        /// <summary>The material swap <see cref="SwapMaterials"/> returns: dispose to put the originals back.</summary>
        public sealed class MaterialSwap : IDisposable
        {
            private readonly Dictionary<Renderer, Material[]> _originals = new();
            private readonly List<Material> _temporary = new();

            internal MaterialSwap(Transform root, Shader shader)
            {
                Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < renderers.Length; r++)
                {
                    Renderer renderer = renderers[r];
                    if (renderer == null || renderer.transform.name == "InteractionOutline")
                    {
                        continue;
                    }

                    Material[] shared = renderer.sharedMaterials;
                    _originals[renderer] = shared;
                    if (renderer.TryGetComponent(out IHiddenInIcons _))
                    {
                        // Without materials it isn't drawn. Its own would still draw: a vent's lid would hide the vent.
                        renderer.sharedMaterials = Array.Empty<Material>();
                        continue;
                    }

                    Material[] replacements = new Material[shared.Length];
                    for (int m = 0; m < shared.Length; m++)
                    {
                        Material iconMat = new(shader)
                        {
                            hideFlags = HideFlags.HideAndDontSave,
                        };
                        CopyIconProperties(shared[m], iconMat);
                        _temporary.Add(iconMat);
                        replacements[m] = iconMat;
                    }

                    renderer.sharedMaterials = replacements;
                }
            }

            public void Dispose()
            {
                foreach (KeyValuePair<Renderer, Material[]> pair in _originals)
                {
                    if (pair.Key != null)
                    {
                        pair.Key.sharedMaterials = pair.Value;
                    }
                }

                for (int i = 0; i < _temporary.Count; i++)
                {
                    if (_temporary[i] != null)
                    {
                        Object.DestroyImmediate(_temporary[i]);
                    }
                }

                _originals.Clear();
                _temporary.Clear();
            }
        }

        private static void CopyIconProperties(Material source, Material destination)
        {
            if (source == null)
            {
                return;
            }

            if (source.HasProperty(MainTexId))
            {
                destination.SetTexture(MainTexId, source.GetTexture(MainTexId));
                destination.SetTextureScale(MainTexId, source.GetTextureScale(MainTexId));
                destination.SetTextureOffset(MainTexId, source.GetTextureOffset(MainTexId));
            }

            if (source.HasProperty(ColorId))
            {
                Color color = source.GetColor(ColorId);

                // ObjectIcon outputs texture alpha * _Color.a, but opaque world shaders ignore _Color.a.
                // Several floor materials (TileGrey, TileWhite) ship with a: 0 and rendered as blank icons.
                if (source.renderQueue <= (int)UnityEngine.Rendering.RenderQueue.GeometryLast)
                {
                    color.a = 1f;
                }

                destination.SetColor(ColorId, color);
            }

            if (source.HasProperty(ColIntenseId))
            {
                destination.SetFloat(ColIntenseId, source.GetFloat(ColIntenseId));
            }

            if (source.HasProperty(ColBrightId))
            {
                destination.SetFloat(ColBrightId, source.GetFloat(ColBrightId));
            }

            if (source.HasProperty(EmissionMapId))
            {
                destination.SetTexture(EmissionMapId, source.GetTexture(EmissionMapId));
            }

            if (source.HasProperty(EmissionColorId))
            {
                destination.SetColor(EmissionColorId, source.GetColor(EmissionColorId));
            }
        }
    }
}
