using SS3D.Core.Behaviours;
using SS3D.Data.Persistence;
using UnityEngine;
namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>A container's contents as authored setup; the work is in <see cref="ContainerContentsSetup"/>.</summary>
    public partial class AttachedContainer : IPersistentSetup
    {
        [Tooltip("Off: the contents aren't saved with the map, for a container that always fills itself (a paper bin). A locker's preset (Container Starting Contents) keeps this on.")]
        [SerializeField]
        private bool _saveContents = true;

        /// <summary>No key (nothing saved) when the container fills itself (<see cref="_saveContents"/> off).</summary>
        public string SetupKey => _saveContents ? ContainerContentsSetup.KeyFor(this) : null;

        public string CaptureSetup() => ContainerContentsSetup.Capture(this);

        public void RestoreSetup(string json)
        {
            if (this.RefuseOnClient()) return;
            ContainerContentsSetup.Restore(this, json);
        }
    }
}
