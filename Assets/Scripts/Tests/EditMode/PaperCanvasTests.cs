using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Paper;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Paper (Documents/plans/paper.plan.md): the canvas wire format round-trips and refuses bad bytes; the server's
    /// edit rules take ink, sizes and font from the utensil and writer, refuse what the utensil can't do and anything
    /// over a cap; the rate limiter holds a connection to its allowance; handwriting follows the odds and role
    /// rules; the pens' ink is their Palette05 cell; the paper prefab is wired; a save covering both sides packs
    /// and unpacks whole; every stamp has its mark and the right flags; the paper's shapes, the bundle and the bin
    /// are wired.
    /// </summary>
    public class PaperCanvasTests
    {
        private static readonly Color32 Black = new(19, 19, 20, 255);
        private static readonly UtensilSpec Pen = new(WritingModes.Text | WritingModes.Freehand, Black, 5, 40, 0);
        private static readonly UtensilSpec BorgWriter = new(WritingModes.Text | WritingModes.Line, Black, 4, 36, 0);

        [Test]
        public void EditLog_DescribesWhatChanged_AndKeepsTheNewest()
        {
            List<CanvasOp> added = new()
            {
                CanvasOp.TextBox(80, 80, 300, 100, "hi", 0, Black, 40),
                CanvasOp.StraightLine(0, 0, 10, 10, Black, 4),
                CanvasOp.StraightLine(0, 10, 10, 0, Black, 4),
            };
            Assert.AreEqual("wrote a text box and drew 2 lines on the back", CanvasEditLog.Describe(added, 1));

            CanvasEditLog log = new();
            log.Add("ckey1", "Hector Duarte", CanvasEditLog.Describe(added, 0));
            log.Add((SS3D.Systems.Entities.Entity)null, "printed a form on the front");
            string text = log.Format("Paper log:");
            StringAssert.Contains("Hector Duarte (ckey1): wrote a text box and drew 2 lines on the front", text);
            StringAssert.Contains("the game: printed a form on the front", text);

            for (int i = 0; i < CanvasEditLog.MaxEntries + 5; i++)
            {
                log.Add("ckey" + i, "Writer " + i, "drew a line on the front");
            }

            Assert.AreEqual(CanvasEditLog.MaxEntries, log.Entries.Count, "Capped");
            Assert.AreEqual("ckey" + (CanvasEditLog.MaxEntries + 4), log.Entries[log.Entries.Count - 1].Ckey, "The newest is kept");
        }

        [Test]
        public void Pack_RoundTripsEveryEditKind()
        {
            List<CanvasOp> ops = new()
            {
                CanvasOp.TextBox(80, 80, 840, 1153, "Meet me in Medbay ✓", 3, Black, 40),
                CanvasOp.FreehandStroke(new ushort[] { 10, 20, 30, 40, 50, 60 }, new Color32(57, 87, 157, 255), 6),
                CanvasOp.StraightLine(100, 200, 300, 400, Black, 4),
                CanvasOp.StampAt(2, 500, 600, 315),
            };

            List<CanvasOp> back = new();
            Assert.IsTrue(CanvasSerializer.TryUnpack(CanvasSerializer.Pack(ops), back));
            Assert.AreEqual(ops.Count, back.Count);
            Assert.AreEqual("Meet me in Medbay ✓", back[0].Text);
            Assert.AreEqual(3, back[0].Font);
            Assert.AreEqual(840, back[0].Width);
            CollectionAssert.AreEqual(ops[1].Points, back[1].Points);
            Assert.AreEqual(new Color32(57, 87, 157, 255), back[1].Color);
            Assert.AreEqual(CanvasOpKind.Line, back[2].Kind);
            Assert.AreEqual(315, back[3].Rotation);
            Assert.AreEqual(2, back[3].Stamp);
        }

        [Test]
        public void Unpack_RefusesTruncatedForeignAndOversizedCounts()
        {
            byte[] packed = CanvasSerializer.Pack(new[] { CanvasOp.TextBox(0, 0, 100, 100, "hello", 0, Black, 40) });
            List<CanvasOp> ops = new();
            Assert.IsFalse(CanvasSerializer.TryUnpack(packed.Take(packed.Length - 1).ToArray(), ops), "truncated");
            Assert.IsEmpty(ops);
            byte[] wrongVersion = (byte[])packed.Clone();
            wrongVersion[0] = 99;
            Assert.IsFalse(CanvasSerializer.TryUnpack(wrongVersion, ops), "another version");
            // A claimed 65535 points with no bytes behind them must fail before allocating.
            byte[] liar = { CanvasSerializer.Version, 1, 0, (byte)CanvasOpKind.Stroke, 0, 0, 0, 255, 5, 255, 255 };
            Assert.IsFalse(CanvasSerializer.TryUnpack(liar, ops), "point count past the end");
            Assert.IsFalse(CanvasSerializer.TryUnpack(null, ops));
            Assert.IsTrue(CanvasSerializer.TryUnpack(CanvasSerializer.Empty(), ops));
            Assert.IsEmpty(ops);
        }

        [Test]
        public void Rules_TakeInkSizeAndFontFromTheUtensilAndWriter_AndClampToThePage()
        {
            CanvasOp forged = CanvasOp.TextBox(990, 1300, 5000, 5000, "hi\u0007 there", 7, new Color32(255, 0, 0, 255), 120);
            CanvasOp stroke = CanvasOp.FreehandStroke(new ushort[] { 0, 0, 2000, 2000 }, new Color32(0, 255, 0, 255), 48);
            List<CanvasOp> accepted = new();
            Assert.IsTrue(CanvasEditRules.TryAccept(new List<CanvasOp>(), new[] { forged, stroke }, Pen, 4, 1000, 1313, accepted, out _));
            Assert.AreEqual(4, accepted[0].Font, "the writer's handwriting, not the client's");
            Assert.AreEqual(Black, accepted[0].Color, "the utensil's ink");
            Assert.AreEqual(40, accepted[0].Size, "the utensil's text size");
            Assert.AreEqual("hi there", accepted[0].Text, "control characters dropped");
            Assert.LessOrEqual(accepted[0].X + accepted[0].Width, 1000);
            Assert.LessOrEqual(accepted[0].Y + accepted[0].Height, 1313);
            Assert.AreEqual(5, accepted[1].Size, "the utensil's line width");
            Assert.AreEqual(1000, accepted[1].Points[2]);
            Assert.AreEqual(1313, accepted[1].Points[3]);
        }

        [Test]
        public void Rules_RefuseWhatTheUtensilCantDo()
        {
            List<CanvasOp> accepted = new();
            CanvasOp freehand = CanvasOp.FreehandStroke(new ushort[] { 0, 0, 10, 10, 20, 20 }, Black, 4);
            Assert.IsFalse(CanvasEditRules.TryAccept(new List<CanvasOp>(), new[] { freehand }, BorgWriter, 9, 1000, 1313, accepted, out string refusal),
                "a borg only draws straight lines");
            Assert.IsNotNull(refusal);
            CanvasOp line = CanvasOp.StraightLine(0, 0, 500, 500, Black, 4);
            Assert.IsTrue(CanvasEditRules.TryAccept(new List<CanvasOp>(), new[] { line }, BorgWriter, 9, 1000, 1313, accepted, out _));
            CanvasOp stamp = CanvasOp.StampAt(1, 10, 10, 0);
            Assert.IsFalse(CanvasEditRules.TryAccept(new List<CanvasOp>(), new[] { stamp }, Pen, 0, 1000, 1313, accepted, out _), "a pen can't stamp");
        }

        [Test]
        public void Rules_RefuseAConfirmThatWouldOverfillTheSide()
        {
            List<CanvasOp> committed = new() { CanvasOp.TextBox(0, 0, 1000, 1313, new string('a', CanvasLimits.MaxCharsPerSide - 5), 0, Black, 40) };
            List<CanvasOp> accepted = new();
            Assert.IsFalse(CanvasEditRules.TryAccept(committed, new[] { CanvasOp.TextBox(0, 0, 500, 500, "too long here", 0, Black, 40) },
                Pen, 0, 1000, 1313, accepted, out _));
            Assert.IsEmpty(accepted, "nothing is half-applied");

            List<CanvasOp> tooMany = Enumerable.Range(0, CanvasLimits.MaxOpsPerCommit + 1)
                .Select(i => CanvasOp.FreehandStroke(new ushort[] { 0, 0, 5, 5 }, Black, 4)).ToList();
            Assert.IsFalse(CanvasEditRules.TryAccept(new List<CanvasOp>(), tooMany, Pen, 0, 1000, 1313, accepted, out _));
        }

        [Test]
        public void RateLimiter_AllowsABurstThenOnePerRefill()
        {
            CanvasRateLimiter limiter = new(burst: 3, refillSeconds: 2f);
            Assert.IsTrue(limiter.TryConsume(1, 0f));
            Assert.IsTrue(limiter.TryConsume(1, 0f));
            Assert.IsTrue(limiter.TryConsume(1, 0f));
            Assert.IsFalse(limiter.TryConsume(1, 0.5f), "burst spent");
            Assert.IsTrue(limiter.TryConsume(2, 0.5f), "another connection has its own allowance");
            Assert.IsTrue(limiter.TryConsume(1, 2.6f), "one more after a refill");
            Assert.IsFalse(limiter.TryConsume(1, 2.7f));
        }

        [Test]
        public void Handwriting_FollowsRoleRulesAndForcesSilicons()
        {
            List<PaperFontEntry> fonts = new()
            {
                new PaperFontEntry { Id = 0, Weight = 50f },
                new PaperFontEntry { Id = 8, Weight = 0.5f },
                new PaperFontEntry { Id = 9, Weight = 0f },
            };
            List<HandwritingRoleRule> rules = new() { new HandwritingRoleRule { Role = "Doctor", Font = 8, Multiplier = 100f } };

            Assert.AreEqual(9, Handwriting.Roll(fonts, rules, 9, "Doctor", silicon: true, 0.1f), "a borg always gets the borg font");
            int doctorScrawl = 0;
            int crewScrawl = 0;
            for (int i = 0; i < 1000; i++)
            {
                float roll = (i + 0.5f) / 1000f;
                doctorScrawl += Handwriting.Roll(fonts, rules, 9, "Doctor", false, roll) == 8 ? 1 : 0;
                crewScrawl += Handwriting.Roll(fonts, rules, 9, "Assistant", false, roll) == 8 ? 1 : 0;
                Assert.AreNotEqual(9, Handwriting.Roll(fonts, rules, 9, "Assistant", false, roll), "nobody else gets the borg font");
            }

            Assert.That(doctorScrawl, Is.InRange(450, 550), "about half of doctors");
            Assert.That(crewScrawl, Is.InRange(5, 15), "about 1% of everyone else");

            rules.Add(new HandwritingRoleRule { Role = "Clerk", Font = 0, Forced = true });
            Assert.AreEqual(0, Handwriting.Roll(fonts, rules, 9, "Clerk", false, 0.999f));
        }

        [Test]
        public void Settings_HaveEveryFontAndTheDoctorAndEngineerRules()
        {
            PaperSettings settings = AssetDatabase.LoadAssetAtPath<PaperSettings>(PaperPrefabSetup.SettingsPath);
            Assert.IsNotNull(settings, PaperPrefabSetup.SettingsPath);
            Assert.AreEqual(12, settings.Fonts.Count, "ten hands and print, plus Eiko's two form scripts");
            Assert.IsTrue(settings.TryGetFont(PackingSlip.ScriptFont, out PaperFontEntry script) && script.Name == "F-01" && script.Weight == 0f,
                "F-01 decorates forms and is never anyone's handwriting");
            Assert.IsTrue(settings.TryGetFont(PackingSlip.ScriptFontAlt, out PaperFontEntry alt) && alt.Name == "F-02" && alt.Weight == 0f);
            Assert.IsTrue(settings.Fonts.All(f => f.Font != null), "every font has its TTF");
            Assert.AreEqual(settings.Fonts.Count, settings.Fonts.Select(f => f.Id).Distinct().Count(), "font ids are unique");
            Assert.IsTrue(settings.TryGetFont(settings.SiliconFont, out PaperFontEntry silicon) && silicon.Name == "Courier Prime");
            Assert.IsTrue(settings.RoleRules.Any(r => r.Role == "Doctor" && settings.TryGetFont(r.Font, out PaperFontEntry f) && f.Name == "Redacted Script"));
            Assert.IsTrue(settings.RoleRules.Any(r => r.Role == "Engineer" && settings.TryGetFont(r.Font, out PaperFontEntry f) && f.Name == "Rock Salt"));
            CollectionAssert.Contains(PlayerSettings.GetPreloadedAssets(), settings, "preloaded, so builds find it");
        }

        [TestCase("PenBlack")]
        [TestCase("PenBlue")]
        [TestCase("PenRed")]
        public void Pen_InkIsItsPaletteCell(string name)
        {
            GameObject pen = AssetDatabase.LoadAssetAtPath<GameObject>(PaperPrefabSetup.Folder + name + ".prefab");
            Assert.IsNotNull(pen, name);
            WritingUtensil utensil = pen.GetComponent<WritingUtensil>();
            Assert.IsNotNull(utensil);
            Assert.AreEqual(PaperPrefabSetup.PaletteColor(utensil.PaletteCell), utensil.Ink, "the ink is baked from Palette05");
            Assert.AreEqual(WritingModes.Text | WritingModes.Freehand, utensil.Modes);
        }

        [Test]
        public void PaperPrefab_IsATwoSidedCanvasWithAPageRendererPerSide()
        {
            GameObject paper = AssetDatabase.LoadAssetAtPath<GameObject>(PaperPrefabSetup.PaperPath);
            Assert.IsNotNull(paper);
            NetworkedCanvas canvas = paper.GetComponent<NetworkedCanvas>();
            Assert.IsNotNull(canvas);
            Assert.AreEqual(2, canvas.SideCount);
            Assert.AreEqual(PaperPrefabSetup.SheetSize.y / PaperPrefabSetup.SheetSize.x, canvas.PageHeight / (float)canvas.PageWidth, 0.01f,
                "the page has the sheet's shape");
            Assert.IsNotNull(paper.GetComponent<SS3D.Systems.Paper.Paper>());
            Assert.IsNotNull(paper.GetComponent<PaperSurface>());
            Assert.IsNotNull(paper.transform.Find("Flat/PageFront")?.GetComponent<Renderer>());
            Assert.IsNotNull(paper.transform.Find("Flat/PageBack")?.GetComponent<Renderer>());
            Assert.AreEqual(SizeClass.Tiny, paper.GetComponent<Item>().SizeClass);
        }

        [Test]
        public void PackingSlip_FitsTheSide_ListsTheContents_AndLeavesRoomToStamp()
        {
            PackingSlipData data = new()
            {
                OrderId = 7,
                PackName = "Medical resupply",
                Cost = 200,
                OrderedBy = "Ada Lovelace",
                Destination = "Delta Outpost 7",
                ShippedAtSeconds = 872,
            };
            for (int i = 0; i < 12; i++)
            {
                data.Lines.Add(new KeyValuePair<string, int>("Thing " + i, i + 1));
            }

            List<CanvasOp> ops = PackingSlip.Build(data, 9);
            CanvasEditRules.Tally(ops, out int count, out int chars, out int points, out int stamps);
            Assert.LessOrEqual(count, CanvasLimits.MaxOpsPerSide - 24, "room left for notes and stamps");
            Assert.LessOrEqual(chars, CanvasLimits.MaxCharsPerSide / 2);
            Assert.LessOrEqual(CanvasSerializer.Pack(ops).Length, CanvasLimits.MaxSideBytes / 2);
            string printed = string.Join("\n", ops.Where(op => op.Kind == CanvasOpKind.Text).Select(op => op.Text));
            StringAssert.Contains("#0007", printed);
            StringAssert.Contains("Ada Lovelace", printed);
            StringAssert.Contains("Delta Outpost 7", printed, "and the station, to check it against");
            StringAssert.Contains("Cargo", printed, "no approver: Cargo ordered it itself");
            StringAssert.Contains("Thing 0", printed);
            StringAssert.Contains("more (see the crate)", printed, "a long list says how many more");
            StringAssert.Contains("TOTAL ITEMS  78", printed);
            Assert.IsTrue(ops.Any(op => op.Kind == CanvasOpKind.Text && op.Font == PackingSlip.ScriptFont), "the company script decorates it");
            List<CanvasOp> texts = ops.Where(op => op.Kind == CanvasOpKind.Text).ToList();
            Assert.AreEqual(1, texts.Count(op => new RectInt(op.X, op.Y, op.Width, op.Height).Overlaps(PackingSlip.StampBox)),
                "only the box's own label sits in the stamp box");
            foreach (CanvasOp op in texts)
            {
                Assert.LessOrEqual(op.Y + op.Height, 1313, op.Text + " is on the page");
            }

            Assert.AreEqual("14:32", PackingSlip.Clock(872));
            Assert.AreEqual("1:00:05", PackingSlip.Clock(3605));
        }

        [TestCase("Airlock")]
        [TestCase("CivillianAirlock")]
        [TestCase("SecurityAirlock")]
        [TestCase("MedicalAirlockGlass")]
        [TestCase("ExternalAirlock")]
        public void Doors_TakeANoteOnEachFace(string door)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PaperPrefabSetup.DoorFolder + door + ".prefab");
            Assert.IsNotNull(prefab, door);
            PaperMounts mounts = prefab.GetComponent<PaperMounts>();
            Assert.IsNotNull(mounts, door + " offers sticking a note on");
            Assert.AreEqual(2, mounts.Mounts.Count, "one for each face");
            Assert.Less(Vector3.Dot(mounts.Mounts[0].transform.forward, mounts.Mounts[1].transform.forward), -0.99f, "facing opposite ways");
            Assert.AreNotEqual(mounts.Mounts[0].name, mounts.Mounts[1].name, "distinct names, so both save with the map");
            foreach (PaperMount mount in mounts.Mounts)
            {
                Assert.IsNotNull(mount.GetComponent<SS3D.Systems.Inventory.Containers.ContainerItemDisplay>(), "shows its sheet");
            }
        }

        [Test]
        public void SupplyCrate_TapesItsSlipOutside()
        {
            GameObject crate = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Furniture/Storage/Crates/SupplyCrate.prefab");
            PaperMounts mounts = crate.GetComponent<PaperMounts>();
            Assert.IsNotNull(mounts, "the slip can be torn off from outside");
            Assert.AreEqual(2, mounts.Mounts.Count, "the slip, and the note taken by the wrapped crate");
            Assert.AreEqual(mounts.Mounts[0], new SerializedObject(crate.GetComponent<SS3D.Systems.Cargo.SupplyCrate>()).FindProperty("_slipMount").objectReferenceValue);
        }

        [Test]
        public void StampExamine_ListsStampsInPlainEnglish()
        {
            Assert.AreEqual("APPROVED", StampExamine.Join(new[] { "APPROVED" }));
            Assert.AreEqual("APPROVED and CAPTAIN", StampExamine.Join(new[] { "APPROVED", "CAPTAIN" }));
            Assert.AreEqual("APPROVED, CAPTAIN and WARDEN", StampExamine.Join(new[] { "APPROVED", "CAPTAIN", "WARDEN" }));
            Assert.AreEqual(string.Empty, StampExamine.Join(new string[0]));
        }

        [Test]
        public void QuickStampPoint_KeepsTheStampInItsAreaAndOnThePage()
        {
            RectInt box = PackingSlip.StampBox;
            Vector2 size = new(240, 240);
            foreach ((float u, float v) in new[] { (0f, 0f), (1f, 1f), (0.5f, 0.3f) })
            {
                Vector2 point = CanvasEditRules.QuickStampPoint(box, size, 1000, 1313, u, v);
                Assert.That(point.x - 120, Is.GreaterThanOrEqualTo(box.xMin));
                Assert.That(point.x + 120, Is.LessThanOrEqualTo(box.xMax));
                Assert.That(point.y - 120, Is.GreaterThanOrEqualTo(box.yMin));
                Assert.That(point.y + 120, Is.LessThanOrEqualTo(box.yMax));
            }

            Assert.AreEqual(new Vector2(500, 500), CanvasEditRules.QuickStampPoint(new RectInt(450, 450, 100, 100), size, 1000, 1313, 0f, 1f),
                "an area smaller than the stamp gets it centred");
            Vector2 corner = CanvasEditRules.QuickStampPoint(new RectInt(0, 0, 1000, 1313), size, 1000, 1313, 0f, 0f);
            Assert.AreEqual(new Vector2(120, 120), corner, "never off the page");
        }

        [Test]
        public void PackCommit_CarriesEverySideWhole_AndRefusesBadBytes()
        {
            IReadOnlyList<CanvasOp>[] drafts =
            {
                new List<CanvasOp> { CanvasOp.TextBox(80, 80, 840, 400, "Front", 0, Black, 40) },
                new List<CanvasOp> { CanvasOp.StampAt(2, 500, 600, 10), CanvasOp.StraightLine(10, 10, 200, 200, Black, 4) },
            };
            byte[] packed = CanvasSerializer.PackCommit(drafts);
            List<KeyValuePair<int, byte[]>> sides = new();
            Assert.IsTrue(CanvasSerializer.TryUnpackCommit(packed, sides));
            Assert.AreEqual(2, sides.Count);
            List<CanvasOp> ops = new();
            Assert.IsTrue(CanvasSerializer.TryUnpack(sides[1].Value, ops));
            Assert.AreEqual(1, sides[1].Key);
            Assert.AreEqual(CanvasOpKind.Stamp, ops[0].Kind);

            // An empty side is left out; a side named twice, a truncated blob or trailing bytes are refused.
            Assert.IsTrue(CanvasSerializer.TryUnpackCommit(CanvasSerializer.PackCommit(new IReadOnlyList<CanvasOp>[] { new List<CanvasOp>(), drafts[1] }), sides));
            Assert.AreEqual(1, sides.Count);
            Assert.AreEqual(1, sides[0].Key);
            byte[] twice = CanvasSerializer.PackCommit(drafts);
            twice[1 + 3 + System.BitConverter.ToUInt16(twice, 2)] = 0;
            Assert.IsFalse(CanvasSerializer.TryUnpackCommit(twice, sides), "a side named twice");
            Assert.IsFalse(CanvasSerializer.TryUnpackCommit(packed.Take(packed.Length - 1).ToArray(), sides), "truncated");
            Assert.IsFalse(CanvasSerializer.TryUnpackCommit(packed.Append((byte)7).ToArray(), sides), "trailing bytes");
            Assert.IsFalse(CanvasSerializer.TryUnpackCommit(null, sides));
        }

        [Test]
        public void Stamps_OnlyStamp_HaveTheirMark_AndApprovedAndDeniedSetTheirFlags()
        {
            PaperSettings settings = AssetDatabase.LoadAssetAtPath<PaperSettings>(PaperPrefabSetup.SettingsPath);
            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Content/WorldObjects/Items/Functional/Generic/Stamps" });
            Assert.AreEqual(15, guids.Length, "one prefab per SS3D-Art stamp");
            HashSet<byte> ids = new();
            foreach (string guid in guids)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                UtensilSpec spec = prefab.GetComponent<WritingUtensil>().Spec;
                Assert.AreEqual(WritingModes.Stamp, spec.Modes, prefab.name + " only stamps");
                Assert.IsTrue(settings.TryGetStamp(spec.Stamp, out PaperStampEntry entry), prefab.name + " has a stamp entry");
                Assert.IsNotNull(entry.Image, prefab.name + " has a mark");
                Assert.IsTrue(ids.Add(spec.Stamp), prefab.name + " has its own stamp id");
            }

            Assert.AreEqual("approved", Flag("StampAccepted"));
            Assert.AreEqual("denied", Flag("StampDenied"));

            string Flag(string name)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Items/Functional/Generic/Stamps/" + name + ".prefab");
                settings.TryGetStamp(prefab.GetComponent<WritingUtensil>().Spec.Stamp, out PaperStampEntry entry);
                return entry.Flag;
            }
        }

        [Test]
        public void PaperShapes_BundleAndBin_AreWired()
        {
            GameObject paper = AssetDatabase.LoadAssetAtPath<GameObject>(PaperPrefabSetup.PaperPath);
            Assert.IsNotNull(paper.GetComponent<PaperForm>());
            Assert.IsTrue(paper.transform.Find("Flat").gameObject.activeSelf, "a new sheet is flat");
            Assert.IsFalse(paper.transform.Find("Crumpled").gameObject.activeSelf);
            Assert.IsFalse(paper.transform.Find("Plane").gameObject.activeSelf);
            Assert.IsNotNull(paper.transform.Find("Crumpled").GetComponent<MeshFilter>().sharedMesh);
            Assert.IsNotNull(paper.transform.Find("Plane").GetComponent<MeshFilter>().sharedMesh);

            GameObject bundle = AssetDatabase.LoadAssetAtPath<GameObject>(PaperPrefabSetup.BundlePath);
            GameObject bin = AssetDatabase.LoadAssetAtPath<GameObject>(PaperPrefabSetup.BinPath);
            foreach (GameObject stack in new[] { bundle, bin })
            {
                Assert.IsNotNull(stack.GetComponent<PaperStack>(), stack.name);
                Assert.IsNotNull(stack.GetComponent<SS3D.Systems.Inventory.Containers.AttachedContainer>(), stack.name);
                Assert.IsNull(stack.GetComponent<SS3D.Systems.Paper.Paper>(), stack.name + " is not itself a sheet");
            }

            Assert.IsTrue(bundle.GetComponent<PaperStack>().IsBundle);
            Assert.IsFalse(bin.GetComponent<PaperStack>().IsBundle);
            Assert.IsNotNull(bundle.GetComponentInChildren<PaperSurface>(), "a bundle shows its top page");
            Assert.AreEqual(bundle, new SerializedObject(paper.GetComponent<SS3D.Systems.Paper.Paper>()).FindProperty("_bundlePrefab").objectReferenceValue);
            Assert.AreEqual(paper, new SerializedObject(bin.GetComponent<PaperStack>()).FindProperty("_sheetPrefab").objectReferenceValue);
        }
    }
}
