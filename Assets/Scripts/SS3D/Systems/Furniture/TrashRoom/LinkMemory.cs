using System;
using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>A multitool's memory (/tg/ <c>multitool.buffer</c>): the link of the stacking console it was last used on.</summary>
    public sealed class LinkMemory : NetworkActor
    {
        private readonly SyncVar<SavedLink> _saved = new();

        /// <summary>The saved link number on <paramref name="map"/>, where link numbers count; 0 for none.</summary>
        public int On(int map) => _saved.Value.Map == map ? _saved.Value.Id : 0;

        public void ServerSave(int id, int map)
        {
            if (this.RefuseOnClient()) return;
            _saved.Value = new SavedLink { Id = id, Map = map };
        }

        [Serializable]
        public struct SavedLink
        {
            public int Id;
            public int Map;
        }
    }
}
