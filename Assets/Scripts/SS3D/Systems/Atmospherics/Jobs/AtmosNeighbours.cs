namespace SS3D.Systems.Atmospherics.Jobs
{
    public struct AtmosNeighbours
    {
        /// <summary>No link: the neighbour's edge, a missing cell or a wall cuts it.</summary>
        public const int Unlinked = -1;

        /// <summary>No link, cut by this cell's own edge (a closed door). Like every cut link, it is below 0.</summary>
        public const int SealedByCell = -2;

        public int North;
        public int East;
        public int South;
        public int West;

        public int Get(int directionIndex)
        {
            return directionIndex switch
            {
                0 => North,
                1 => East,
                2 => South,
                3 => West,
                _ => -1,
            };
        }

        public void Set(int directionIndex, int neighbourIndex)
        {
            switch (directionIndex)
            {
                case 0: North = neighbourIndex; break;
                case 1: East = neighbourIndex; break;
                case 2: South = neighbourIndex; break;
                case 3: West = neighbourIndex; break;
            }
        }
    }
}
