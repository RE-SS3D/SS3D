using System.Collections.Generic;
using FishNet.Object;
using SS3D.Systems.Engineering;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Containers;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// /tg/ <c>bumpopen</c> on an electrified airlock: walking up to a live, shut door shocks you, whatever your access,
    /// and it doesn't open for you. Insulated gloves take the shock (sparks only) and the door opens as usual. One touch
    /// per approach: the door's proximity pass runs several times a second, so a body lying at the door isn't shocked
    /// again until it leaves and comes back. Server-side, owned by <see cref="AirLockOpener"/>.
    /// </summary>
    internal sealed class AirlockShockTouch
    {
        /// <summary>Bodies that touched the live door this approach, and whether the shock got through.</summary>
        private readonly Dictionary<HumanInventory, bool> _touches = new();
        private readonly List<HumanInventory> _pruneScratch = new();

        /// <summary>Someone is still lying at the door after a touch, so it needs its empty passes.</summary>
        public int Count => _touches.Count;

        /// <summary>
        /// <paramref name="entity"/> is at the door this pass. True when they were shocked this approach, so the door
        /// mustn't open for them.
        /// </summary>
        [Server]
        public bool Blocks(Entity entity, HumanInventory inventory, bool live, NetworkObject door)
        {
            if (!live)
            {
                return false;
            }

            if (!_touches.TryGetValue(inventory, out bool shocked))
            {
                shocked = Electrocution.ServerShock(entity, Electrocution.SelectedSide(entity), door) == ShockOutcome.Shocked;
                _touches[inventory] = shocked;
            }

            return shocked;
        }

        /// <summary>Forgets whoever left the door (they're shocked again on their next approach), or everyone once it isn't live.</summary>
        public void Prune(HashSet<HumanInventory> present, bool live)
        {
            if (!live)
            {
                _touches.Clear();
                return;
            }

            _pruneScratch.Clear();
            foreach (HumanInventory inventory in _touches.Keys)
            {
                if (inventory == null || !present.Contains(inventory))
                {
                    _pruneScratch.Add(inventory);
                }
            }

            for (int i = 0; i < _pruneScratch.Count; i++)
            {
                _touches.Remove(_pruneScratch[i]);
            }
        }
    }
}
