using System;
using System.Collections;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Firefighting;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:extinguisher: a remote client takes the extinguisher out of a cabinet, takes its safety off
    /// and sprays a hot tile, and the server cools it. The host runs them in the test room.
    /// </summary>
    public sealed class ExtinguisherAutomation : IRemoteProofSteps
    {
        private const string CabinetAsset = "FireExtinguisherCabinet";
        private const float SettleSeconds = 8f;
        private const float HeatKelvin = 2000f;
        private const int Sprays = 2;

        private static readonly Vector3 CabinetWall = new(1f, 0f, 2f);
        private static readonly Vector3 ClientSpot = new(1f, 0f, 1f);
        private static readonly Vector3 HostAside = new(-1.5f, 0f, 0.8f);

        /// <summary>The client sprays south from its spot.</summary>
        private static readonly Vector3 HotSpot = new(1f, 0f, -1f);

        private static ExtinguisherCabinet Subject;

        public bool Handles(string opcode) => opcode is "place_extinguisher" or "assert_extinguisher_used" or "use_extinguisher";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "place_extinguisher" => Place(),
            "assert_extinguisher_used" => AssertUsed(timeoutSeconds),
            "use_extinguisher" => Use(timeoutSeconds),
            _ => throw new InvalidOperationException($"ExtinguisherAutomation has no step {opcode}"),
        };

        /// <summary>Server: puts a cabinet on the wall and the remote body, with empty hands, in front of it.</summary>
        private static IEnumerator Place()
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            Entity client = SubSystems.Get<EntitySubSystem>().SpawnedPlayers.First(body => body != null && !body.IsOwner && body.Owner.IsValid);
            StandAt(OwnBody(), HostAside, Vector3.right);
            foreach (Hand hand in client.GetComponent<Hands>().PlayerHands)
                hand.ItemInHand?.Delete();

            PlaceResult placed = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset(CabinetAsset), CabinetWall, Direction.South,
                replaceExisting: false, skipBuildCheck: true);
            if (!placed.Success || placed.Instance == null || !placed.Instance.TryGetComponent(out Subject))
                throw new InvalidOperationException("place_extinguisher: no cabinet placed");

            yield return Wait(() => Subject.Stored != null, SettleSeconds, "place_extinguisher: the cabinet to fill itself");
            StandAt(client, ClientSpot, Vector3.forward);
        }

        /// <summary>Server: the client took the extinguisher and sprayed, and the hot tile cooled for it.</summary>
        private static IEnumerator AssertUsed(float timeoutSeconds)
        {
            FireExtinguisher extinguisher = Subject.Stored.GetComponent<FireExtinguisher>();
            AtmosSimulation air = SubSystems.Get<AtmosSubSystem>().Simulation;
            yield return Wait(() => extinguisher.SafetyOff, timeoutSeconds, "assert_extinguisher_used: the client to take the safety off");
            SubSystems.Get<AtmosSubSystem>().LedgerSite.SetKelvinNow(
                new TileCoord(air.MapId, Mathf.RoundToInt(HotSpot.x), Mathf.RoundToInt(HotSpot.z)), HeatKelvin, MatterAccount.Admin);
            yield return Wait(() => extinguisher.Water <= ExtinguisherSpray.MaxWater - (Sprays * ExtinguisherSpray.WaterPerSpray), timeoutSeconds,
                "assert_extinguisher_used: the client to spray");
            air.TryGetCellTemperature(new TileCoord(air.MapId, Mathf.RoundToInt(HotSpot.x), Mathf.RoundToInt(HotSpot.z)), out float temperature);
            if (temperature > HeatKelvin * 0.4f)
                throw new InvalidOperationException($"assert_extinguisher_used: the sprayed tile is still {temperature:F0} K");

            if (!Subject.IsOpen || Subject.Stored != null)
                throw new InvalidOperationException("assert_extinguisher_used: the cabinet isn't open and empty");

            TestSignal.Emit(extinguisher, "ExtinguisherUsed", $"{temperature:F0} K, {extinguisher.Water} water");
        }

        /// <summary>Client: sees the extinguisher hang in the shut cabinet, takes it, takes its safety off and sprays; each shows here.</summary>
        private static IEnumerator Use(float timeoutSeconds)
        {
            Entity own = OwnBody();
            yield return Wait(() => TryFindCabinet(own), timeoutSeconds, "use_extinguisher: a cabinet with an extinguisher in front of this body");
            yield return new WaitForSeconds(1f);
            Item item = Subject.Stored;
            if (Vector3.Distance(item.transform.position, Subject.transform.position + (Vector3.up * 1.4f)) > 0.6f)
                throw new InvalidOperationException($"use_extinguisher: the extinguisher shows at {item.transform.position}, not in the cabinet");

            yield return Click(own, Subject.gameObject, Subject.transform.position + Vector3.up, "ExtinguisherCabinetDoor");
            yield return Wait(() => Subject.IsOpen, SettleSeconds, "use_extinguisher: the door to open");
            yield return Click(own, item.gameObject, item.transform.position, "Pickup");
            Hand hand = own.GetComponent<Hands>().SelectedHand;
            yield return Wait(() => hand.ItemInHand == item && Subject.IsOpen && Subject.Stored == null, SettleSeconds,
                "use_extinguisher: the extinguisher in hand and the cabinet open and empty");
            yield return new WaitForSeconds(1f);

            FireExtinguisher extinguisher = item.GetComponent<FireExtinguisher>();
            own.GetComponent<InteractionController>().UseHeldItem();
            yield return Wait(() => extinguisher.SafetyOff, SettleSeconds, "use_extinguisher: the safety to come off");
            yield return new WaitForSeconds(1f);

            for (int spray = 0; spray < Sprays; spray++)
            {
                int water = extinguisher.Water;
                int shown = ExtinguisherSprayVfx.Shown;
                yield return Click(own, item.gameObject, HotSpot, "SprayExtinguisher");
                yield return Wait(() => extinguisher.Water < water, SettleSeconds, "use_extinguisher: the spray to cost water");
                yield return Wait(() => ExtinguisherSprayVfx.Shown > shown, SettleSeconds, "use_extinguisher: the spray to show on this client");
                yield return new WaitForSeconds(ExtinguisherSpray.CooldownSeconds + 0.3f);
            }

            TestSignal.Emit(extinguisher, "ExtinguisherSprayed", extinguisher.Water.ToString());
        }

        private static bool TryFindCabinet(Entity own)
        {
            Subject = InstanceFinder.ClientManager.Objects.Spawned.Values
                .Select(spawned => spawned != null ? spawned.GetComponent<ExtinguisherCabinet>() : null)
                .FirstOrDefault(cabinet => cabinet != null && Vector3.Distance(cabinet.transform.position, own.transform.position) < 1.6f);
            return Subject != null && Subject.Stored != null;
        }

        private static IEnumerator Click(Entity own, GameObject target, Vector3 point, string interaction)
        {
            string refusal = null;
            for (float waited = 0f; waited < 3f; waited += Time.deltaTime)
            {
                refusal = RunInteraction(own, target, point, interaction);
                if (refusal == null)
                    yield break;

                yield return null;
            }

            throw new InvalidOperationException($"{interaction} on {target.name}: {refusal}");
        }

        private static string RunInteraction(Entity own, GameObject target, Vector3 point, string interaction)
        {
#if UNITY_EDITOR
            return own.GetComponent<InteractionController>().RunInteractionForTesting(target, point, interaction, IntentType.Help);
#else
            return "RunInteractionForTesting is editor-only";
#endif
        }

        private static void StandAt(Entity body, Vector3 at, Vector3 facing)
        {
            at.y = body.transform.position.y;
            BodyMover.ServerTeleport(body.gameObject, at, Quaternion.LookRotation(facing));
        }

        private static Entity OwnBody()
        {
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity))
                throw new InvalidOperationException("ExtinguisherAutomation: this process has no body");

            return entity;
        }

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
