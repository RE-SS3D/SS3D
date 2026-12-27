using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;

namespace EditorTests
{
    /// <summary>The tremble of a body in withdrawal (<see cref="Tremor"/>), over the procedural Human's own pose.</summary>
    public sealed class TremorTests
    {
        private const float Frame = 1f / 60f;

        private ProceduralBodyProbe _probe;
        private Tremor _tremor;

        [SetUp]
        public void SetUp()
        {
            _probe = new ProceduralBodyProbe();
            _tremor = new Tremor(7);
            for (int i = 0; i < 300; i++)
            {
                _tremor.Step(0.6f, Frame);
            }
        }

        [TearDown]
        public void TearDown() => _probe.Dispose();

        [Test]
        public void TheHandsTremble_Smoothly_AndTheFeetStayPut()
        {
            float most = 0f;
            float roughest = 0f;
            float feet = 0f;
            Vector3 before = Vector3.zero;
            Watch(_ => default, rig =>
            {
                Vector3 hand = rig.ArmRight.End.position;
                Vector3 foot = rig.LegLeft.End.position;
                return () =>
                {
                    Vector3 off = rig.ArmRight.End.position - hand;
                    most = Mathf.Max(most, off.magnitude);
                    roughest = Mathf.Max(roughest, (off - before).magnitude);
                    feet = Mathf.Max(feet, (rig.LegLeft.End.position - foot).magnitude);
                    before = off;
                };
            });

            Assert.That(most, Is.InRange(0.015f, 0.08f));
            Assert.That(roughest, Is.LessThan(0.03f), "metres in a frame");
            Assert.That(feet, Is.LessThan(1e-4f));
        }

        [Test]
        public void ASecondHand_StaysOnTheGun([Values] bool isPistol)
        {
            Transform muzzle = null;
            float slip = 0f;
            Watch(_ => new ProceduralCombatState
            {
                Mode = HumanoidCombatMode.Ranged, PistolHold = isPistol, WieldsGun = true, Muzzle = muzzle, HasAimPoint = true,
                AimPoint = new Vector3(0f, 1.2f, 6f),
            }, rig =>
            {
                Vector3 held = Apart(rig);
                return () => slip = Mathf.Max(slip, (Apart(rig) - held).magnitude);
            }, body =>
            {
                muzzle = new GameObject("Muzzle").transform;
                muzzle.SetParent(body.Rig.HoldRight, false);
                muzzle.localPosition = new Vector3(0f, 0.05f, 0.4f);
            });

            Assert.That(slip, Is.LessThan(0.002f));
        }

        [Test]
        public void ItComesOff_AndLetsGo()
        {
            float left = 0f;
            _probe.Run(new ProceduralBodyProbe.Script
            {
                Name = "Tremor",
                Seconds = 1f,
                Observe = (_, body) =>
                {
                    Quaternion rest = body.Rig.ArmRight.End.rotation;
                    _tremor.Step(0.6f, Frame);
                    _tremor.Pose(body);
                    _tremor.Restore();
                    left = Mathf.Max(left, Quaternion.Angle(rest, body.Rig.ArmRight.End.rotation));
                },
            });
            Assert.That(left, Is.LessThan(0.05f));

            for (int i = 0; i < 60; i++)
            {
                _tremor.Step(0f, Frame);
            }

            Assert.That(_tremor.Strength, Is.Zero);
        }

        // Asks for a look at the bones before each frame's tremble, and takes it again with the tremble on.
        private void Watch(System.Func<float, ProceduralCombatState> combat, System.Func<ProceduralRig, System.Action> look,
            System.Action<ProceduralHumanoidAnimator> configure = null) => _probe.Run(new ProceduralBodyProbe.Script
        {
            Name = "Tremor",
            Seconds = 8f,
            Configure = configure,
            CombatAt = combat,
            Observe = (time, body) =>
            {
                // It has raised the gun by then.
                if (time < 1f)
                {
                    return;
                }

                System.Action after = look(body.Rig);
                _tremor.Step(0.6f, Frame);
                _tremor.Pose(body);
                after();
                _tremor.Restore();
            },
        });

        private static Vector3 Apart(ProceduralRig rig) =>
            Quaternion.Inverse(rig.ArmRight.End.rotation) * (rig.ArmLeft.End.position - rig.ArmRight.End.position);
    }
}
