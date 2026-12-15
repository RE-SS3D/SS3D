using FishNet.Object;
using SS3D.Data.Persistence;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>A container's contents as authored setup; the work is in <see cref="ContainerContentsSetup"/>.</summary>
    public partial class AttachedContainer : IPersistentSetup
    {
        [Tooltip("Off: the contents aren't saved with the map, for a container that fills itself (a paper bin).")]
        [SerializeField]
        private bool _saveContents = true;

        /// <summary>No key (nothing saved) when the container fills itself (<see cref="_saveContents"/> off).</summary>
        public string SetupKey => _saveContents ? ContainerContentsSetup.KeyFor(this) : null;

        public string CaptureSetup() => ContainerContentsSetup.Capture(this);

        [Server]
        public void RestoreSetup(string json) => ContainerContentsSetup.Restore(this, json);
    }
}
