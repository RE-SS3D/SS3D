using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using SS3D.Rendering.URP;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SS3D.Tests.EditMode
{
    public sealed class GlowAndRimRenderTests
    {
        private const int Width = 640;
        private const int Height = 480;

        private readonly List<Object> _created = new();
        private RenderTexture _target;
        private Camera _camera;
        private UniversalRenderPipelineAsset _pipeline;
        private UpscalingFilterSelection _upscalingFilter;
        private bool _asyncShaders;

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device to render.");

            _asyncShaders = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            _pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (_pipeline != null)
            {
                _upscalingFilter = _pipeline.upscalingFilter;
                _pipeline.upscalingFilter = UpscalingFilterSelection.Auto;
            }

            _target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            GameObject host = Track(new GameObject("GlowAndRimCamera"));
            _camera = host.AddComponent<Camera>();
            host.AddComponent<UniversalAdditionalCameraData>();
            _camera.enabled = false;
            _camera.fieldOfView = 40f;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Color.black;
            _camera.targetTexture = _target;
        }

        [TearDown]
        public void TearDown()
        {
            InteractionSilhouettes.PlayerCamera = null;
            if (_target != null)
                ShaderUtil.allowAsyncCompilation = _asyncShaders;
            if (_pipeline != null)
                _pipeline.upscalingFilter = _upscalingFilter;

            foreach (Object created in _created)
            {
                if (created is Renderer source)
                    InteractionSilhouettes.Hide(source);
                else if (created is MonoBehaviour flame)
                    Call(flame, "OnDisable");
                else if (created != null)
                    Object.DestroyImmediate(created);
            }

            _created.Clear();
            if (_target != null)
            {
                _target.Release();
                Object.DestroyImmediate(_target);
            }
        }

        [Test]
        public void AnOutlinedThingInFrontOfAnother_KeepsItsRim()
        {
            LookFrom(new Vector3(0f, 6f, -3f), Vector3.zero);
            Outline(Box(Vector3.zero, new Vector3(3f, 0.2f, 3f), Color.gray), Color.red);
            Renderer item = Box(new Vector3(0f, 0.3f, 0f), Vector3.one * 0.4f, Color.gray);
            Assert.That(GreenPixels(Render()), Is.Zero);

            Outline(item, Color.green);
            Assert.That(GreenPixels(Render()), Is.GreaterThan(60), "the item is hovered over an inspected table");
        }

        [Test]
        public void FireOnDeepLiquid_GlowsAtItsFootAsOnTheFloor()
        {
            LookFrom(new Vector3(0f, 8f, -2f), Vector3.up * 0.5f);
            Renderer floor = Box(new Vector3(0f, 0.45f, 0f), new Vector3(12f, 0.1f, 12f), Color.black);
            Light(new Vector3(0f, 0.5f, 0f));
            int onFloor = LitPixels(Render());
            floor.transform.position += Vector3.down * 0.5f;
            int onLiquid = LitPixels(Render());
            Assert.That(onFloor, Is.GreaterThan(1000));
            Assert.That(onLiquid, Is.GreaterThan(onFloor * 0.9f), "liquid writes no depth, so the camera sees the floor under it");
        }

        [Test]
        public void TwoFarFires_LeaveNoGlowOnTheBareFloorBesideThem()
        {
            LookFrom(new Vector3(-12f, 3f, 0f), new Vector3(-21f, 0f, 0f));
            Box(new Vector3(-10f, -0.05f, 0f), new Vector3(60f, 0.1f, 20f), Color.black);
            Light(new Vector3(-15f, 0f, 4f), new Vector3(15f, 0f, 0f));
            Color bare = Patch(Render(), _camera.WorldToViewportPoint(new Vector3(-21f, 0f, 0f)));
            Assert.That(bare.r, Is.LessThan(0.02f));
        }

        [Test]
        public void AGreenLamp_StaysGreenUnderTheGlow()
        {
            const string profile = "Assets/Settings/URP/VolumeProfiles/SS3D_GameplayVolumeProfile.asset";
            const string lamp = "Assets/Content/WorldObjects/World/Materials/LampGreen.mat";
            LookFrom(Vector3.back * 2f, Vector3.zero);
            _camera.allowHDR = true;
            _camera.GetComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            Volume volume = Track(new GameObject("Grading")).AddComponent<Volume>();
            volume.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profile);
            Box(Vector3.zero, Vector3.one * 0.5f, Color.black).sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(lamp);
            Color shown = Patch(Render(), new Vector3(0.5f, 0.5f));
            Assert.That(shown.g - shown.r, Is.GreaterThan(0.1f), "yellow means a low cell on an APC");
        }

        [Test]
        public void NearlySpentPuddles_StillShowFlames()
        {
            LookFrom(new Vector3(0f, 16f, -3f), Vector3.zero);
            Box(Vector3.down * 0.05f, new Vector3(30f, 0.1f, 30f), Color.black);
            Vector3[] spots = new Vector3[81];
            for (int i = 0; i < spots.Length; i++)
                spots[i] = new Vector3((i % 9) - 4f, 0f, (i / 9) - 4f) * 1.2f;
            Light(0.2f, 0.3f, spots);
            int lit = LitPixels(Render());
            Assert.That(lit, Is.GreaterThan(6000));
        }

        private static void Call(MonoBehaviour target, string method) =>
            target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, null);

        private static int GreenPixels(Texture2D frame)
        {
            int count = 0;
            foreach (Color pixel in frame.GetPixels())
            {
                if (pixel.g - Mathf.Max(pixel.r, pixel.b) > 0.3f)
                    count++;
            }

            return count;
        }

        private static int LitPixels(Texture2D frame)
        {
            int count = 0;
            foreach (Color pixel in frame.GetPixels())
            {
                if (pixel.r > 0.1f)
                    count++;
            }

            return count;
        }

        private static Color Patch(Texture2D frame, Vector3 centre)
        {
            Color sum = Color.clear;
            for (int y = -12; y <= 12; y++)
            {
                for (int x = -12; x <= 12; x++)
                    sum += frame.GetPixel((int)(centre.x * Width) + x, (int)(centre.y * Height) + y);
            }

            return sum / 625f;
        }

        private void LookFrom(Vector3 eye, Vector3 target)
        {
            _camera.transform.position = eye;
            _camera.transform.LookAt(target);
        }

        private void Outline(Renderer source, Color color)
        {
            InteractionSilhouettes.PlayerCamera = _camera;
            InteractionSilhouettes.Show(source, color);
            _created.Insert(0, source);
        }

        private void Light(params Vector3[] spots) => Light(0.7f, 0.8f, spots);

        private void Light(float reach, float strength, Vector3[] spots)
        {
            GameObject host = Track(new GameObject("Fire"));
            FlameBed bed = FlameBed.Create(host.transform, "Test fire", 0f);
            for (int i = 0; i < 12; i++)
            {
                bed.TryRestart(Vector3.zero, 0.2f);
                foreach (Vector3 spot in spots)
                    bed.Burn(spot, reach, strength);
                bed.Show(Vector2.zero);
            }

            MonoBehaviour source = (MonoBehaviour)bed.GetComponent("FlameSource");
            Call(source, "OnEnable");
            _created.Insert(0, source);
        }

        private Renderer Box(Vector3 position, Vector3 scale, Color color)
        {
            GameObject box = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            box.transform.position = position;
            box.transform.localScale = scale;
            Material material = Track(new Material(Shader.Find("Universal Render Pipeline/Unlit")));
            material.SetColor("_BaseColor", color);
            box.GetComponent<Renderer>().sharedMaterial = material;
            return box.GetComponent<Renderer>();
        }

        private Texture2D Render()
        {
            _camera.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = _target;
            Texture2D frame = Track(new Texture2D(Width, Height, TextureFormat.RGBA32, false));
            frame.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            frame.Apply();
            RenderTexture.active = previous;
            return frame;
        }

        private T Track<T>(T created)
            where T : Object
        {
            _created.Add(created);
            return created;
        }
    }
}
