using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Gets a body up off the floor with no clip. The trunk moves on one curve from the pose the body lies in, through
    /// <see cref="GetUpSettings"/>' keys, into the stance the layers under it pose this frame. The hands and feet go from
    /// spot to spot (<see cref="GetUpPlan"/>): a palm stays on the floor while it pushes and a foot stays where it is put, the
    /// arms and legs bending to them. Both ends are live, so the start plays on the motion the body fell with and the end is
    /// whatever stance, walk or aim the body has by then.
    /// </summary>
    internal sealed class GetUpPoser
    {
        private const int Trunk = 5;
        private const int LeftArm = 0;
        private const int RightArm = 1;
        private const int LeftLeg = 2;
        private const int RightLeg = 3;

        /// <summary>The heel's lift with the ball of the foot on the floor behind a kneeling body, degrees.</summary>
        private const float KneelHeelLift = 70f;

        private readonly GetUpPlan _plan = new();
        private readonly GetUpLimbPose[] _startLimbs = new GetUpLimbPose[4];
        private readonly GetUpLimbPose[] _standLimbs = new GetUpLimbPose[4];
        private readonly Quaternion[] _startTrunk = new Quaternion[Trunk];
        private readonly Quaternion[] _standTrunk = new Quaternion[Trunk];
        private readonly Transform[] _trunk = new Transform[Trunk];
        /// <summary>The floor's height where each hand and foot lay, root space.</summary>
        private readonly float[] _floors = new float[4];
        private readonly bool[] _holds = new bool[2];
        /// <summary>The way each limb's knee or elbow points off it, root space, as last posed.</summary>
        private readonly Vector3[] _bends = new Vector3[4];
        private float _lastSeconds;
        private float _step;
        private Quaternion[] _stand;
        private Quaternion[][] _flatFingers;

        private float[] _times;
        private float[] _values;
        private Quaternion[] _turns;
        private int _count;

        /// <summary>Lays out the get-up from the pose the bones hold, the root already where the body will stand.</summary>
        public void Begin(ProceduralFrame frame, bool facingDown)
        {
            ProceduralRig rig = frame.Rig;
            _lastSeconds = 0f;
            System.Array.Clear(_bends, 0, _bends.Length);
            _holds[LeftArm] = HoldsSomething(rig.HoldLeft);
            _holds[RightArm] = HoldsSomething(rig.HoldRight);
            _plan.Decide(frame, facingDown, _holds[LeftArm], _holds[RightArm]);
            for (int i = 0; i < _floors.Length; i++)
            {
                _floors[i] = GetUpPlan.OnFloor(frame, rig.ToRootSpace(Chain(rig, i).End.position)).y;
            }

            _trunk[0] = rig.Hips;
            _trunk[1] = rig.Spine;
            _trunk[2] = rig.Chest;
            _trunk[3] = rig.Neck;
            _trunk[4] = rig.Head;
            _flatFingers ??= new[] { FlatFingers(rig, rig.GripFingersLeft), FlatFingers(rig, rig.GripFingersRight) };
        }

        /// <summary>
        /// Poses the body <paramref name="seconds"/> into the get-up, over the stance the bones hold: from
        /// <paramref name="start"/> (local rotations) and its hips in root space, the pose it lay in.
        /// </summary>
        public void Pose(ProceduralFrame frame, float seconds, Quaternion[] start, Vector3 startHips, Quaternion startHipsRotation)
        {
            ProceduralRig rig = frame.Rig;
            GetUpSettings settings = frame.Body.GetUp;
            Transform[] whole = frame.Bones.Whole;
            _step = Mathf.Max(0f, seconds - _lastSeconds);
            _lastSeconds = seconds;
            float time = Mathf.Min(seconds * _plan.Rate, _plan.End);

            if (_stand == null || _stand.Length != whole.Length)
            {
                _stand = new Quaternion[whole.Length];
            }

            for (int b = 0; b < whole.Length; b++)
            {
                _stand[b] = whole[b].localRotation;
            }

            Vector3 standHips = rig.ToRootSpace(rig.Hips.position);
            Read(rig, _standTrunk, _standLimbs);

            for (int b = 0; b < whole.Length; b++)
            {
                whole[b].localRotation = start[b];
            }

            rig.Hips.SetPositionAndRotation(ToWorld(rig, startHips), rig.Root.rotation * startHipsRotation);
            Read(rig, _startTrunk, _startLimbs);

            // The shoulders, the fingers and the limbs' own twist ease out of how they lay.
            float untwist = GetUpCurve.Reach(0f, settings.UntwistSeconds, time);
            for (int i = 0; i < _startLimbs.Length; i++)
            {
                // A hand or foot that came to lie in the floor rises out of it, without waiting for its first move.
                float sunk = _floors[i] + (settings.JointClearance * rig.BodyScale) - _startLimbs[i].Position.y;
                _startLimbs[i].Position.y += Mathf.Max(0f, sunk) * untwist;
            }

            for (int b = 0; b < whole.Length; b++)
            {
                whole[b].localRotation = Quaternion.Slerp(start[b], _stand[b], untwist);
            }

            PoseTrunk(rig, settings, time, startHips, standHips);
            PoseLeg(frame, LeftLeg, time, untwist);
            PoseLeg(frame, RightLeg, time, untwist);
            PoseArm(frame, LeftArm, time, untwist);
            PoseArm(frame, RightArm, time, untwist);
        }

        private static bool HoldsSomething(Transform hold) => hold != null && hold.GetComponentInChildren<Renderer>() != null;

        private static Vector3 ToWorld(ProceduralRig rig, Vector3 rootPoint) => rig.Root.position + (rig.Root.rotation * rootPoint);

        private static TwoBoneChain Chain(ProceduralRig rig, int limb) => limb switch
        {
            LeftArm => rig.ArmLeft,
            RightArm => rig.ArmRight,
            LeftLeg => rig.LegLeft,
            _ => rig.LegRight,
        };

        private static Quaternion[] FlatFingers(ProceduralRig rig, Transform[][] fingers)
        {
            if (fingers == null)
            {
                return System.Array.Empty<Quaternion>();
            }

            Quaternion[] flat = new Quaternion[fingers.Length * HumanoidBoneNames.FingerJoints];
            for (int i = 0; i < flat.Length; i++)
            {
                flat[i] = rig.RestLocalRotation(fingers[i / HumanoidBoneNames.FingerJoints][i % HumanoidBoneNames.FingerJoints]);
            }

            return flat;
        }

        private void Read(ProceduralRig rig, Quaternion[] trunk, GetUpLimbPose[] limbs)
        {
            for (int i = 0; i < Trunk; i++)
            {
                trunk[i] = rig.ToRootSpace(_trunk[i].rotation);
            }

            for (int i = 0; i < limbs.Length; i++)
            {
                TwoBoneChain chain = Chain(rig, i);
                Vector3 upper = rig.ToRootSpace(chain.Upper.position);
                Vector3 joint = rig.ToRootSpace(chain.Lower.position);
                Vector3 end = rig.ToRootSpace(chain.End.position);
                Vector3 bend = Vector3.ProjectOnPlane(joint - upper, end - upper);
                if (bend.sqrMagnitude < 1e-5f)
                {
                    // Straight: the way the hinge would bend it.
                    bend = Vector3.Cross(end - upper, Quaternion.Inverse(rig.Root.rotation) * chain.HingeWorld);
                }

                limbs[i] = new GetUpLimbPose
                {
                    Position = end,
                    Rotation = rig.ToRootSpace(chain.End.rotation),
                    Pole = bend.normalized,
                    Toes = i < LeftLeg ? Quaternion.identity : rig.ToRootSpace((i == LeftLeg ? rig.ToesLeft : rig.ToesRight).rotation),
                };
            }
        }

        private void PoseTrunk(ProceduralRig rig, GetUpSettings settings, float time, Vector3 startHips, Vector3 standHips)
        {
            GetUpTrunkKey[] keys = _plan.FromBelly ? settings.FromBelly : settings.FromBack;
            FillTimes(keys);
            float scale = rig.BodyScale;
            Vector3 lay = _plan.Lay;

            for (int k = 0; k < keys.Length; k++)
            {
                _values[k + 1] = keys[k].Travel;
            }

            _values[0] = 0f;
            _values[_count - 1] = 1f;
            float travel = GetUpCurve.Value(_times, _values, _count, time);
            for (int k = 0; k < keys.Length; k++)
            {
                _values[k + 1] = (keys[k].Height * scale) + (lay.y * (1f - keys[k].Travel));
            }

            _values[0] = startHips.y;
            _values[_count - 1] = standHips.y;
            float height = GetUpCurve.Value(_times, _values, _count, time);
            Vector3 hips = Vector3.Lerp(startHips, standHips, travel);
            hips.y = height;

            Quaternion hipsTurn = TrunkTurn(keys, time, 0, key => key.Hips);
            Quaternion chestTurn = TrunkTurn(keys, time, 2, key => key.Chest);
            Quaternion headTurn = TrunkTurn(keys, time, 4, key => key.Head);
            // The start's own bend of the spine and neck fades out as the keys take over.
            float own = 1f - GetUpCurve.Reach(0f, _times[1], time);
            Quaternion spineTurn = Quaternion.Slerp(Quaternion.Slerp(hipsTurn, chestTurn, 0.5f), StartTurn(1), own);
            Quaternion neckTurn = Quaternion.Slerp(Quaternion.Slerp(chestTurn, headTurn, 0.5f), StartTurn(3), own);

            Quaternion root = rig.Root.rotation;
            rig.Hips.SetPositionAndRotation(ToWorld(rig, hips), root * hipsTurn * _standTrunk[0]);
            rig.Spine.rotation = root * spineTurn * _standTrunk[1];
            rig.Chest.rotation = root * chestTurn * _standTrunk[2];
            rig.Neck.rotation = root * neckTurn * _standTrunk[3];
            rig.Head.rotation = root * headTurn * _standTrunk[4];
        }

        private void FillTimes(GetUpTrunkKey[] keys)
        {
            _count = keys.Length + 2;
            if (_times == null || _times.Length < _count)
            {
                _times = new float[_count];
                _values = new float[_count];
                _turns = new Quaternion[_count];
            }

            _times[0] = 0f;
            for (int k = 0; k < keys.Length; k++)
            {
                _times[k + 1] = keys[k].Time;
            }

            _times[_count - 1] = _plan.End;
        }

        /// <summary>A trunk bone's turn away from the stance as the body lay.</summary>
        private Quaternion StartTurn(int bone) => _startTrunk[bone] * Quaternion.Inverse(_standTrunk[bone]);

        /// <summary>A trunk bone's turn away from the stance, root space: as it lay at the start, none at the end.</summary>
        private Quaternion TrunkTurn(GetUpTrunkKey[] keys, float time, int bone, System.Func<GetUpTrunkKey, float> pitch)
        {
            float side = _plan.LeftLeads ? -1f : 1f;
            _turns[0] = StartTurn(bone);
            for (int k = 0; k < keys.Length; k++)
            {
                _turns[k + 1] = Quaternion.AngleAxis(keys[k].Turn * side, Vector3.up)
                    * Quaternion.AngleAxis(-keys[k].Lean * side, Vector3.forward)
                    * Quaternion.AngleAxis(pitch(keys[k]), Vector3.right);
            }

            _turns[_count - 1] = Quaternion.identity;
            return GetUpCurve.Rotation(_times, _turns, _count, time);
        }

        private void PoseLeg(ProceduralFrame frame, int limb, float time, float untwist)
        {
            ProceduralRig rig = frame.Rig;
            GetUpSettings settings = frame.Body.GetUp;
            bool left = limb == LeftLeg;
            bool leads = left == _plan.LeftLeads;
            GetUpLimbPose foot = _startLimbs[limb];
            if (_plan.FromBelly)
            {
                GetUpLimbPose kneel = Kneel(frame, left);
                new GetUpMove(leads ? 0.36f : 0.44f, leads ? 0.9f : 1f, 0.02f).Carry(ref foot, kneel, time);
                new GetUpMove(leads ? 0.98f : 1.46f, leads ? 1.44f : 2f, settings.FootLift).Carry(ref foot, _standLimbs[limb], time);
            }
            else
            {
                // The knees stay up while the legs point along the floor, where the stance's way forward is no way to bend.
                GetUpLimbPose stand = _standLimbs[limb];
                stand.Pole += Vector3.up * (1.5f * (1f - GetUpCurve.Reach(0.9f, _plan.End, time)));
                new GetUpMove(leads ? 0.06f : 0.2f, leads ? 0.66f : 0.84f, settings.FootLift).Carry(ref foot, stand, time);
            }

            Solve(rig, settings, limb, foot, untwist);
            (left ? rig.ToesLeft : rig.ToesRight).rotation = rig.Root.rotation * foot.Toes;
        }

        /// <summary>The ball of the foot on the floor behind a body on its hands and knees, the heel up.</summary>
        private GetUpLimbPose Kneel(ProceduralFrame frame, bool left)
        {
            FootGeometry geometry = left ? frame.Measure.Left : frame.Measure.Right;
            Quaternion ahead = Quaternion.identity;
            return new GetUpLimbPose
            {
                Position = geometry.AnkleAt(left ? _plan.KneelLeft : _plan.KneelRight, ahead, -KneelHeelLift),
                Rotation = geometry.PitchRotation(ahead, -KneelHeelLift) * geometry.FootRoot,
                Toes = geometry.ToesRoot,
                Pole = new Vector3(left ? -0.12f : 0.12f, -0.6f, 1f).normalized,
            };
        }

        private void PoseArm(ProceduralFrame frame, int limb, float time, float untwist)
        {
            ProceduralRig rig = frame.Rig;
            GetUpSettings settings = frame.Body.GetUp;
            bool left = limb == LeftArm;
            float side = left ? -1f : 1f;
            bool leads = left == _plan.LeftLeads;
            GetUpLimbPose hand = _startLimbs[limb];
            float down;
            float let;
            if (_plan.FromBelly)
            {
                down = leads ? 0.4f : 0.46f;
                let = leads ? 1.16f : 1.36f;
                new GetUpMove(leads ? 0f : 0.05f, down, settings.HandLift).Carry(ref hand, OnFloor(frame, left), time);
                if (leads)
                {
                    new GetUpMove(let, 1.56f, 0f).Carry(ref hand, OnThigh(frame, left), time);
                }
            }
            else if (!leads)
            {
                down = 0.5f;
                let = 0.98f;
                new GetUpMove(0.04f, down, settings.HandLift).Carry(ref hand, OnFloor(frame, left), time);
                new GetUpMove(let, 1.5f, new Vector3(side * 0.14f, 0.04f, 0f)).Carry(ref hand, OnThigh(frame, left), time);
            }
            else
            {
                down = let = 0f;
                new GetUpMove(0.08f, 0.88f, new Vector3(side * 0.26f, 0f, 0f)).Carry(ref hand, SwungForward(frame, left), time);
                new GetUpMove(0.84f, 1.4f, 0f).Carry(ref hand, OnThigh(frame, left), time);
            }

            TwoBoneChain arm = Chain(rig, limb);
            Solve(rig, settings, limb, hand, untwist);
            float palm = let > down ? GetUpCurve.Reach(down - 0.2f, down, time) * (1f - GetUpCurve.Reach(let, let + 0.25f, time)) : 0f;
            FlattenFingers(frame, left, palm);
            HangBack(frame, arm, GetUpCurve.Reach(_plan.FromBelly && !leads ? let : 1.6f, _plan.End, time));
        }

        /// <summary>The palm on the floor where the body pushes, the elbow bending back.</summary>
        private GetUpLimbPose OnFloor(ProceduralFrame frame, bool left)
        {
            ProceduralRig rig = frame.Rig;
            float side = left ? -1f : 1f;
            // Round something held, the hand rests on its knuckles.
            float wrist = frame.Body.GetUp.WristHeight * rig.BodyScale * (_holds[left ? LeftArm : RightArm] ? 1.8f : 1f);
            Vector3 fingers = _plan.FromBelly ? new Vector3(side * 0.25f, 0f, 1f) : new Vector3(side, 0f, -0.35f);
            return new GetUpLimbPose
            {
                Position = (left ? _plan.PalmLeft : _plan.PalmRight) + (Vector3.up * wrist),
                Rotation = HandTurn(rig, left, fingers.normalized, Vector3.down),
                Toes = Quaternion.identity,
                Pole = (_plan.FromBelly ? new Vector3(side * 0.8f, 0.15f, -1f) : new Vector3(side * 0.5f, 0.1f, -1f)).normalized,
            };
        }

        /// <summary>The free arm thrown forward to carry the trunk up and over the feet.</summary>
        private GetUpLimbPose SwungForward(ProceduralFrame frame, bool left)
        {
            float side = left ? -1f : 1f;
            Vector3 shoulder = frame.Rig.ToRootSpace(Chain(frame.Rig, left ? LeftArm : RightArm).Upper.position);
            return new GetUpLimbPose
            {
                Position = shoulder + (new Vector3(side * 0.02f, -0.06f, 0.36f) * frame.Rig.BodyScale),
                Rotation = HandTurn(frame.Rig, left, new Vector3(0f, -0.1f, 1f).normalized, new Vector3(-side * 0.5f, -1f, 0f).normalized),
                Toes = Quaternion.identity,
                Pole = new Vector3(side * 0.8f, -1f, 0f).normalized,
            };
        }

        /// <summary>The hand on its own thigh above the knee, pushing the body up.</summary>
        private GetUpLimbPose OnThigh(ProceduralFrame frame, bool left)
        {
            ProceduralRig rig = frame.Rig;
            TwoBoneChain leg = left ? rig.LegLeft : rig.LegRight;
            float side = left ? -1f : 1f;
            Vector3 hip = rig.ToRootSpace(leg.Upper.position);
            Vector3 knee = rig.ToRootSpace(leg.Lower.position);
            Vector3 along = (knee - hip).normalized;
            Vector3 top = Vector3.ProjectOnPlane(new Vector3(side * 0.25f, 1f, 0.6f), along).normalized;
            return new GetUpLimbPose
            {
                Position = Vector3.Lerp(knee, hip, frame.Body.GetUp.HandUpThigh) + (top * (0.085f * rig.BodyScale)),
                Rotation = HandTurn(rig, left, (along + new Vector3(-side * 0.25f, 0f, 0f)).normalized, -top),
                Toes = Quaternion.identity,
                Pole = new Vector3(side, 0f, -0.45f).normalized,
            };
        }

        /// <summary>The hand's root-space rotation with its fingers and palm facing these root-space ways.</summary>
        private static Quaternion HandTurn(ProceduralRig rig, bool left, Vector3 fingers, Vector3 palm)
        {
            Transform hand = left ? rig.ArmLeft.End : rig.ArmRight.End;
            HandAxes axes = left ? rig.HandAxesLeft : rig.HandAxesRight;
            Quaternion root = rig.Root.rotation;
            return axes.IsValid ? rig.ToRootSpace(axes.TurnToward(hand, root * fingers, root * palm) * hand.rotation) : rig.ToRootSpace(hand.rotation);
        }

        private void Solve(ProceduralRig rig, GetUpSettings settings, int limb, in GetUpLimbPose pose, float untwist)
        {
            TwoBoneChain chain = Chain(rig, limb);
            float side = limb is LeftArm or LeftLeg ? -1f : 1f;
            Quaternion upper = chain.Upper.localRotation;
            Quaternion lower = chain.Lower.localRotation;
            Quaternion root = rig.Root.rotation;
            Vector3 target = ToWorld(rig, pose.Position);
            if (limb < LeftLeg)
            {
                target = SoftReach(chain, target);
            }

            float floor = rig.Root.position.y + (settings.JointClearance * rig.BodyScale);
            Vector3 last = root * (_bends[limb] == Vector3.zero ? _startLimbs[limb].Pole : _bends[limb]);
            Vector3 pole = ClearOfFloor(chain, target, root * pose.Pole, floor, last + (root * new Vector3(0.35f * side, 0f, 0f)));
            pole = SwingBend(settings, limb, target - chain.Upper.position, last, pole, root);
            chain.Solve(target, pole);
            if (untwist < 1f)
            {
                chain.Upper.localRotation = Quaternion.Slerp(upper, chain.Upper.localRotation, untwist);
                chain.Lower.localRotation = Quaternion.Slerp(lower, chain.Lower.localRotation, untwist);
                // Between the two poses the end strays off its spot: put it back without turning the limb.
                chain.Shift(target);
            }

            chain.End.rotation = root * pose.Rotation;
        }

        /// <summary>The bend carried from the <paramref name="last"/> frame's toward <paramref name="pole"/>, round the limb.</summary>
        private Vector3 SwingBend(GetUpSettings settings, int limb, Vector3 along, Vector3 last, Vector3 pole, Quaternion root)
        {
            Vector3 wanted = Vector3.ProjectOnPlane(pole, along);
            last = Vector3.ProjectOnPlane(last, along);
            if (last.sqrMagnitude > 1e-6f && wanted.sqrMagnitude > 1e-8f)
            {
                float turn = Vector3.SignedAngle(last, wanted, along);
                float most = settings.JointSwingSpeed * _step;
                turn *= 1f - Mathf.Exp(-_step / Mathf.Max(1e-3f, settings.JointSwingSeconds));
                wanted = Quaternion.AngleAxis(Mathf.Clamp(turn, -most, most), along) * last;
            }

            wanted.Normalize();
            _bends[limb] = Quaternion.Inverse(root) * wanted;
            return wanted;
        }

        /// <summary>
        /// A target near the end of the arm's reach drawn in, more the farther it is, so the elbow eases straight instead of
        /// snapping there.
        /// </summary>
        private static Vector3 SoftReach(TwoBoneChain chain, Vector3 target)
        {
            const float From = 0.86f;
            Vector3 shoulder = chain.Upper.position;
            Vector3 reach = target - shoulder;
            float distance = reach.magnitude;
            float soft = chain.Length * From;
            if (distance <= soft)
            {
                return target;
            }

            float left = chain.Length * (0.99f - From);
            return shoulder + (reach * ((soft + (left * (1f - Mathf.Exp((soft - distance) / left)))) / distance));
        }

        /// <summary>
        /// The pole turned up about the limb, on the side <paramref name="near"/> points to, as far as it takes to keep the knee
        /// or elbow over the floor: a knee drawn up under a body lying low goes out to the side it is already on.
        /// </summary>
        private static Vector3 ClearOfFloor(TwoBoneChain chain, Vector3 target, Vector3 pole, float floor, Vector3 near)
        {
            Vector3 upper = chain.Upper.position;
            Vector3 joint = chain.JointFor(upper, target, pole);
            Vector3 along = (target - upper).normalized;
            Vector3 centre = upper + (along * Vector3.Dot(joint - upper, along));
            Vector3 bend = joint - centre;
            float radius = bend.magnitude;
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, along);
            float rise = up.magnitude;
            if (radius < 1e-4f || rise < 1e-3f)
            {
                return pole;
            }

            up /= rise;
            Vector3 across = Vector3.Cross(up, along);
            float own = Vector3.Dot(bend / radius, up);
            float raised = Mathf.Clamp(SoftMax(own, (floor - centre.y) / (radius * rise)), -1f, 1f);
            if (raised <= own + 1e-4f)
            {
                return pole;
            }

            float toward = Vector3.Dot(near, across);
            return (up * raised) + (across * (Mathf.Sqrt(1f - (raised * raised)) * (toward < 0f ? -1f : 1f)));
        }

        /// <summary>The larger of the two, rounded where they cross, so a joint nears the floor and leaves it without a jolt.</summary>
        private static float SoftMax(float a, float b)
        {
            const float Round = 0.6f;
            float near = Mathf.Max(0f, Round - Mathf.Abs(a - b)) / Round;
            return Mathf.Max(a, b) + (near * near * Round * 0.25f);
        }

        private void FlattenFingers(ProceduralFrame frame, bool left, float weight)
        {
            Transform[][] fingers = left ? frame.Rig.GripFingersLeft : frame.Rig.GripFingersRight;
            if (weight <= 0f || !frame.Fingers || fingers == null || _holds[left ? LeftArm : RightArm])
            {
                return;
            }

            Quaternion[] flat = _flatFingers[left ? LeftArm : RightArm];
            for (int i = 0; i < flat.Length; i++)
            {
                Transform joint = fingers[i / HumanoidBoneNames.FingerJoints][i % HumanoidBoneNames.FingerJoints];
                joint.localRotation = Quaternion.Slerp(joint.localRotation, flat[i], weight);
            }
        }

        /// <summary>The arm lets go and swings back to how the stance holds it.</summary>
        private void HangBack(ProceduralFrame frame, TwoBoneChain arm, float weight)
        {
            if (weight <= 0f)
            {
                return;
            }

            Transform[] whole = frame.Bones.Whole;
            for (int b = 0; b < whole.Length; b++)
            {
                if (whole[b] == arm.Upper || whole[b] == arm.Lower || whole[b] == arm.End)
                {
                    whole[b].localRotation = Quaternion.Slerp(whole[b].localRotation, _stand[b], weight);
                }
            }
        }
    }
}
