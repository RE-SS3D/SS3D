using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace EditorTests
{
    /// <summary>
    /// Open space always shows, and glass is not in the depth the field of view's mask is made from, so the mask can't
    /// hide a pane with only space behind it: the glass has to do it itself (systems/fov.md).
    /// </summary>
    public class VisionGlassTests
    {
        private const string GlassMaterial = "Assets/Content/WorldObjects/World/Materials/PaletteGlass.mat";
        private const int Size = 32;

        // Guards: windows of rooms out of sight drawn against space (#2001) · Not cheaper because: only drawn pixels show it
        [TestCase(false, true, false, TestName = "APaneOutOfSight_InFrontOfSpace_IsNotDrawn")]
        [TestCase(true, true, true, TestName = "APaneInSight_InFrontOfSpace_IsDrawn")]
        [TestCase(false, false, true, TestName = "APaneInFrontOfSpace_WithoutAFieldOfView_IsDrawn")]
        public void PaneInFrontOfSpace(bool isInSight, bool hasFieldOfView, bool isDrawn)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.Ignore("Renders a picture: needs a graphics device.");
            }

            string[] floats = { "_SS3DSightMaskOn", "_VisionRooms", "_VisionWallMinY" };
            string[] textures = { "_SS3DSightMask", "_VisionHistory", "_CameraDepthTexture" };
            float[] floatsBefore = System.Array.ConvertAll(floats, Shader.GetGlobalFloat);
            Texture[] texturesBefore = System.Array.ConvertAll(textures, Shader.GetGlobalTexture);
            Vector4 originBefore = Shader.GetGlobalVector("_VisionTileOrigin");

            GameObject pane = GameObject.CreatePrimitive(PrimitiveType.Quad);
            GameObject holder = new("Vision glass test camera");
            RenderTexture target = new(Size, Size, 24);
            Texture2D picture = new(Size, Size);
            CommandBuffer commands = new();
            try
            {
                Renderer renderer = pane.GetComponent<Renderer>();
                Material glass = AssetDatabase.LoadAssetAtPath<Material>(GlassMaterial);
                pane.transform.position = Vector3.up * 5000f;
                holder.transform.position = pane.transform.position + (Vector3.back * 2f);
                Camera camera = holder.AddComponent<Camera>();
                camera.enabled = false;
                camera.aspect = 1f;

                Shader.SetGlobalFloat("_SS3DSightMaskOn", hasFieldOfView ? 1f : 0f);
                Shader.SetGlobalFloat("_VisionRooms", 1f);
                Shader.SetGlobalFloat("_VisionWallMinY", 0f);
                Shader.SetGlobalVector("_VisionTileOrigin", new Vector4(-16f, -16f, 33f, 0f));
                // The mask lets space through; the picture of what is in sight does not have the pane's tile.
                Shader.SetGlobalTexture("_SS3DSightMask", Texture2D.whiteTexture);
                Shader.SetGlobalTexture("_VisionHistory", isInSight ? Texture2D.whiteTexture : Texture2D.blackTexture);
                Shader.SetGlobalTexture("_CameraDepthTexture", SystemInfo.usesReversedZBuffer ? Texture2D.blackTexture : Texture2D.whiteTexture);

                commands.SetRenderTarget(target);
                commands.ClearRenderTarget(true, true, Color.gray);
                commands.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.projectionMatrix);
                commands.DrawRenderer(renderer, glass, 0, glass.FindPass("Transmit"));
                commands.DrawRenderer(renderer, glass, 0, glass.FindPass("Surface"));
                Graphics.ExecuteCommandBuffer(commands);

                RenderTexture active = RenderTexture.active;
                RenderTexture.active = target;
                picture.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                RenderTexture.active = active;

                Color through = picture.GetPixel(Size / 2, Size / 2);
                Color beside = picture.GetPixel(1, Size / 2);
                float difference = Mathf.Abs(through.r - beside.r) + Mathf.Abs(through.g - beside.g) + Mathf.Abs(through.b - beside.b);
                Assert.That(difference > 0.02f, Is.EqualTo(isDrawn), $"through the pane {through}, beside it {beside}");
            }
            finally
            {
                for (int i = 0; i < floats.Length; i++)
                    Shader.SetGlobalFloat(floats[i], floatsBefore[i]);
                for (int i = 0; i < textures.Length; i++)
                    Shader.SetGlobalTexture(textures[i], texturesBefore[i]);
                Shader.SetGlobalVector("_VisionTileOrigin", originBefore);
                commands.Dispose();
                Object.DestroyImmediate(pane);
                Object.DestroyImmediate(holder);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(picture);
            }
        }
    }
}
