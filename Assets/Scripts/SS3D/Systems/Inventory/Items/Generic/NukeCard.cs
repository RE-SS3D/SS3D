#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using FishNet.Object;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Entities;
using SS3D.Systems.PlayerControl;

namespace SS3D.Systems.Inventory.Items.Generic
{
    /// <summary>
    /// The syndies love to use this to blow up the place
    /// </summary>
    public class NukeCard : Item
    {
        /// <summary>Server: the last player who held the disk, and the container it was last seen in, for the hand-over log line.</summary>
        private string _lastHolderCkey;
        private AttachedContainer _lastContainer;

        /// <summary>Server: registered while spawned, so the disk checks find every live disk, held or in a bag.</summary>
        public override void OnStartServer()
        {
            base.OnStartServer();
            SceneRegistry<NukeCard>.Register(this);
        }

        public override void OnStopServer()
        {
            SceneRegistry<NukeCard>.Unregister(this);
            base.OnStopServer();
        }

        internal override void Tick()
        {
            base.Tick();
            if (IsServerInitialized && Container != _lastContainer)
            {
                _lastContainer = Container;
                LogHolderChange();
            }
        }

        /// <summary>Server: logs each time a different player ends up holding the disk (hand, worn bag, pocket).</summary>
        [Server]
        private void LogHolderChange()
        {
            // Not GamemodeEventLog.CkeyOf: Gamemodes already depends on Inventory (G4 folder cycles).
            Entity entity = Container != null ? Container.GetComponentInParent<Entity>() : null;
            string holder = entity != null && SubSystems.TryGet(out PlayerSubSystem players) ? players.GetCkey(entity.Owner) : null;
            if (holder == null || holder == _lastHolderCkey)
            {
                return;
            }

            Log.Information(this, "Nuke disk passed from {previous} to {holder} at {position}", Logs.ServerOnly,
                _lastHolderCkey ?? "nobody", holder, transform.position.ToString("F1"));
            _lastHolderCkey = holder;
        }
    }
}