using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace EditorTests
{
    /// <summary>
    /// The station shaders leave out what the player's field of view has black (systems/fov.md). That must never reach
    /// another camera: an item icon or a preview would come out with the player's darkness cut into it.
    /// </summary>
    public class VisionSightMaskTests
    {
        private const string MaskOn = "_SS3DSightMaskOn";

        [Test]
        public void APictureOfAnItem_IsNotCutByThePlayersSight()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.Ignore("Renders a picture: needs a graphics device.");
            }

            float before = Shader.GetGlobalFloat(MaskOn);
            Texture maskBefore = Shader.GetGlobalTexture("_SS3DSightMask");
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            GameObject holder = new("Sight mask test camera");
            RenderTexture target = new(32, 32, 24);
            Texture2D picture = new(32, 32);
            Material station = new(Shader.Find("SS3D/Station"));
            try
            {
                Vector3 place = new(0f, 5000f, 0f);
                cube.transform.position = place;
                station.EnableKeyword("_EMISSION");
                station.SetColor("_EmissionColor", Color.white * 2f);
                cube.GetComponent<Renderer>().sharedMaterial = station;
                holder.transform.position = place + (Vector3.back * 2f);
                Camera camera = holder.AddComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.targetTexture = target;

                // As the player's camera leaves them, with nothing at all in sight.
                Shader.SetGlobalFloat(MaskOn, 1f);
                Shader.SetGlobalTexture("_SS3DSightMask", Texture2D.blackTexture);
                camera.Render();

                RenderTexture active = RenderTexture.active;
                RenderTexture.active = target;
                picture.ReadPixels(new Rect(0, 0, 32, 32), 0, 0);
                RenderTexture.active = active;
                Assert.Greater(picture.GetPixel(16, 16).maxColorComponent, 0.1f, "the item shows");
            }
            finally
            {
                Shader.SetGlobalFloat(MaskOn, before);
                Shader.SetGlobalTexture("_SS3DSightMask", maskBefore);
                Object.DestroyImmediate(cube);
                Object.DestroyImmediate(holder);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(picture);
                Object.DestroyImmediate(station);
            }
        }
    }
}
