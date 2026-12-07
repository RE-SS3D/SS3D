using NUnit.Framework;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Inventory.Items;
using SS3D.Utils;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The icon framing the game applies (<see cref="IconFraming"/>), the baker's per-item camera
    /// (<see cref="ItemIconCamera"/>) and the studio's look effects (<see cref="ItemIconEffects"/>);
    /// Documents/architecture/systems/inventory.md. The tests that render are ignored without a GPU.
    /// </summary>
    public class ItemIconStudioTests
    {
        private static readonly Color32 Clear = new(0, 0, 0, 0);
        private static readonly Color32 Grey = new(120, 120, 120, 255);

        // ── IconFraming.Crop ─────────────────────────────────────────────────

        [Test]
        public void Crop_SameSizeNoOffset_IsTheRender()
        {
            Color32[] source = Numbered(4, 4);

            Color32[] result = IconFraming.Crop(source, 4, 4, 4, 4, Vector2.zero);

            CollectionAssert.AreEqual(source, result);
        }

        [Test]
        public void Crop_TwiceAsLarge_KeepsTheMiddle()
        {
            Color32[] source = Numbered(4, 4);

            Color32[] result = IconFraming.Crop(source, 4, 4, 2, 2, Vector2.zero);

            Assert.AreEqual(source[(1 * 4) + 1], result[0]);
            Assert.AreEqual(source[(2 * 4) + 2], result[3]);
        }

        [Test]
        public void Crop_OffsetRight_MovesTheObjectRight()
        {
            Color32[] source = Numbered(4, 4);

            Color32[] result = IconFraming.Crop(source, 4, 4, 4, 4, new Vector2(0.25f, 0f));

            Assert.AreEqual(Clear, result[0], "the left column comes in from outside the render");
            Assert.AreEqual(source[0], result[1]);
        }

        [Test]
        public void Crop_SmallerRender_IsPaddedWithTransparency()
        {
            Color32[] source = Numbered(2, 2);

            Color32[] result = IconFraming.Crop(source, 2, 2, 4, 4, Vector2.zero);

            Assert.AreEqual(Clear, result[0]);
            Assert.AreEqual(source[0], result[(1 * 4) + 1]);
            Assert.AreEqual(source[3], result[(2 * 4) + 2]);
        }

        // ── ItemIconCamera ───────────────────────────────────────────────────

        [TestCase(ItemIconView.Front, 0f, 0f, 1f)]
        [TestCase(ItemIconView.Right, 1f, 0f, 0f)]
        [TestCase(ItemIconView.Left, -1f, 0f, 0f)]
        [TestCase(ItemIconView.Back, 0f, 0f, -1f)]
        public void ViewRotation_TurnsTheChosenSideTowardTheCamera(ItemIconView view, float x, float y, float z)
        {
            Quaternion rest = Quaternion.Euler(0f, 0f, 90f);

            Quaternion rotation = ItemIconCamera.ViewRotation(rest, view);

            Vector3 side = rotation * Quaternion.Inverse(rest) * new Vector3(x, y, z);
            Assert.Less(Vector3.Angle(side, ItemIconCamera.TowardCamera), 0.01f);
        }

        [Test]
        public void StepZoom_TakesEvenSixPercentStepsAndStopsAtTheEnds()
        {
            float step = Mathf.Pow(2f, 1f / ItemIconCamera.StepsPerDoubling);
            Assert.AreEqual(step, ItemIconCamera.StepZoom(1f, 1), 0.0001f);
            Assert.AreEqual(1f / step, ItemIconCamera.StepZoom(1f, -1), 0.0001f);
            Assert.AreEqual(8f * step, ItemIconCamera.StepZoom(8f, 1), 0.001f, "800 % is followed by about 848 %, not 1000 %");
            Assert.AreEqual(1.189f, ItemIconCamera.StepZoom(1.17f, 1), 0.001f, "off the grid snaps to the next step");
            Assert.AreEqual(2f, ItemIconCamera.StepZoom(1f, 1, ItemIconCamera.StepsPerDoubling), 0.001f);
            Assert.AreEqual(IconFraming.MaxZoom, ItemIconCamera.StepZoom(IconFraming.MaxZoom, 1), 0.001f);
            Assert.AreEqual(IconFraming.MinZoom, ItemIconCamera.StepZoom(IconFraming.MinZoom, -1), 0.001f);
        }

        [Test]
        public void ZoomAbout_KeepsWhatIsAtTheAnchorInPlace()
        {
            IconFrame frame = new(2f, new Vector2(0.3f, -0.1f), 0f);
            Vector2 anchor = new(0.2f, 0.25f);
            // The default-fit point under the anchor: anchor = zoom * point + offset.
            Vector2 point = (anchor - frame.Offset) / frame.Zoom;

            IconFrame zoomed = ItemIconCamera.ZoomAbout(frame, 5f, anchor);

            Assert.AreEqual(5f, zoomed.Zoom);
            Vector2 after = (zoomed.Zoom * point) + zoomed.Offset;
            Assert.Less((after - anchor).magnitude, 0.0001f);
        }

        [Test]
        public void ZoomAbout_TheCentre_KeepsACentredItemCentred()
        {
            IconFrame centred = new(1.5f, Vector2.zero, 20f);

            IconFrame zoomed = ItemIconCamera.ZoomAbout(centred, 3f, Vector2.zero);

            Assert.AreEqual(Vector2.zero, zoomed.Offset);
            Assert.AreEqual(20f, zoomed.FieldOfView);
        }

        [Test]
        public void SnapOffset_RoundsToTheDragGrid()
        {
            Vector2 snapped = ItemIconCamera.SnapOffset(new Vector2(0.0249f, -0.0151f));

            Assert.AreEqual(0.02f, snapped.x, 0.0001f);
            Assert.AreEqual(-0.02f, snapped.y, 0.0001f);
        }

        [Test]
        public void SetFraming_AddsTheComponentOnlyAwayFromTheDefaults_AndRestoreUndoes()
        {
            GameObject go = new("ItemIconStudioTests");
            try
            {
                Item item = go.AddComponent<Item>();
                ItemIconCamera.FramingSnapshot before = ItemIconCamera.CaptureFraming(item);

                ItemIconCamera.SetFraming(item, new IconFrame(2f, new Vector2(0.1f, -0.05f), 35f));
                Assert.IsTrue(go.TryGetComponent(out IconFraming framing));
                Assert.AreEqual(2f, framing.Frame.Zoom);
                Assert.AreEqual(new Vector2(0.1f, -0.05f), framing.Frame.Offset);
                Assert.AreEqual(35f, framing.Frame.FieldOfView);

                ItemIconCamera.SetFraming(item, new IconFrame(1f, Vector2.zero, 35f));
                Assert.IsTrue(go.TryGetComponent(out IconFraming _), "a perspective lens alone is not the default");

                ItemIconCamera.SetFraming(item, IconFrame.Default);
                Assert.IsFalse(go.TryGetComponent(out IconFraming _), "back at the defaults the prefab carries nothing");

                ItemIconCamera.SetFraming(item, new IconFrame(1.5f, Vector2.zero, 0f));
                ItemIconCamera.RestoreFraming(item, before);
                Assert.IsFalse(go.TryGetComponent(out IconFraming _));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // ── ItemIconPose (copy / paste) ──────────────────────────────────────

        [Test]
        public void Pose_CopiedFromOneItem_PastesExactlyOntoAnother()
        {
            GameObject from = new("ItemIconStudioTests From"), to = new("ItemIconStudioTests To");
            try
            {
                Item source = from.AddComponent<Item>();
                Item target = to.AddComponent<Item>();
                ItemPoseEdit.Restore(source, new ItemPoseEdit.Snapshot(ItemPose.Icon, new Vector3(10f, 45f, 0f), true));
                ItemIconCamera.SetFraming(source, new IconFrame(2.5f, new Vector2(0.1f, -0.2f), 35f));

                ItemIconPose.Of(source).ApplyTo(target);

                Assert.IsTrue(target.OverridesIconRotation);
                Assert.Less(Quaternion.Angle(source.IconRotation, target.IconRotation), 0.01f);
                IconFrame frame = ItemIconCamera.Framing(target);
                Assert.AreEqual(2.5f, frame.Zoom);
                Assert.AreEqual(new Vector2(0.1f, -0.2f), frame.Offset);
                Assert.AreEqual(35f, frame.FieldOfView);

                ItemIconPose.Of(new GameObject("ItemIconStudioTests Plain").AddComponent<Item>()).ApplyTo(target);
                Assert.IsFalse(target.OverridesIconRotation, "pasting a default camera clears the override");
                Assert.IsFalse(to.TryGetComponent(out IconFraming _), "and the framing");
            }
            finally
            {
                Object.DestroyImmediate(from);
                Object.DestroyImmediate(to);
                Object.DestroyImmediate(GameObject.Find("ItemIconStudioTests Plain"));
            }
        }

        [Test]
        public void Pose_SurvivesTheClipboardAndRejectsOtherText()
        {
            ItemIconPose pose = new()
            {
                IconRotation = new Vector3(0f, 90f, 15f),
                OverridesRotation = true,
                Zoom = 3f,
                Offset = new Vector2(-0.5f, 0.25f),
                FieldOfView = 20f,
                Source = "Crowbar",
            };

            Assert.IsTrue(ItemIconPose.TryParse(pose.ToClipboard(), out ItemIconPose parsed));
            Assert.AreEqual(pose.IconRotation, parsed.IconRotation);
            Assert.AreEqual(pose.Zoom, parsed.Zoom);
            Assert.AreEqual(pose.Offset, parsed.Offset);
            Assert.AreEqual(pose.FieldOfView, parsed.FieldOfView);
            Assert.AreEqual("Crowbar", parsed.Source);
            Assert.IsFalse(ItemIconPose.TryParse("some other text", out _));
            Assert.IsFalse(ItemIconPose.TryParse(null, out _));
        }

        // ── ItemIconAutoFrame ────────────────────────────────────────────────

        [Test]
        public void Frame_Fit_CentresTheSilhouetteAndFillsTheIcon()
        {
            Rect silhouette = Rect.MinMaxRect(0f, -0.15f, 0.2f, 0.05f);

            IconFrame frame = ItemIconAutoFrame.Frame(silhouette, new IconFrame(1f, Vector2.zero, 20f), true);

            Assert.AreEqual(ItemIconAutoFrame.Fill / 0.2f, frame.Zoom, 0.01f);
            Vector2 centre = (frame.Zoom * silhouette.center) + frame.Offset;
            Assert.Less(centre.magnitude, 0.01f, "the silhouette's centre lands on the icon's");
            Assert.AreEqual(20f, frame.FieldOfView, "the lens is kept");
        }

        [Test]
        public void Frame_CentreOnly_KeepsTheZoom()
        {
            IconFrame frame = ItemIconAutoFrame.Frame(Rect.MinMaxRect(-0.4f, 0.1f, 0f, 0.3f), new IconFrame(2f, new Vector2(0.3f, 0f), 0f), false);

            Assert.AreEqual(2f, frame.Zoom);
            Assert.AreEqual(0.4f, frame.Offset.x, 0.001f);
            Assert.AreEqual(-0.4f, frame.Offset.y, 0.001f);
        }

        [Test]
        public void ToDefaultFit_UndoesTheFramesZoomAndOffset()
        {
            IconFrame frame = new(2f, new Vector2(0.25f, 0f), 0f);
            // In a 100 px render framed at 200 % and moved right by a quarter, the default fit's centre is at x 75.
            Rect rect = ItemIconAutoFrame.ToDefaultFit(new RectInt(65, 40, 20, 20), 100, frame);

            Assert.AreEqual(-0.05f, rect.xMin, 0.0001f);
            Assert.AreEqual(0.05f, rect.xMax, 0.0001f);
            Assert.AreEqual(-0.05f, rect.yMin, 0.0001f);
        }

        [Test]
        public void TryCoverage_FindsTheCoveredRectangle()
        {
            Color32[] pixels = new Color32[6 * 4];
            pixels[(1 * 6) + 2] = Grey;
            pixels[(2 * 6) + 4] = Grey;

            Assert.IsTrue(ItemIconAutoFrame.TryCoverage(pixels, 6, 4, out RectInt covered));
            Assert.AreEqual(new RectInt(2, 1, 3, 2), covered);
            Assert.IsFalse(ItemIconAutoFrame.TryCoverage(new Color32[4], 2, 2, out _));
        }

        // ── ItemIconEffects ──────────────────────────────────────────────────

        [Test]
        public void AmbientOcclusion_OpenFlatSurface_StaysLit()
        {
            Color[] geometry = Plane(16, 16, 1f);

            float[] ambient = ItemIconEffects.AmbientOcclusion(geometry, 16, 16, 0.01f, 0.05f, 1.5f);

            foreach (float value in ambient)
            {
                Assert.Greater(value, 0.98f);
            }
        }

        [Test]
        public void AmbientOcclusion_FloorBesideAWall_Darkens()
        {
            // A floor facing the camera; its right half is a block standing 3 cm nearer the camera.
            Color[] geometry = Plane(16, 16, 1f);
            for (int y = 0; y < 16; y++)
            {
                for (int x = 8; x < 16; x++)
                {
                    geometry[(y * 16) + x] = new Color(0f, 0f, 1f, 0.97f);
                }
            }

            float[] ambient = ItemIconEffects.AmbientOcclusion(geometry, 16, 16, 0.01f, 0.05f, 1.5f);

            Assert.Less(ambient[(8 * 16) + 7], 0.9f, "the floor at the foot of the block");
            Assert.Greater(ambient[(8 * 16) + 12], ambient[(8 * 16) + 7], "the block's own top is open");
        }

        [Test]
        public void EdgeLines_DepthStep_MarksOnlyTheFarSide()
        {
            Color[] geometry = Plane(8, 1, 1f);
            for (int x = 4; x < 8; x++)
            {
                geometry[x] = new Color(0f, 0f, 1f, 0.5f);
            }

            float[] lines = ItemIconEffects.EdgeLines(geometry, 8, 1, 0.05f, 1);

            Assert.AreEqual(1f, lines[3], "the far pixel beside the step");
            Assert.AreEqual(0f, lines[4], "the near side stays clean");
            Assert.AreEqual(0f, lines[0]);
        }

        [Test]
        public void Outline_PaintsTheBackgroundWithinTheWidthOnly()
        {
            Color32[] pixels = new Color32[9 * 9];
            pixels[(4 * 9) + 4] = Grey;
            Color32 ink = new(10, 10, 10, 255);

            ItemIconEffects.Outline(pixels, 9, 9, 2f, ink);

            Assert.AreEqual(Grey, pixels[(4 * 9) + 4], "the covered pixel keeps its colour");
            Assert.AreEqual(255, pixels[(4 * 9) + 5].a, "one pixel out is inside the line");
            Assert.AreEqual(128, pixels[(4 * 9) + 6].a, 1, "the line's outer edge is anti-aliased");
            Assert.AreEqual(0, pixels[(4 * 9) + 8].a, "four pixels out is background");
        }

        [Test]
        public void Sharpen_LeavesFlatColourAndTransparencyAlone()
        {
            Color32[] pixels = new Color32[5 * 5];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = i % 5 < 3 ? Grey : Clear;
            }

            Color32[] result = ItemIconEffects.Sharpen(pixels, 5, 5, 1f);

            CollectionAssert.AreEqual(pixels, result, "no neighbour differs in colour, and the background bleeds nothing in");
        }

        // ── Studio ───────────────────────────────────────────────────────────

        [TestCase("Crowbar", 1f, 0f, 0f, 0f)]
        [TestCase("Boombox", 1f, 0f, 0f, 0f)]
        [TestCase("JumpsuitEngineer", 1f, 0f, 0f, 0f)]
        [TestCase("Boombox", 2f, 0.25f, 0f, 0f)]
        [TestCase("Boombox", 1f, 0f, 0f, 35f)]
        [TestCase("Boombox", 1.5f, -0.125f, 0.0625f, 20f)]
        public void StudioGameLook_MatchesTheGameIcon(string prefabName, float zoom, float x, float y, float lens)
        {
            if (Application.isBatchMode)
            {
                // Item.GenerateIcon draws nothing in batch mode (CI), even with a GPU, so there is no game icon to match.
                Assert.Ignore("The game's icon needs an interactive editor.");
            }

            Item prefab = LoadItem(prefabName);
            Item instance = Object.Instantiate(prefab);
            instance.gameObject.hideFlags = HideFlags.DontSave;
            Texture2D game = null, studio = null;
            try
            {
                // Independent of edits to the prefab's icon: its rest pose, and offsets of whole pixels at 128 px (the game
                // crops to whole pixels, the studio shifts exactly).
                ItemPoseEdit.FollowRest(instance);
                ItemIconCamera.SetFraming(instance, new IconFrame(zoom, new Vector2(x, y), lens));
                game = ItemPoseRenderer.RenderIcon(instance);
                studio = ItemIconStudio.Render(instance, 128, false, ItemIconLook.GameLook, 1);
                Assert.IsNotNull(game, "the game draws an icon");
                Assert.IsNotNull(studio, "the studio draws an icon");
                Assert.Greater(Overlap(game, studio), 0.97f, "the studio frames the item as the game's icon does");
            }
            finally
            {
                Object.DestroyImmediate(instance.gameObject);
                Object.DestroyImmediate(game);
                Object.DestroyImmediate(studio);
            }
        }

        [Test]
        public void AutoFit_CentresAndFillsASmallOffCentreSilhouette()
        {
            Item prefab = LoadItem("HumanEarLeft");
            IconFrame? frame = ItemIconAutoFrame.Solve(prefab, false, true, IconFrame.Default);
            Assert.IsNotNull(frame, "the ear draws something");

            Texture2D render = ItemIconStudio.Render(prefab, ItemIconAutoFrame.ProbeSize, false, ItemIconLook.GameLook, 1, frame);
            try
            {
                Assert.IsTrue(ItemIconAutoFrame.TryCoverage(render.GetPixels32(), render.width, render.height, out RectInt covered));
                float size = ItemIconAutoFrame.ProbeSize;
                Vector2 centre = (covered.center / size) - (Vector2.one * 0.5f);
                Assert.Less(centre.magnitude, 0.02f, "centred");
                Assert.AreEqual(ItemIconAutoFrame.Fill, Mathf.Max(covered.width, covered.height) / size, 0.03f, "fills the icon");
            }
            finally
            {
                Object.DestroyImmediate(render);
            }
        }

        // ── IconPreviewGenerator ─────────────────────────────────────────────

        [Test]
        public void Generate_FramedThroughALens_RestoresTheGeneratorAndLeavesNoLens()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                Assert.Ignore("Renders an icon: needs a graphics device.");
            }

            Camera previousCamera = RuntimePreviewGenerator.PreviewRenderCamera;
            bool previousOrthographic = RuntimePreviewGenerator.OrthographicMode;
            Color previousBackground = RuntimePreviewGenerator.BackgroundColor;
            bool previousNonReadable = RuntimePreviewGenerator.MarkTextureNonReadable;
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.hideFlags = HideFlags.DontSave;
            Texture2D icon = null;
            try
            {
                // Settings no icon render uses, so a leak of the icon's own can't pass for a restore.
                RuntimePreviewGenerator.PreviewRenderCamera = null;
                RuntimePreviewGenerator.OrthographicMode = false;
                RuntimePreviewGenerator.BackgroundColor = Color.magenta;
                RuntimePreviewGenerator.MarkTextureNonReadable = true;
                Material material = cube.GetComponent<Renderer>().sharedMaterial;
                cube.AddComponent<IconFraming>().Set(new IconFrame(2f, new Vector2(0.125f, -0.125f), 35f));
                int lensesBefore = CountLenses();

                icon = IconPreviewGenerator.Generate(cube.transform, 64, 64);

                Assert.IsNotNull(icon, "the framed cube renders");
                Assert.AreEqual(new Vector2Int(64, 64), new Vector2Int(icon.width, icon.height), "cropped back to the icon's size");
                Assert.IsNull(RuntimePreviewGenerator.PreviewRenderCamera, "the lens camera is handed back");
                Assert.IsFalse(RuntimePreviewGenerator.OrthographicMode, "orthographic mode is restored");
                Assert.AreEqual(Color.magenta, RuntimePreviewGenerator.BackgroundColor, "the background is restored");
                Assert.IsTrue(RuntimePreviewGenerator.MarkTextureNonReadable, "readability is restored");
                Assert.AreEqual(lensesBefore, CountLenses(), "the temporary lens is destroyed");
                Assert.AreSame(material, cube.GetComponent<Renderer>().sharedMaterial, "the cube's own material is put back");
            }
            finally
            {
                RuntimePreviewGenerator.PreviewRenderCamera = previousCamera;
                RuntimePreviewGenerator.OrthographicMode = previousOrthographic;
                RuntimePreviewGenerator.BackgroundColor = previousBackground;
                RuntimePreviewGenerator.MarkTextureNonReadable = previousNonReadable;
                Object.DestroyImmediate(cube);
                Object.DestroyImmediate(icon);
            }
        }

        private static int CountLenses()
        {
            int count = 0;
            foreach (Camera camera in Resources.FindObjectsOfTypeAll<Camera>())
            {
                count += camera.name == "IconPreviewGenerator Lens" ? 1 : 0;
            }

            return count;
        }

        private static Item LoadItem(string prefabName)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                Assert.Ignore("Renders icons: needs a graphics device.");
            }

            foreach (string guid in AssetDatabase.FindAssets(prefabName + " t:Prefab", new[] { "Assets/Content/WorldObjects" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(path) == prefabName)
                {
                    return AssetDatabase.LoadAssetAtPath<Item>(path);
                }
            }

            Assert.Fail("No prefab " + prefabName);
            return null;
        }

        /// <summary>Shared coverage over either's (intersection over union of alpha above half).</summary>
        private static float Overlap(Texture2D a, Texture2D b)
        {
            Color32[] pa = a.GetPixels32(), pb = b.GetPixels32();
            int both = 0, either = 0;
            for (int i = 0; i < pa.Length; i++)
            {
                bool x = pa[i].a > 127, y = pb[i].a > 127;
                both += x && y ? 1 : 0;
                either += x || y ? 1 : 0;
            }

            return either == 0 ? 1f : both / (float)either;
        }

        private static Color32[] Numbered(int width, int height)
        {
            Color32[] pixels = new Color32[width * height];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = new Color32((byte)(i + 1), 0, 0, 255);
            }

            return pixels;
        }

        private static Color[] Plane(int width, int height, float depth)
        {
            Color[] geometry = new Color[width * height];
            for (int i = 0; i < geometry.Length; i++)
            {
                geometry[i] = new Color(0f, 0f, 1f, depth);
            }

            return geometry;
        }
    }
}
