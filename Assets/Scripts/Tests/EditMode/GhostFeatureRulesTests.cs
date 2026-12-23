using NUnit.Framework;
using SS3D.Rendering.URP;
using SS3D.Systems.Entities.Observing;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The rules behind the ghost's follow, darkness toggle, Hide ghosts and machine viewing (observer.md §3), checked against /tg/'s
    /// numbers: a 2 s orbit, the visible → medium → high → fullbright cycle starting at medium, and a view range of 15.
    /// </summary>
    public sealed class GhostFeatureRulesTests
    {
        [Test]
        public void Lighting_CyclesAsTg_AndWrapsToTheStationsLights()
        {
            Assert.AreEqual(GhostLightingLevel.Medium, GhostLightingRules.Next(GhostLightingLevel.Real));
            Assert.AreEqual(GhostLightingLevel.High, GhostLightingRules.Next(GhostLightingLevel.Medium));
            Assert.AreEqual(GhostLightingLevel.Fullbright, GhostLightingRules.Next(GhostLightingLevel.High));
            Assert.AreEqual(GhostLightingLevel.Real, GhostLightingRules.Next(GhostLightingLevel.Fullbright));
        }

        [Test]
        public void Lighting_StartsAtMedium_AsTgObserversDo()
        {
            Assert.AreEqual(GhostLightingLevel.Medium, GhostLightingRules.Default);
            Assert.AreEqual(GhostLightingLevel.Medium, GhostLightingRules.FromSaved(99), "a bad saved value falls back to the default");
            Assert.AreEqual(GhostLightingLevel.Medium, GhostLightingRules.FromSaved(-1));
            Assert.AreEqual(GhostLightingLevel.High, GhostLightingRules.FromSaved((int)GhostLightingLevel.High));
        }

        [Test]
        public void Lighting_FloorsRiseWithTheLevel_AndOnlyFullbrightUsesTheSwitch()
        {
            Assert.AreEqual(0f, GhostLightingRules.AmbientFloor(GhostLightingLevel.Real));
            Assert.Less(GhostLightingRules.AmbientFloor(GhostLightingLevel.Real), GhostLightingRules.AmbientFloor(GhostLightingLevel.Medium));
            Assert.Less(GhostLightingRules.AmbientFloor(GhostLightingLevel.Medium), GhostLightingRules.AmbientFloor(GhostLightingLevel.High));
            Assert.IsTrue(GhostLightingRules.IsFullbright(GhostLightingLevel.Fullbright));
            Assert.IsFalse(GhostLightingRules.IsFullbright(GhostLightingLevel.High));
        }

        [Test]
        public void Hide_StepsFromAllToOnlyMineToNone_AndBack()
        {
            Assert.AreEqual(GhostsShown.All, GhostHideRules.Default);
            Assert.AreEqual(GhostsShown.OnlyMine, GhostHideRules.Next(GhostsShown.All));
            Assert.AreEqual(GhostsShown.None, GhostHideRules.Next(GhostsShown.OnlyMine));
            Assert.AreEqual(GhostsShown.All, GhostHideRules.Next(GhostsShown.None));
        }

        [Test]
        public void Hide_EachStepHidesTheRightGhosts_BodyAndChips()
        {
            GameObject mineObject = NewGhost(out GhostHideAbility mine);
            GameObject otherObject = NewGhost(out GhostHideAbility other);
            try
            {
                GhostHideAbility[] ghosts = { mine, other };
                AssertHidden(ghosts, mine, GhostsShown.All, false, false);
                AssertHidden(ghosts, mine, GhostsShown.OnlyMine, false, true);
                AssertHidden(ghosts, mine, GhostsShown.None, true, true);

                GhostHideAbility.Apply(ghosts, null);
                Assert.IsFalse(IsHidden(mine) || IsHidden(other), "no ghost of the player's own: nothing stays hidden");
            }
            finally
            {
                Object.DestroyImmediate(mineObject);
                Object.DestroyImmediate(otherObject);
            }
        }

        [Test]
        public void Orbit_OneTurnTakesTwoSeconds()
        {
            float start = 0.3f;
            float later = GhostOrbitRules.Advance(start, GhostOrbitRules.PeriodSeconds);
            Assert.AreEqual(start, later, 1e-4f, "a full period comes back to the same angle");
            Assert.AreEqual(Mathf.PI, GhostOrbitRules.Advance(0f, GhostOrbitRules.PeriodSeconds / 2f), 1e-4f, "half a period is half a turn");
        }

        [Test]
        public void Orbit_CirclesAtItsRadius_LevelWithTheCentre_StartingWhereTheGhostIs()
        {
            Vector3 centre = new(3f, 1f, -2f);
            Vector3 ghost = centre + new Vector3(0f, 0.4f, 2f);
            float radians = GhostOrbitRules.AngleOf(centre, ghost);
            Vector3 onCircle = GhostOrbitRules.Position(centre, radians);
            Assert.AreEqual(GhostOrbitRules.RadiusMetres, Vector3.Distance(centre, onCircle), 1e-4f);
            Assert.AreEqual(centre.y, onCircle.y, 1e-5f);
            Assert.Greater(onCircle.z, centre.z, "the circle starts on the ghost's side of the target");
        }

        [Test]
        public void Orbit_EndsOnMovementInput_OrWhenTheTargetGoes()
        {
            Assert.IsFalse(GhostOrbitRules.ShouldStop(hasMovementInput: false, targetExists: true));
            Assert.IsTrue(GhostOrbitRules.ShouldStop(hasMovementInput: true, targetExists: true), "the ghost moving itself ends it, as in /tg/");
            Assert.IsTrue(GhostOrbitRules.ShouldStop(hasMovementInput: false, targetExists: false));
        }

        [Test]
        public void Orbit_ResultLines()
        {
            Assert.AreEqual("Following Jane Doe", GhostOrbitRules.ResultLine(GhostJumpOutcome.Jumped, "Jane Doe"));
            Assert.AreEqual("Jane Doe is no longer there", GhostOrbitRules.ResultLine(GhostJumpOutcome.NoLongerThere, "Jane Doe"));
            Assert.AreEqual("You can't follow yourself", GhostOrbitRules.ResultLine(GhostJumpOutcome.Self, "Me"));
        }

        [Test]
        public void View_RangeIsTgsViewDistance()
        {
            Assert.IsTrue(GhostViewRules.InViewRange(Vector3.zero, new Vector3(14.9f, 0f, 0f)));
            Assert.IsFalse(GhostViewRules.InViewRange(Vector3.zero, new Vector3(15f, 0f, 0f)), "/tg/: get_dist < view size");
            Assert.IsFalse(GhostViewRules.InViewRange(Vector3.zero, new Vector3(10f, 0f, 12f)));
        }

        [Test]
        public void View_OnlyAnAdminWithAdminInteractOnGetsControls()
        {
            Assert.IsTrue(GhostViewRules.OpensInteractive(adminInteractOn: true, isAdministrator: true));
            Assert.IsFalse(GhostViewRules.OpensInteractive(adminInteractOn: false, isAdministrator: true), "off by default, as /tg/'s AI Interact");
            Assert.IsFalse(GhostViewRules.OpensInteractive(adminInteractOn: true, isAdministrator: false), "a demoted admin's switch does nothing");
            Assert.IsFalse(GhostViewRules.OpensInteractive(adminInteractOn: false, isAdministrator: false));
        }

        [Test]
        public void GhostPrefab_CarriesEveryGhostFeature_WithItsSlot()
        {
            GameObject ghost = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Entities/Humanoids/Ghost.prefab");
            Assert.IsNotNull(ghost, "Ghost.prefab");
            Assert.IsNotNull(ghost.GetComponent<GhostOrbit>(), "GhostOrbit (run the Human prefab recipes)");
            Assert.IsNotNull(ghost.GetComponent<GhostMachineViewer>(), "GhostMachineViewer");
            Assert.IsNotNull(ghost.GetComponent<GhostPointing>(), "GhostPointing");
            Assert.IsNotNull(ghost.GetComponent<GhostFollowAbility>()?.Definition, "the follow's slot");
            Assert.IsNotNull(ghost.GetComponent<GhostDarknessAbility>()?.Definition, "the darkness toggle's slot");
            Assert.IsNotNull(ghost.GetComponent<GhostAdminInteract>()?.Definition, "Admin Interact's slot");
            Assert.IsNotNull(ghost.GetComponent<GhostHideAbility>()?.Definition, "Hide ghosts' slot");
        }

        private static GameObject NewGhost(out GhostHideAbility ability)
        {
            GameObject ghost = new("ghost");
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.transform.SetParent(ghost.transform);
            ability = ghost.AddComponent<GhostHideAbility>();
            return ghost;
        }

        private static void AssertHidden(GhostHideAbility[] ghosts, GhostHideAbility mine, GhostsShown shown, bool mineHidden, bool otherHidden)
        {
            mine.SetShown(shown);
            GhostHideAbility.Apply(ghosts, mine);
            Assert.AreEqual(mineHidden, IsHidden(mine), $"{shown}: my ghost");
            Assert.AreEqual(otherHidden, IsHidden(ghosts[1]), $"{shown}: another's ghost");
        }

        /// <summary>The body isn't drawn, and the answer the chat bubbles read agrees.</summary>
        private static bool IsHidden(GhostHideAbility ghost)
        {
            bool hidden = GhostHideAbility.IsHidden(ghost.transform);
            Renderer renderer = ghost.GetComponentInChildren<Renderer>();
            Assert.AreEqual(hidden, RendererHiding.IsHidden(renderer, RendererHiding.Reason.GhostHidden));
            Assert.AreEqual(hidden, renderer.forceRenderingOff);
            return hidden;
        }
    }
}
