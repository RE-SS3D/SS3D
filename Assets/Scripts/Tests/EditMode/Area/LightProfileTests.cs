using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Area;
using UnityEngine;

namespace EditorTests
{
    /// <summary>Room light profiles: catalog, department defaults, overrides and the colour a fixture shows.</summary>
    public class LightProfileTests
    {
        [Test]
        public void EveryProfileHasAUniqueLowerCaseId()
        {
            string[] ids = LightProfiles.Ids.ToArray();
            CollectionAssert.AreEqual(
                new[] { LightProfiles.Warm, LightProfiles.Neutral, LightProfiles.Cold, LightProfiles.Fluorescent, LightProfiles.Sodium },
                ids);
            Assert.IsTrue(ids.All(id => id == id.ToLowerInvariant()));
        }

        [TestCase("Command", LightProfiles.Cold)]
        [TestCase("Security", LightProfiles.Cold)]
        [TestCase("Engineering", LightProfiles.Warm)]
        [TestCase("Medical", LightProfiles.Cold)]
        [TestCase("Science", LightProfiles.Cold)]
        [TestCase("Service", LightProfiles.Warm)]
        [TestCase("Cargo", LightProfiles.Fluorescent)]
        [TestCase("Maintenance", LightProfiles.Sodium)]
        [TestCase("Hallways", LightProfiles.Neutral)]
        [TestCase("", LightProfiles.Neutral)]
        [TestCase(null, LightProfiles.Neutral)]
        public void DepartmentSetsTheDefault(string department, string expected)
        {
            Assert.AreEqual(expected, new AreaRecord { ParentTag = department }.EffectiveLightProfileId);
        }

        [Test]
        public void EveryDepartmentHasAListedDefault()
        {
            foreach (string department in AreaDepartments.All)
            {
                // A department missing from the table would silently light Neutral.
                Assert.IsTrue(LightProfiles.HasDepartmentDefault(department), department);
                Assert.IsTrue(LightProfiles.TryGet(LightProfiles.DefaultIdFor(department), out _), department);
            }
        }

        [Test]
        public void OverrideBeatsDepartment()
        {
            AreaRecord office = new() { ParentTag = "Command", LightProfileId = LightProfiles.Warm };
            Assert.AreEqual(LightProfiles.Warm, office.EffectiveLightProfileId);
        }

        [Test]
        public void UnknownOverrideFallsBackToNeutral()
        {
            AreaRecord room = new() { ParentTag = "Maintenance", LightProfileId = "disco" };
            Assert.AreEqual(LightProfiles.Neutral, room.EffectiveLightProfileId);
        }

        [TestCase("SODIUM", LightProfiles.Sodium)]
        [TestCase(" warm ", LightProfiles.Warm)]
        [TestCase("disco", "")]
        [TestCase("", "")]
        [TestCase(null, "")]
        public void NormalizeKeepsListedIdsOnly(string id, string expected)
        {
            Assert.AreEqual(expected, LightProfiles.Normalize(id));
        }

        [TestCase("disco")]
        [TestCase("")]
        [TestCase(null)]
        public void UnknownIdResolvesToNeutral(string id)
        {
            Assert.AreEqual(LightProfiles.Neutral, LightProfiles.Resolve(id).Id);
        }

        [Test]
        public void NeutralKeepsTodaysFixtureLook()
        {
            LightProfiles.ComposeNormal(LightProfiles.Resolve(LightProfiles.Neutral), 2f,
                out Color light, out float intensity, out Color glass);

            Assert.AreEqual(new Color(1f, 0.96f, 0.9f), light);
            Assert.AreEqual(2f, intensity);
            Assert.AreEqual(Color.white, glass);
        }

        [Test]
        public void SodiumTintsLightAndGlassOrange()
        {
            LightProfiles.ComposeNormal(LightProfiles.Resolve(LightProfiles.Sodium), 2f,
                out Color light, out _, out Color glass);

            Assert.Greater(light.r, light.b);
            Assert.Greater(glass.r, glass.b);
            Assert.LessOrEqual(glass.maxColorComponent, 1f);
        }

        [Test]
        public void OnlySodiumDesaturates()
        {
            foreach (LightProfile profile in LightProfiles.All)
            {
                if (profile.Id == LightProfiles.Sodium)
                {
                    Assert.Greater(profile.Desaturate, 0f);
                    Assert.Less(profile.Desaturate, 1f, "capped so hues stay readable");
                }
                else
                {
                    Assert.AreEqual(0f, profile.Desaturate, profile.Id);
                }
            }
        }

        [Test]
        public void SodiumDesaturatesTheViewOnlyWhileTheRoomIsNormal()
        {
            Assert.AreEqual(-30f, LightProfiles.ViewSaturationOffset(AreaLightingState.Normal, LightProfiles.Sodium), 0.001f);
            Assert.AreEqual(0f, LightProfiles.ViewSaturationOffset(AreaLightingState.Emergency, LightProfiles.Sodium));
            Assert.AreEqual(0f, LightProfiles.ViewSaturationOffset(AreaLightingState.Dark, LightProfiles.Sodium));
        }

        [Test]
        public void OtherProfilesAndUnknownIdsLeaveTheViewAlone()
        {
            foreach (string id in new[] { LightProfiles.Warm, LightProfiles.Neutral, LightProfiles.Cold, LightProfiles.Fluorescent, "", null, "nope" })
                Assert.AreEqual(0f, LightProfiles.ViewSaturationOffset(AreaLightingState.Normal, id), id ?? "null");
        }

        [Test]
        public void CacheHoldsTheSyncedSnapshot()
        {
            AreaFloorVisualCache cache = new();
            cache.ReplaceProfileIds(new ushort[] { 3, 4 }, new[] { "", "" }, new[] { LightProfiles.Sodium, "" });

            Assert.IsTrue(cache.TryGetLightProfileId(3, out string id));
            Assert.AreEqual(LightProfiles.Sodium, id);
            Assert.IsFalse(cache.TryGetLightProfileId(4, out _));

            cache.Clear();
            Assert.IsFalse(cache.TryGetLightProfileId(3, out _));
        }
    }
}
