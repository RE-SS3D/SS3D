using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Systems.Bots;
using SS3D.Systems.Entities;
using SS3D.Systems.Health;
using SS3D.Systems.Liquids;
using SS3D.Systems.Npc;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.SpawnPoints;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:cleanbot (bots.md): a remote client sees the server's Cleanbot mop blood, get switched off
    /// and locked, and destroyed; one that rejoins finds it still off and locked, and gets the patrol beacons and gas markers.
    /// </summary>
    public sealed class CleanbotAutomation : IRemoteProofSteps
    {
        private const float BloodLitres = 0.3f;

        /// <summary>Firststation's patrol beacons (bots.md §3).</summary>
        private const int FirststationBeacons = 11;

        private static Vector3 BloodAt;

        public bool Handles(string opcode) => opcode is "cleanbot_mops" or "cleanbot_switch_off" or "cleanbot_destroy"
            or "assert_cleanbot_mops" or "assert_cleanbot_off" or "assert_cleanbot_markers" or "assert_cleanbot_gone";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "cleanbot_mops" => Mops(timeoutSeconds),
            "cleanbot_switch_off" => SwitchOff(),
            "cleanbot_destroy" => Destroy(),
            "assert_cleanbot_mops" => AssertMops(timeoutSeconds),
            "assert_cleanbot_off" => AssertOff(timeoutSeconds),
            "assert_cleanbot_markers" => AssertMarkers(timeoutSeconds),
            "assert_cleanbot_gone" => AssertGone(timeoutSeconds),
            _ => throw new InvalidOperationException($"CleanbotAutomation has no step {opcode}"),
        };

        /// <summary>Server: blood by the remote body and a Cleanbot a few tiles off; waits until the blood is gone.</summary>
        private static IEnumerator Mops(float timeoutSeconds)
        {
            NpcSubSystem npcs = SubSystems.Get<NpcSubSystem>();
            if (NpcCatalog.Instance == null || !NpcCatalog.Instance.TryGet(BotSpawns.CleanbotId, out NpcActor prefab))
                throw new InvalidOperationException("cleanbot_mops: the catalog has no cleanbot");

            Vector3 body = RemoteBody().transform.position;
            BloodAt = Open(npcs.Navigator, prefab.Profile, body, 1, 2);
            Vector3 spot = Open(npcs.Navigator, prefab.Profile, BloodAt, 3, 4);
            FloorLiquidSubSystem liquids = SubSystems.Get<FloorLiquidSubSystem>();
            if (!liquids.Moves.Pour(BloodAt, MatterSite.External(MatterAccount.Admin), CoreReagents.Blood, BloodLitres))
                throw new InvalidOperationException($"cleanbot_mops: no floor for blood at {BloodAt}");

            npcs.ServerSpawn(prefab, spot, Quaternion.identity);
            yield return Wait(() => liquids.ServerLitresAt(BloodAt) <= 0.001f, timeoutSeconds, "cleanbot_mops the blood gone",
                () => $"litres={liquids.ServerLitresAt(BloodAt):F3}");
            TestSignal.Emit(nameof(CleanbotAutomation), "BloodMopped");
        }

        /// <summary>Server: someone with access unlocks it, switches it off and locks it again.</summary>
        private static IEnumerator SwitchOff()
        {
            BotControls bot = Bot();
            if (bot == null)
                throw new InvalidOperationException("cleanbot_switch_off: no cleanbot");

            // The swipe of a Service or Science ID: the access rule itself is EditMode's (BotRulesTests).
            FieldInfo[] fields = typeof(BotControls).GetFields(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            FieldInfo field = fields.FirstOrDefault(f => f.Name.Contains("locked", StringComparison.OrdinalIgnoreCase) && f.FieldType == typeof(SyncVar<bool>));
            if (field == null || field.GetValue(bot) is not SyncVar<bool> locked)
                throw new InvalidOperationException("cleanbot_switch_off: no lock SyncVar among " + string.Join(", ", fields.Select(f => $"{f.Name}:{f.FieldType.Name}")));

            locked.Value = false;
            if (!bot.ServerUse(BotControl.Power, null) || !bot.ServerUse(BotControl.Lock, null))
                throw new InvalidOperationException("cleanbot_switch_off: refused");

            TestSignal.Emit(nameof(CleanbotAutomation), "SwitchedOff", $"on={bot.IsOn} locked={bot.IsLocked}");
            yield break;
        }

        private static IEnumerator Destroy()
        {
            BotControls bot = Bot();
            if (bot == null)
                throw new InvalidOperationException("cleanbot_destroy: no cleanbot");

            NpcActor actor = bot.GetComponent<NpcActor>();
            actor.Health.ServerApplyHit(new CreatureHit(actor.Profile.MaxHealth * 2f, 0f, 0f, 0f, actor.transform.position + Vector3.forward));
            TestSignal.Emit(nameof(CleanbotAutomation), "Destroyed");
            yield break;
        }

        /// <summary>Client: its own copy of the bot drives off, reads as cleaning, and the blood goes from its floor.</summary>
        private static IEnumerator AssertMops(float timeoutSeconds)
        {
            yield return Wait(() => Bot() != null, timeoutSeconds, "assert_cleanbot_mops a cleanbot");
            BotControls bot = Bot();
            Vector3 start = bot.transform.position;
            bool moved = false, cleaning = false;
            yield return Wait(() =>
            {
                moved |= (bot.transform.position - start).magnitude > 0.5f;
                cleaning |= bot.IsCleaning;
                return moved && cleaning;
            }, timeoutSeconds, "assert_cleanbot_mops", () => $"moved={moved} cleaning={cleaning} on={bot.IsOn} locked={bot.IsLocked}");
            yield return Wait(() => !bot.IsCleaning, timeoutSeconds, "assert_cleanbot_mops done cleaning");
            TestSignal.Emit(nameof(CleanbotAutomation), "MopSeen", $"on={bot.IsOn} locked={bot.IsLocked} patrols={bot.Patrols}");
        }

        /// <summary>Client: the bot reads as off and locked, and stands still.</summary>
        private static IEnumerator AssertOff(float timeoutSeconds)
        {
            yield return Wait(() => Bot() is { IsOn: false, IsLocked: true }, timeoutSeconds, "assert_cleanbot_off",
                () => Bot() is { } bot ? $"on={bot.IsOn} locked={bot.IsLocked}" : "no cleanbot");
            // Switched off mid-stride, it finishes the step it was taking; after that it must stand still.
            yield return new WaitForSeconds(1.5f);
            BotControls off = Bot();
            Vector3 at = off.transform.position;
            yield return new WaitForSeconds(2f);
            if ((off.transform.position - at).magnitude > 0.1f)
                throw new InvalidOperationException($"assert_cleanbot_off: an off bot moved {(off.transform.position - at).magnitude:F2} m");

            TestSignal.Emit(nameof(CleanbotAutomation), "OffSeen", $"damage={off.Damage}");
        }

        /// <summary>Client: the map's patrol beacons, and its gas markers, reached this client.</summary>
        private static IEnumerator AssertMarkers(float timeoutSeconds)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            int Beacons() => tiles.SpawnPoints.Records.Count(PatrolBeaconRoute.IsBeacon);
            yield return Wait(() => Beacons() == FirststationBeacons && tiles.GasMarkers.Records.Count > 0, timeoutSeconds,
                "assert_cleanbot_markers", () => $"beacons={Beacons()} gas={tiles.GasMarkers.Records.Count}");
            TestSignal.Emit(nameof(CleanbotAutomation), "MarkersSeen", $"beacons={Beacons()} gas={tiles.GasMarkers.Records.Count}");
        }

        /// <summary>Client: the destroyed bot is gone from this client too.</summary>
        private static IEnumerator AssertGone(float timeoutSeconds)
        {
            yield return Wait(() => Bot() == null, timeoutSeconds, "assert_cleanbot_gone");
            TestSignal.Emit(nameof(CleanbotAutomation), "GoneSeen");
        }

        private static BotControls Bot()
        {
            foreach (NpcActor npc in SceneRegistry<NpcActor>.All)
            {
                if (npc != null && npc.TryGetComponent(out BotControls bot))
                    return bot;
            }

            return null;
        }

        /// <summary>An open tile <paramref name="near"/> to <paramref name="far"/> tiles from a point.</summary>
        private static Vector3 Open(NpcNavigator navigator, NpcProfile profile, Vector3 from, int near, int far)
        {
            for (int distance = near; distance <= far; distance++)
            {
                for (int angle = 0; angle < 360; angle += 45)
                {
                    Vector2Int cell = navigator.ToCell(from + (Quaternion.Euler(0f, angle, 0f) * Vector3.forward * distance));
                    if (navigator.IsPassableNow(profile.NavMode, cell))
                    {
                        Vector3 spot = navigator.ToWorld(cell);
                        spot.y = 0f;
                        return spot;
                    }
                }
            }

            throw new InvalidOperationException($"cleanbot: no open tile near {from}");
        }

        private static Entity RemoteBody()
        {
            foreach (Entity body in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (body != null && !body.IsOwner)
                    return body;
            }

            throw new InvalidOperationException("cleanbot_mops: no remote body");
        }

        private static IEnumerator Wait(Func<bool> condition, float timeoutSeconds, string label, Func<string> detail = null)
        {
            float startTime = Time.time;
            while (!condition())
            {
                if (Time.time - startTime > timeoutSeconds)
                    throw new TimeoutException($"Timed out after {timeoutSeconds}s waiting for {label} {detail?.Invoke()}");
                yield return null;
            }
        }
    }
}
