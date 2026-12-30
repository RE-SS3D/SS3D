using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>How a belt runs through its tile. Every belt lets out the way it faces.</summary>
    public enum ConveyorBend : byte
    {
        /// <summary>In from behind.</summary>
        Straight = 0,

        /// <summary>In from its left.</summary>
        FromLeft = 1,

        /// <summary>In from its right.</summary>
        FromRight = 2,
    }

    /// <summary>A belt's looks: its bend and which of its ends another belt carries on from.</summary>
    public readonly struct ConveyorShape : System.IEquatable<ConveyorShape>
    {
        public readonly ConveyorBend Bend;

        /// <summary>A belt feeds it, so the belt runs on over that edge instead of rolling under.</summary>
        public readonly bool Fed;

        /// <summary>It feeds a belt.</summary>
        public readonly bool Feeds;

        public ConveyorShape(ConveyorBend bend, bool fed, bool feeds)
        {
            Bend = bend;
            Fed = fed;
            Feeds = feeds;
        }

        public byte Packed => (byte)((byte)Bend | (Fed ? 4 : 0) | (Feeds ? 8 : 0));

        public static ConveyorShape Unpack(byte packed) => new((ConveyorBend)(packed & 3), (packed & 4) != 0, (packed & 8) != 0);

        public bool Equals(ConveyorShape other) => Packed == other.Packed;

        public override bool Equals(object obj) => obj is ConveyorShape other && Equals(other);

        public override int GetHashCode() => Packed;
    }

    /// <summary>
    /// How conveyor belts carry things (design disposal.md, "The trash room"). Pure, so EditMode tests it. A tile is a metre;
    /// local points are measured from the belt's middle, x to its right and y the way it faces.
    /// </summary>
    public static class ConveyorRules
    {
        /// <summary>
        /// /tg/ moves a tile every 0.2 s, about its run speed. Ours is half a run here, so a walk against it loses and a run
        /// wins as it does there, and a loose thing takes a bend without flying off it. A lever set slower runs its belts at a
        /// part of this (<see cref="ConveyorLever.Fastest"/>).
        /// </summary>
        public const float Speed = 2f;

        /// <summary>How fast a thing drifts to the belt's middle, per second and metre off it.</summary>
        private const float Centring = 2f;

        private const float Half = 0.5f;

        /// <summary>
        /// Two belts overlap by this at their seam, metres. Without it a thing right on the seam could be on neither: the tile grid
        /// rounds it onto one belt, whose own sums put it a hair past the edge, and it lay there for good.
        /// </summary>
        private const float Seam = 0.001f;

        /// <summary>Which way a belt is fed. Behind wins; a belt fed from both sides stays straight and takes from both.</summary>
        public static ConveyorBend BendOf(bool fromBehind, bool fromLeft, bool fromRight) =>
            fromBehind || fromLeft == fromRight ? ConveyorBend.Straight : fromLeft ? ConveyorBend.FromLeft : ConveyorBend.FromRight;

        public static bool IsOn(Vector2 local) => Mathf.Abs(local.x) <= Half + Seam && Mathf.Abs(local.y) <= Half + Seam;

        /// <summary>
        /// The velocity of a thing at <paramref name="local"/> on a belt running <paramref name="run"/> (1 the way it faces,
        /// −1 backwards, less when it is set slower): along the belt, round the inside corner of a bend. <paramref name="centred"/> adds the pull to the
        /// middle, which keeps loose things from working their way off an edge; a player's body keeps where it stands.
        /// </summary>
        public static Vector2 Flow(ConveyorBend bend, Vector2 local, float run, bool centred)
        {
            if (run == 0)
            {
                return Vector2.zero;
            }

            if (bend == ConveyorBend.Straight)
            {
                return new Vector2(centred ? -local.x * Centring : 0f, Speed * run);
            }

            bool right = bend == ConveyorBend.FromRight;
            Vector2 arm = local - new Vector2(right ? Half : -Half, Half);
            float radius = arm.magnitude;
            if (radius < 0.01f)
            {
                return new Vector2(0f, Speed * run);
            }

            Vector2 outward = arm / radius;
            Vector2 along = right ? new Vector2(outward.y, -outward.x) : new Vector2(-outward.y, outward.x);
            Vector2 flow = along * (Speed * run);
            return centred ? flow - (outward * ((radius - Half) * Centring)) : flow;
        }

        /// <summary>How fast a thing turns with a bend, radians a second clockwise from above; 0 on a straight belt.</summary>
        public static float Turn(ConveyorBend bend, float run) =>
            bend == ConveyorBend.Straight ? 0f : (bend == ConveyorBend.FromRight ? 1f : -1f) * run * Speed / Half;

        /// <summary>The way a belt facing <paramref name="faces"/> sends things, reversed or not (/tg/ <c>forwards</c>).</summary>
        public static Direction Forwards(Direction faces, ConveyorBend bend, bool inverted)
        {
            if (!inverted)
            {
                return faces;
            }

            return bend switch
            {
                ConveyorBend.FromLeft => TileHelper.GetPreviousCardinalDir(faces),
                ConveyorBend.FromRight => TileHelper.GetNextCardinalDir(faces),
                _ => TileHelper.GetOpposite(faces),
            };
        }
    }
}
