using System;
using System.Collections;
using FishNet;
using FishNet.Connection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Rounds;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace SS3D.Tests
{
    // Guards (observer): a body-less player observing mid-round gets an owned ghost and no Human, and can neither respawn nor observe twice (observer.md §2, EntitySubSystem.TryObserve)
    // Guards: death leaves a corpse and a ghost, the cooldown refuses an early respawn, and a respawn gives a controllable new body and removes only the previous corpse, twice in a row (death-cloning-respawn §6, EntitySubSystem.TryRespawn; the old respawn-cleanup pilot) · Not cheaper because: needs a live round, the ghost swap and the spawn path on a networked host
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Respawn)]
    public class RespawnScenarios : ScenarioFixture
    {
        private ServerSettings _settingsBefore;

        [UnitySetUp]
        public IEnumerator SaveSettings()
        {
            _settingsBefore = Settings.Current;
            yield break;
        }

        [UnityTearDown]
        public IEnumerator RestoreSettings()
        {
            // Gone after a scenario that leaves the session; the next boot loads the settings again.
            if (SubSystems.TryGet(out ServerSettingsService settings))
                settings.ApplyServerSettingsForTesting(_settingsBefore);
            yield break;
        }

        [UnityTest]
        public IEnumerator Kill_Ghost_Respawn_NewBodyIsControllable()
        {
            for (int life = 1; life <= 2; life++)
            {
                Entity body = HostEntity;
                SetRespawnRules(cooldownSeconds: 30);
                yield return Console.Expect($"kill {ServerHelpers.LocalCkey}", "Player killed");
                yield return WaitFor(IsGhost, $"life {life}: the dead player becomes a ghost");
                // Playtest 2026-12-30: death took the corpse's inventory away, so only dummies could be searched.
                Assert.IsTrue(CharacterExamineTargetUtility.TryResolveFromTransform(body.transform, out _, out HumanInventory worn),
                    $"Life {life}: the corpse can be searched");
                Assert.IsNotEmpty(worn.Containers, $"Life {life}: and has its slots");

                Assert.IsFalse(SubSystems.Get<EntitySubSystem>().TryRespawn(InstanceFinder.ClientManager.Connection, out string refusal),
                    $"Life {life}: the cooldown refuses an early respawn");
                StringAssert.StartsWith("You can respawn in", refusal);
                Assert.IsTrue(body != null && body.IsSpawned, $"Life {life}: a refused respawn keeps the corpse");

                SetRespawnRules(cooldownSeconds: 0);
                Assert.IsTrue(SubSystems.Get<EntitySubSystem>().TryRespawn(InstanceFinder.ClientManager.Connection, out refusal),
                    $"Life {life}: respawn succeeds once the cooldown is gone ({refusal})");
                yield return WaitFor(() => HostEntity != null && !IsGhost() && HostEntity.NetworkObject.IsClientInitialized,
                    $"life {life}: the host's client has the new body");
                yield return WaitFor(() => body == null, $"life {life}: respawn removes the previous corpse");
                Assert.AreEqual(1, Object.FindObjectsByType<Human>(FindObjectsSortMode.None).Length,
                    $"Life {life}: one living Human and no corpses");

                Entity fresh = HostEntity;
                Assert.IsTrue(fresh.IsOwner, $"Life {life}: the host owns the new body");
                EmptyHands(fresh);
                yield return null;
                yield return Console.Expect("spawn MedicalPatch hand", "spawned in hand");
                yield return Console.Run("spawn MedicalPatch hand");
                StringAssert.Contains("not empty", Console.LastAnswer, $"Life {life}: the new body's hand holds what it was given");
            }
        }

        // 2026-12-05 playtest: a player who died with a storage panel open left a corpse whose ContainerViewer threw a
        // NullReferenceException every server frame (death disposes Hands, the viewer kept checking reach with them).
        // A logged exception fails the test.
        [UnityTest]
        public IEnumerator DyingWithAStoragePanelOpen_ClosesIt_AndTheCorpseStaysQuiet()
        {
            Entity body = HostEntity;
            ContainerViewer viewer = body.GetComponent<ContainerViewer>();
            AttachedContainer own = body.GetComponentInChildren<AttachedContainer>();
            Assert.IsNotNull(own, "The body has a container of its own");
            viewer.ShowContainerUI(own);
            Assert.AreEqual(1, viewer.DisplayedContainerCount, "The panel is open before death");

            yield return Console.Expect($"kill {ServerHelpers.LocalCkey}", "Player killed");
            yield return WaitFor(IsGhost, "the dead player becomes a ghost");
            Assert.AreEqual(0, viewer.DisplayedContainerCount, "Death closes the dead player's panels");

            // The viewer's reach check runs every half second: give it a few.
            yield return Hold(2f);
            Assert.IsTrue(body != null && body.IsSpawned, "The corpse is still there");
        }

        [UnityTest]
        public IEnumerator Observe_MidRound_GhostWithNoBody_CannotRespawn()
        {
            EntitySubSystem entities = SubSystems.Get<EntitySubSystem>();
            NetworkConnection conn = InstanceFinder.ClientManager.Connection;
            SetRespawnRules(cooldownSeconds: 0);
            Assert.IsFalse(entities.TryObserve(conn, out _), "A player who has a body can't observe");

            // Stand in for a player who never took a body this round.
            Entity body = Body;
            Mind bodyMind = entities.DespawnBodyForTesting(Host);
            if (bodyMind != null && bodyMind.IsSpawned)
                InstanceFinder.ServerManager.Despawn(bodyMind.NetworkObject);
            yield return WaitFor(() => body == null && HostEntity == null, "the host has no body");
            int humans = Object.FindObjectsByType<Human>(FindObjectsSortMode.None).Length;

            Assert.IsTrue(entities.TryObserve(conn, out string refusal), $"Observing a running round succeeds ({refusal})");
            yield return WaitFor(() => IsGhost() && HostEntity.NetworkObject.IsClientInitialized && HostEntity.IsOwner,
                "the host's client controls an observer ghost");
            Assert.AreEqual(humans, Object.FindObjectsByType<Human>(FindObjectsSortMode.None).Length, "Observing spawns no body");
            Assert.IsTrue(entities.IsObserver(Host), "The server records the host as an observer");

            Assert.IsFalse(entities.TryRespawn(conn, out refusal), "An observer can't respawn, even with respawn on and no cooldown");
            StringAssert.Contains("Observers", refusal);
            Assert.IsFalse(entities.TryObserve(conn, out _), "Observing twice is refused");
        }

        private static ServerSettingsService Settings => SubSystems.Get<ServerSettingsService>();

        private bool IsGhost() => HostEntity != null && HostEntity.GetComponent<HumanoidGhostController>() != null;

        private static void SetRespawnRules(int cooldownSeconds)
        {
            ServerSettings settings = Settings.Current;
            settings.RespawnEnabled = true;
            settings.RemoveCorpseOnRespawn = true;
            settings.RespawnCooldownSeconds = cooldownSeconds;
            Settings.ApplyServerSettingsForTesting(settings);
        }
    }
}
