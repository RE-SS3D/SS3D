#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// Optional side-effects for optimistic control application (e.g. APC channel diagnostics).
    /// </summary>
    public readonly struct MachineOptimisticControlCallbacks
    {
        public MachineOptimisticControlCallbacks(Action<string, bool> channelToggled)
        {
            ChannelToggled = channelToggled;
        }

        public Action<string, bool> ChannelToggled { get; }
    }

    /// <summary>
    /// Client-side optimistic mutations for an open machine view-model type.
    /// </summary>
    public interface IMachineOptimisticControlHandler
    {
        Type ViewModelType { get; }

        void ApplyBool(object model, byte controlId, bool isOn, MachineOptimisticControlCallbacks callbacks);

        void ApplyNumeric(object model, byte controlId, float delta, MachineOptimisticControlCallbacks callbacks);

        void ApplyAction(object model, byte controlId, int value, MachineOptimisticControlCallbacks callbacks);
    }

    /// <summary>
    /// Registry of optimistic control handlers keyed by view-model type.
    /// </summary>
    public static class MachineOptimisticControlRegistry
    {
        private static readonly System.Collections.Generic.Dictionary<Type, IMachineOptimisticControlHandler> Handlers = new();

        private static bool Registered;

        public static void EnsureRegistered()
        {
            if (Registered)
            {
                return;
            }

            Register(new ApcOptimisticControlHandler());
            Register(new SmesOptimisticControlHandler());
            Register(new VendingOptimisticControlHandler());
            Register(new ScrubberOptimisticControlHandler());
            Register(new VentOptimisticControlHandler());
            Register(new PumpOptimisticControlHandler());
            Register(new CanisterOptimisticControlHandler());
            Register(new DisposalUnitOptimisticControlHandler());
            Register(new GravityGeneratorOptimisticControlHandler());
            Register(new GeneratorOptimisticControlHandler());
            Register(new FilterOptimisticControlHandler());
            Register(new MixerOptimisticControlHandler());
            Register(new AirAlarmOptimisticControlHandler());
            Registered = true;
        }

        public static void Register(IMachineOptimisticControlHandler handler)
        {
            Handlers[handler.ViewModelType] = handler;
        }

        public static bool TryGet(Type viewModelType, out IMachineOptimisticControlHandler handler) =>
            Handlers.TryGetValue(viewModelType, out handler);
    }
}
