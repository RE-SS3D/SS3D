using NUnit.Framework;
using SS3D.Interactions;
using SS3D.UI.MainHud.Components;

namespace EditorTests
{
    public class ZoneReticleModeTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void HarmShowsReticleWithoutLabel(bool holdsZoneTreatment)
        {
            ZoneReticleMode.Resolve(IntentType.Harm, holdsZoneTreatment, out bool visible, out bool showLabel);
            Assert.IsTrue(visible);
            Assert.IsFalse(showLabel);
        }

        [Test]
        public void HelpWithTreatmentShowsReticleAndLabel()
        {
            ZoneReticleMode.Resolve(IntentType.Help, true, out bool visible, out bool showLabel);
            Assert.IsTrue(visible);
            Assert.IsTrue(showLabel);
        }

        [Test]
        public void HelpWithoutTreatmentHidesReticle()
        {
            ZoneReticleMode.Resolve(IntentType.Help, false, out bool visible, out bool showLabel);
            Assert.IsFalse(visible);
            Assert.IsFalse(showLabel);
        }

        [Test]
        public void HarmWithoutAimingWeaponIsTheRedDot()
        {
            Assert.AreEqual(ZoneReticleLook.Hostile, ZoneReticleMode.ResolveLook(harm: true, wieldsAimingWeapon: false));
        }

        [Test]
        public void HarmWithAimingWeaponIsTheLightDot()
        {
            Assert.AreEqual(ZoneReticleLook.Aim, ZoneReticleMode.ResolveLook(harm: true, wieldsAimingWeapon: true));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void HelpKeepsTheBrackets(bool wieldsAimingWeapon)
        {
            Assert.AreEqual(ZoneReticleLook.Brackets, ZoneReticleMode.ResolveLook(harm: false, wieldsAimingWeapon));
        }

        [TestCase(ZoneReticleLook.Hostile, ZoneReticleColorMode.Hostile)]
        [TestCase(ZoneReticleLook.Aim, ZoneReticleColorMode.Aiming)]
        public void DotLooksTintByLookEvenWhileRecoveringOrInRange(ZoneReticleLook look, ZoneReticleColorMode expected)
        {
            ZoneReticleDriver driver = new();
            driver.SetLook(look);
            driver.SetVisible(true);
            driver.SetAimInput(UnityEngine.Vector2.zero, string.Empty, inRange: true);
            driver.SetRecoveryInput(0.25f, recovering: true);

            driver.Tick(out ZoneReticleFrame frame);

            Assert.AreEqual(expected, frame.Color);
            Assert.AreEqual(look, frame.Look);
            Assert.AreEqual(0.25f, frame.BracketReady01, 0.0001f, "Recovery still reaches the view, which shows it as dot size");
        }

        [TestCase(-1f, 0f)]
        [TestCase(0f, 1f)]
        [TestCase(0.5f, 0.25f)]
        [TestCase(1f, 0f)]
        public void HitPunchStartsFullAndEasesOutWithoutOvershoot(float hitT, float expected)
        {
            ZoneReticleFrame frame = new(
                visible: true,
                cursorScreen: UnityEngine.Vector2.zero,
                zoneLabel: string.Empty,
                color: ZoneReticleColorMode.Hostile,
                bracketReady01: 1f,
                hitT: hitT,
                shakeOffset: UnityEngine.Vector2.zero,
                look: ZoneReticleLook.Hostile);

            Assert.AreEqual(expected, frame.HitPunch01, 0.0001f);
        }

        [Test]
        public void ConnectHitStartsAPunchThatTheDriverReportsUntilItEnds()
        {
            ZoneReticleDriver driver = new();
            driver.SetLook(ZoneReticleLook.Hostile);
            driver.SetVisible(true);

            driver.Tick(out ZoneReticleFrame before);
            driver.NotifyConnectHit();
            driver.Tick(out ZoneReticleFrame during);

            Assert.Less(before.HitT, 0f);
            Assert.GreaterOrEqual(during.HitT, 0f);
            Assert.Greater(during.HitPunch01, 0f);
        }

        [Test]
        public void HidingTheReticleDropsALeftoverHitPunch()
        {
            ZoneReticleDriver driver = new();
            driver.SetVisible(true);
            driver.NotifyConnectHit();
            driver.SetVisible(false);
            driver.SetVisible(true);

            driver.Tick(out ZoneReticleFrame frame);

            Assert.Less(frame.HitT, 0f);
        }

        [Test]
        public void BracketsKeepTheRecoveryAndRangeColours()
        {
            ZoneReticleDriver driver = new();
            driver.SetLook(ZoneReticleLook.Brackets);
            driver.SetVisible(true);
            driver.SetAimInput(UnityEngine.Vector2.zero, "Chest", inRange: true);
            driver.Tick(out ZoneReticleFrame inRange);
            driver.SetRecoveryInput(0.5f, recovering: true);
            driver.Tick(out ZoneReticleFrame recovering);

            Assert.AreEqual(ZoneReticleColorMode.Valid, inRange.Color);
            Assert.AreEqual(ZoneReticleColorMode.Recharging, recovering.Color);
        }
    }
}
