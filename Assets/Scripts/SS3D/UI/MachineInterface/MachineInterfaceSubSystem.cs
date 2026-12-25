using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Inputs;
using SS3D.Systems.Interactions;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using SS3D.Systems.Electricity;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// Client-side coordinator for machine interface panels.
    /// </summary>
    public class MachineInterfaceSubSystem : SubSystem
    {
        public event Action<string, bool> ChannelToggled;

        /// <summary>Fired after a panel successfully opens (Main HUD listens to suppress chrome).</summary>
        public event Action InterfaceOpened;

        /// <summary>Fired after close animation + teardown complete.</summary>
        public event Action InterfaceClosed;

        private IMachineInterfaceViewModel _openModel;
        private string _openInterfaceId;
        private IMachineInterfaceClientBridge _clientBridge;
        private InputSubSystem _inputSystem;
        private IInputHandle _machineHandle;
        private bool _isClosing;
        private bool _readOnly;

        public bool IsOpen => !string.IsNullOrEmpty(_openInterfaceId);

        /// <summary>The open panel is this device's.</summary>
        public bool IsOpenFor(IMachineInterfaceClientBridge bridge) => IsOpen && _clientBridge == bridge;

        /// <summary>The pointer is over a screen worked with a mouse, so it is an arrow and not the game's dot.</summary>
        public bool PointerIsOnMouseScreen { get; set; }

        /// <summary>
        /// The open screen is a ghost's to look at only (observer.md §3): it shows VIEW ONLY and sends no controls. The
        /// server refuses them anyway; this keeps the panel from showing a change that will never happen.
        /// </summary>
        public bool IsReadOnly => _readOnly;

        public void Open(string interfaceId, IMachineInterfaceViewModel viewModel)
        {
            // Dedicated-server player builds have no local UI; skip before touching UITK.
#if UNITY_SERVER
            return;
#endif
            // Host.Open tears down any in-flight close without invoking its callback.
            _isClosing = false;

            MachineInterfaceHost host = GetHost();
            if (host == null || !host.Open(interfaceId, viewModel))
            {
                return;
            }

            _openInterfaceId = interfaceId;
            _openModel = viewModel;
            SetReadOnly(host, false);
            SetGameplayInputBlocked(true);
            InterfaceOpened?.Invoke();
        }

        public void Refresh(IMachineInterfaceViewModel viewModel)
        {
            _openModel = viewModel;

            MachineInterfaceHost host = GetHost();
            if (host != null)
            {
                host.Refresh(viewModel);
            }
        }

        public void Close()
        {
            if (_isClosing)
            {
                return;
            }

            MachineInterfaceHost host = GetHost();
            if (host == null || !host.IsOpen)
            {
                FinishClose();
                return;
            }

            _isClosing = true;
            // Keep _openInterfaceId until teardown so IsOpen stays true (HUD suppress, cancel).
            host.Close(FinishClose);
        }

        public void OpenFromNetwork(
            string interfaceId,
            IMachineInterfaceViewModel viewModel,
            IMachineInterfaceClientBridge bridge)
        {
            _clientBridge = bridge;
            Open(interfaceId, viewModel);

            if (!IsOpen)
            {
                _clientBridge = null;
            }
        }

        public void RefreshFromNetwork(string interfaceId, IMachineInterfaceViewModel viewModel)
        {
            if (!IsOpen || _openInterfaceId != interfaceId)
            {
                return;
            }

            Refresh(viewModel);
        }

        /// <summary>The server's word on whether the open machine's screen is on; ignored for a panel that isn't open.</summary>
        public void SetScreenFromNetwork(IMachineInterfaceClientBridge bridge, bool powered)
        {
            if (!IsOpen || _clientBridge != bridge)
            {
                return;
            }

            MachineInterfaceHost host = GetHost();
            if (host != null)
            {
                host.SetScreenPowered(powered);
            }
        }

        /// <summary>The server's word that the open machine's screen is view-only for this client; ignored for a panel that isn't open.</summary>
        public void SetReadOnlyFromNetwork(IMachineInterfaceClientBridge bridge, bool readOnly)
        {
            if (!IsOpen || _clientBridge != bridge)
            {
                return;
            }

            SetReadOnly(GetHost(), readOnly);
        }

        public void CloseFromNetwork(IMachineInterfaceClientBridge bridge)
        {
            if (_clientBridge != bridge)
            {
                return;
            }

            Close();
        }

        public void RequestCloseFromUi(string interfaceId)
        {
            if (_openInterfaceId != interfaceId)
            {
                return;
            }

            _clientBridge?.RequestClose();
            Close();
        }

        public void NotifyClosed(string interfaceId)
        {
            if (_openInterfaceId != interfaceId)
            {
                return;
            }

            _clientBridge?.RequestClose();
            Close();
        }

        public void NotifyBoolControl(byte controlId, bool isOn)
        {
            if (_openModel == null || _readOnly)
            {
                return;
            }

            MachineOptimisticControlRegistry.EnsureRegistered();
            if (MachineOptimisticControlRegistry.TryGet(_openModel.GetType(), out IMachineOptimisticControlHandler handler))
            {
                handler.ApplyBool(_openModel, controlId, isOn, CreateOptimisticCallbacks());
            }

            _clientBridge?.SetControl(controlId, isOn);
            Refresh(_openModel);
        }

        public void NotifyNumericControl(byte controlId, float delta)
        {
            if (_openModel == null || _readOnly)
            {
                return;
            }

            MachineOptimisticControlRegistry.EnsureRegistered();
            if (!MachineOptimisticControlRegistry.TryGet(_openModel.GetType(), out IMachineOptimisticControlHandler handler))
            {
                return;
            }

            handler.ApplyNumeric(_openModel, controlId, delta, CreateOptimisticCallbacks());
            _clientBridge?.SetNumericControl(controlId, delta);
            Refresh(_openModel);
        }

        public void NotifyActionControl(byte controlId, int value)
        {
            if (_openModel == null || _readOnly)
            {
                return;
            }

            MachineOptimisticControlRegistry.EnsureRegistered();
            if (MachineOptimisticControlRegistry.TryGet(_openModel.GetType(), out IMachineOptimisticControlHandler handler))
            {
                handler.ApplyAction(_openModel, controlId, value, CreateOptimisticCallbacks());
            }

            _clientBridge?.SetActionControl(controlId, value);

            if (_openModel is VendingInterfaceViewModel
                or ScrubberInterfaceViewModel
                or VentInterfaceViewModel
                or PumpInterfaceViewModel
                or FilterInterfaceViewModel
                or MixerInterfaceViewModel
                or AirAlarmInterfaceViewModel
                or ApcInterfaceViewModel
                or SmesInterfaceViewModel)
            {
                Refresh(_openModel);
            }
        }

        public void SimulateApcState(ApcPowerState state)
        {
            ApcInterfaceViewModel model = state switch
            {
                ApcPowerState.Overload => ApcInterfaceViewModel.CreateOverload(),
                ApcPowerState.Critical => ApcInterfaceViewModel.CreateCritical(),
                _ => ApcInterfaceViewModel.CreateNominal(),
            };

            if (IsOpen && _openInterfaceId == MachineInterfaceIds.Apc)
            {
                Refresh(model);
            }
            else
            {
                Open(MachineInterfaceIds.Apc, model);
            }
        }

        public void SimulateSmesState(SmesPowerState state)
        {
            SmesInterfaceViewModel model = state switch
            {
                SmesPowerState.Degraded => SmesInterfaceViewModel.CreateDegraded(),
                SmesPowerState.Overload => SmesInterfaceViewModel.CreateOverload(),
                SmesPowerState.Fault => SmesInterfaceViewModel.CreateFault(),
                _ => SmesInterfaceViewModel.CreateNominal(),
            };

            if (IsOpen && _openInterfaceId == MachineInterfaceIds.Smes)
            {
                Refresh(model);
            }
            else
            {
                Open(MachineInterfaceIds.Smes, model);
            }
        }

        public void SimulateVendingState()
        {
            VendingInterfaceViewModel model = VendingInterfaceViewModel.CreateSample();

            if (IsOpen && _openInterfaceId == MachineInterfaceIds.Vending)
            {
                Refresh(model);
            }
            else
            {
                Open(MachineInterfaceIds.Vending, model);
            }
        }

        /// <summary>
        /// Closes the open panel on Escape. Escape is read from the keyboard, as the paper window and the bug report read it,
        /// because the UiCancel action alone did not close the panel in play (owner, 2026-12-14); only while no menu, dialog,
        /// console or text field is over it.
        /// </summary>
        private void Update()
        {
            if (!IsOpen || _isClosing)
            {
                return;
            }

            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame && !EscapeOrder.IsTakenAbove(EscapeOrder.Taker.MachinePanel))
            {
                RequestCloseFromUi(_openInterfaceId);
            }
        }

        protected override void OnDestroyed()
        {
            MachineInterfaceHost host = GetHost();
            host?.CloseImmediate();
            FinishClose();
            base.OnDestroyed();
        }

        protected override void OnDisabled()
        {
            SetGameplayInputBlocked(false);
            base.OnDisabled();
        }

        private void SetReadOnly(MachineInterfaceHost host, bool readOnly)
        {
            _readOnly = readOnly;
            if (host != null)
            {
                host.SetReadOnly(readOnly);
            }
        }

        private void FinishClose()
        {
            _isClosing = false;
            _readOnly = false;
            _openInterfaceId = null;
            _openModel = null;
            _clientBridge = null;
            SetGameplayInputBlocked(false);
            InterfaceClosed?.Invoke();
        }

        private static MachineInterfaceHost GetHost()
        {
            List<MachineInterfaceHost> hosts = ViewLocator.Get<MachineInterfaceHost>();
            return hosts is { Count: > 0 } ? hosts[0] : null;
        }

        private MachineOptimisticControlCallbacks CreateOptimisticCallbacks() =>
            new MachineOptimisticControlCallbacks((channelId, isOn) => ChannelToggled?.Invoke(channelId, isOn));

        private void SetGameplayInputBlocked(bool blocked)
        {
            if (!SubSystems.TryGet(out _inputSystem))
            {
                return;
            }

            if (blocked && _machineHandle == null)
            {
                _machineHandle = _inputSystem.PushContext(InputContext.MachineUI);
                _inputSystem.UiCancel.performed += HandleUiCancel;
            }
            else if (!blocked && _machineHandle != null)
            {
                _inputSystem.UiCancel.performed -= HandleUiCancel;
                _machineHandle.Dispose();
                _machineHandle = null;
            }
        }

        private void HandleUiCancel(InputAction.CallbackContext context)
        {
            if (IsOpen && !_isClosing)
            {
                RequestCloseFromUi(_openInterfaceId);
            }
        }
    }
}
