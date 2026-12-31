using UnityEngine;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>
    /// A machine that puts things out onto a belt (a disposal outlet, a stacker), so the belt bends to it as it does
    /// to another belt. It tells the belt with <see cref="ConveyorBelt.ServerFeederChanged"/> when it comes and when it goes.
    /// </summary>
    public interface IBeltFeeder
    {
        /// <summary>A point over the tile it puts things onto.</summary>
        Vector3 FeedsAt { get; }
    }
}
