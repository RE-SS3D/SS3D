using System;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The trunk at one moment of a get-up (<see cref="GetUpPoser"/>). The pitches are from standing, positive forward: 90 lies on
    /// the belly, -90 on the back.
    /// </summary>
    [Serializable]
    public struct GetUpTrunkKey
    {
        [Tooltip("Seconds after the get-up starts.")]
        public float Time;
        [Tooltip("The hips' height over the floor, metres, on a body of standard height.")]
        public float Height;
        [Tooltip("How far the hips have come from where the body lay (0) to where it will stand (1).")]
        public float Travel;
        [Tooltip("The hips' pitch, degrees.")]
        public float Hips;
        [Tooltip("The chest's pitch, degrees; the spine bends between the hips' and this.")]
        public float Chest;
        [Tooltip("The head's pitch, degrees.")]
        public float Head;
        [Tooltip("The trunk's turn toward the side the leading foot is on, degrees.")]
        public float Turn;
        [Tooltip("The trunk's lean toward the side the leading foot is on, degrees.")]
        public float Lean;

        public GetUpTrunkKey(float time, float height, float travel, float hips, float chest, float head, float turn = 0f, float lean = 0f)
        {
            Time = time;
            Height = height;
            Travel = travel;
            Hips = hips;
            Chest = chest;
            Head = head;
            Turn = turn;
            Lean = lean;
        }
    }

    /// <summary>
    /// How a body gets up from the floor. Only the poses on the way are here: a get-up starts from the pose the body lies in and
    /// ends in the stance it stands in, whatever they are.
    /// </summary>
    [Serializable]
    public sealed class GetUpSettings
    {
        [Tooltip("From the belly, after the hand-keyed Prone_GetUp take: the hips rise over the knees with the chest low, the leading "
            + "foot steps up under the body, it stands.")]
        public GetUpTrunkKey[] FromBelly =
        {
            new(0.48f, 0.245f, 0f, 96f, 108f, 33f),
            new(0.92f, 0.385f, 0.04f, 95f, 114f, 37f, -3f, -1f),
            new(1.18f, 0.4f, 0.2f, 76f, 106f, 40f, -10f, -6f),
            new(1.4f, 0.42f, 0.45f, 56f, 82f, 40f, -14f, -5f),
            new(1.8f, 0.62f, 0.82f, 24f, 41f, 22f, -8f, -1f),
        };

        [Tooltip("From the back: the body sits up on one hand, draws its feet in, rocks forward over them and stands.")]
        public GetUpTrunkKey[] FromBack =
        {
            new(0.42f, 0.12f, 0f, -66f, -46f, -14f, -6f, -4f),
            new(0.88f, 0.14f, 0.06f, -12f, 12f, 6f, -12f, -6f),
            new(1.28f, 0.3f, 0.5f, 26f, 48f, 18f, -6f, -2f),
            new(1.68f, 0.54f, 0.82f, 28f, 42f, 12f, 0f, 0f),
        };

        [Tooltip("How far the get-up lifts a foot that steps, metres.")]
        public float FootLift = 0.07f;
        [Tooltip("How far it lifts a hand that moves along the floor, metres.")]
        public float HandLift = 0.05f;
        [Tooltip("The wrist's height over the floor with the palm on it, metres.")]
        public float WristHeight = 0.05f;
        [Tooltip("Knees and elbows stay this far over the floor, metres.")]
        public float JointClearance = 0.05f;
        [Tooltip("How far up the thigh from the knee a hand pushes off it, as a share of the thigh.")]
        [Range(0f, 0.6f)]
        public float HandUpThigh = 0.18f;
        [Tooltip("A knee or elbow swings round its limb over about this many seconds (a time constant), and no faster than the "
            + "speed below, degrees a second: however the body landed, no joint flips over.")]
        public float JointSwingSeconds = 0.05f;
        public float JointSwingSpeed = 420f;
        [Tooltip("Seconds for the limbs to come out of the twist they lay in.")]
        public float UntwistSeconds = 0.5f;
    }
}
