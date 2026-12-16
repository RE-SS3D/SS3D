using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;

namespace SS3D.Systems.Atmospherics.Jobs
{
    /// <summary>Lists each active cell and every cell it links to, once each, in the order it meets them.</summary>
    [BurstCompile]
    public struct WorkingSetJob : IJob
    {
        [ReadOnly] public NativeArray<int> ActiveCells;
        [ReadOnly] public NativeArray<AtmosNeighbours> Neighbours;
        public int CellCount;
        public NativeList<int> WorkingSet;

        public void Execute()
        {
            WorkingSet.Clear();
            var listed = new NativeArray<bool>(CellCount, Allocator.Temp);
            for (int i = 0; i < ActiveCells.Length; i++)
            {
                int cell = ActiveCells[i];
                Add(cell, listed);
                for (int direction = 0; direction < 4; direction++)
                {
                    int neighbour = Neighbours[cell].Get(direction);
                    if (neighbour >= 0 && neighbour < CellCount)
                        Add(neighbour, listed);
                }
            }
        }

        private void Add(int cell, NativeArray<bool> listed)
        {
            if (listed[cell])
                return;

            listed[cell] = true;
            WorkingSet.Add(cell);
        }
    }
}
