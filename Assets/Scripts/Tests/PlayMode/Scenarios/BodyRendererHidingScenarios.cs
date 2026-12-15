using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Rendering.URP;
using SS3D.Systems.Health;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a body's severed limb and the baked hair its style replaces stay hidden when FishNet shows the body's renderers
    // again (a host's range check, a respawn into view: SetRenderersVisible). SS3D hides through RendererHiding reasons
    // (forceRenderingOff), which FishNet never touches; a Renderer.enabled write it undoes (contributor-scale debt Phase D,
    // D-16 and D-18) · Not cheaper because: needs a spawned host body with FishNet's renderer cache and the real style and
    // severance paths
    [Category(TestCategories.Scenarios)]
    public class BodyRendererHidingScenarios : ScenarioFixture
    {
        [UnityTest]
        public IEnumerator SeveredLimbAndReplacedHair_StayHidden_WhenFishNetShowsTheBody()
        {
            ChangesRoom = true;
            yield return Hold(0.5f);
            // FishNet caches the renderers that are on at its first visibility pass on the host; in a round that pass comes
            // long before a limb goes.
            ShowAsFishNetDoes();
            Assert.IsTrue(Body.GetComponent<HumanHealthController>().TrySeverZone(BodyZone.LeftArm, true), "The left arm comes off");
            yield return Hold(0.3f);

            // The arm's own meshes, under its sleeve too, as the sleeve can come off.
            Renderer[] severed = Body.GetComponentsInChildren<AnatomyNode>(true)
                .Where(node => node.IsSevered)
                .SelectMany(node => node.GetComponentsInChildren<Renderer>(true))
                .Where(r => r.gameObject.activeInHierarchy)
                .Distinct()
                .ToArray();
            Assert.IsNotEmpty(severed, "The severance hides the arm");
            AssertHidden(severed, "the severed arm");
            Renderer[] bakedHair = BakedHair().ToArray();
            Assert.IsNotEmpty(bakedHair, "The body has the baked hair its style replaces");
            AssertHidden(bakedHair, "the baked hair");

            ShowAsFishNetDoes();
            // Undressed, nothing else hides the arm.
            foreach (Renderer renderer in severed)
                RendererHiding.Set(renderer, RendererHiding.Reason.CoveredByClothes, false);

            yield return null;
            AssertHidden(severed, "the severed arm, after FishNet showed the body and its sleeve came off");
            AssertHidden(bakedHair, "the baked hair, after FishNet showed the body");
        }

        /// <summary>The host's visibility pass, forced, on the body and each object in it with its own renderer cache (a limb).</summary>
        private void ShowAsFishNetDoes()
        {
            foreach (FishNet.Object.NetworkObject networkObject in Body.GetComponentsInChildren<FishNet.Object.NetworkObject>(true))
                networkObject.SetRenderersVisible(true, force: true);
        }

        private static bool Draws(Renderer r) => r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy;

        /// <summary>The meshes the style applier turns off: the baked hair, facial hair and eyebrows under "03 Hair".</summary>
        private IEnumerable<Renderer> BakedHair()
        {
            Transform group = Body.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "03 Hair");
            if (group == null)
                yield break;

            foreach (Transform child in group)
            {
                if (child.name is "Hair" or "Facial Hair" or "Eyebrows" && child.TryGetComponent(out Renderer renderer))
                    yield return renderer;
            }
        }

        private static void AssertHidden(IEnumerable<Renderer> renderers, string what)
        {
            Renderer drawn = renderers.FirstOrDefault(Draws);
            Assert.IsNull(drawn, $"{what}: {(drawn != null ? drawn.name : "")} draws");
        }
    }
}
