namespace SS3D.Systems.Tile
{
    /// <summary>
    /// What a floor sounds like underfoot (audio.md §3). Follows /tg/station's turf footstep types: a tiled floor, bare
    /// plating, wood, carpet, a catwalk, grass and dirt. Set per floor asset on <see cref="TileObjectSo.footstepSurface"/>.
    /// </summary>
    public enum FootstepSurface : byte
    {
        Floor = 0,
        Plating = 1,
        Wood = 2,
        Carpet = 3,
        Catwalk = 4,
        Grass = 5,
        Sand = 6,
    }
}
