using System.Collections.Generic;
using System.Linq;
using FishNet.Serializing;
using NUnit.Framework;
using SS3D.Systems.Bureaucracy;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Paper;
using SS3D.UI.MachineInterface;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Tests.EditMode
{
    // Guards: the photocopier and the hand labeler (paper.md §9, §10): every blank form fits a sheet's two sides with room left to fill it in, a photocopy is grey, pale on low toner, with light print still lighter than its band, label text is refused as /tg/ refuses it, the copier's slots hold what goes in them and are open to nobody, and its window's numbers survive the network · Not cheaper because: already the cheapest tier; the audits read the shipped forms and prefabs, with no scene
    public class BureaucracyTests
    {
        private const string Copier = "Assets/Content/WorldObjects/Furniture/Machines/Generic/Photocopier.prefab";
        private const string Items = "Assets/Content/WorldObjects/Items/Functional/Tools/Logistics/";

        [Test]
        public void EveryForm_FitsASheet_WithRoomToFillItIn()
        {
            Assert.AreEqual(35, BlankForms.All.Count);
            Assert.AreEqual(BlankForms.All.Count, BlankForms.All.Select(form => form.Name).Distinct().Count(), "Each has a name of its own");
            foreach (BlankForm form in BlankForms.All)
            {
                List<List<CanvasOp>> pages = BlankForms.Print(form, PaperSettings.Get().PrintFont);
                Assert.That(pages.Count, Is.InRange(1, 2), form.Name);
                foreach (List<CanvasOp> page in pages)
                {
                    Assert.IsNotEmpty(page, form.Name);
                    Assert.LessOrEqual(page.Count, CanvasLimits.MaxOpsPerSide - 16, form.Name + " leaves room for ink");
                    Assert.LessOrEqual(page.Sum(op => op.Text.Length), CanvasLimits.MaxCharsPerSide - 400, form.Name + " leaves room for text");
                    foreach (CanvasOp op in page.Where(op => op.Kind == CanvasOpKind.Text))
                    {
                        Assert.GreaterOrEqual(op.Size, CanvasLimits.MinTextSize, form.Name);
                        Assert.LessOrEqual(op.X + op.Width, 1000, form.Name + ": " + op.Text);
                        Assert.LessOrEqual(op.Y + op.Height, 1313, form.Name + ": " + op.Text);
                    }
                }
            }
        }

        [Test]
        public void APhotocopy_IsGrey_AndPaleOnLowToner()
        {
            CanvasOp[] sheet =
            {
                CanvasOp.StraightLine(50, 50, 900, 50, new Color32(40, 90, 200, 255), 40),
                CanvasOp.TextBox(60, 30, 800, 60, "Order form", 0, new Color32(244, 241, 232, 255), 30),
                CanvasOp.StampAt(1, 500, 500, 15),
            };
            List<CanvasOp> full = BlankForms.Photocopy(sheet, false);
            List<CanvasOp> low = BlankForms.Photocopy(sheet, true);
            foreach (CanvasOp op in full.Concat(low).Where(op => op.Kind != CanvasOpKind.Stamp))
            {
                Assert.LessOrEqual(Mathf.Max(op.Color.r, op.Color.g, op.Color.b) - Mathf.Min(op.Color.r, op.Color.g, op.Color.b), 6, "No colour comes through");
            }

            Assert.Greater(full[1].Color.r, full[0].Color.r + 60, "Light print still reads on its band");
            Assert.Greater(low[0].Color.r, full[0].Color.r + 40, "A nearly empty cartridge prints pale");
            Assert.AreEqual(new Color32(40, 90, 200, 255), sheet[0].Color, "The original keeps its colours");
            Assert.AreEqual(1, full[2].Stamp);
        }

        [TestCase("Metal", ExpectedResult = "Metal")]
        [TestCase("  Ada's lunch  ", ExpectedResult = "Ada's lunch")]
        [TestCase("   ", ExpectedResult = null)]
        [TestCase(null, ExpectedResult = null)]
        [TestCase("<b>loud</b>", ExpectedResult = null)]
        [TestCase("two\nlines", ExpectedResult = null)]
        [TestCase("a text of more than the forty-two letters it takes", ExpectedResult = null)]
        public string LabelText_IsReadAsTg(string raw) => HandLabeler.TryReadText(raw, out string text) ? text : null;

        [Test]
        public void TheCopier_HasItsSlots_OpenToNobody()
        {
            GameObject copier = DB.LoadAssetAtPath<GameObject>(Copier);
            AttachedContainer[] slots = copier.GetComponentsInChildren<AttachedContainer>(true)
                .Where(slot => !slot.TryGetComponent(out SS3D.Systems.Assembly.MachineComponentParts _)).ToArray();
            Assert.AreEqual(2, slots.Length);
            Assert.IsFalse(copier.GetComponent<IStorageAccessGate>().AllowsStorageAccess);
            Assert.IsNotNull(copier.GetComponent<PhotocopierInterfaceController>());
            foreach (string item in new[] { Items + "TonerCartridge.prefab", "Assets/Content/WorldObjects/Items/Functional/Generic/Paper/Paper.prefab" })
            {
                GameObject prefab = DB.LoadAssetAtPath<GameObject>(item);
                Assert.IsNotNull(prefab, item);
                Assert.IsTrue(slots.All(slot => prefab.GetComponent<Item>().SizeClass <= slot.MaxSizeClass), item + " fits");
            }

            Assert.IsNotNull(DB.LoadAssetAtPath<GameObject>(Items + "HandLabeler.prefab").GetComponent<HandLabelerInterfaceController>());
            Assert.IsNotNull(DB.LoadAssetAtPath<GameObject>(Items + "HandLabelerRefill.prefab").GetComponent<HandLabelerRefill>());
        }

        [Test]
        public void TheCopiersNumbers_SurviveTheNetwork()
        {
            Writer writer = new();
            writer.WritePhotocopierInterfaceSnapshot(new PhotocopierInterfaceSnapshot
            {
                InterfaceId = MachineInterfaceIds.Photocopier, Subtitle = "Cargo Bay", Original = "Order form", HasToner = true, TonerPercent = 40,
                Sheets = 270, MaxSheets = 300, Copies = 7, JobLeft = 2, JobSize = 5,
            });
            Reader reader = new(writer.GetArraySegment(), null);
            PhotocopierInterfaceViewModel model = PhotocopierInterfaceSnapshotMapper.ToViewModel(reader.ReadPhotocopierInterfaceSnapshot());
            Assert.AreEqual(0, reader.Remaining);
            Assert.AreEqual(("Cargo Bay", "Order form", true, 40), (model.Subtitle, model.Original, model.HasToner, model.TonerPercent));
            Assert.AreEqual((270, 300, 7, 2, 5, true), (model.Sheets, model.MaxSheets, model.Copies, model.JobLeft, model.JobSize, model.IsBusy));
        }
    }
}
