using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Paper;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards (second scenario): a stamp's save covers both sides at once and sets its flag with the stamper's name;
    // the shapes swap visuals and throw rules and keep the writing; the bin fills itself and hands out a sheet; two
    // sheets make a bundle that falls back to a single sheet. Guards: a pen opens the page window, a Confirm reaches the server and comes back as ink on the page in the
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

        [UnityTest]
        public IEnumerator Stamps_SetFlags_ShapesThrow_BundlesAndTheBinHandOutSheets()
        {
            Hand hand = Body.GetComponent<HumanInventory>().Hands.SelectedHand;
            Hand other = Body.GetComponent<HumanInventory>().Hands.PlayerHands.First(h => h != hand);
            yield return Console.Expect("spawn StampAccepted hand", "spawned in hand");
            WritingUtensil stamp = hand.ItemInHand.GetComponent<WritingUtensil>();
            HashSet<SS3D.Systems.Paper.Paper> oldSheets = new(Object.FindObjectsByType<SS3D.Systems.Paper.Paper>(FindObjectsSortMode.None));
            yield return Console.Expect("spawn Paper", "spawned");
            SS3D.Systems.Paper.Paper page = Nearest<SS3D.Systems.Paper.Paper>(p => p != null && !oldSheets.Contains(p));
            NetworkedCanvas canvas = page.Canvas;
            yield return WaitFor(() => canvas.SideCount == 2, "The paper arrives", timeout: 2f);

            // A click stamps only with the stamp in the active hand: from the other hand it doesn't count.
            Assert.AreEqual(stamp, QuickStampInteraction.StampFor(new SS3D.Interactions.InteractionEvent(stamp.GetComponent<Item>(), page)),
                "clicking with the stamp stamps");
            Assert.IsNull(QuickStampInteraction.StampFor(new SS3D.Interactions.InteractionEvent(other, page)),
                "clicking with the other hand (the paper's) reads instead");

            // Stamping both sides in one save: one Confirm, both land, and the stamp's flag records the stamper.
            canvas.ServerOpenEditor(hand, stamp);
            yield return Hold(0.3f);
            canvas.Commit(new IReadOnlyList<CanvasOp>[]
            {
                new List<CanvasOp> { CanvasOp.StampAt(0, 500, 300, 0) },
                new List<CanvasOp> { CanvasOp.StampAt(0, 500, 900, 15) },
            });
            yield return WaitFor(() => canvas.GetOps(0).Count == 1 && canvas.GetOps(1).Count == 1, "Both sides are stamped in one save", timeout: 3f);
            Assert.AreEqual(stamp.Spec.Stamp, canvas.GetOps(0)[0].Stamp, "the stamp's own mark, not the client's");
            Assert.IsTrue(canvas.TryGetFlag("approved", out string stamper), "Approved sets its flag");
            Assert.IsFalse(string.IsNullOrEmpty(stamper), "with who stamped it");
            List<SS3D.Systems.Examine.ExamineSection> lines = new();
            page.AppendSections(null, lines);
            Assert.AreEqual("It's stamped APPROVED.", lines[0].Text, "Examine says what it's stamped");
            Assert.AreEqual(SS3D.Systems.Examine.ExamineBand.Any, lines[0].Band, "from any distance");
            Assert.AreEqual($"Stamped by {stamper}.", lines[1].Text, "and who stamped it");
            Assert.AreEqual(SS3D.Systems.Examine.ExamineBand.Close, lines[1].Band, "up close");
            canvas.CloseEditor();

            // Shapes: crumpled can't be read; flat barely throws, a plane goes further, a ball is normal.
            PaperForm form = page.GetComponent<PaperForm>();
            Assert.Less(ThrowFlight.For(form).Range, 0.5f, "a flat sheet barely leaves the hand");
            form.SetShape(PaperShape.Plane);
            Assert.Greater(ThrowFlight.For(form).Range, 1f, "a plane glides further");
            form.SetShape(PaperShape.Crumpled);
            Assert.AreEqual(1f, ThrowFlight.For(form).Range, "a ball throws like anything light");
            Assert.IsFalse(page.IsFlat);
            lines.Clear();
            page.AppendSections(null, lines);
            Assert.IsEmpty(lines, "A ball hides its stamps");
            yield return Hold(0.3f);
            Assert.IsTrue(page.transform.Find("Crumpled").gameObject.activeSelf);
            Assert.IsFalse(page.transform.Find("Flat").gameObject.activeSelf);
            form.SetShape(PaperShape.Flat);
            Assert.IsTrue(form.Wrinkled, "smoothed out, it stays wrinkled");
            Assert.AreEqual(1, canvas.GetOps(0).Count, "the writing survives every shape");

            // The bin starts full and hands out a sheet.
            HashSet<PaperStack> oldStacks = new(Object.FindObjectsByType<PaperStack>(FindObjectsSortMode.None));
            yield return Console.Expect("spawn PaperBin", "spawned");
            PaperStack bin = Nearest<PaperStack>(s => s != null && !s.IsBundle && !oldStacks.Contains(s));
            yield return WaitFor(() => bin.Count == 15, "The bin fills with blank sheets", timeout: 3f);
            Item handStamp = hand.ItemInHand;
            hand.Container.RemoveItem(handStamp);
            handStamp.GetComponent<FishNet.Object.NetworkObject>().Despawn();
            yield return Hold(0.2f);
            bin.TakeTop(hand);
            yield return WaitFor(() => hand.ItemInHand != null, "A sheet comes out of the bin", timeout: 2f);
            Assert.AreEqual(14, bin.Count);
            Item sheet = hand.ItemInHand;

            // Two sheets make a bundle; taking the top sheet off leaves the stamped page on its own again.
            PaperStack.Bundle(hand, sheet, page.GetComponent<Item>(),
                (GameObject)typeof(SS3D.Systems.Paper.Paper).GetField("_bundlePrefab", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(page));
            PaperStack bundle = null;
            yield return WaitFor(() => (bundle = Object.FindObjectsByType<PaperStack>(FindObjectsSortMode.None).FirstOrDefault(s => s.IsBundle)) != null && bundle.Count == 2,
                "The two sheets become a bundle", timeout: 2f);
            Assert.AreEqual(sheet.GetComponent<SS3D.Systems.Paper.Paper>(), bundle.Top, "the sheet put on is on top");
            Assert.IsTrue(other.IsEmpty() || hand.IsEmpty());
            Hand free = hand.IsEmpty() ? hand : other;
            bundle.TakeTop(free);
            yield return WaitFor(() => Object.FindObjectsByType<PaperStack>(FindObjectsSortMode.None).All(s => !s.IsBundle), "One sheet left: the bundle is gone", timeout: 2f);
            Assert.IsNull(page.GetComponent<Item>().Container, "the stamped page lies where the bundle was");
            Assert.AreEqual(1, canvas.GetOps(0).Count, "with its stamp");
        }

        private T Nearest<T>(System.Func<T, bool> where) where T : Component =>
            Object.FindObjectsByType<T>(FindObjectsSortMode.None).Where(where)
                .OrderBy(c => Vector3.Distance(c.transform.position, Body.transform.position)).First();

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
