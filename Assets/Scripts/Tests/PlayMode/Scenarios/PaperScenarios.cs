using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Paper;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a pen opens the page window, a Confirm reaches the server and comes back as ink on the page in the
    // writer's hand and the pen's colour, a second Confirm straight after is held back by the rate limit, and the
    // offscreen baker draws a written side into a texture · Not cheaper because: the session, the TargetRpcs, the
    // SyncList round trip and the UI Toolkit panel rendering into a texture only run in a live host session
    [Category(TestCategories.Scenarios)]
    public class PaperScenarios : ScenarioFixture
    {
        [UnityTest]
        public IEnumerator PenOnPaper_WritesInTheWritersHand_AndTheBakerDrawsIt()
        {
            yield return Console.Expect("spawn PenBlack hand", "spawned in hand");
            Hand hand = Body.GetComponent<HumanInventory>().Hands.SelectedHand;
            WritingUtensil pen = hand.ItemInHand.GetComponent<WritingUtensil>();
            Assert.IsNotNull(pen, "The pen is in hand");
            yield return Console.Expect("spawn Paper", "spawned");
            SS3D.Systems.Paper.Paper paper = Object.FindObjectsByType<SS3D.Systems.Paper.Paper>(FindObjectsSortMode.None)
                .OrderBy(p => Vector3.Distance(p.transform.position, Body.transform.position)).First();
            NetworkedCanvas canvas = paper.Canvas;
            yield return WaitFor(() => canvas.IsBlank(0) && canvas.SideCount == 2, "The paper arrives blank", timeout: 2f);

            CanvasEditorContext opened = default;
            bool gotOpen = false;
            void OnOpened(NetworkedCanvas c, CanvasEditorContext context)
            {
                if (c == canvas)
                {
                    opened = context;
                    gotOpen = true;
                }
            }

            int accepted = 0;
            string refused = null;
            void OnAccepted(NetworkedCanvas c) => accepted += c == canvas ? 1 : 0;
            void OnRefused(NetworkedCanvas c, string reason) => refused = c == canvas ? reason : refused;
            NetworkedCanvas.EditorOpened += OnOpened;
            NetworkedCanvas.CommitAccepted += OnAccepted;
            NetworkedCanvas.CommitRefused += OnRefused;
            try
            {
                canvas.ServerOpenEditor(hand, pen);
                yield return WaitFor(() => gotOpen, "The editor opens for the writer", timeout: 2f);
                Assert.IsTrue(opened.CanEdit);
                Assert.AreEqual(WritingModes.Text | WritingModes.Freehand, opened.Utensil.Modes);
                Assert.AreEqual(canvas, PaperEditorController.OpenCanvas, "The page window is open on this paper");

                List<CanvasOp> draft = new()
                {
                    // A forged colour, size and font: the server must replace them.
                    CanvasOp.TextBox(80, 80, 840, 400, "Captain, meet me in Medbay.", 99, new Color32(255, 0, 0, 255), 120),
                    CanvasOp.FreehandStroke(new ushort[] { 100, 600, 300, 650, 500, 600, 700, 700 }, new Color32(0, 255, 0, 255), 48),
                };
                canvas.Commit(0, draft);
                yield return WaitFor(() => accepted == 1 || refused != null, "The server answers the Confirm", timeout: 3f);
                Assert.IsNull(refused, "The Confirm is accepted");
                yield return WaitFor(() => canvas.GetOps(0).Count == 2, "The ink reaches the page", timeout: 2f);

                IReadOnlyList<CanvasOp> ops = canvas.GetOps(0);
                Assert.AreEqual(opened.Handwriting, ops[0].Font, "Text is in the writer's handwriting");
                Assert.AreNotEqual(99, ops[0].Font);
                Assert.AreEqual(pen.Ink, ops[0].Color, "The pen's ink, not the client's");
                Assert.AreEqual(pen.Ink, ops[1].Color);
                Assert.IsTrue(canvas.IsBlank(1), "The back is untouched");

                canvas.Commit(0, new[] { CanvasOp.TextBox(80, 600, 840, 200, "Again", 0, pen.Ink, 40) });
                yield return WaitFor(() => refused != null || accepted == 2, "The server answers the second Confirm", timeout: 3f);
                Assert.IsNotNull(refused, "A Confirm straight after another is held back");
                Assert.AreEqual(2, canvas.GetOps(0).Count);

                RenderTexture target = new(CanvasBaker.TextureWidth, CanvasBaker.TextureHeightFor(canvas), 0, RenderTextureFormat.ARGB32);
                target.Create();
                try
                {
                    CanvasBaker.Enqueue(canvas, 0, target);
                    yield return Hold(0.5f);
                    Assert.Greater(InkPixels(target, canvas.PaperColor), 200, "The baked side shows the writing");
                }
                finally
                {
                    target.Release();
                    Object.Destroy(target);
                }
            }
            finally
            {
                NetworkedCanvas.EditorOpened -= OnOpened;
                NetworkedCanvas.CommitAccepted -= OnAccepted;
                NetworkedCanvas.CommitRefused -= OnRefused;
                canvas.CloseEditor();
            }
        }

        /// <summary>Pixels well away from the paper colour.</summary>
        private static int InkPixels(RenderTexture texture, Color32 paper)
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = texture;
            Texture2D read = new(texture.width, texture.height, TextureFormat.RGBA32, false);
            read.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
            read.Apply();
            RenderTexture.active = previous;
            int ink = 0;
            foreach (Color32 pixel in read.GetPixels32())
            {
                int distance = Mathf.Abs(pixel.r - paper.r) + Mathf.Abs(pixel.g - paper.g) + Mathf.Abs(pixel.b - paper.b);
                ink += pixel.a > 128 && distance > 150 ? 1 : 0;
            }

            Object.Destroy(read);
            return ink;
        }
    }
}
