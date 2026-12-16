using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// A grounding rod (/tg/ <c>tesla/coil.dm</c> <c>grounding_rod</c>): bolted down, it catches every crystal arc that
    /// reaches it, ranked below a coil and above a body, and soaks the whole arc up. It makes no power and needs no
    /// cable; it's what keeps the coils' leftovers off the engineers. Loose, it's just a machine to an arc.
    /// </summary>
    public sealed class GroundingRod : MonoBehaviour
    {
        public bool Anchored => !FloorAnchor.IsLoose(this);

        /// <summary>Arcs it has caught, for tests and examine-free debugging.</summary>
        public int ArcsCaught { get; private set; }

        /// <summary>Server: an arc lands here. Returns what jumps on: nothing.</summary>
        public float ServerTakeArc(float joules)
        {
            ArcsCaught++;
            return 0f;
        }
    }
}
