#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using System.Collections.Generic;
using FishNet.Object;
using SS3D.Systems.Engineering;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Containers;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// /tg/ <c>bumpopen</c> on an electrified airlock: a live, shut door doesn't open as you approach; walking into it
    /// shocks you, whatever your access, and it stays shut. Insulated gloves take the shock (sparks only) and the door
    /// opens as usual. A shock knocks you down, and a body on the floor doesn't bump, so it isn't shocked again while it
    /// lies there; you're shocked again once you've stepped back out of reach and walk into it again (/tg/: every bump,
    /// past a 1 s grace). Server-side, owned by <see cref="AirLockOpener"/>.
    /// </summary>
    internal sealed class AirlockShockTouch
    {
        /// <summary>
        /// How close to the door volume a body's centre must be to touch the shut door. The trigger box spans nearly the
        /// whole tile and the solid panels are shallower, so a 0.25 m body pressed against them sits about 0.09 m outside
        /// it; a tile away is well past this. The approach range (0.85 m) starts more than a tile and a half out.
        /// </summary>
        public const float TouchReach = 0.2f;

        /// <summary>Bodies that touched the live door this approach, and whether their gloves took it (they may pass).</summary>
        private readonly Dictionary<HumanInventory, bool> _touches = new();
        private readonly List<HumanInventory> _pruneScratch = new();

        /// <summary>Someone is still lying at the door after a touch, so it needs its empty passes.</summary>
        public int Count => _touches.Count;

        /// <summary>
        /// <paramref name="entity"/> is in the door's approach range this pass, <paramref name="touching"/> it or not.
        /// True when the door mustn't open for them: it's live and they haven't touched it with insulated gloves.
        /// </summary>
        [Server]
        public bool Blocks(Entity entity, HumanInventory inventory, bool live, bool touching, NetworkObject door)
        {
            if (!live)
            {
                return false;
            }

            // On the floor (most likely from the shock): no bump, and its root can swing about, so leave its record be.
            Ragdoll ragdoll = entity.GetComponent<Ragdoll>();
            if (ragdoll != null && ragdoll.IsKnockedDown)
            {
                return !_touches.TryGetValue(inventory, out bool insulated) || !insulated;
            }

            if (!touching)
            {
                // Standing back from the door: the next touch is a new bump.
                _touches.Remove(inventory);
                return true;
            }

            if (!_touches.TryGetValue(inventory, out bool passes))
            {
                passes = Electrocution.ServerShock(entity, Electrocution.SelectedSide(entity), door) != ShockOutcome.Shocked;
                _touches[inventory] = passes;
            }

            return !passes;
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
