using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FishNet;
using FishNet.Connection;
using SS3D.Core;
using SS3D.Systems.Atmospherics.Pipes;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:atmos-feedback: a remote client sees the station gas pump's status lamp follow the host
    /// switching it, and an air alarm the host opens for the client lists its devices with their room and line pressures.
    /// The air alarm's panel lives in <c>SS3D.UI.MachineInterface</c>, which this assembly can't reference, so its controller,
    /// subsystem and view model are reached by name.
    /// </summary>
    public sealed class AtmosFeedbackAutomation : IRemoteProofSteps
    {
        private const string MachineInterfaceAssembly = "SS3D.UI.MachineInterface";

        /// <summary>How long a client gives the synced state to arrive (seconds).</summary>
        private const float SettleSeconds = 8f;

        public bool Handles(string opcode) => opcode is "set_station_pump" or "assert_pump_lamp"
            or "open_air_alarm_for_client" or "assert_air_alarm_pressures";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds)
        {
            string arg = args.Length >= 1 ? args[0] : string.Empty;
            return opcode switch
            {
                "set_station_pump" => SetPump(arg, timeoutSeconds),
                "assert_pump_lamp" => AssertLamp(arg),
                "open_air_alarm_for_client" => OpenAirAlarm(timeoutSeconds),
                "assert_air_alarm_pressures" => AssertPressures(),
                _ => throw new InvalidOperationException($"AtmosFeedbackAutomation has no step {opcode}"),
            };
        }

        /// <summary>Server: switches the station's gas pump <c>on</c> or <c>off</c>, once a remote client observes it.</summary>
        private static IEnumerator SetPump(string state, float timeoutSeconds)
        {
            if (state is not ("on" or "off"))
                throw new InvalidOperationException($"set_station_pump takes on or off, not {state}");

            AtmosPumpController pump = ServerSpawned<AtmosPumpController>().FirstOrDefault();
            if (pump == null)
                throw new InvalidOperationException("set_station_pump: the station has no gas pump");
            if (state == "on" && !pump.IsPowered())
                throw new InvalidOperationException("set_station_pump on: the station's pump has no power, so its lamp stays dark");

            yield return Wait(() => pump.NetworkObject.Observers.Any(c => !c.IsLocalClient), timeoutSeconds,
                "set_station_pump: a remote client to observe the pump");
            pump.ServerSetEnabled(state == "on");
            TestSignal.Emit(pump, "PumpSwitched", state);
        }

        /// <summary>Client: the pump's lamp shows <c>off</c> (dark) or <c>lit</c> (amber or green) within <see cref="SettleSeconds"/>.</summary>
        private static IEnumerator AssertLamp(string state)
        {
            if (state is not ("off" or "lit"))
                throw new InvalidOperationException($"assert_pump_lamp takes off or lit, not {state}");

            AtmosPumpController pump = null;
            yield return Wait(() => (pump = ClientPump()) != null, SettleSeconds, "assert_pump_lamp: the pump on this client");

            float start = Time.time;
            while (!Shows(Lamp(pump), state))
            {
                if (Time.time - start > SettleSeconds)
                {
                    throw new TimeoutException($"assert_pump_lamp {state}: after {SettleSeconds}s the lamp is {LampName(pump)} "
                        + $"(enabled {pump.IsEnabled}, powered {pump.IsPowered()})");
                }

                yield return null;
            }

            TestSignal.Emit(pump, "PumpLampSeen", LampName(pump));
        }

        /// <summary>
        /// Server: opens, for the remote client, the first air alarm whose room has a device with a line under it.
        /// </summary>
        private static IEnumerator OpenAirAlarm(float timeoutSeconds)
        {
            yield return Wait(() => RemoteClient() != null, timeoutSeconds, "open_air_alarm_for_client: a remote client");
            NetworkConnection client = RemoteClient();

            Type controllerType = Type.GetType($"SS3D.UI.MachineInterface.AirAlarmInterfaceController, {MachineInterfaceAssembly}")
                ?? throw new InvalidOperationException("open_air_alarm_for_client: no AirAlarmInterfaceController type");
            MethodInfo open = BaseMethod(controllerType, "OpenInterfaceForViewer");

            List<AtmosAreaPortRecord> ports = new();
            foreach (AirAlarmController alarm in ServerSpawned<AirAlarmController>())
            {
                ports.Clear();
                if (!AtmosAreaDeviceQuery.TryCollectAreaPorts(alarm.AreaId, ports)
                    || !ports.Any(port => port.RoomKpa > 0f && !float.IsNaN(port.LineKpa) && port.LineKpa > 0f))
                    continue;

                Component controller = alarm.GetComponent(controllerType);
                if (controller == null)
                    continue;

                open.Invoke(controller, new object[] { client });
                TestSignal.Emit(alarm, "AirAlarmOpened", $"{ports.Count} devices");
                yield break;
            }

            throw new InvalidOperationException("open_air_alarm_for_client: no air alarm has a device with gas in its line");
        }

        /// <summary>
        /// Client: an air alarm panel is open and lists a device with a room pressure and a line pressure, both above zero.
        /// </summary>
        private static IEnumerator AssertPressures()
        {
            Type subsystemType = Type.GetType($"SS3D.UI.MachineInterface.MachineInterfaceSubSystem, {MachineInterfaceAssembly}")
                ?? throw new InvalidOperationException("assert_air_alarm_pressures: no MachineInterfaceSubSystem type");
            FieldInfo openModel = subsystemType.GetField("_openModel", BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("assert_air_alarm_pressures: MachineInterfaceSubSystem has no _openModel");

            MethodInfo getSubsystem = typeof(SubSystems).GetMethod(nameof(SubSystems.GetOrNull)).MakeGenericMethod(subsystemType);
            string seen = "nothing open";
            float start = Time.time;
            while (true)
            {
                object subsystem = getSubsystem.Invoke(null, null);
                object model = subsystem != null ? openModel.GetValue(subsystem) : null;
                if (model != null && model.GetType().Name == "AirAlarmInterfaceViewModel")
                {
                    seen = DescribeDevices(model, out bool hasBoth);
                    if (hasBoth)
                        break;
                }
                else if (model != null)
                {
                    seen = model.GetType().Name;
                }

                if (Time.time - start > SettleSeconds)
                    throw new TimeoutException($"assert_air_alarm_pressures: after {SettleSeconds}s the client shows {seen}");

                yield return null;
            }

            TestSignal.Emit(nameof(AtmosFeedbackAutomation), "AirAlarmPressuresSeen", seen);
        }

        /// <summary>The model's devices as "name room/line" and whether one has both pressures above zero.</summary>
        private static string DescribeDevices(object model, out bool hasBoth)
        {
            hasBoth = false;
            if (model.GetType().GetProperty("ConnectedDevices")?.GetValue(model) is not IEnumerable devices)
                return "an air alarm with no device list";

            List<string> rows = new();
            foreach (object device in devices)
            {
                Type type = device.GetType();
                float room = (float)type.GetField("RoomKpa").GetValue(device);
                float line = (float)type.GetField("LineKpa").GetValue(device);
                string name = type.GetField("Id")?.GetValue(device) as string;
                rows.Add($"{name} {room:0.#}/{line:0.#}");
                hasBoth |= room > 0f && !float.IsNaN(line) && line > 0f;
            }

            return rows.Count == 0 ? "an air alarm with no devices" : $"air alarm devices (room/line kPa): {string.Join(", ", rows)}";
        }

        private static IEnumerable<T> ServerSpawned<T>() where T : Component =>
            InstanceFinder.ServerManager.Objects.Spawned.Values
                .Select(spawned => spawned != null ? spawned.GetComponent<T>() : null)
                .Where(component => component != null);

        private static AtmosPumpController ClientPump() =>
            InstanceFinder.ClientManager.Objects.Spawned.Values
                .Select(spawned => spawned != null ? spawned.GetComponent<AtmosPumpController>() : null)
                .FirstOrDefault(pump => pump != null);

        /// <summary>The lamp's current material: the body's status-strip slot, or a <c>RunningLamp</c> block on art without one.</summary>
        private static Material Lamp(AtmosPumpController pump)
        {
            Transform block = pump.transform.Find("RunningLamp");
            MeshRenderer renderer = block != null ? block.GetComponent<MeshRenderer>() : pump.GetComponent<MeshRenderer>();
            if (renderer == null)
                return null;

            return renderer.sharedMaterials.FirstOrDefault(material =>
                material != null && material.name.StartsWith("AtmosRunningLamp", StringComparison.Ordinal));
        }

        private static string LampName(AtmosPumpController pump)
        {
            Material lamp = Lamp(pump);
            return lamp != null ? lamp.name : "missing";
        }

        private static bool Shows(Material lamp, string state)
        {
            if (lamp == null)
                return false;

            return state == "off" ? lamp.name.EndsWith("Off", StringComparison.Ordinal)
                : lamp.name.EndsWith("Idle", StringComparison.Ordinal) || lamp.name.EndsWith("Flowing", StringComparison.Ordinal);
        }

        private static MethodInfo BaseMethod(Type type, string name)
        {
            for (Type current = type; current != null; current = current.BaseType)
            {
                MethodInfo method = current.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
                if (method != null)
                    return method;
            }

            throw new InvalidOperationException($"{type.Name} has no {name}");
        }

        private static NetworkConnection RemoteClient() =>
            InstanceFinder.ServerManager.Clients.Values.FirstOrDefault(connection => !connection.IsLocalClient);

        private static IEnumerator Wait(Func<bool> condition, float timeoutSeconds, string label)
        {
            float start = Time.time;
            while (!condition())
            {
                if (Time.time - start > timeoutSeconds)
                    throw new TimeoutException($"Timed out after {timeoutSeconds}s waiting for {label}");
                yield return null;
            }
        }
    }
}
