using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: gibbing a player hands them to a ghost, throws the body out as parts and takes it away; a body whose player can't be handed over stays a corpse, visible and whole (health.md §4, HumanGibbing); a burst is heard, and a foot on guts squishes (GibAudio) · Not cheaper because: needs a live round, the ghost swap and the spawn path on a networked host
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Respawn)]
    public class GibScenarios : ScenarioFixture
    {
        [UnityTearDown]
        public IEnumerator DryTheFloor()
        {
            if (SubSystems.TryGet(out FloorLiquidSubSystem liquids))
                liquids.ServerClear();
            yield break;
        }

        [UnityTest]
        public IEnumerator GibbedPlayer_IsAGhost_AndTheBodyIsGone()
        {
            ChangesRoom = true; // The blood is warm, and warms the room.
            Entity body = HostEntity;
            Mind mind = body.Mind;
            yield return Console.Expect($"gib {ServerHelpers.LocalCkey}", "Gibbed");

            yield return WaitFor(() => HostEntity != null && HostEntity.GetComponent<HumanoidGhostController>() != null,
                "the gibbed player becomes a ghost");
            Assert.AreEqual(mind, HostEntity.Mind, "The ghost has the player's mind");
            Assert.GreaterOrEqual(LooseParts(), 6, "The head, the torso and four limbs lie loose");
            yield return WaitFor(() => body == null, "the burst body is taken away", 3f);
            Assert.IsTrue(HostEntity != null && HostEntity.IsSpawned, "The ghost outlives the body");
        }

        // Playtest 2026-12-16: a burst body logged "Requested tile asset … was not found" for each of its parts, and the parts
        // outlived the round's unload as reset leftovers, then "Destroying untracked item" warnings at the next load.
        [UnityTest]
        public IEnumerator BurstBodyParts_LogNothing_AndGoWithTheStationsUnload()
        {
            ChangesRoom = true;
            var warnings = new List<string>();
            void Collect(string message, string stackTrace, LogType type)
            {
                if (type == LogType.Warning && (message.Contains("Requested tile asset") || message.Contains("Destroying untracked item")))
                    warnings.Add(message);
            }

            UnityEngine.Application.logMessageReceived += Collect;
            try
            {
                yield return Console.Expect($"gib {ServerHelpers.LocalCkey}", "Gibbed");
                yield return WaitFor(() => LooseParts() >= 6, "the body lies in parts");

                yield return StationUnload.Run(SubSystems.Get<TileSubSystem>(), CancellationToken.None).ToCoroutine();
                yield return null;

                Assert.AreEqual(0, LooseParts(), "The unload takes the parts away");
                CollectionAssert.IsEmpty(warnings, "Neither the burst nor the unload warns about the parts");
            }
            finally
            {
                UnityEngine.Application.logMessageReceived -= Collect;
            }
        }

        // PR review, 2026-12-10: a body no ghost could take the player out of was burst all the same, which hid it on every
        // screen and left the player in it.
        [UnityTest]
        public IEnumerator BodyItsPlayerCantLeave_IsNotBurst()
        {
            Entity body = HostEntity;
            MindSubSystem minds = SubSystems.Get<MindSubSystem>();

            // A player swapped into a dummy: the spawned-player list doesn't know that body, so it gets no ghost.
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(
                body.transform.position + (body.transform.forward * 1.5f), Quaternion.identity);
            yield return WaitFor(() => dummy.NetworkObject.IsClientInitialized, "the host's client has the dummy");
            minds.SwapMinds(body, dummy);
            yield return null;
            int parts = LooseParts();

            bool burst = HumanGibbing.TryServerGib(dummy.GetComponent<HumanHealthController>(), out string refusal);
            Assert.IsFalse(burst, "A body with a player still in it is not burst");
            StringAssert.Contains("ghost", refusal);
            yield return Hold(2f);
            Assert.IsTrue(dummy != null && dummy.IsSpawned, "The corpse is still there");
            Assert.AreEqual(parts, LooseParts(), "Nothing was thrown out of it");
            bool isShown = false;
            foreach (SkinnedMeshRenderer skin in dummy.GetComponentsInChildren<SkinnedMeshRenderer>())
                isShown |= skin.enabled;
            Assert.IsTrue(isShown, "The corpse is still drawn");

            // Back into their own body, for the next scenario.
            minds.SwapMinds(dummy, body);
            yield return WaitFor(() => HostEntity == body && body.IsOwner, "the host has its own body again");
        }

        [UnityTest]
        public IEnumerator BurstBody_IsHeard()
        {
            ChangesRoom = true; // The blood is warm, and warms the room.
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(
                Body.transform.position + (Vector3.right * 2f), Quaternion.identity);
            yield return WaitFor(() => dummy.NetworkObject.IsClientInitialized && !Plays(GibAudio.Burst), "a whole dummy, in silence");
            Assert.IsTrue(HumanGibbing.TryServerGib(dummy.GetComponent<HumanHealthController>(), out string refusal), refusal);
            yield return WaitFor(() => Plays(GibAudio.Burst), "the burst is heard", 1f);
        }

        [UnityTest]
        public IEnumerator FootOnGuts_Squishes()
        {
            // A burst body's blood and chunks squish too, and some of the last scenario's was still to pour when it ended.
            yield return ReloadRoom();
            Vector3 start = Body.transform.position;
            for (float ahead = 0f; ahead <= 2f; ahead += 0.1f)
                Assert.IsFalse(GibAudio.IsUnderfoot(start + (Vector3.right * ahead)), "Nothing else to tread on lies in the way");

            Item gut = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.HumanIntestineSmall, start + Vector3.right + (Vector3.up * 0.2f), Quaternion.identity);
            yield return Hold(2f);
            Assert.IsFalse(Plays(GibAudio.Step), "Nobody has trodden on it yet");

            // Over it and on past it at a walk, until a foot comes down on it. The body may push it along.
            bool squished = false;
            for (int pass = 0; pass < 8 && !squished; pass++)
            {
                Vector3 from = Body.transform.position;
                Vector3 to = gut.transform.position;
                to += Vector3.ProjectOnPlane(to - from, Vector3.up).normalized * 0.8f;
                to.y = from.y;
                float length = Vector3.Distance(from, to);
                for (float walked = 0f; walked < length && !squished; walked += 1.4f * Time.deltaTime)
                {
                    Teleport(Body, Vector3.Lerp(from, to, walked / length));
                    yield return null;
                    squished = Plays(GibAudio.Step);
                }
            }

            Assert.IsTrue(squished, "A foot on the gut squishes");
        }

        private static bool Plays(string clipId)
        {
            AudioClip clip = Assets.Get<AudioClip>(AssetDatabases.Sounds, clipId);
            return Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None).Any(source => source.clip == clip && source.isPlaying);
        }

        private static int LooseParts()
        {
            int parts = 0;
            foreach (Item item in Object.FindObjectsByType<Item>(FindObjectsSortMode.None))
            {
                if (item.TryGetComponent(out BodyPartLook _))
                    parts++;
            }

            return parts;
        }
    }
}
