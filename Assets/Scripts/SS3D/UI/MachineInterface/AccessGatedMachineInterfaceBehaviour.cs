using FishNet.Connection;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using System.Collections;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// Server-side ID access session handling for machine interfaces that gate controls behind a credential check.
    /// </summary>
    [RequireComponent(typeof(AuthLogDeviceBehaviour))]
    public abstract class AccessGatedMachineInterfaceBehaviour : MachineInterfaceBehaviour
    {
        private const float IdScanDelaySeconds = 0.8f;

        private readonly SyncVar<bool> _accessGranted = new();

        // LockHeldOpen, for the peers that can't see what holds it.
        private readonly SyncVar<bool> _heldOpen = new();

        private readonly SyncVar<bool> _accessScanning = new();

        private readonly SyncVar<bool> _accessDenied = new();

        private Coroutine _scanCoroutine;
        private NetworkConnection _scanConnection;
        private AuthLogDeviceBehaviour _authLogDevice;

        /// <summary>
        /// Server: the controls are unlocked for <see cref="MachineInterfaceBehaviour.ActingViewer"/>: someone read a good
        /// ID, or the viewer is an admin ghost with Admin Interact on, whom the lock never stops (/tg/
        /// <c>HAS_SILICON_ACCESS</c>; observer.md §3). Read per viewer, so a screen built for an admin ghost shows the
        /// lock open while everyone else's shows it shut.
        /// </summary>
        protected bool AccessGranted => (_accessGranted.Value && ReaderWorks) || LockHeldOpen || ViewerBypassesLocks(ActingViewer);

        /// <summary>The lock itself, on every peer: what a lamp on the machine shows, whoever looks.</summary>
        public bool IsUnlocked => _accessGranted.Value || _heldOpen.Value;

        protected bool AccessScanning => _accessScanning.Value;

        protected bool AccessDenied => _accessDenied.Value;

        protected virtual AccessMask RequiredAccess =>
            AccessMask.FromLevels(AccessLevel.Engineering);

        /// <summary>Locking again takes the same access as unlocking, not just anyone at the panel.</summary>
        protected virtual bool LockingNeedsAccess => false;

        /// <summary>The reader takes a card; without it nobody can unlock the controls (an APC's cut ID wire).</summary>
        protected virtual bool ReaderWorks => true;

        /// <summary>The controls are unlocked for everyone, card or not (an APC's pulsed ID wire).</summary>
        protected virtual bool LockHeldOpen => false;

        /// <summary>Server: someone locks the controls while <see cref="LockHeldOpen"/>: whatever holds them open lets go.</summary>
        protected virtual void ServerReleaseHeldLock() { }

        protected abstract byte ReadIdControlId { get; }

        /// <summary>The ID in <paramref name="held"/>: a card, or the one in a PDA.</summary>
        public static IDCard CardIn(Item held) => held switch
        {
            IDCard card => card,
            PDA pda => pda.GetInsertedIdCard(),
            _ => null,
        };

        /// <summary>
        /// Server: an ID swiped at the machine flips its lock at once, for everyone (/tg/ <c>togglelock</c>). The card in the
        /// hand counts first, then whatever its holder wears. False when refused.
        /// </summary>
        public bool ServerSwipeId(HumanInventory inventory)
        {
            if (this.RefuseOnClient() || _accessScanning.Value)
            {
                return false;
            }

            bool passed = ReaderWorks && HasAccess(inventory);
            if (passed)
            {
                bool unlock = !_accessGranted.Value && !LockHeldOpen;
                ServerCloseLock();
                _accessGranted.Value = unlock;
            }
            else
            {
                ConsoleAudio.ServerPlay(ConsoleAudio.DeniedBeep, transform.position);
            }

            _accessDenied.Value = !passed;
            RefreshAllViewers();
            return passed;
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _accessGranted.OnChange += OnAccessStateChanged;
            _heldOpen.OnChange += OnAccessStateChanged;
            _accessScanning.OnChange += OnAccessStateChanged;
            _accessDenied.OnChange += OnAccessStateChanged;
            _authLogDevice = GetComponent<AuthLogDeviceBehaviour>();
        }

        protected override bool ApplyActionControl(byte controlId, int value)
        {
            if (controlId != ReadIdControlId)
            {
                return false;
            }

            if (!IsServerInitialized)
            {
                return true;
            }

            HandleReadIdAction(LastControlConnection);
            return true;
        }

        /// <summary>Server: <see cref="LockHeldOpen"/> may have changed.</summary>
        protected void ServerNoteHeldLock()
        {
            if (_heldOpen.Value != LockHeldOpen)
            {
                _heldOpen.Value = LockHeldOpen;
            }
        }

        /// <summary>Server: locks the controls again, as reading a card on an unlocked machine does. A scan under way is dropped.</summary>
        protected void ServerLockControls()
        {
            if (_scanCoroutine != null)
            {
                StopCoroutine(_scanCoroutine);
                _scanCoroutine = null;
                _scanConnection = null;
                _accessScanning.Value = false;
            }

            _accessGranted.Value = false;
        }

        private void HandleReadIdAction(NetworkConnection conn)
        {
            if (_accessScanning.Value)
            {
                return;
            }

            // An admin ghost has no card: the button locks or unlocks the machine for everyone, as the AI's does.
            if (ViewerBypassesLocks(conn))
            {
                bool unlock = !_accessGranted.Value && !LockHeldOpen;
                ServerCloseLock();
                _accessGranted.Value = unlock;
                RefreshAllViewers();
                return;
            }

            if (_accessGranted.Value || LockHeldOpen)
            {
                // Whoever locks it while a wire holds it open only ends that; locking what a card opened may take a card.
                if (LockingNeedsAccess && !LockHeldOpen)
                {
                    MachineInterfaceOperatorResolver.TryResolveInventory(conn, out HumanInventory swiper);
                    ServerSwipeId(swiper);
                    return;
                }

                ServerCloseLock();
                RefreshAllViewers();
                return;
            }

            if (!ReaderWorks)
            {
                _accessDenied.Value = true;
                ConsoleAudio.ServerPlay(ConsoleAudio.DeniedBeep, transform.position);
                RefreshAllViewers();
                return;
            }

            _accessScanning.Value = true;
            _accessDenied.Value = false;
            _scanConnection = conn;
            RefreshAllViewers();

            if (_scanCoroutine != null)
            {
                StopCoroutine(_scanCoroutine);
            }

            _scanCoroutine = StartCoroutine(CompleteIdScan());
        }

        private void ServerCloseLock()
        {
            _accessGranted.Value = false;
            _accessDenied.Value = false;
            if (LockHeldOpen)
            {
                ServerReleaseHeldLock();
            }
        }

        private IEnumerator CompleteIdScan()
        {
            yield return new WaitForSeconds(IdScanDelaySeconds);

            if (!IsServerInitialized)
            {
                yield break;
            }

            _scanCoroutine = null;
            _accessScanning.Value = false;

            _accessGranted.Value = MachineInterfaceOperatorResolver.TryResolveInventory(_scanConnection, out HumanInventory inventory)
                                   && HasAccess(inventory);

            _accessDenied.Value = !_accessGranted.Value;
            if (_accessDenied.Value)
            {
                ConsoleAudio.ServerPlay(ConsoleAudio.DeniedBeep, transform.position);
            }

            _scanConnection = null;
            RefreshAllViewers();
        }

        private bool HasAccess(HumanInventory inventory)
        {
            if (inventory == null || !SubSystems.TryGet(out IdAccessSubSystem idAccess))
            {
                return false;
            }

            Hand hand = inventory.Hands != null ? inventory.Hands.SelectedHand : null;
            IDCard held = hand != null ? CardIn(hand.ItemInHand) : null;
            return (held != null && idAccess.CheckCard(held, RequiredAccess, _authLogDevice).Passed)
                   || idAccess.CheckAccess(inventory, RequiredAccess, _authLogDevice).Passed;
        }

        /// <summary>Every peer: the lock was opened or shut, or an ID was read or refused.</summary>
        protected virtual void OnLockChanged()
        {
        }

        private void OnAccessStateChanged(bool _, bool __, bool asServer)
        {
            OnLockChanged();
            if (asServer)
            {
                RefreshAllViewers();
            }
        }

        protected override void OnDestroyed()
        {
            if (_scanCoroutine != null)
            {
                StopCoroutine(_scanCoroutine);
                _scanCoroutine = null;
            }

            base.OnDestroyed();
        }
    }
}
