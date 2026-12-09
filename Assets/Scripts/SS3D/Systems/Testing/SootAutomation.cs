using System;
using System.Collections;
using FishNet;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Entities;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:soot (plan <c>plasma-ignition</c>): the server chars the floor round a remote body and
    /// soots everything it wears; that client checks it draws both, once live and once again after reconnecting, when
    /// the whole set arrives as a late joiner's initial state.
    /// </summary>
    public static class SootAutomation
    {
        private const int Radius = 2;
        private const float Level = 0.8f;
        private static readonly int BoundsId = Shader.PropertyToID("_SS3DScorchBounds");

        public static bool Handles(string opcode) => opcode is "soot_client" or "assert_soot_seen" or "assert_scorch_seen";

        public static IEnumerator Run(string opcode, float timeoutSeconds)
        {
            switch (opcode)
            {
                case "soot_client":
                    TestSignal.Emit(nameof(SootAutomation), "Sooted", SootClient());
                    break;
                case "assert_soot_seen":
                    yield return AssertSootSeen(timeoutSeconds);
                    break;
                case "assert_scorch_seen":
                    yield return Wait(ScorchDrawn, timeoutSeconds, "assert_scorch_seen scorch texture");
                    TestSignal.Emit(nameof(SootAutomation), "ScorchSeen");
                    break;
                default:
                    throw new InvalidOperationException($"SootAutomation has no step {opcode}");
            }
        }

        /// <summary>Server: scorches the tiles round the first remote body and soots every garment it wears.</summary>
        private static string SootClient()
        {
            foreach (Entity body in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (body == null || body.IsOwner)
                    continue;

                TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
                AtmosSubSystem atmos = SubSystems.Get<AtmosSubSystem>();
                TileCoord centre = tiles.QueryService.WorldToTile(body.transform.position, tiles.CurrentMap.MapId);
                for (int x = -Radius; x <= Radius; x++)
                {
                    for (int z = -Radius; z <= Radius; z++)
                        atmos.ServerScorch(new TileCoord(centre.MapId, centre.Grid.x + x, centre.Grid.y + z), Level);
                }

                int garments = 0;
                foreach ((ClothType _, Item item) in body.GetComponent<ClothesDisplayer>().ServerShownClothes())
                {
                    if (item == null || !item.TryGetComponent(out ClothSoot soot))
                        continue;

                    for (int zone = 0; zone < HealthConstants.ZoneCount; zone++)
                        soot.ServerLevels[zone] = Level;
                    soot.ServerPublish(CharacterSootRules.Pack(soot.ServerLevels));
                    garments++;
                }

                if (garments == 0)
                    throw new InvalidOperationException("soot_client: the remote body wears no garment with ClothSoot");
                return $"{centre} garments={garments}";
            }

            throw new InvalidOperationException("soot_client: no remote body");
        }

        /// <summary>Client: the floor char reached the shaders, and its own body shows a sooted garment.</summary>
        private static IEnumerator AssertSootSeen(float timeoutSeconds)
        {
            yield return Wait(ScorchDrawn, timeoutSeconds, "assert_soot_seen scorch texture");

            Entity own = null;
            yield return Wait(() => SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out own),
                timeoutSeconds, "assert_soot_seen embarked");
            ClothesDisplayer clothes = own.GetComponent<ClothesDisplayer>();
            yield return Wait(() => AnySootedGarment(clothes), timeoutSeconds, "assert_soot_seen garment soot");
            TestSignal.Emit(nameof(SootAutomation), "SootSeen");
        }

        private static bool ScorchDrawn() => Shader.GetGlobalVector(BoundsId).z > 0f;

        private static bool AnySootedGarment(ClothesDisplayer clothes)
        {
            foreach (ClothType type in Enum.GetValues(typeof(ClothType)))
            {
                if (clothes.TryGetShownCloth(type, out Item item) && item.TryGetComponent(out ClothSoot soot) && soot.Packed != 0UL)
                    return true;
            }

            return false;
        }

        private static IEnumerator Wait(Func<bool> condition, float timeoutSeconds, string label)
        {
            float startTime = Time.time;
            while (!condition())
            {
                if (Time.time - startTime > timeoutSeconds)
                    throw new TimeoutException($"Timed out after {timeoutSeconds}s waiting for {label}");
                yield return null;
            }
        }
    }
}
