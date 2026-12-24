using UnityEngine;

namespace SS3D.Systems.Tile.Connections
{
    /// <summary>
    /// The plain colour a floor lends to the half tile under an airlock, for floors whose pattern can't be cut to a half
    /// tile (carpet, which joins its neighbours and is coloured from the shared Palette atlas). Goes on the floor prefab;
    /// a floor without one is copied by material, or leaves the half open (<see cref="AirlockFloorSides"/>).
    /// </summary>
    public sealed class FloorEdgeSwatch : MonoBehaviour
    {
        [SerializeField]
        [Tooltip("UV of the floor's border colour in its own atlas material. Use the centre of the palette square.")]
        private Vector2 _atlasUv;

        public Vector2 AtlasUv => _atlasUv;
    }
}
