#if UNITY_EDITOR
using SS3D.Systems.Inventory.Items;
using SS3D.Utils;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// The baker's own icon renderer (editor only). It frames an item exactly as the game's icon does (the item at its
    /// <see cref="Item.IconRotation"/>, <see cref="RuntimePreviewGenerator"/>'s camera direction and bounds fit, then the
    /// prefab's <see cref="IconFraming"/>) with a camera of its own, so it can also render a geometry pass (normals and
    /// depth, linear float) for the look's ambient occlusion and edge lines. Shading <see cref="ItemIconShading.Game"/>
    /// with no effects is the game's icon. Documents/architecture/systems/inventory.md.
    /// </summary>
    public static class ItemIconStudio
    {
        public const string StudioShaderPath = "Assets/Content/Systems/UI/ItemIconBaker/Shaders/ItemIconStudio.shader";
        public const string GeometryShaderPath = "Assets/Content/Systems/UI/ItemIconBaker/Shaders/ItemIconGBuffer.shader";

        /// <summary><see cref="RuntimePreviewGenerator"/>'s preview layer: the camera sees nothing else.</summary>
        private const int StudioLayer = 22;

        /// <summary>Ambient occlusion reach and the depth step that draws a line, as shares of the icon's width.</summary>
        private const float AmbientRadius = 0.07f;
        private const float LineDepthStep = 0.025f;

        private static readonly Vector3 StudioPosition = new(-750f, -750f, -750f);
        private static readonly int ShadeId = Shader.PropertyToID("_SS3DIconShade");

        /// <summary>
        /// The icon at <paramref name="size"/> px with the look's shading, ambient occlusion, edge lines and outline;
        /// <paramref name="lineScale"/> render pixels make one final pixel (the bake's supersampling), so lines and
        /// outlines keep their width. Sharpening runs after the bake averages down. <paramref name="frame"/> replaces the
        /// prefab's framing (the auto-fit measures with it). Null when there is nothing to draw. Caller destroys the texture.
        /// </summary>
        public static Texture2D Render(Item prefab, int size, bool wornForm, ItemIconLook look, float lineScale, IconFrame? frame = null)
        {
            Shot shot = Capture(prefab, size, wornForm, look, frame);
            if (shot == null)
            {
                return null;
            }

            Texture2D result = new(size, size, TextureFormat.RGBA32, false) { name = prefab.name, hideFlags = HideFlags.HideAndDontSave };
            result.SetPixels32(Compose(shot, look, lineScale));
            result.Apply(false, false);
            return result;
        }

        /// <summary>What the GPU drew for one icon: colour, and normals and depth when the look needs them.</summary>
        public sealed class Shot
        {
            public int Size;
            public Color32[] Color;
            public Color[] Geometry;
            public float IconWidth;
            public float ReferenceDepth;
        }

        /// <summary>
        /// The GPU part of <see cref="Render"/>, on the main thread: the colour pass and, when the look needs it, the
        /// geometry pass. Null when there is nothing to draw. <see cref="Compose"/> finishes it, on any thread.
        /// </summary>
        public static Shot Capture(Item prefab, int size, bool wornForm, ItemIconLook look, IconFrame? frame = null)
        {
            if (prefab == null || size <= 0 || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                return null;
            }

            Shader colorShader = look.Shading == ItemIconShading.Game
                ? Shader.Find(IconPreviewGenerator.ObjectIconShaderName)
                : AssetDatabase.LoadAssetAtPath<Shader>(StudioShaderPath);
            Shader geometryShader = AssetDatabase.LoadAssetAtPath<Shader>(GeometryShaderPath);
            if (colorShader == null || (look.NeedsGeometry && geometryShader == null))
            {
                Debug.LogError("[ItemIconStudio] Missing icon shader (ObjectIcon or the studio's).");
                return null;
            }

            Item instance = PrepareClone(prefab, wornForm);
            GameObject cameraObject = new("ItemIconStudio Camera") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                Camera camera = cameraObject.AddComponent<Camera>();
                IconFrame framing = frame ?? ItemIconCamera.Framing(prefab);
                if (!Frame(camera, instance.transform, framing, out float iconWidth, out float referenceDepth))
                {
                    return null;
                }

                Shot shot = new() { Size = size, IconWidth = iconWidth, ReferenceDepth = referenceDepth };
                Shader.SetGlobalFloat(ShadeId, look.Shading == ItemIconShading.Soft ? 1f : 0f);
                using (IconPreviewGenerator.SwapMaterials(instance.transform, colorShader))
                {
                    shot.Color = RenderColor(camera, size);
                }

                bool anything = false;
                foreach (Color32 c in shot.Color)
                {
                    anything |= c.a > 0;
                }

                if (!anything)
                {
                    return null;
                }

                if (look.NeedsGeometry)
                {
                    using (IconPreviewGenerator.SwapMaterials(instance.transform, geometryShader))
                    {
                        shot.Geometry = RenderGeometry(camera, size);
                    }
                }

                return shot;
            }
            finally
            {
                Object.DestroyImmediate(cameraObject);
                Object.DestroyImmediate(instance.gameObject);
            }
        }

        /// <summary>
        /// The CPU part of <see cref="Render"/>: ambient occlusion, edge lines and outline over the shot's colour. Uses no
        /// Unity objects, so it runs on a worker thread too (the window's preview does).
        /// </summary>
        public static Color32[] Compose(Shot shot, ItemIconLook look, float lineScale)
        {
            Color32[] color = (Color32[])shot.Color.Clone();
            int size = shot.Size;
            float pixelSize = shot.IconWidth / size;
            if (look.NeedsGeometry && shot.Geometry != null)
            {
                float[] ambient = look.AmbientStrength > 0f
                    ? ItemIconEffects.AmbientOcclusion(shot.Geometry, size, size, pixelSize, AmbientRadius * shot.IconWidth, look.AmbientStrength, shot.ReferenceDepth)
                    : null;
                float[] lines = look.EdgeStrength > 0f
                    ? ItemIconEffects.EdgeLines(shot.Geometry, size, size, LineDepthStep * shot.IconWidth, Mathf.Max(1, Mathf.RoundToInt(lineScale)))
                    : null;
                ItemIconEffects.Shade(color, ambient, lines, look.EdgeStrength);
            }

            if (look.HasOutline)
            {
                ItemIconEffects.Outline(color, size, size, look.OutlinePixels * Mathf.Max(1f, lineScale), look.OutlineColor);
            }

            return color;
        }

        /// <summary>
        /// A clone set up as <see cref="Item.GenerateIcon"/> sets its own: no outline shells, clothing in one form,
        /// renderers on, at the icon rotation, on the studio layer and position.
        /// </summary>
        private static Item PrepareClone(Item prefab, bool wornForm)
        {
            Item instance = Object.Instantiate(prefab);
            instance.gameObject.hideFlags = HideFlags.DontSave;
            instance.gameObject.SetActive(true); // the window's working copy is kept inactive

            // A clone of prefab contents (an edit in progress) lands in their preview scene, which the camera can't see.
            UnityEngine.SceneManagement.Scene active = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (instance.gameObject.scene != active)
            {
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(instance.gameObject, active);
            }

            RemoveOutlines(instance.transform);
            ClothingItemPresentation presentation = instance.GetComponent<ClothingItemPresentation>();
            if (presentation != null)
            {
                presentation.PrepareIconPreview(wornForm);
            }

            if (wornForm && presentation != null)
            {
                presentation.ApplyWornShapedForm();
                foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
                {
                    renderer.enabled = true;
                    renderer.forceRenderingOff = false;
                }
            }
            else
            {
                instance.SetVisibility(true);
            }

            instance.transform.SetPositionAndRotation(StudioPosition, prefab.IconRotation);
            foreach (Transform child in instance.GetComponentsInChildren<Transform>(true))
            {
                child.gameObject.layer = StudioLayer;
            }

            return instance;
        }

        private static void RemoveOutlines(Transform root)
        {
            for (int i = root.childCount - 1; i >= 0; i--)
            {
                Transform child = root.GetChild(i);
                if (child.name == SS3D.Systems.Interactions.InteractionOutlineView.OutlineObjectName)
                {
                    Object.DestroyImmediate(child.gameObject);
                    continue;
                }

                RemoveOutlines(child);
            }
        }

        /// <summary>
        /// The game's fit (<see cref="RuntimePreviewGenerator.CalculateBounds"/>, then
        /// <see cref="RuntimePreviewGenerator.CalculateCameraPosition"/>) through the frame's lens, then its zoom and
        /// offset: the orthographic camera narrows and moves, the perspective one takes the off-centre frustum that is the
        /// game's crop of a larger render. <paramref name="iconWidth"/> is the view's width in world units (for perspective,
        /// at <paramref name="referenceDepth"/>, the bounds' centre; 0 when orthographic).
        /// </summary>
        private static bool Frame(Camera camera, Transform target, IconFrame frame, out float iconWidth, out float referenceDepth)
        {
            iconWidth = 0f;
            referenceDepth = 0f;
            Quaternion rotation = RuntimePreviewGenerator.CameraRotation;
            if (!RuntimePreviewGenerator.CalculateBounds(target, true, rotation, out Bounds bounds))
            {
                return false;
            }

            camera.enabled = false;
            camera.orthographic = frame.Orthographic;
            if (!frame.Orthographic)
            {
                camera.fieldOfView = frame.FieldOfView;
            }

            camera.aspect = 1f;
            camera.cullingMask = 1 << StudioLayer;
            camera.clearFlags = CameraClearFlags.Depth;
            camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            camera.allowHDR = false;
            camera.allowMSAA = false;
            camera.nearClipPlane = 0.01f;
            camera.transform.rotation = rotation;
            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            data.renderType = CameraRenderType.Base;
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            data.requiresColorOption = CameraOverrideOption.Off;
            data.requiresDepthOption = CameraOverrideOption.Off;
            data.renderShadows = false;
            data.dithering = false;

            RuntimePreviewGenerator.CalculateCameraPosition(camera, bounds, RuntimePreviewGenerator.Padding);
            camera.farClipPlane = (camera.transform.position - bounds.center).magnitude + bounds.size.magnitude;

            if (frame.Orthographic)
            {
                camera.orthographicSize /= frame.Zoom;
                float width = camera.orthographicSize * 2f;
                camera.transform.position -= (camera.transform.right * (frame.Offset.x * width))
                    + (camera.transform.up * (frame.Offset.y * width));
                iconWidth = width;
                return iconWidth > 0f;
            }

            float near = camera.nearClipPlane;
            float half = near * Mathf.Tan(frame.FieldOfView * 0.5f * Mathf.Deg2Rad);
            float size = 2f * half / frame.Zoom;
            float centreX = -frame.Offset.x * size, centreY = -frame.Offset.y * size;
            camera.projectionMatrix = Matrix4x4.Frustum(
                centreX - (size * 0.5f), centreX + (size * 0.5f), centreY - (size * 0.5f), centreY + (size * 0.5f), near, camera.farClipPlane);
            referenceDepth = Vector3.Dot(bounds.center - camera.transform.position, camera.transform.forward);
            iconWidth = size * referenceDepth / near;
            return iconWidth > 0f;
        }

        private static Color32[] RenderColor(Camera camera, int size)
        {
            RenderTexture target = new(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default) { antiAliasing = 1 };
            Texture2D readback = new(size, size, TextureFormat.RGBA32, false);
            RenderTexture previous = RenderTexture.active;
            try
            {
                RenderInto(camera, target, readback);
                return readback.GetPixels32();
            }
            finally
            {
                RenderTexture.active = previous;
                Release(target, readback);
            }
        }

        private static Color[] RenderGeometry(Camera camera, int size)
        {
            RenderTexture target = new(size, size, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear) { antiAliasing = 1 };
            Texture2D readback = new(size, size, TextureFormat.RGBAFloat, false, true);
            RenderTexture previous = RenderTexture.active;
            try
            {
                RenderInto(camera, target, readback);
                return readback.GetPixels();
            }
            finally
            {
                RenderTexture.active = previous;
                Release(target, readback);
            }
        }

        /// <summary>Clears <paramref name="target"/> to transparent, renders the camera into it and reads it back.</summary>
        private static void RenderInto(Camera camera, RenderTexture target, Texture2D readback)
        {
            target.Create();
            RenderTexture.active = target;
            GL.Clear(true, true, new Color(0f, 0f, 0f, 0f));
            camera.targetTexture = target;
            camera.Render();
            camera.targetTexture = null;
            RenderTexture.active = target;
            readback.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
            readback.Apply(false, false);
        }

        private static void Release(RenderTexture target, Texture2D readback)
        {
            target.Release();
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(readback);
        }
    }
}
#endif
