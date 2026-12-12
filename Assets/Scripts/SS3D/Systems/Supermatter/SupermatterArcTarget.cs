using UnityEngine;

namespace SS3D.Systems.Supermatter
{
    /// <summary>What an arc can land on, lowest priority first (/tg/ <c>supermatter_zap</c>'s ladder, without bikes).</summary>
    public enum SupermatterArcTargetKind : byte
    {
        /// <summary>Any object: always taken when nothing better is in reach.</summary>
        Object = 0,

        /// <summary>A machine: 40% each time it's considered.</summary>
        Machine = 1,

        /// <summary>A living body: 20%.</summary>
        Living = 2,

        /// <summary>A bolted grounding rod: always, and it never sits out a second. It soaks up the whole arc.</summary>
        Rod = 3,

        /// <summary>A bolted tesla coil: 70%. One that misses its roll can still be taken as a machine.</summary>
        Coil = 4,
    }

    /// <summary>One thing in an arc's reach. <see cref="Handle"/> is the world's own reference to it.</summary>
    public readonly struct SupermatterArcTarget
    {
        public readonly SupermatterArcTargetKind Kind;
        public readonly object Handle;
        public readonly Vector2Int Tile;
        public readonly Vector3 Point;

        public SupermatterArcTarget(SupermatterArcTargetKind kind, object handle, Vector2Int tile, Vector3 point)
        {
            Kind = kind;
            Handle = handle;
            Tile = tile;
            Point = point;
        }
    }

    /// <summary>One drawn bolt, from where the arc jumped to where it landed.</summary>
    public readonly struct SupermatterArcSegment
    {
        public readonly Vector3 From;
        public readonly Vector3 To;

        public SupermatterArcSegment(Vector3 from, Vector3 to)
        {
            From = from;
            To = to;
        }
    }

    /// <summary>The world as an arc sees it. The runtime one walks the tile map and physics; tests fake it.</summary>
    public interface ISupermatterArcWorld
    {
        /// <summary>
        /// Everything within <paramref name="range"/> tiles (square, as /tg/'s <c>oview</c>) of <paramref name="from"/>
        /// that it can see, other than <paramref name="from"/> itself.
        /// </summary>
        void Gather(in SupermatterArcTarget from, int range, System.Collections.Generic.List<SupermatterArcTarget> into);

        /// <summary>Air pressure (kPa) on <paramref name="tile"/>, which sets how far the arc jumps next.</summary>
        float PressureKpa(Vector2Int tile);

        /// <summary>
        /// /tg/ <c>zap_act</c> on a coil, machine or object: a coil keeps its share, anything else halves it.
        /// <paramref name="objectDamage"/> is /tg/'s <c>ZAP_OBJ_DAMAGE</c>. Returns what carries on.
        /// </summary>
        float ZapAct(in SupermatterArcTarget target, float joules, bool objectDamage);

        /// <summary>/tg/ <c>electrocute_act</c> on a living body; insulated gloves stop it.</summary>
        void Shock(in SupermatterArcTarget target, float damage);
    }
}
