using System.Collections;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Assembly;
using SS3D.Systems.Engineering;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Furniture.TrashRoom;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Cargo.Bounties
{
    /// <summary>
    /// The civilian bounty pad (cargo.md §7a, /tg/ <c>piratepad/civilian</c>): what a bounty terminal near it
    /// (<see cref="BountiesApp"/>) sends off. Its lights are on while it charges up and blink as it sends. Better parts in it
    /// make for a shorter wait between bounties.
    /// </summary>
    public sealed class BountyPad : NetworkActor
    {
        /// <summary>/tg/ <c>locate() in range(4, src)</c>, in tiles.</summary>
        private const float TerminalReach = 4f;

        /// <summary>Seconds a grade over the parts it is built with takes off the wait.</summary>
        private const int SecondsPerGrade = 30;
        private const int StartingGrades = 2;

        private const int Blinks = 3;
        private const float BlinkSeconds = 0.12f;

        [SerializeField]
        [Tooltip("The trigger box over the pad: what is in it is what a terminal sends.")]
        private BoxCollider _over;

        [SerializeField]
        [Tooltip("Shown while it charges.")]
        private GameObject _lights;

        private readonly SyncVar<bool> _charging = new();
        private readonly MachineSpot _spot = new();

        /// <summary>Its maintenance panel is open, so it sends nothing.</summary>
        public bool PanelOpen => TryGetComponent(out MaintenancePanel panel) && panel.IsOpen;

        /// <summary>Seconds its parts take off the wait between bounties (/tg/ <c>cooldown_reduction</c>).</summary>
        public int SoonerSeconds => TryGetComponent(out MachineComponentParts parts)
            ? Mathf.Max(0, parts.TierSum(StockPartFamily.MicroLaser) + parts.TierSum(StockPartFamily.ScanningModule) - StartingGrades) * SecondsPerGrade
            : 0;

        /// <summary>The nearest pad within reach of a terminal at <paramref name="terminal"/>; null when there is none.</summary>
        public static BountyPad Near(Vector3 terminal)
        {
            BountyPad best = null;
            float bestDistance = TerminalReach + 0.5f;
            foreach (BountyPad pad in SceneRegistry<BountyPad>.All)
            {
                Vector3 away = pad != null ? pad.transform.position - terminal : Vector3.positiveInfinity;
                float distance = Mathf.Max(Mathf.Abs(away.x), Mathf.Abs(away.z));
                if (distance < bestDistance)
                {
                    best = pad;
                    bestDistance = distance;
                }
            }

            return best;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            _charging.OnChange += HandleChargingChanged;
            _lights.SetActive(_charging.Value);
        }

        public override void OnStopClient()
        {
            _charging.OnChange -= HandleChargingChanged;
            base.OnStopClient();
        }

        /// <summary>Server: what stands on it, not counting what is held, bolted down or being dragged.</summary>
        public List<GameObject> ServerLook()
        {
            List<GameObject> goods = new();
            _spot.Look(_over);
            foreach (Item item in _spot.Items)
            {
                goods.Add(item.gameObject);
            }

            foreach (Draggable piece in _spot.Furniture)
            {
                goods.Add(piece.gameObject);
            }

            return goods;
        }

        public void ServerSetCharging(bool charging)
        {
            if (this.RefuseOnClient()) return;
            _charging.Value = charging;
        }

        /// <summary>Server: it sends, for everybody to see.</summary>
        public void ServerFlash()
        {
            if (this.RefuseOnClient()) return;
            RpcFlash();
        }

        protected override void OnEnabled()
        {
            base.OnEnabled();
            SceneRegistry<BountyPad>.Register(this);
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            SceneRegistry<BountyPad>.Unregister(this);
        }

        [ObserversRpc]
        private void RpcFlash() => StartCoroutine(Blink());

        private IEnumerator Blink()
        {
            for (int i = 0; i < Blinks * 2; i++)
            {
                _lights.SetActive(i % 2 == 0);
                yield return new WaitForSeconds(BlinkSeconds);
            }

            _lights.SetActive(_charging.Value);
        }

        private void HandleChargingChanged(bool was, bool charging, bool asServer) => _lights.SetActive(charging);
    }
}
