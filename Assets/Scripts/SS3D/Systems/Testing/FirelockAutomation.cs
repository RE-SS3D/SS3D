using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.FireSafety;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:firelock: on the round's own map, a remote client sees a pulled fire alarm ring, its
    /// beacons turn and a firelock shut; the reset opens it; and a client that joins while bad air holds one shut sees it
    /// shut from the spawn copy alone.
    /// </summary>
    public sealed class FirelockAutomation : IRemoteProofSteps
    {
        /// <summary>How long a client gives what it should see to arrive: longer than the reset's whole way back to open (seconds).</summary>
        private const float SettleSeconds = 25f;

        /// <summary>How long the host leaves each state up for the client to read (seconds).</summary>
        private const float ShowSeconds = 6f;

        private const float FoulPlasmaMoles = 100f;

        public bool Handles(string opcode) => opcode is "run_fire_drill" or "foul_firelock_for_late_join" or "assert_firelock";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds)
        {
            return opcode switch
            {
                "run_fire_drill" => FireDrill(timeoutSeconds),
                "foul_firelock_for_late_join" => FoulForLateJoin(timeoutSeconds),
                "assert_firelock" => AssertFirelock(args.Length == 1 ? args[0] : string.Empty),
                _ => throw new InvalidOperationException($"FirelockAutomation has no step {opcode}"),
            };
        }

        /// <summary>Server: pulls the alarm beside the firelock nearest the host once a client sees that firelock, then resets it.</summary>
        private static IEnumerator FireDrill(float timeoutSeconds)
        {
            (Firelock firelock, FireAlarmController alarm) = Nearest();
            yield return Wait(() => firelock.NetworkObject.Observers.Any(c => !c.IsLocalClient), timeoutSeconds,
                "run_fire_drill: a remote client to observe the firelock");
            yield return new WaitForSeconds(ShowSeconds);

            if (!firelock.IsOpen)
                throw new InvalidOperationException("run_fire_drill: the firelock was already shut before the alarm");

            alarm.ServerSetAreaRinging(true);
            yield return Wait(() => !firelock.IsOpen, ShowSeconds, "run_fire_drill: the alarm to shut the firelock");
            AirLockOpener airlock = SceneRegistry<AirLockOpener>.All.FirstOrDefault(door => door.IsSealed && !door.IsOpen);
            if (airlock == null)
                throw new InvalidOperationException("run_fire_drill: no shut airlock inside a shut firelock");
            airlock.ServerDebugHoldOpen();
            if (airlock.IsOpen)
                throw new InvalidOperationException("run_fire_drill: an airlock opened inside a shut firelock");

            TestSignal.Emit(firelock, "FirelockShut");
            yield return new WaitForSeconds(ShowSeconds);

            alarm.ServerSetAreaRinging(false);
            yield return Wait(() => firelock.IsOpen, SettleSeconds, "run_fire_drill: the reset to open the firelock");
            yield return Wait(() => !airlock.IsSealed, SettleSeconds, "run_fire_drill: the firelock around the airlock to open");
            airlock.ServerDebugHoldOpen();
            if (!airlock.IsOpen)
                throw new InvalidOperationException("run_fire_drill: the airlock stayed shut once its firelock opened");

            TestSignal.Emit(firelock, "FirelockOpen");
        }

        /// <summary>Server: while the client is away, fills the tiles beside the firelock with plasma, then waits for it to come back.</summary>
        private static IEnumerator FoulForLateJoin(float timeoutSeconds)
        {
            (Firelock firelock, FireAlarmController _) = Nearest();
            yield return Wait(() => RemoteClients() == 0, timeoutSeconds, "foul_firelock_for_late_join: the client to leave");

            AtmosSimulation air = SubSystems.Get<AtmosSubSystem>().Simulation;
            foreach (Vector2Int side in new Vector2Int[] { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left })
                air.DebugAddMoles(new TileCoord(firelock.Tile.MapId, firelock.Tile.Grid + side), AtmosConstants.Plasma, FoulPlasmaMoles);

            yield return Wait(() => !firelock.IsOpen, ShowSeconds, "foul_firelock_for_late_join: the plasma to shut the firelock");
            if (RemoteClients() != 0)
                throw new InvalidOperationException("foul_firelock_for_late_join: the client came back before the firelock shut");

            yield return Wait(() => RemoteClients() > 0, timeoutSeconds, "foul_firelock_for_late_join: the client to come back");
        }

        /// <summary>
        /// Client: <c>open</c>: firelocks are spawned, none is up, and the lights are at full. <c>alarm</c>: a fire
        /// alarm rings, a beacon turns with its lights on, the lights around it are down, and a firelock is up. <c>shut</c>: a firelock is up.
        /// </summary>
        private static IEnumerator AssertFirelock(string state)
        {
            Func<bool> shown = state switch
            {
                "open" => () => Spawned<Firelock>().Any() && !Spawned<Firelock>().Any(IsUp) && Lights(LightPower.FixtureVisual.Normal) > 0
                    && Lights(LightPower.FixtureVisual.Emergency) == 0,
                "alarm" => () => Lights(LightPower.FixtureVisual.Emergency) > 0 && Spawned<FireAlarmController>().Any(alarm => alarm.IsRinging) && Spawned<Firelock>().Any(IsUp)
                    && Spawned<EmergencyBeacon>().Any(beacon => beacon.IsRunning && beacon.GetComponentsInChildren<Light>().All(light => light.enabled)),
                "shut" => () => Spawned<Firelock>().Any(IsUp),
                _ => throw new InvalidOperationException($"assert_firelock takes open, alarm or shut, not {state}"),
            };

            float start = Time.time;
            while (!shown())
            {
                if (Time.time - start > SettleSeconds)
                    throw new TimeoutException($"assert_firelock {state}: after {SettleSeconds}s it sees {Describe()}");
                yield return null;
            }

            TestSignal.Emit(Spawned<Firelock>().First(), "FirelockSeen", $"{state}: {Describe()}");
        }

        /// <summary>Solid, not just synced: the block is in the doorway and the model shows its shut pose.</summary>
        private static bool IsUp(Firelock firelock) =>
            !firelock.IsOpen && firelock.transform.Find("Blocker").gameObject.activeSelf
            && firelock.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).IsName("Shut");

        private static string Describe() =>
            $"{Spawned<Firelock>().Count(IsUp)} of {Spawned<Firelock>().Count()} firelocks up, "
            + $"{Spawned<FireAlarmController>().Count(alarm => alarm.IsRinging)} alarms ringing, "
            + $"{Spawned<EmergencyBeacon>().Count(beacon => beacon.IsRunning)} of {Spawned<EmergencyBeacon>().Count()} beacons turning, "
            + $"{Lights(LightPower.FixtureVisual.Normal)} lights full, {Lights(LightPower.FixtureVisual.Emergency)} low";

        private static int Lights(LightPower.FixtureVisual visual) => Spawned<LightPower>().Count(light => light.Visual == visual);

        private static IEnumerable<T> Spawned<T>()
            where T : Component =>
            InstanceFinder.ClientManager.Objects.Spawned.Values
                .Select(spawned => spawned != null ? spawned.GetComponent<T>() : null)
                .Where(component => component != null);

        /// <summary>The firelock nearest the host's body, and an alarm in an area it borders.</summary>
        private static (Firelock Firelock, FireAlarmController Alarm) Nearest()
        {
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity body))
                throw new InvalidOperationException("The host has no body");

            foreach (Firelock firelock in SceneRegistry<Firelock>.All.OrderBy(f => (f.transform.position - body.transform.position).sqrMagnitude))
            {
                foreach (FireAlarmController alarm in SceneRegistry<FireAlarmController>.All)
                {
                    if (alarm.ServerTryGetArea(out AreaId area) && firelock.Borders(area))
                        return (firelock, alarm);
                }
            }

            throw new InvalidOperationException("The map has no firelock beside an area with a fire alarm");
        }

        private static int RemoteClients() =>
            InstanceFinder.ServerManager.Clients.Values.Count(connection => !connection.IsLocalClient);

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
