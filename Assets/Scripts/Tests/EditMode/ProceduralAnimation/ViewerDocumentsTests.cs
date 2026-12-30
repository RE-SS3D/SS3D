using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using UnityEditor;

namespace EditorTests
{
    /// <summary>
    /// What the viewer edits and saves (<see cref="IViewerDocument"/>): SAVE ALL covers every kind and stops at one that cannot be
    /// saved, and the body's settings, edited in place, go back to what is saved when they are reverted or the viewer closes.
    /// </summary>
    public class ViewerDocumentsTests
    {
        private const string SettingsPath = "Assets/Settings/ProceduralAnimationSettings.asset";

        private readonly List<string> _said = new();

        [SetUp]
        public void SetUp() => _said.Clear();

        [Test]
        public void SaveAll_SavesOnlyWhatIsUnsaved_AndSaysHowMany()
        {
            FakeDocument clean = new("clean", 0);
            FakeDocument dirty = new("dirty", 2);
            ViewerDocuments documents = new((text, _) => _said.Add(text), clean, dirty);

            Assert.AreEqual(2, documents.DirtyCount());
            Assert.AreEqual("dirty: 2", documents.Unsaved());
            Assert.IsTrue(documents.SaveAll());

            Assert.AreEqual(0, clean.Saves);
            Assert.AreEqual(1, dirty.Saves);
            Assert.IsNull(documents.Unsaved());
            CollectionAssert.AreEqual(new[] { "Saved 2 changes." }, _said);
        }

        [Test]
        public void SaveAll_StopsAtADocumentThatCannotBeSaved_AndLeavesItsReason()
        {
            FakeDocument stuck = new("stuck", 1) { CanSave = false };
            FakeDocument after = new("after", 1);
            ViewerDocuments documents = new((text, _) => _said.Add(text), stuck, after);

            Assert.IsFalse(documents.SaveAll());

            Assert.AreEqual(0, after.Saves);
            Assert.IsEmpty(_said);
        }

        [Test]
        public void BodySettings_EditedInPlace_AreUnsaved_AndCloseDropsTheEdit()
        {
            ProceduralAnimationSettings settings = AssetDatabase.LoadAssetAtPath<ProceduralAnimationSettings>(SettingsPath);
            ViewerBodySettings document = new(settings);
            ProceduralBodySettings body = settings.Body;
            float before = body.HarmPitchShare;
            try
            {
                Assert.AreEqual(0, document.DirtyCount());

                body.HarmPitchShare = before + 0.25f;
                Assert.AreEqual(1, document.DirtyCount());

                document.Close();
                Assert.AreSame(body, settings.Body, "the bodies keep reading the instance they have");
                Assert.AreEqual(before, body.HarmPitchShare);
                Assert.AreEqual(0, document.DirtyCount());
            }
            finally
            {
                body.HarmPitchShare = before;
            }
        }

        [Test]
        public void AScriptReload_ClosesTheDocuments_AsTheViewerIsNotDestroyedInTime()
        {
            FakeDocument document = new("document", 0);
            using ViewerExitGuard guard = new(new ViewerDocuments((text, _) => _said.Add(text), document));

            guard.HandleReload();

            Assert.AreEqual(1, document.Closes);
        }

        [Test]
        public void AQuit_ClosesTheDocumentsOnce_BeforeTheEditorSavesTheProject()
        {
            FakeDocument document = new("document", 0);
            ViewerDocuments documents = new((text, _) => _said.Add(text), document);
            using ViewerExitGuard guard = new(documents);

            guard.HandleQuit();
            documents.Close();

            Assert.AreEqual(1, document.Closes, "The viewer's own OnDestroy closes them again.");
        }

        private sealed class FakeDocument : IViewerDocument
        {
            private int _dirty;

            internal FakeDocument(string title, int dirty)
            {
                Title = title;
                _dirty = dirty;
            }

            public string Title { get; }

            internal bool CanSave { get; set; } = true;

            internal int Saves { get; private set; }

            internal int Closes { get; private set; }

            public int DirtyCount() => _dirty;

            public bool SaveAll()
            {
                Saves++;
                _dirty = CanSave ? 0 : _dirty;
                return CanSave;
            }

            public void Close() => Closes++;
        }
    }
}
