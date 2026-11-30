using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The feet and legs on the gait's plan: each foot's pitch and ankle target (the heel's strike and lift, the roll onto
    /// the ball when out of reach), then two-bone leg IK with the knee's pole.
    /// </summary>
    internal sealed class LegPoser
    {
        private FootPose _leftPose;
        private FootPose _rightPose;

        /// <summary>Where the left ankle goes this frame.</summary>
        public Vector3 LeftAnkle => _leftPose.Ankle;

        public Vector3 RightAnkle => _rightPose.Ankle;

        /// <summary>The planted left leg is about to be out of reach (<see cref="GaitInput.LeftStretched"/>), as last solved.</summary>
        public bool LeftStretched => _leftPose.Stretched;

        public bool RightStretched => _rightPose.Stretched;

        /// <summary>Each foot's pitch and ankle target for this frame, before the pelvis is placed.</summary>
        public void PlaceFeet(ProceduralFrame frame, LimpModel limp)
        {
            ComputeFootPose(frame, limp, frame.Gait.Left, frame.Measure.Left, ref _leftPose);
            ComputeFootPose(frame, limp, frame.Gait.Right, frame.Measure.Right, ref _rightPose);
        }

        /// <summary>Moves one foot's target for this frame, after the feet are placed (an action's step).</summary>
        public void Nudge(bool left, Vector3 offset)
        {
            if (left)
            {
                _leftPose.Ground += offset;
                _leftPose.Ankle += offset;
            }
            else
            {
                _rightPose.Ground += offset;
                _rightPose.Ankle += offset;
            }
        }

        /// <summary>Bends the legs to the ankle targets, under the pelvis as placed.</summary>
        public void Solve(ProceduralFrame frame)
        {
            ProceduralRig rig = frame.Rig;
            SolveLeg(frame, rig.LegLeft, rig.ToesLeft, frame.Gait.Left, frame.Measure.Left, ref _leftPose);
            SolveLeg(frame, rig.LegRight, rig.ToesRight, frame.Gait.Right, frame.Measure.Right, ref _rightPose);
        }

        public void DrawDebug(ProceduralFrame frame)
        {
            DrawFoot(frame.Gait.Left, _leftPose, new Color(0.3f, 0.6f, 1f));
            DrawFoot(frame.Gait.Right, _rightPose, new Color(1f, 0.45f, 0.3f));
            DrawChain(frame.Rig.LegLeft, Color.green);
            DrawChain(frame.Rig.LegRight, Color.green);
        }

        private static void ComputeFootPose(ProceduralFrame frame, LimpModel limp, FootState foot, FootGeometry geometry, ref FootPose pose)
        {
            ProceduralBodySettings body = frame.Body;
            float runBlend = frame.Gait.RunBlend;
            float heelStrike = Mathf.Lerp(body.WalkHeelStrike, body.RunHeelStrike, runBlend);
            if (foot.IsSwinging && !pose.WasSwinging)
            {
                pose.LiftoffPitch = pose.Pitch;
            }

            pose.WasSwinging = foot.IsSwinging;
            float pitch;
            if (foot.IsSwinging)
            {
                float t = foot.SwingProgress;
                float strike = foot.IsGaitStep ? heelStrike * ProceduralMath.SmoothStep(0.55f, 1f, t) : 0f;
                pitch = Mathf.Lerp(pose.LiftoffPitch, 0f, ProceduralMath.SmoothStep(0f, 0.35f, t)) + strike;
            }
            else
            {
                float settle = foot.IsGaitStep ? 1f - ProceduralMath.SmoothStep(0f, body.HeelStrikeSettle, foot.PlantedTime) : 0f;
                pitch = heelStrike * settle;

                // Heel lifts as the foot trails the body (toe-off).
                Vector3 velocity = frame.Motion.Velocity;
                Vector3 behind = frame.Root.position - foot.Point;
                behind.y = 0f;
                float trailing = Vector3.Dot(behind, velocity.sqrMagnitude > 0.01f ? velocity.normalized : frame.Root.forward);
                float lift = Mathf.Max(0f, trailing - body.HeelLiftDeadZone) * body.HeelLiftPerMetre * frame.Blends.MoveBlend;
                pitch -= Mathf.Min(lift, body.MaxHeelLift);
                pitch += limp.FootPitch(frame, foot);
            }

            pose.Pitch = pitch;
            pose.Frame = Quaternion.FromToRotation(Vector3.up, foot.Normal) * Quaternion.Euler(0f, foot.Yaw, 0f);
            pose.Ground = foot.Point + (Vector3.up * (foot.Lift + limp.Hover(frame, foot)));
            pose.Ankle = geometry.AnkleAt(pose.Ground, pose.Frame, pitch);
        }

        private static void SolveLeg(ProceduralFrame frame, TwoBoneChain leg, Transform toes, FootState foot, FootGeometry geometry, ref FootPose pose)
        {
            ProceduralBodySettings body = frame.Body;
            ProceduralRig rig = frame.Rig;
            // A planted foot the leg cannot reach rolls onto its ball (heel up) until it can.
            float reach = leg.Length * body.MaxLegExtension;
            Vector3 thigh = leg.Upper.position;
            if (!foot.IsSwinging && pose.Pitch <= 0f && Vector3.Distance(thigh, pose.Ankle) > reach)
            {
                float low = pose.Pitch;
                float high = -body.MaxHeelLift;
                for (int i = 0; i < 10; i++)
                {
                    float mid = (low + high) * 0.5f;
                    if (Vector3.Distance(thigh, geometry.AnkleAt(pose.Ground, pose.Frame, mid)) > reach)
                    {
                        low = mid;
                    }
                    else
                    {
                        high = mid;
                    }
                }

                pose.Pitch = high;
                pose.Ankle = geometry.AnkleAt(pose.Ground, pose.Frame, high);
            }

            // A planted leg that will be out of reach even with the heel nearly full up asks the gait to step it.
            Vector3 ahead = frame.Motion.Velocity * body.StepAheadSeconds;
            pose.Stretched = !foot.IsSwinging
                && Vector3.Distance(thigh + ahead, geometry.AnkleAt(pose.Ground, pose.Frame, -body.MaxHeelLift * body.StretchHeelShare)) > reach;

            // Knee toward the foot's facing, eased toward the body's. Blended as angles: a vector slerp between
            // near-opposite directions is undefined and flips the knee. A swinging foot's knee leads it, toward the facing it
            // lands with, and the shin follows (the owner, 2026-11-29: in quick turns the lower legs did not follow the
            // knees); the lead grows and fades with the swing, so the knee does not jump as the foot lifts or lands.
            float footYaw = foot.IsSwinging
                ? Mathf.LerpAngle(foot.Yaw, foot.TargetYaw, body.KneeLead * Mathf.Sin(foot.SwingProgress * Mathf.PI))
                : foot.Yaw;
            float poleYaw = Mathf.LerpAngle(footYaw, frame.Root.eulerAngles.y, 0.3f);
            // Natural hip rotation: the knee turns out at most HipExternalRotation and in at most HipInternalRotation from
            // the way the pelvis faces (read from the thighs, so a bladed stance counts), never twisting across the body.
            Vector3 across = rig.LegRight.Upper.position - rig.LegLeft.Upper.position;
            across.y = 0f;
            if (across.sqrMagnitude > 1e-6f)
            {
                float pelvisYaw = Quaternion.LookRotation(Vector3.Cross(across, Vector3.up)).eulerAngles.y;
                float side = leg == rig.LegLeft ? -1f : 1f;
                float outward = Mathf.DeltaAngle(pelvisYaw, poleYaw) * side;
                poleYaw = pelvisYaw + (Mathf.Clamp(outward, -body.HipInternalRotation, body.HipExternalRotation) * side);
            }

            Vector3 pole = Quaternion.Euler(0f, poleYaw, 0f) * Vector3.forward;
            leg.Solve(pose.Ankle, pole);

            Quaternion pitchRotation = geometry.PitchRotation(pose.Frame, pose.Pitch);
            Quaternion toesFlat = pose.Frame * geometry.ToesRoot;
            leg.End.rotation = pitchRotation * pose.Frame * geometry.FootRoot;
            // Toes stay flat on the floor while the heel is up; with the toes lifted they ride the foot.
            toes.rotation = pose.Pitch < 0f ? toesFlat : pitchRotation * toesFlat;
        }

        private static void DrawFoot(FootState foot, FootPose pose, Color color)
        {
            ProceduralDebugLines.Circle(foot.PlantPoint + (foot.PlantNormal * 0.005f), foot.PlantNormal, 0.05f, foot.IsSwinging ? color * 0.5f : color);
            if (foot.IsSwinging)
            {
                ProceduralDebugLines.Circle(foot.TargetPoint + (foot.TargetNormal * 0.005f), foot.TargetNormal, 0.07f, Color.yellow);
                ProceduralDebugLines.Add(pose.Ground, foot.TargetPoint, Color.yellow * 0.8f);
            }

            ProceduralDebugLines.Cross(pose.Ankle, 0.025f, color);
        }

        private static void DrawChain(TwoBoneChain chain, Color color)
        {
            ProceduralDebugLines.Add(chain.Upper.position, chain.Lower.position, color);
            ProceduralDebugLines.Add(chain.Lower.position, chain.End.position, color);
        }

        /// <summary>This frame's foot placement (and the pitch carried into a swing at lift-off).</summary>
        private struct FootPose
        {
            public Vector3 Ground;
            public Quaternion Frame;
            public Vector3 Ankle;
            public float Pitch;
            public float LiftoffPitch;
            public bool WasSwinging;
            /// <summary>Planted and about to be out of reach: the gait steps it next frame.</summary>
            public bool Stretched;
        }
    }
}
