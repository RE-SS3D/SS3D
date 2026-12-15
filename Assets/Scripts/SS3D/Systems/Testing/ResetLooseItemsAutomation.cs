using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FishNet;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Entities;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Rounds;
using SS3D.Systems.Rounds.Messages;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:reset-no-loose-items (contributor-scale debt Phase D, step 2): the host lets items go the
    /// ways a round lets them go (an aimed drop, a dropped hand, a dumped toolbox, a destroyed locker) and places a machine
    /// with cells, then ends the round. On both peers the reset must take every item away, so no Item is a scene root
    /// afterwards, and it must never let a stored item go on the way: a released cell turned physical inside its SMES
    /// and flew before its despawn arrived.
    /// </summary>
    public sealed class ResetLooseItemsAutomation : IRemoteProofSteps
    {
        /// <summary>The test room's empty middle room, where the releases happen.</summary>
        private static readonly Vector3 Stage = new(1f, 0f, -2f);

        /// <summary>How long after the station is unloaded the check waits for the last despawns, seconds.</summary>
        private const float SettleSeconds = 4f;

        private static readonly FieldInfo HolderField = typeof(Item).GetField("_holder", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        public bool Handles(string opcode) => opcode is "stage_loose_releases" or "end_round_quickly" or "assert_reset_clean";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "stage_loose_releases" => StageReleases(),
            "end_round_quickly" => EndRound(),
            "assert_reset_clean" => AssertResetClean(timeoutSeconds),
            _ => throw new InvalidOperationException($"ResetLooseItemsAutomation has no step {opcode}"),
        };

        /// <summary>Server: lets items go every way a round does, and places an SMES and an APC with their cells.</summary>
        private static IEnumerator StageReleases()
        {
            Entity host = HostBody();
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            Hands hands = host.GetComponent<Hands>();
            foreach (Hand each in hands.PlayerHands)
                each.ItemInHand?.Delete();

            // An aimed drop and a dropped hand.
            Hand hand = hands.PlayerHands.First();
            Require(items.SpawnItemInContainer(Items.Crowbar, hand.Container), "a crowbar in hand");
            hand.DropToward(host.transform.position + host.transform.forward, hand.transform.position);
            yield return new WaitForSeconds(0.5f);
            Require(items.SpawnItemInContainer(Items.BikeHorn, hand.Container), "a horn in hand");
            hand.Container.Dump();
            yield return new WaitForSeconds(0.5f);

            // A toolbox dumped out on the floor.
            Item toolbox = items.SpawnItem(Items.ToolboxBlue, Stage + Vector3.up * 0.2f, Quaternion.identity);
            AttachedContainer inside = toolbox.GetComponentsInChildren<AttachedContainer>().First();
            Require(items.SpawnItemInContainer(Items.Crowbar, inside), "a crowbar in the toolbox");
            Require(items.SpawnItemInContainer(Items.BikeHorn, inside), "a horn in the toolbox");
            inside.Dump();

            // A locker whose contents spill as it is destroyed.
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            AttachedContainer locker = Place(tiles, "Locker", Stage + new Vector3(1f, 0f, 0f)).GetComponentInChildren<LockerContents>().GetComponent<AttachedContainer>();
            Require(items.SpawnItemInContainer(Items.Medkit, locker), "a medkit in the locker");
            locker.ReleaseForDestruction();

            // Machines whose cells the unload must take away without letting them go.
            Place(tiles, "SMES", Stage + new Vector3(-1f, 0f, 1f));
            Place(tiles, "APC", Stage + new Vector3(-1f, 0f, -1f));
            yield return new WaitForSeconds(1f);
            TestSignal.Emit(host, "LooseReleasesStaged");
        }

        private static GameObject Place(TileSubSystem tiles, string asset, Vector3 at)
        {
            PlaceResult placed = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset(asset), at, Direction.North,
                replaceExisting: false, skipBuildCheck: true);
            if (!placed.Success || placed.Instance == null)
                throw new InvalidOperationException($"stage_loose_releases: no {asset} placed at {at}");

            return placed.Instance;
        }

        /// <summary>Host: ends the round with a short end beat.</summary>
        private static IEnumerator EndRound()
        {
#if UNITY_EDITOR
            SubSystems.Get<RoundSubSystem>().SetEndBeatSecondsForTesting(2);
#endif
            InstanceFinder.ClientManager.Broadcast(new ChangeRoundStateMessage(false));
            yield return null;
        }

        /// <summary>
        /// Either peer: watches every item's holder from now until the station is gone, then looks for Item roots. A stored
        /// item let go while the round winds down, or an Item left in a scene, fails it.
        /// </summary>
        private static IEnumerator AssertResetClean(float timeoutSeconds)
        {
            RoundSubSystem rounds = SubSystems.Get<RoundSubSystem>();
            var watched = new HashSet<Item>();
            var released = new List<string>();
            float start = Time.time;
            bool ended = false;
            float unloadedAt = -1f;
            while (unloadedAt < 0f || Time.time - unloadedAt < SettleSeconds)
            {
                if (Time.time - start > timeoutSeconds * 2f)
                    throw new TimeoutException($"assert_reset_clean: the round never ended and unloaded (state {rounds.CurrentRoundState})");

                Watch(watched, released, () => ended);
                ended |= rounds.CurrentRoundState is RoundState.Ending or RoundState.Stopped;
                if (unloadedAt < 0f && rounds.CurrentRoundState == RoundState.Stopped
                    && rounds.CurrentStationLoadState == StationLoadState.NotLoaded)
                {
                    unloadedAt = Time.time;
                }

                yield return null;
            }

            var problems = new List<string>();
            if (released.Count > 0)
                problems.Add($"the reset let {released.Count} stored items go: {string.Join(", ", released.Distinct().Take(8))}");

            string[] roots = ItemRoots();
            if (roots.Length > 0)
                problems.Add($"{roots.Length} Items left as scene roots: {string.Join(", ", roots.Take(8))}");

            if (problems.Count > 0)
                throw new InvalidOperationException($"assert_reset_clean: {string.Join("; ", problems)}");

            TestSignal.Emit(rounds, "ResetClean", watched.Count.ToString());
        }

        /// <summary>Hooks each item's holder once; a stored item going loose after the round ended is a release.</summary>
        private static void Watch(HashSet<Item> watched, List<string> released, Func<bool> ended)
        {
            // The host's client sees every object, so its spawned list covers the server's too.
            foreach (Item item in InstanceFinder.ClientManager.Objects.Spawned.Values
                         .Where(spawned => spawned != null)
                         .Select(spawned => spawned.GetComponent<Item>())
                         .Where(found => found != null)
                         .ToArray())
            {
                if (!item.IsSceneInstance || !watched.Add(item))
                    continue;

                var holder = (SyncVar<ItemHolder>)HolderField.GetValue(item);
                string name = item.name;
                holder.OnChange += (previous, next, asServer) =>
                {
                    if (ended() && previous.Kind == HolderKind.Container && next.Kind == HolderKind.None)
                        released.Add($"{name}{(asServer ? " (server)" : "")}");
                };
            }
        }

        private static string[] ItemRoots()
        {
            var roots = new List<string>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded)
                    continue;

                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    if (root.TryGetComponent(out Item item) && item.IsSceneInstance)
                        roots.Add($"{root.name} at {root.transform.position}");
                }
            }

            return roots.ToArray();
        }

        private static void Require(Item item, string what)
        {
            if (item == null)
                throw new InvalidOperationException($"stage_loose_releases: {what} didn't spawn");
        }

        private static Entity HostBody()
        {
            foreach (Entity body in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (body != null && body.IsOwner)
                    return body;
            }

            throw new InvalidOperationException("stage_loose_releases: the host has no body");
        }
    }
}
