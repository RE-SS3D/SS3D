using System.Reflection;
using NUnit.Framework;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// Phase 4's ragdoll hand-off (decisions 29 and 38), on a procedural body stepped frame by frame over a floor: while ragdolled it
    /// shows the bones as the ragdoll leaves them, and recovering gets up from that pose and
    /// hands control back when the game does, or blends into lying while Downed.
    /// </summary>
    public class ProceduralRagdollTests
    {
        private const string HumanPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";
        private const string KeyPosesPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanKeyPoses.asset";
        private const string ActionsPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanActions.asset";
        private const float Dt = 1f / 60f;

        private GameObject _human;
        private GameObject _floor;
        private Vector3 _thighRest;

        [TearDown]
        public void TearDown()
        {
            if (_human != null)
            {
                Object.DestroyImmediate(_human);
            }

            if (_floor != null)
            {
                Object.DestroyImmediate(_floor);
            }
        }

        private ProceduralHumanoidAnimator CreateBody()
        {
            _floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            _floor.transform.localScale = Vector3.one * 10f;
            _human = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(HumanPath));
            // The body's own colliders would catch the floor probes (the viewer's copies have them off too).
            foreach (Collider collider in _human.GetComponentsInChildren<Collider>(true))
            {
                collider.enabled = false;
            }

            ProceduralHumanoidAnimator body = _human.AddComponent<ProceduralHumanoidAnimator>();
            // Nothing wakes in Edit Mode.
            typeof(ProceduralHumanoidAnimator).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(body, null);
            body.Configure(AssetDatabase.LoadAssetAtPath<HumanoidKeyPoseLibrary>(KeyPosesPath), AssetDatabase.LoadAssetAtPath<HumanoidActionLibrary>(ActionsPath));
            body.DebugDraw = false;
            Physics.SyncTransforms();
            Assert.IsNotNull(body.Rig, "The procedural rig was not built.");
            Step(body, ProceduralPresentation.Standing, 30);
            _thighRest = body.Rig.LegLeft.Upper.localPosition;
            return body;
        }

        private static void Step(ProceduralHumanoidAnimator body, ProceduralPresentation presentation, int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                body.BodyState = new ProceduralBodyState { Presentation = presentation };
                body.Tick(Dt);
            }
        }

        /// <summary>
        /// What a ragdoll leaves on the bones this frame: lying face down just over the floor (the body pitched forward onto its
        /// belly), a forearm swinging with <paramref name="frame"/>, and the left thigh's joint stretched 2 cm.
        /// </summary>
        private void PoseRagdoll(ProceduralRig rig, Transform root, int frame)
        {
            Quaternion lying = Quaternion.AngleAxis(90f, root.right) * root.rotation;
            rig.Hips.SetPositionAndRotation(root.position + (root.forward * 0.3f) + (Vector3.up * 0.12f), lying);
            rig.ArmRight.Lower.localRotation = Quaternion.Euler(0f, 0f, 20f + (frame * 3f));
            rig.LegLeft.Upper.localPosition = _thighRest + (Vector3.up * 0.02f);
        }

        private ProceduralHumanoidAnimator CollapseFor(int frames)
        {
            ProceduralHumanoidAnimator body = CreateBody();
            for (int i = 0; i < frames; i++)
            {
                PoseRagdoll(body.Rig, body.transform, i);
                Step(body, ProceduralPresentation.Collapsed, 1);
            }

            return body;
        }

        [Test]
        public void Ragdolled_ShowsTheBonesAsTheRagdollLeavesThem_AndCannotMove()
        {
            ProceduralHumanoidAnimator body = CreateBody();
            ProceduralRig rig = body.Rig;
            for (int i = 0; i < 10; i++)
            {
                PoseRagdoll(rig, body.transform, i);
                Vector3 hips = rig.Hips.position;
                Quaternion hipsRotation = rig.Hips.rotation;
                Quaternion forearm = rig.ArmRight.Lower.localRotation;
                Step(body, ProceduralPresentation.Collapsed, 1);

                Assert.AreEqual(ProceduralFloorPhase.Ragdolled, body.FloorPhase);
                Assert.IsFalse(body.BodyCanMove, "A ragdolled body let the controller move it.");
                Assert.That(Vector3.Distance(rig.Hips.position, hips), Is.LessThan(1e-4f), $"Frame {i}: the hips moved off the ragdoll's.");
                Assert.That(Quaternion.Angle(rig.Hips.rotation, hipsRotation), Is.LessThan(0.01f), $"Frame {i}: the hips turned off the ragdoll's.");
                Assert.That(Quaternion.Angle(rig.ArmRight.Lower.localRotation, forearm), Is.LessThan(0.01f), $"Frame {i}: the forearm was posed over.");
                Assert.That(Vector3.Distance(rig.LegLeft.Upper.localPosition, _thighRest + (Vector3.up * 0.02f)), Is.LessThan(1e-5f),
                    $"Frame {i}: the joint's stretch was put back to rest under the ragdoll.");
            }
        }

        /// <summary>Guards: the hips' shift of a blow stayed set under the ragdoll, and the camera went on leaving it out.</summary>
        [Test]
        public void Ragdolled_RightAfterABlowLands_NothingIsLeftOfTheBlow()
        {
            ProceduralHumanoidAnimator body = CreateBody();
            // As in the game, where a ragdoll's bones are only read.
            body.RunOverAnimator();
            body.Combat = new ProceduralCombatState
            {
                FollowsAim = true,
                Action = ProceduralAction.Swing,
                ActionSequence = 1,
                ActionWindup = MeleeWeaponProfile.Fists.WindupSeconds,
                HasActionTarget = true,
                ActionTarget = new Vector3(0.1f, 1.25f, 0.6f),
                Contact = new SwingContact(new Vector3(0.1f, 1.25f, 0.6f), StruckKind.Solid),
            };
            for (int i = 0; i < 120 && body.Blows.Kick < 0.5f; i++)
            {
                Step(body, ProceduralPresentation.Standing, 1);
            }

            Assert.That(body.Blows.Kick, Is.GreaterThanOrEqualTo(0.5f), "The blow never kicked.");
            Assert.That(body.Blows.HipShift.magnitude, Is.GreaterThan(0.001f), "The blow never moved the hips.");

            PoseRagdoll(body.Rig, body.transform, 0);
            Step(body, ProceduralPresentation.Collapsed, 1);
            Assert.AreEqual(ProceduralFloorPhase.Ragdolled, body.FloorPhase);
            Assert.AreEqual(Vector3.zero, body.Blows.HipShift, "The camera still leaves out a shift that is gone.");
            Assert.Zero(body.Blows.Kick);

            Step(body, ProceduralPresentation.Standing, 1);
            Assert.Zero(body.Blows.Kick, "The blow kicked again as the body got up.");
        }

        [Test]
        public void GettingUpFromARagdoll_StartsFromItsPose_AndHandsBackWhenTheGameDoes()
        {
            ProceduralHumanoidAnimator body = CollapseFor(10);
            ProceduralRig rig = body.Rig;
            Transform[] points = { rig.ArmLeft.End, rig.ArmRight.End, rig.LegLeft.End, rig.LegRight.End, rig.Head };
            Vector3[] before = new Vector3[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                before[i] = points[i].position;
            }

            Step(body, ProceduralPresentation.Standing, 1);
            Assert.AreEqual(ProceduralFloorPhase.GettingUp, body.FloorPhase);
            for (int i = 0; i < points.Length; i++)
            {
                // It sets off from rest: no jump off the ragdoll's pose.
                Assert.That(Vector3.Distance(points[i].position, before[i]), Is.LessThan(0.08f), $"{points[i].name} jumped off the ragdoll's pose.");
            }

            float elapsed = Dt;
            string getUp = null;
            while (!body.BodyCanMove && elapsed < 5f)
            {
                Step(body, ProceduralPresentation.Standing, 1);
                elapsed += Dt;
                getUp = body.GetUpName ?? getUp;
            }

            // Lying on its belly: it gets up from the belly, and control comes back when the game gives it.
            Assert.AreEqual(GetUpAnimation.FaceDown.StateName, getUp);
            float expected = GetUpAnimation.FaceDown.ControlBackSeconds;
            Assert.That(elapsed, Is.EqualTo(expected).Within(2.5f * Dt), "Control came back off the game's time.");
        }

        /// <summary>However the body landed, no joint snaps or flips on the way up, and nothing goes through the floor.</summary>
        [TestCase(90f, 0f)]
        [TestCase(80f, 25f)]
        [TestCase(80f, 80f)]
        [TestCase(-88f, 0f)]
        [TestCase(-82f, -20f)]
        public void GettingUp_MovesSmoothly_AndEndsInTheStance(float pitch, float roll)
        {
            ProceduralHumanoidAnimator body = CreateBody();
            ProceduralRig rig = body.Rig;
            Quaternion lying = body.transform.rotation * Quaternion.AngleAxis(pitch, Vector3.right) * Quaternion.AngleAxis(roll, Vector3.up);
            for (int i = 0; i < 5; i++)
            {
                rig.Hips.SetPositionAndRotation(body.transform.position + (Vector3.up * 0.15f), lying);
                Step(body, ProceduralPresentation.Collapsed, 1);
            }

            Transform[] points =
            {
                rig.Hips, rig.Head, rig.ArmLeft.Lower, rig.ArmRight.Lower, rig.ArmLeft.End, rig.ArmRight.End,
                rig.LegLeft.Lower, rig.LegRight.Lower, rig.LegLeft.End, rig.LegRight.End,
            };
            Vector3[] last = System.Array.ConvertAll(points, point => point.position);
            Quaternion[] lastTurn = System.Array.ConvertAll(points, point => point.rotation);
            int frames = Mathf.CeilToInt(GetUpAnimation.For(pitch > 0f).TotalSeconds / Dt) + 1;
            for (int f = 0; f < frames; f++)
            {
                Step(body, ProceduralPresentation.Standing, 1);
                for (int i = 0; i < points.Length; i++)
                {
                    string where = $"{points[i].name} at {f * Dt:F2} s";
                    Assert.That(Vector3.Distance(points[i].position, last[i]) / Dt, Is.LessThan(5f), $"{where} snapped.");
                    Assert.That(Quaternion.Angle(points[i].rotation, lastTurn[i]) / Dt, Is.LessThan(1000f), $"{where} flipped.");
                    // Past the first moments: a pose the test lays down may start a little under it.
                    if (f * Dt > GetUpAnimation.BlendInSeconds)
                    {
                        Assert.That(points[i].position.y, Is.GreaterThan(0f), $"{where} went through the floor.");
                    }

                    last[i] = points[i].position;
                    lastTurn[i] = points[i].rotation;
                }
            }

            Assert.AreEqual(ProceduralFloorPhase.None, body.FloorPhase);
        }

        [Test]
        public void TheRagdollsStretch_EasesOutOverTheBlend()
        {
            ProceduralHumanoidAnimator body = CollapseFor(5);
            Transform thigh = body.Rig.LegLeft.Upper;

            // Half way through the 0.5 s blend, half the stretch is left; at its end, none.
            Step(body, ProceduralPresentation.Standing, 15);
            Assert.That(Vector3.Distance(thigh.localPosition, _thighRest), Is.EqualTo(0.01f).Within(0.002f));
            Step(body, ProceduralPresentation.Standing, 17);
            Assert.That(Vector3.Distance(thigh.localPosition, _thighRest), Is.LessThan(0.001f));
        }

        [Test]
        public void RecoveringWhileDowned_BlendsIntoLying_WithoutGettingUp()
        {
            ProceduralHumanoidAnimator body = CollapseFor(10);
            for (int i = 0; i < 45 && body.FloorPhase != ProceduralFloorPhase.Lying; i++)
            {
                Step(body, ProceduralPresentation.Downed, 1);
                Assert.AreNotEqual(ProceduralFloorPhase.GettingUp, body.FloorPhase, "A Downed body got up.");
            }

            Assert.AreEqual(ProceduralFloorPhase.Lying, body.FloorPhase);
        }
    }
}
