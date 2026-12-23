using System.Collections;
using System.IO;
using System.Linq;
using FishNet;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Networking;
using SS3D.Systems.Abilities;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Observing;
using SS3D.Systems.Inputs;
using SS3D.UI.MainHud.Abilities;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a ghost gets the jump on its ability bar, the jump picker lists its own corpse, a pick lands the ghost on it, a
    // despawned target is refused, an observer alone gets the empty list, and Ability 1–9 are off while typing or in the
    // map editor (observer.md §3, main-hud.md §8a; GhostJumpAbility, AbilityBarUiSubSystem) · Not cheaper because: needs
    // the ghost hand-off, the owner-only RPC round trip and the Hud layer of a live round
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.GhostJump)]
    public class GhostJumpScenarios : ScenarioFixture
    {
        [UnityTest]
        public IEnumerator Ghost_PicksItsCorpse_LandsOnIt_DespawnedCorpseIsRefused()
        {
            AbilitySubSystem abilities = SubSystems.Get<AbilitySubSystem>();
            Assert.IsFalse(abilities.Slots.IsVisible, "A living body has no abilities, so no bar");
            yield return Console.Expect("ghostjump", "Only ghosts");

            Entity corpse = HostEntity;
            yield return Console.Expect($"kill {ServerHelpers.LocalCkey}", "Player killed");
            yield return WaitFor(IsGhost, "the dead player becomes a ghost");
            Entity ghost = HostEntity;
            yield return WaitFor(() => ghost.IsOwner && ghost.NetworkObject.IsClientInitialized, "the host's client has the ghost");
            yield return WaitFor(() => JumpSlot(abilities) >= 0, "the ghost's jump is on the bar");
            GhostJumpAbility jump = (GhostJumpAbility)abilities.Slots.SourceAt(JumpSlot(abilities));
            Assert.AreEqual("J", abilities.KeyLabel(JumpSlot(abilities)), "The jump is on J: 1 and 3 turn the camera");

            AbilityBarUiSubSystem bar = SubSystems.GetOrNull<AbilityBarUiSubSystem>();
            if (bar != null)
            {
                yield return WaitFor(() => bar.View != null && bar.View.IsVisible && bar.View.SlotCount == abilities.Slots.Count,
                    "the bar shows the ghost's slots");
                yield return Shot("ghost-jump-bar");
                using (SubSystems.Get<InputSubSystem>().PushContext(InputContext.Menu))
                {
                    yield return WaitFor(() => !bar.View.IsVisible, "the Escape menu hides the bar");
                }

                yield return WaitFor(() => bar.View.IsVisible, "the bar comes back");
            }

            Teleport(ghost, corpse.transform.position + new Vector3(30f, 0f, 30f));
            int received = GhostRosterClient.ReceivedCount;
            Assert.IsTrue(abilities.Activate(JumpSlot(abilities)), "The slot is used");
            Assert.IsTrue(jump.IsActive, "Using the slot opens the picker");
            yield return WaitFor(() => GhostRosterClient.ReceivedCount > received, "the server sends the list");
            GhostRosterEntry row = jump.Roster.FirstOrDefault(e => e.ObjectId == corpse.ObjectId);
            Assert.AreEqual(corpse.ObjectId, row.ObjectId, "The list has the ghost's own corpse");
            Assert.AreEqual(GhostRosterGroup.Dead, row.Group, "…in the Dead group");
            Assert.IsFalse(jump.Roster.Any(e => e.ObjectId == ghost.ObjectId), "The ghost isn't on its own list");

            if (bar != null)
            {
                yield return WaitFor(() => bar.Picker.IsShown && bar.Picker.VisibleRowCount == jump.Roster.Count, "the picker shows the list");
                yield return Shot("ghost-jump-picker");
                bar.Picker.SetSearch("zzz-nobody");
                Assert.AreEqual(0, bar.Picker.VisibleRowCount, "A search that matches nobody empties the list");
                bar.Picker.SetSearch(string.Empty);
            }

            jump.JumpTo(corpse.ObjectId);
            Assert.IsFalse(jump.IsActive, "A pick closes the picker");
            yield return WaitFor(() => jump.LastResultLine.StartsWith("Jumped to"), "the result line says where");
            yield return Hold(1f);
            Vector3 offset = ghost.transform.position - corpse.transform.position;
            Assert.Less(new Vector2(offset.x, offset.z).magnitude, 1.5f, "The ghost landed on the corpse and stayed");
            if (bar != null)
            {
                Assert.AreEqual(jump.LastResultLine, bar.Picker.LineText, "The line shows on the HUD");
                yield return Shot("ghost-jump-line");
            }

            yield return Hold(1.1f); // the rate limit's window
            int corpseId = corpse.ObjectId;
            InstanceFinder.ServerManager.Despawn(corpse.NetworkObject);
            yield return WaitFor(() => corpse == null, "the corpse is gone");
            jump.JumpTo(corpseId);
            yield return WaitFor(() => jump.LastResultLine.EndsWith("is no longer there"), "a despawned target is refused");
        }

        [UnityTest]
        public IEnumerator ObserverAlone_GetsTheEmptyList()
        {
            EntitySubSystem entities = SubSystems.Get<EntitySubSystem>();
            Entity body = Body;
            Mind bodyMind = entities.DespawnBodyForTesting(Host);
            if (bodyMind != null && bodyMind.IsSpawned)
                InstanceFinder.ServerManager.Despawn(bodyMind.NetworkObject);
            yield return WaitFor(() => body == null && HostEntity == null, "the host has no body");

            Assert.IsTrue(entities.TryObserve(InstanceFinder.ClientManager.Connection, out string refusal), $"observe ({refusal})");
            yield return WaitFor(() => IsGhost() && HostEntity.IsOwner && HostEntity.NetworkObject.IsClientInitialized, "an owned observer ghost");
            AbilitySubSystem abilities = SubSystems.Get<AbilitySubSystem>();
            yield return WaitFor(() => JumpSlot(abilities) >= 0, "the observer has the jump");
            GhostJumpAbility jump = (GhostJumpAbility)abilities.Slots.SourceAt(JumpSlot(abilities));

            int received = GhostRosterClient.ReceivedCount;
            jump.SetPickerOpen(true);
            yield return WaitFor(() => GhostRosterClient.ReceivedCount > received, "the server answers");
            Assert.IsEmpty(jump.Roster, "Nobody else is in the round");
            jump.SetPickerOpen(false);

            // Hide ghosts rides on this ghost: with no other ghost in the round, only the last step hides one, its own.
            Assert.IsTrue(HostEntity.TryGetComponent(out GhostHideAbility hide), "Ghost.prefab has Hide ghosts");
            Assert.IsTrue(abilities.Slots.Sources.Contains(hide), "…and its slot");
            Assert.AreEqual(GhostsShown.All, hide.Shown, "a new ghost sees every ghost");
            hide.Activate();
            Assert.IsFalse(GhostHideAbility.IsHidden(HostEntity), "only yours: your own stays");
            hide.Activate();
            Assert.IsTrue(GhostHideAbility.IsHidden(HostEntity), "none: your own goes too");
            hide.Activate();
            Assert.IsFalse(GhostHideAbility.IsHidden(HostEntity), "back to all");
        }

        [UnityTest]
        public IEnumerator AbilityKeys_OffWhileTyping_AndInTheMapEditor()
        {
            InputSubSystem input = SubSystems.Get<InputSubSystem>();
            Assert.AreEqual(9, input.AbilityActions.Count);
            yield return WaitFor(() => input.AbilityActions[0].enabled, "Ability 1 is live in normal play");

            using (input.PushContext(InputContext.TextEntry))
            {
                yield return null;
                Assert.IsTrue(input.AbilityActions.All(a => !a.enabled), "Typing (chat, console, the picker's search) turns every slot key off");
            }

            using (input.PushContext(InputContext.MapEditor))
            {
                yield return null;
                Assert.IsTrue(input.AbilityActions.All(a => !a.enabled), "The map editor keeps 1–5 for itself");
            }

            using (input.PushContext(InputContext.Menu))
            {
                yield return null;
                Assert.IsFalse(input.AbilityActions[0].enabled, "The Escape menu turns them off too");
            }

            yield return WaitFor(() => input.AbilityActions[0].enabled, "back on afterwards");
        }

        // For a person to look at (the plan's visual check); a batchmode editor never reaches the end of a frame.
        private static IEnumerator Shot(string name)
        {
            if (UnityEngine.Application.isBatchMode)
                yield break;

            yield return new WaitForEndOfFrame();
            Texture2D shot = ScreenCapture.CaptureScreenshotAsTexture();
            string path = Path.Combine(Directory.GetCurrentDirectory(), "artifacts", "ui", name + ".png");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, shot.EncodeToPNG());
            Object.Destroy(shot);
            Debug.Log($"[GhostJump] screenshot: {path}");
        }

        private bool IsGhost() => HostEntity != null && HostEntity.GetComponent<HumanoidGhostController>() != null;

        /// <summary>The jump's slot, or -1: a ghost has other abilities beside it, and an admin's has one more.</summary>
        private static int JumpSlot(AbilitySubSystem abilities)
        {
            for (int i = 0; i < abilities.Slots.Count; i++)
            {
                if (abilities.Slots.SourceAt(i) is GhostJumpAbility)
                    return i;
            }

            return -1;
        }
    }
}
