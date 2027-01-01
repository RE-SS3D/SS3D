using System.Collections.Generic;
using SS3D.Attributes;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace SS3D.Rendering.URP
{
    public static class InteractionSilhouettes
    {
        [SessionScoped] public static Camera PlayerCamera;
        [RoundScoped] internal static readonly Dictionary<Renderer, Color> Sources = new();

        public static bool IsShown(Renderer source) => Sources.ContainsKey(source);

        public static void Show(Renderer source, Color color) => Sources[source] = color.linear;
        public static void Hide(Renderer source) => Sources.Remove(source);

        [SessionReset(StateScope.Round)]
        private static int ClearSources()
        {
            int count = Sources.Count;
            Sources.Clear();
            return count;
        }

        [SessionReset(StateScope.Session)]
        private static int ClearCamera()
        {
            int count = PlayerCamera != null ? 1 : 0;
            PlayerCamera = null;
            return count;
        }
    }

    internal sealed class InteractionSilhouettePass : ScriptableRenderPass
    {
        private static readonly int Tint = Shader.PropertyToID("_SilhouetteTint");
        private static readonly int Row0 = Shader.PropertyToID("_SilhouetteRow0");
        private static readonly int Row1 = Shader.PropertyToID("_SilhouetteRow1");
        private static readonly int Row2 = Shader.PropertyToID("_SilhouetteRow2");
        private readonly List<Material> _slots = new();
        private readonly Material _material;

        private sealed class MaskData
        {
            public InteractionSilhouettePass Pass;
            public Camera Camera;
        }

        private sealed class EdgeData
        {
            public Material Material;
            public TextureHandle Mask;
            public Rect Region;
        }

        public InteractionSilhouettePass()
        {
            renderPassEvent = RenderPassEvent.AfterRenderingTransparents;
            Shader shader = Shader.Find("Custom/InteractionOutline");
            if (shader == null)
            {
                Debug.LogWarning("InteractionSilhouettePass: Custom/InteractionOutline is missing, so hover outlines won't draw.");
                return;
            }

            _material = CoreUtils.CreateEngineMaterial(shader);
        }

        public bool ShouldDraw(Camera camera) => _material != null && camera == InteractionSilhouettes.PlayerCamera
            && InteractionSilhouettes.Sources.Count != 0;

        public void Release() => CoreUtils.Destroy(_material);

        private static bool Visible(Renderer source, Camera camera) => source != null && source.enabled
            && !source.forceRenderingOff && source.gameObject.activeInHierarchy
            && (camera.cullingMask & (1 << source.gameObject.layer)) != 0;

        private static Rect Region(Camera camera, int width, int height)
        {
            Vector2 min = Vector2.one;
            Vector2 max = Vector2.zero;
            foreach (Renderer source in InteractionSilhouettes.Sources.Keys)
            {
                if (!Visible(source, camera))
                    continue;

                Bounds bounds = source.bounds;
                Vector3 low = bounds.min;
                Vector3 high = bounds.max;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 point = camera.WorldToViewportPoint(new Vector3(
                        (i & 1) == 0 ? low.x : high.x, (i & 2) == 0 ? low.y : high.y, (i & 4) == 0 ? low.z : high.z));
                    if (point.z <= camera.nearClipPlane)
                        return new Rect(0, 0, width, height);
                    min = Vector2.Min(min, point);
                    max = Vector2.Max(max, point);
                }
            }

            return Rect.MinMaxRect(Mathf.Max(0, Mathf.Floor(min.x * width) - 8),
                Mathf.Max(0, Mathf.Floor(min.y * height) - 8), Mathf.Min(width, Mathf.Ceil(max.x * width) + 8),
                Mathf.Min(height, Mathf.Ceil(max.y * height) + 8));
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
        {
            UniversalResourceData resources = frameData.Get<UniversalResourceData>();
            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            RenderTextureDescriptor desc = cameraData.cameraTargetDescriptor;
            if (!resources.activeDepthTexture.IsValid() || desc.msaaSamples > 1)
                return;

            Rect region = Region(cameraData.camera, desc.width, desc.height);
            if (region.width <= 0 || region.height <= 0)
                return;

            TextureHandle mask = graph.CreateTexture(new TextureDesc(desc.width, desc.height)
            {
                name = "Interaction silhouette",
                format = GraphicsFormat.R8G8B8A8_UNorm,
                clearBuffer = true,
                clearColor = Color.clear,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            });

            using (var builder = graph.AddRasterRenderPass<MaskData>("Interaction mask", out var data))
            {
                data.Pass = this;
                data.Camera = cameraData.camera;
                builder.SetRenderAttachment(mask, 0, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.Read);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (MaskData pass, RasterGraphContext context) =>
                    pass.Pass.DrawMask(context.cmd, pass.Camera));
            }

            using (var builder = graph.AddRasterRenderPass<EdgeData>("Interaction rim", out var data))
            {
                data.Material = _material;
                data.Mask = mask;
                data.Region = region;
                builder.UseTexture(mask);
                builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
                builder.SetRenderFunc(static (EdgeData pass, RasterGraphContext context) =>
                {
                    context.cmd.EnableScissorRect(pass.Region);
                    Blitter.BlitTexture(context.cmd, pass.Mask, new Vector4(1f, 1f, 0f, 0f), pass.Material, 1);
                    context.cmd.DisableScissorRect();
                });
            }
        }

        private void DrawMask(RasterCommandBuffer cmd, Camera camera)
        {
            foreach (var pair in InteractionSilhouettes.Sources)
            {
                Renderer source = pair.Key;
                if (!Visible(source, camera))
                    continue;

                Mesh mesh = source is SkinnedMeshRenderer skin ? skin.sharedMesh : source.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null)
                    continue;

                source.GetSharedMaterials(_slots);
                cmd.SetGlobalVector(Tint, pair.Value);
                for (int i = 0; i < mesh.subMeshCount && _slots.Count > 0; i++)
                {
                    Material slot = _slots[Mathf.Min(i, _slots.Count - 1)];
                    if (slot == null)
                        continue;
                    DoorwayClipShader.TryGetRows(slot, out Vector4 a, out Vector4 b, out Vector4 c);
                    cmd.SetGlobalVector(Row0, a);
                    cmd.SetGlobalVector(Row1, b);
                    cmd.SetGlobalVector(Row2, c);
                    cmd.DrawRenderer(source, _material, i, 0);
                }
            }
            _slots.Clear();
        }
    }
}
