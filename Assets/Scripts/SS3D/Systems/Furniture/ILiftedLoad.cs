using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Whatever has a placed object off its tile (<see cref="TileRelocation.TryLift"/>): a machine in somebody's hands, a crate
    /// on a MULEbot. A map save writes the object in where it would land (<see cref="LiftedMachineSave"/>), and a map that goes
    /// has it put back first (<see cref="CarriedMachine.ServerSettleAll"/>). Registered in <c>SceneRegistry</c>.
    /// </summary>
    public interface ILiftedLoad
    {
        /// <summary>What is off its tile, or null while nothing is.</summary>
        PlacedTileObject Lifted { get; }

        /// <summary>Where it is looked from for a tile to land on.</summary>
        Vector3 LiftedFrom { get; }

        /// <summary>The way it faces when it is set down, on the station.</summary>
        Direction LiftedFacing { get; }

        /// <summary>Server: puts it on the nearest free tile, or leaves it where it is when there is none.</summary>
        void ServerLetGo();
    }
}
