using FishNet.Broadcast;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Gases
{
    /// <summary>One cloud as the server sends it: each gas by its registry index (matter model Decision 60). One with no gas is gone.</summary>
    public struct MapEditorGasCloudSnapshot
    {
        public Vector2Int Tile;
        public float FloorY;
        public ushort[] Reagents;
        public float[] Moles;

        /// <summary>All of it is in the air already: drawn only for who looks at the Gases tab.</summary>
        public bool IsReleased;

        public readonly bool IsGone => Moles == null || Moles.Length == 0;

        public readonly float Total
        {
            get
            {
                float total = 0f;
                foreach (float moles in Moles ?? System.Array.Empty<float>())
                    total += moles;
                return total;
            }
        }
    }

    /// <summary>Server to clients: clouds that changed, or with <see cref="IsAll"/> every cloud there is (a client that asked).</summary>
    public struct MapEditorGasCloudsMessage : IBroadcast
    {
        public MapEditorGasCloudSnapshot[] Clouds;
        public bool IsAll;
    }

    /// <summary>
    /// Client to server: send me every cloud (<see cref="MapEditorGasCloudsMessage.IsAll"/>). Asked when it joins or reconnects,
    /// and when it opens its map editor.
    /// </summary>
    public struct MapEditorGasCloudsRequest : IBroadcast
    {
    }
}
