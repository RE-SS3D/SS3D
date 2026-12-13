using System;
using System.Collections;
using System.Linq;
using FishNet;
using FishNet.Transporting;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Tile.MapEditor.ObjectSettings;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:object-settings: a remote client reads and edits the station gas pump's settings through
    /// the broadcasts the Select tool's Settings panel sends (<see cref="ObjectSettingsRequest"/>, <see cref="ObjectSettingsEdit"/>,
    /// <see cref="ObjectSettingsReply"/>). With the map editor closed it is refused and nothing changes; with it open, the
    /// server applies the edit, clamps an out-of-range value and the host sees the pump switch off.
    /// </summary>
    public sealed class ObjectSettingsAutomation : IRemoteProofSteps
    {
        private const string Key = "atmos-device";
        private const string OnField = "enabled";
        private const string TargetField = "targetOutletPressureKpa";

        /// <summary>How long a client waits for the server's reply (seconds).</summary>
        private const float ReplySeconds = 8f;

        private static ObjectSettingsReply? LastReply;
        private static bool Listening;

        public bool Handles(string opcode) => opcode is "station_pump_on" or "wait_station_pump_off"
            or "settings_edit_refused" or "settings_expect" or "settings_edit";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds)
        {
            return opcode switch
            {
                "station_pump_on" => PumpOn(),
                "wait_station_pump_off" => WaitPumpOff(timeoutSeconds),
                "settings_edit_refused" => EditRefused(),
                "settings_expect" => Expect(Arg(args, 0, opcode), Arg(args, 1, opcode)),
                "settings_edit" => Edit(Arg(args, 0, opcode), Arg(args, 1, opcode), args.Length >= 3 ? args[2] : Arg(args, 1, opcode)),
                _ => throw new InvalidOperationException($"ObjectSettingsAutomation has no step {opcode}"),
            };
        }

        /// <summary>Server: switches the station's gas pump on, so a client edit has something to turn off.</summary>
        private static IEnumerator PumpOn()
        {
            AtmosPumpController pump = ServerPump();
            pump.ServerSetEnabled(true);
            TestSignal.Emit(pump, "PumpOn");
            yield return null;
        }

        /// <summary>Server: waits for the pump to be switched off by the client's edit.</summary>
        private static IEnumerator WaitPumpOff(float timeoutSeconds)
        {
            AtmosPumpController pump = ServerPump();
            float start = Time.time;
            while (pump.IsEnabled)
            {
                if (Time.time - start > timeoutSeconds)
                    throw new TimeoutException($"wait_station_pump_off: the pump is still on after {timeoutSeconds}s");
                yield return null;
            }

            TestSignal.Emit(pump, "PumpOffByClient");
        }

        /// <summary>Client, editor closed: an edit comes back refused.</summary>
        private static IEnumerator EditRefused()
        {
            yield return Send(new ObjectSettingsEdit { ObjectId = ClientPumpId(), Key = Key, Field = OnField, Value = "false" });
            ObjectSettingsReply reply = LastReply.Value;
            if (string.IsNullOrEmpty(reply.Refusal))
                throw new InvalidOperationException($"settings_edit_refused: the server accepted an edit with the editor closed ({Describe(reply)})");

            TestSignal.Emit(nameof(ObjectSettingsAutomation), "SettingsRefused", reply.Refusal);
        }

        /// <summary>Client: asks for the pump's settings and checks <paramref name="field"/> reads <paramref name="value"/>.</summary>
        private static IEnumerator Expect(string field, string value)
        {
            yield return Send(new ObjectSettingsRequest { ObjectId = ClientPumpId() });
            Check("settings_expect", LastReply.Value, field, value);
        }

        /// <summary>
        /// Client: sets <paramref name="field"/> to <paramref name="value"/>; the reply must read <paramref name="expected"/>,
        /// or the field's own maximum for <c>max</c>.
        /// </summary>
        private static IEnumerator Edit(string field, string value, string expected)
        {
            yield return Send(new ObjectSettingsEdit { ObjectId = ClientPumpId(), Key = Key, Field = Resolve(field), Value = value });
            Check($"settings_edit {field} {value}", LastReply.Value, field, expected);
        }

        private static void Check(string step, ObjectSettingsReply reply, string field, string value)
        {
            if (!string.IsNullOrEmpty(reply.Refusal))
                throw new InvalidOperationException($"{step}: refused: {reply.Refusal}");

            string name = Resolve(field);
            ObjectSettingsField found = reply.Fields.FirstOrDefault(f => f.Key == Key && f.Field == name);
            if (found.Field == null)
                throw new InvalidOperationException($"{step}: no {Key}.{name} in {Describe(reply)}");
            if (value == "max")
                value = Mathf.RoundToInt(found.Max).ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (found.Value != value)
                throw new InvalidOperationException($"{step}: {name} reads {found.Value}, not {value} ({Describe(reply)})");

            TestSignal.Emit(nameof(ObjectSettingsAutomation), "SettingsSeen", Describe(reply));
        }

        /// <summary>Client: sends <paramref name="message"/> and waits for the server's reply to it.</summary>
        private static IEnumerator Send<T>(T message) where T : struct, FishNet.Broadcast.IBroadcast
        {
            if (!Listening)
            {
                InstanceFinder.ClientManager.RegisterBroadcast<ObjectSettingsReply>(OnReply);
                Listening = true;
            }

            LastReply = null;
            InstanceFinder.ClientManager.Broadcast(message);
            float start = Time.time;
            while (LastReply == null)
            {
                if (Time.time - start > ReplySeconds)
                    throw new TimeoutException($"No settings reply after {ReplySeconds}s");
                yield return null;
            }
        }

        private static void OnReply(ObjectSettingsReply reply, Channel channel) => LastReply = reply;

        private static string Resolve(string field) => field switch
        {
            "on" => OnField,
            "target" => TargetField,
            _ => field,
        };

        private static string Describe(ObjectSettingsReply reply) =>
            $"{reply.Title}: " + string.Join(", ", (reply.Fields ?? Array.Empty<ObjectSettingsField>()).Select(f => $"{f.Field}={f.Value}"));

        private static AtmosPumpController ServerPump()
        {
            AtmosPumpController pump = InstanceFinder.ServerManager.Objects.Spawned.Values
                .Select(spawned => spawned != null ? spawned.GetComponent<AtmosPumpController>() : null)
                .FirstOrDefault(found => found != null);
            return pump != null ? pump : throw new InvalidOperationException("The station has no gas pump");
        }

        private static int ClientPumpId()
        {
            AtmosPumpController pump = InstanceFinder.ClientManager.Objects.Spawned.Values
                .Select(spawned => spawned != null ? spawned.GetComponent<AtmosPumpController>() : null)
                .FirstOrDefault(found => found != null);
            return pump != null ? pump.NetworkObject.ObjectId : throw new InvalidOperationException("The client sees no gas pump");
        }

        private static string Arg(string[] args, int index, string opcode) =>
            args.Length > index ? args[index] : throw new InvalidOperationException($"{opcode} is missing argument {index + 1}");
    }
}
