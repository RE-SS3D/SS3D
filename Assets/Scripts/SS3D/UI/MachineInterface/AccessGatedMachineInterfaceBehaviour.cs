#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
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

        private readonly SyncVar<bool> _accessScanning = new();

        private readonly SyncVar<bool> _accessDenied = new();

        private Coroutine _scanCoroutine;
        private NetworkConnection _scanConnection;
        private AuthLogDeviceBehaviour _authLogDevice;

        protected bool AccessGranted => _accessGranted.Value;

        protected bool AccessScanning => _accessScanning.Value;

        protected bool AccessDenied => _accessDenied.Value;

        protected virtual AccessMask RequiredAccess =>
            AccessMask.FromLevels(AccessLevel.Engineering);

        protected abstract byte ReadIdControlId { get; }

        protected override void OnAwake()
        {
            base.OnAwake();
            _accessGranted.OnChange += OnAccessStateChanged;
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

        [Server]
        private void HandleReadIdAction(NetworkConnection conn)
        {
            if (_accessScanning.Value)
            {
                return;
            }

            if (_accessGranted.Value)
            {
                _accessGranted.Value = false;
                _accessDenied.Value = false;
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

        private IEnumerator CompleteIdScan()
        {
            yield return new WaitForSeconds(IdScanDelaySeconds);

            if (!IsServerInitialized)
            {
                yield break;
            }

            _scanCoroutine = null;
            _accessScanning.Value = false;

            if (MachineInterfaceOperatorResolver.TryResolveInventory(_scanConnection, out HumanInventory inventory)
                && SubSystems.TryGet(out IdAccessSubSystem idAccess))
            {
                _accessGranted.Value = idAccess.CheckAccess(inventory, RequiredAccess, _authLogDevice).Passed;
            }
            else
            {
                _accessGranted.Value = false;
            }

            _accessDenied.Value = !_accessGranted.Value;
            if (_accessDenied.Value)
            {
                ConsoleAudio.ServerPlay(ConsoleAudio.DeniedBeep, transform.position);
            }

            _scanConnection = null;
            RefreshAllViewers();
        }

        private void OnAccessStateChanged(bool _, bool __, bool asServer)
        {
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
