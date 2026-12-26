using FishNet.Object;

namespace SS3D.Systems.Tile
{
    /// <summary>The networked object a moving map hangs under. Beside its transform, FishNet needs the behaviour that is the parent.</summary>
    public interface IMapRoot
    {
        NetworkBehaviour AsParent { get; }
    }
}
