using NUnit.Framework;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>Soot on people (owner, 2026-12-09): the body's follows its burn, a garment's builds with fire.</summary>
    public sealed class CharacterSootTests
    {
        [Test]
        public void ZoneBurn_SurvivesTheSnapshot()
        {
            var snapshot = new HealthSnapshot
            {
                ZoneBurnPacked = HealthSnapshot.PackZoneBurn(30f) << ((int)BodyZone.LeftLeg * HealthSnapshot.ZoneBurnBits),
            };

            Assert.That(snapshot.GetZoneBurn(BodyZone.LeftLeg), Is.EqualTo(30f));
            Assert.That(snapshot.GetZoneBurn(BodyZone.Chest), Is.Zero);
            Assert.That(HealthSnapshot.PackZoneBurn(500f), Is.EqualTo(15), "past the top step it saturates, not wraps");
        }

        [Test]
        public void BodySoot_FollowsBurn()
        {
            Assert.That(CharacterSootRules.BodyLevel(0f), Is.Zero);
            Assert.That(CharacterSootRules.BodyLevel(CharacterSootRules.BodySootStartBurn), Is.Zero);
            Assert.That(CharacterSootRules.BodyLevel(25f), Is.InRange(0.4f, 0.6f));
            Assert.That(CharacterSootRules.BodyLevel(CharacterSootRules.BodySootFullBurn), Is.EqualTo(1f));
        }

        [Test]
        public void Garment_SootsInFire_LegsFirst_AndKeepsIt()
        {
            float[] levels = new float[HealthConstants.ZoneCount];
            CharacterSootRules.Accumulate(levels, 0.05f, 900f, 1f, null);

            Assert.That(levels[(int)BodyZone.LeftLeg], Is.GreaterThan(levels[(int)BodyZone.Head]));
            Assert.That(levels[(int)BodyZone.Head], Is.GreaterThan(0f));

            float before = levels[(int)BodyZone.Chest];
            CharacterSootRules.Accumulate(levels, 0f, 293f, 10f, null);
            Assert.That(levels[(int)BodyZone.Chest], Is.EqualTo(before), "cool air neither soots nor cleans");
        }

        [Test]
        public void Garment_NapalmSootsOnlyItsZone()
        {
            float[] levels = new float[HealthConstants.ZoneCount];
            float[] napalm = new float[HealthConstants.ZoneCount];
            napalm[(int)BodyZone.RightArm] = CharacterSootRules.SecondsToSootInNapalm;
            CharacterSootRules.Accumulate(levels, 0f, 293f, 0.5f, napalm);

            Assert.That(levels[(int)BodyZone.RightArm], Is.EqualTo(1f));
            Assert.That(levels[(int)BodyZone.LeftArm], Is.Zero);
        }

        [Test]
        public void SlowHeat_StillAddsUp()
        {
            // 700 K chars at about a fourteenth of full heat: well under one byte step per half-second tick.
            float[] levels = new float[HealthConstants.ZoneCount];
            for (int tick = 0; tick < 600; tick++)
                CharacterSootRules.Accumulate(levels, 0f, 700f, 0.5f, null);

            Assert.That(levels[(int)BodyZone.LeftLeg], Is.GreaterThan(0.5f));
        }

        [Test]
        public void Pack_RoundTripsEachZone()
        {
            float[] levels = { 0f, 0.25f, 0.5f, 0.75f, 1f, 0.1f, 0.9f };
            ulong packed = CharacterSootRules.Pack(levels);
            for (int zone = 0; zone < levels.Length; zone++)
                Assert.That(CharacterSootRules.Level(packed, zone), Is.EqualTo(levels[zone]).Within(1f / 255f));
        }

        [Test]
        public void HumanPrefab_HasWiredSoot()
        {
            var human = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab");
            Assert.That(human.TryGetComponent(out CharacterSoot soot), Is.True);

            var serialized = new SerializedObject(soot);
            Assert.That(serialized.FindProperty("_health").objectReferenceValue, Is.EqualTo(human.GetComponent<HumanHealthController>()));
            Assert.That(serialized.FindProperty("_clothes").objectReferenceValue, Is.EqualTo(human.GetComponent<ClothesDisplayer>()));
        }

        [Test]
        public void SootView_FindsEveryCapsuleBone()
        {
            var human = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab");
            var view = new CharacterSootView(human.transform);
            Assert.That(view.RigFound, Is.True, "a renamed bone would leave people without soot");
        }
    }
}
