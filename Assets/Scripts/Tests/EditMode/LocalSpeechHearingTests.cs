using NUnit.Framework;
using SS3D.Systems.Comms;
using SS3D.Systems.Health;
using SS3D.Systems.Tile.Connections;
using SS3D.Utils;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// How clearly a listener hears a line: how far each way of speaking carries, what blocks it, that it stays as it was
    /// heard, and that a dying listener hears it garbled.
    /// </summary>
    public class LocalSpeechHearingTests
    {
        [Test]
        public void MuffledLineStaysMuffledWhenListenerWalksIntoRange()
        {
            Assert.AreEqual(AudibilityTier.Muffled, LocalSpeechListener.Settle(AudibilityTier.Muffled, AudibilityTier.Clear));
        }

        [Test]
        public void ClearLineHidesWhenListenerWalksOutOfRange()
        {
            Assert.AreEqual(AudibilityTier.Inaudible, LocalSpeechListener.Settle(AudibilityTier.Clear, AudibilityTier.Inaudible));
        }

        [Test]
        public void HealthyListenerHearsClearly()
        {
            Assert.AreEqual(AudibilityTier.Clear, LocalSpeechListener.HearingCap(HealthSnapshot.Default));
        }

        [Test]
        public void CriticalListenerHearsGarbled()
        {
            HealthSnapshot snapshot = HealthSnapshot.Default;
            snapshot.State = HealthState.Critical;

            Assert.AreEqual(AudibilityTier.Muffled, LocalSpeechListener.HearingCap(snapshot));
        }

        [Test]
        public void UnconsciousListenerHearsNothing()
        {
            HealthSnapshot snapshot = HealthSnapshot.Default;
            snapshot.State = HealthState.Critical;
            snapshot.IsConscious = false;

            Assert.AreEqual(AudibilityTier.Inaudible, LocalSpeechListener.HearingCap(snapshot));
        }

        [Test]
        public void DeafenedListenerHearsNothing_UntilTheirHearingIsHalfBack()
        {
            HealthSnapshot snapshot = HealthSnapshot.Default;
            snapshot.Deafness = new SenseLoss(uint.MaxValue, 1f);
            Assert.AreEqual(AudibilityTier.Inaudible, LocalSpeechListener.HearingCap(snapshot));

            snapshot.Deafness = new SenseLoss(uint.MaxValue, Senses.DeafFrom);
            Assert.AreEqual(AudibilityTier.Clear, LocalSpeechListener.HearingCap(snapshot), "a dulled ear still makes out words");
        }

        private const string ConfigPath = "Assets/Content/Systems/UI/Comms/LocalSpeechBubbles/LocalSpeechConfig.asset";

        private static LocalSpeechConfig Config => AssetDatabase.LoadAssetAtPath<LocalSpeechConfig>(ConfigPath);

        private static AudibilityTier Heard(SpeechMode mode, float distance, bool blocked = false) =>
            LocalSpeechListener.Classify(distance, blocked, Config.RangeOf(mode));

        [Test]
        public void SpeechAcrossARoomReadsInFull()
        {
            // Playtest 2026-12-21: two engineers 5.07 m apart, nothing between them, read each other garbled.
            Assert.AreEqual(AudibilityTier.Clear, Heard(SpeechMode.Speak, 9f));
            Assert.AreEqual(AudibilityTier.Muffled, Heard(SpeechMode.Speak, 12f));
            Assert.AreEqual(AudibilityTier.Inaudible, Heard(SpeechMode.Speak, 16f));
        }

        [Test]
        public void ShoutCarriesFurtherThanSpeech()
        {
            Assert.AreEqual(AudibilityTier.Clear, Heard(SpeechMode.Shout, 18f));
            Assert.AreEqual(AudibilityTier.Muffled, Heard(SpeechMode.Shout, 25f));
            Assert.AreEqual(AudibilityTier.Muffled, Heard(SpeechMode.Shout, 8f, blocked: true), "a shout through a wall is heard, not understood");
        }

        [Test]
        public void WhisperIsReadOnlyUpClose()
        {
            Assert.AreEqual(AudibilityTier.Clear, Heard(SpeechMode.Whisper, 1f));
            Assert.AreEqual(AudibilityTier.Muffled, Heard(SpeechMode.Whisper, 2.5f), "a bystander sees that something is whispered");
            Assert.AreEqual(AudibilityTier.Inaudible, Heard(SpeechMode.Whisper, 5f));
            Assert.AreEqual(AudibilityTier.Inaudible, Heard(SpeechMode.Whisper, 1f, blocked: true), "no whisper through a wall");
        }

        [Test]
        public void WhisperPastClearRangeShowsOnlyACue()
        {
            Assert.AreEqual(LocalSpeechChipText.WhisperCue,
                LocalSpeechChipText.FormatDisplayText("the code is 1234", SpeechMode.Whisper, 7, AudibilityTier.Muffled, "Bob", true));
        }

        [Test]
        public void BlockedSpeechIsGarbledCloseAndGoneFar()
        {
            Assert.AreEqual(AudibilityTier.Muffled, Heard(SpeechMode.Speak, 4f, blocked: true));
            Assert.AreEqual(AudibilityTier.Inaudible, Heard(SpeechMode.Speak, 6f, blocked: true));
        }

        [TestCase("Assets/Content/WorldObjects/Structures/Walls/DualGridSteelWall.prefab")]
        [TestCase("Assets/Content/WorldObjects/Structures/Walls/DualGridSteelWindow.prefab")]
        [TestCase("Assets/Content/WorldObjects/Structures/Walls/DualGridSteelWindowReinforced.prefab")]
        [TestCase("Assets/Content/WorldObjects/Structures/Doors/Airlock.prefab")]
        [TestCase("Assets/Content/WorldObjects/Structures/Doors/AirlockGlass.prefab")]
        public void WallsWindowsAndDoorsBlockSpeech(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, path);

            int solid = 0;
            foreach (Collider collider in prefab.GetComponentsInChildren<Collider>(true))
            {
                if (collider.isTrigger || (SpeechBlockers.Mask & (1 << collider.gameObject.layer)) == 0)
                {
                    continue;
                }

                solid++;
                Assert.IsTrue(SpeechBlockers.Blocks(collider), $"{path}: {collider.name} should block speech");
            }

            Assert.Greater(solid, 0, $"{path} has nothing a speech ray can hit");
        }

        [TestCase("Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/Canisters/LargeTankPlasma.prefab")]
        [TestCase("Assets/Content/WorldObjects/Furniture/Generic/Surfaces/Tables/TableSteel.prefab")]
        public void FurnitureDoesNotBlockSpeech(string path)
        {
            // Playtest 2026-12-21: a plasma tank between two people in one room hid their lines, while the typing dots,
            // which follow sight, still showed.
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, path);

            foreach (Collider collider in prefab.GetComponentsInChildren<Collider>(true))
            {
                Assert.IsFalse(SpeechBlockers.Blocks(collider), $"{path}: {collider.name} should not block speech");
            }
        }

        [Test]
        public void SpeechRayPassesFurnitureButNotASightBlocker()
        {
            Vector3 far = new(620f, 1.5f, 620f);
            GameObject tank = new("tank", typeof(BoxCollider));
            GameObject wall = new("wall", typeof(BoxCollider));
            try
            {
                tank.transform.position = far + new Vector3(0f, 0f, 2f);
                wall.transform.position = far + new Vector3(0f, 0f, 50f);
                wall.layer = VisionOccluder.Layer;
                Physics.SyncTransforms();

                Vector3 from = far;
                Vector3 to = far + new Vector3(0f, 0f, 4f);
                Assert.IsTrue(LineOfSight.HasLineOfSightIgnoring(from, to, SpeechBlockers.Mask, null, null, SpeechBlockers.Blocks),
                    "a tank between two people doesn't block speech");

                wall.transform.position = far + new Vector3(0f, 0f, 3f);
                Physics.SyncTransforms();
                Assert.IsFalse(LineOfSight.HasLineOfSightIgnoring(from, to, SpeechBlockers.Mask, null, null, SpeechBlockers.Blocks),
                    "a wall does");
            }
            finally
            {
                Object.DestroyImmediate(tank);
                Object.DestroyImmediate(wall);
            }
        }
    }
}
