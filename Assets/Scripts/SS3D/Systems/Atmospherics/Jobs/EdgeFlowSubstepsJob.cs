using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Jobs
{
    /// <summary>
    /// How many substeps the tick's edge flow takes: a fixed count while anything is moving, so wave speed stays the same
    /// through a breach, and one on a calm station. A calm one is the dear answer: every active cell is read to know it.
    /// </summary>
    [BurstCompile]
    public struct EdgeFlowSubstepsJob : IJob
    {
        [ReadOnly] public NativeArray<int> ActiveCells;
        [ReadOnly] public NativeArray<AtmosCellMeta> CellMeta;
        [ReadOnly] public NativeArray<AtmosNeighbours> Neighbours;
        [ReadOnly] public NativeArray<AtmosEdgeFlow> EdgeFlow;
        [ReadOnly] public NativeArray<float> Moles;
        public int MaxGasTypes;
        public int GasTypeCount;

        /// <summary>One element: the answer.</summary>
        public NativeArray<int> Substeps;

        public void Execute()
        {
            Substeps[0] = 1;
            for (int i = 0; i < ActiveCells.Length; i++)
            {
                if (IsMoving(ActiveCells[i]))
                {
                    Substeps[0] = AtmosFluxConstants.MaxBreachSubsteps;
                    return;
                }
            }
        }

        private bool IsMoving(int cell)
        {
            AtmosEdgeFlow flow = EdgeFlow[cell];
            if (Mathf.Abs(flow.North) > AtmosFluxConstants.EdgeFlowSubstepFlow || Mathf.Abs(flow.East) > AtmosFluxConstants.EdgeFlowSubstepFlow)
                return true;

            float pressure = Pressure(cell);
            for (int direction = 0; direction < 4; direction++)
            {
                int neighbour = Neighbours[cell].Get(direction);
                if (neighbour < 0 || CellMeta[neighbour].State == AtmosCellState.Blocked)
                    continue;

                if (Mathf.Abs(pressure - Pressure(neighbour)) > AtmosFluxConstants.EdgeFlowSubstepPressure)
                    return true;

                // A cell holds its north and east edges; its south and west ones are its neighbours'.
                if (direction >= 2 && Mathf.Abs(EdgeFlow[neighbour].Get(direction - 2)) > AtmosFluxConstants.EdgeFlowSubstepFlow)
                    return true;
            }

            return false;
        }

        private float Pressure(int cell)
        {
            float moles = 0f;
            for (int gas = 0; gas < GasTypeCount; gas++)
                moles += Moles[(cell * MaxGasTypes) + gas];

            return AtmosFluxConstants.PressureKpa(moles, CellMeta[cell].Temperature, CellMeta[cell].Volume);
        }
    }
}
