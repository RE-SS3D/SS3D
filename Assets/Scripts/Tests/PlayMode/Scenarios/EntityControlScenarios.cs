using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Admin.Inspector;
using SS3D.Systems.Bots;
using SS3D.Systems.Combat;
using SS3D.Systems.Comms;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture.Medical;
using SS3D.Systems.Health;
using SS3D.Systems.IngameConsoleSystem.Commands;
using SS3D.Systems.IngameConsoleSystem.Commands.ItemCommands;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Npc;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a player in a creature drives and bites with it, and its death leaves them a ghost; transform and control from
    // the console and the admin inspector carry the player's mind along, drop what the old body held and take it away; spawn
    // makes people and creatures; a beheaded player is a ghost; any body is gibbed or dusted into its own remains, a creature's
    // blood, a bot's parts, ash, and a person's skeleton in the pose they stood in; the engineering borg is a body a player walks and talks with and that breaks into its arms (observer.md §5,
    // admin-tools.md §5, npcs.md §6, bots.md) · Not cheaper because: the mind, ownership, the creature's mover and bite, the
    // bots' falling apart and the despawns only meet on a running host with spawned bodies
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Respawn)]
    public class EntityControlScenarios : ScenarioFixture
    {
        private const string Admin = "scenario";

        private static AdminInspectorSubSystem Inspector => SubSystems.Get<AdminInspectorSubSystem>();

        [UnityTest]
        public IEnumerator CarpUnderControl_SwimsAndBites_AndItsDeathLeavesAGhost()
        {
            Mind mind = Body.Mind;
            Teleport(Body, Corner(1, 1));
            Entity dummy = SpawnBareDummy(Corner(0, 0) + (Vector3.right * 2f));
            CreatureBody carp = Spawn("carp", Corner(0, 1));
            yield return Console.Expect("control carp", "you control");
            yield return WaitForControl(carp);
            Assert.AreSame(mind, carp.Mind, "The mind went along");
            Assert.IsFalse(Body.HasMind, "The body left behind is empty");
            Assert.IsTrue(Body.IsSpawned, "and still there");

            Vector3 from = carp.transform.position;
            yield return Hold(1f);
            Assert.Less(Vector3.Distance(from, carp.transform.position), 0.3f, "With no key held it stays put: its brain stands aside");

            carp.CmdDrive(Vector2.right, true);
            yield return WaitFor(() => carp.transform.position.x > from.x + 1f, "it swims the way the player goes", 3f);
            carp.CmdDrive(new Vector2(float.NaN, 0f), true);
            yield return WaitFor(() => carp.Drive == Vector2.zero, "a way that isn't a number is none, on the server's next tick", 1f);

            // The dummy goes a metre south of the stopped carp. Not the carp to it: the mover drives the carp through its
            // kinematic body, and the move it queued last tick undid a teleport of its transform.
            yield return Hold(0.3f);
            Vector3 carpAt = carp.transform.position;
            Teleport(dummy, new Vector3(carpAt.x, dummy.transform.position.y, carpAt.z - 1f));
            yield return new WaitForFixedUpdate();
            carp.CmdBite(Vector2.up);
            yield return Hold(1f);
            HumanHealthController health = dummy.GetComponent<HumanHealthController>();
            Assert.AreEqual(0f, health.Snapshot.WorstZoneBrute, "A click away from the dummy doesn't bite it");
            carp.CmdBite(Vector2.down);
            yield return WaitFor(() => health.Snapshot.WorstZoneBrute > 0f, "a click at the dummy bites it", 2f);

            yield return Console.Expect("kill me", "Player killed");
            yield return WaitFor(() => HostEntity != null && HostEntity.IsGhost, "the player becomes a ghost");
            Assert.AreSame(mind, HostEntity.Mind, "with the same mind");
            Assert.IsTrue(carp.Actor.IsDead, "The carp is a corpse");
            yield return Console.Expect("kill me", "or a ghost");
        }

        [UnityTest]
        public IEnumerator Transform_IntoARatAndBack_DropsWhatWasCarried()
        {
            Mind mind = Body.Mind;
            Entity old = Body;
            yield return Console.Expect("spawn Crowbar hand", "spawned in hand");
            Item crowbar = Body.GetComponent<HumanInventory>().Hands.SelectedHand.ItemInHand;

            yield return Console.Expect("transform nonsense", "no body called");
            yield return Console.Expect("transform rat", "turned you into Rat");
            CreatureBody rat = HostEntity as CreatureBody;
            Assert.IsNotNull(rat, "The player is a rat");
            yield return WaitForControl(rat);
            Assert.AreSame(mind, rat.Mind);
            yield return WaitFor(() => old == null, "the old body is gone", 3f);
            Assert.IsTrue(crowbar != null && crowbar.NetworkObject.IsSpawned && crowbar.Container == null, "What it held lies on the floor");

            yield return Console.Expect("transform human me", "into Human");
            Entity person = HostEntity;
            Assert.IsInstanceOf<Human>(person, "The player is a person again");
            yield return WaitForControl(person);
            Assert.AreSame(mind, person.Mind);
            Assert.IsTrue(person.GetComponent<HumanInventory>().Containers.Any(container => !container.Empty), "dressed for their job");
            Assert.IsTrue(person.GetComponent<HumanoidLivingController>().enabled, "and able to walk");
            yield return WaitFor(() => rat == null, "the rat is gone", 3f);
        }

        [UnityTest]
        public IEnumerator Transform_FromAGhost_GivesABody()
        {
            Mind mind = Body.Mind;
            yield return Console.Expect("kill me", "Player killed");
            yield return WaitFor(() => HostEntity != null && HostEntity.IsGhost && HostEntity.IsOwner, "the player becomes a ghost");
            Entity ghost = HostEntity;
            yield return WaitFor(() => ghost.NetworkObject.IsClientInitialized, "the host's client has the ghost");

            yield return Console.Expect("transform ian", "into Ian");
            Entity ian = HostEntity;
            Assert.IsInstanceOf<CreatureBody>(ian);
            yield return WaitForControl(ian);
            Assert.AreSame(mind, ian.Mind);
            yield return WaitFor(() => ghost == null, "the ghost is gone", 3f);
        }

        [UnityTest]
        public IEnumerator Spawn_MakesPeopleAndCreatures_AndASpawnedPersonCanBeControlled()
        {
            ChangesRoom = true; // A janicart stays.
            yield return Console.Expect("spawn carp 2", "spawned 2 Space Carp");
            yield return Console.Expect("clearnpcs", "removed 2 NPCs");
            yield return Console.Expect("spawn carp many", "count must be");
            yield return Console.Expect("spawn Crowbar 3", "an item goes to your");
            yield return Console.Expect("spawn Janicart hand", "is furniture");
            yield return Console.Expect("spawn janicart", "Janicart stands at");
            CommandParameter place = new SpawnCommand().Parameters[1];
            Assert.IsEmpty(place.Suggestions(ServerRoleTypes.Administrator, new[] { "Janicart" }), "furniture takes no place, so none is offered");
            Assert.IsNotEmpty(place.Suggestions(ServerRoleTypes.Administrator, new[] { "Crowbar" }));
            yield return Console.Expect("spawn human", "spawned 1 Human");
            Entity person = SceneRegistry<Entity>.All.First(body => body is Human && body != Body && !body.HasMind);
            yield return WaitFor(() => person.NetworkObject.IsClientInitialized, "the person spawns");

            yield return Console.Expect($"control #{person.ObjectId}", "you control");
            yield return WaitForControl(person);
            yield return null;
            Assert.IsFalse(person.TryGetComponent(out CombatDummyBootstrap _), "A taken person is no frozen dummy any more");
            Assert.IsTrue(person.GetComponent<HumanoidLivingController>().enabled, "They can walk");
            FieldInfo input = typeof(InteractionController).GetField("_gameplayHandle", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(input.GetValue(person.GetComponent<InteractionController>()), "The new body hears the player's clicks");
            Assert.IsNull(input.GetValue(Body.GetComponent<InteractionController>()), "and the body left behind doesn't, on a host too");

            yield return Console.Expect($"control #{Body.ObjectId}", "you control");
            yield return WaitForControl(Body);
            yield return Console.Expect("control me", "That's you");
        }

        [UnityTest]
        public IEnumerator Inspector_TakesControl_Transforms_AndSpawns()
        {
            CreatureBody rat = Spawn("rat", Corner(0, 0));
            yield return WaitFor(() => rat.NetworkObject.IsClientInitialized, "the rat spawns");
            InspectSubject subject = Resolve(InspectTarget.ForObject(rat.ObjectId));
            Assert.AreEqual("Alive", Inspector.Engine.Snapshot(subject, InspectTab.Overview).Status, "A creature's page shows its health");
            Edit(subject, InspectBodies.TakeControlKey, default);
            yield return WaitForControl(rat);

            Edit(Resolve(InspectTarget.ForObject(rat.ObjectId)), InspectBodies.TransformKey, new InspectValue { Text = "corgi", Int = 1 });
            Entity corgi = HostEntity;
            Assert.IsInstanceOf<CreatureBody>(corgi);
            Assert.AreNotSame(rat, corgi, "Transform into makes a new body of the kind picked");
            yield return WaitForControl(corgi);

            Vector3 spot = Corner(0, 1);
            TileCoord tile = TileCoordAt(spot);
            int before = SceneRegistry<NpcActor>.All.Count;
            Edit(Resolve(InspectTarget.ForTile(tile)), InspectBodies.SpawnKey, new InspectValue { Text = "ian", Int = 2 });
            Assert.AreEqual(before + 2, SceneRegistry<NpcActor>.All.Count, "A tile's page spawns bodies");

            Edit(Resolve(InspectTarget.ForTile(tile)), InspectBodies.BecomeKey, new InspectValue { Text = "human", Int = 1 });
            Entity person = HostEntity;
            Assert.IsInstanceOf<Human>(person, "and turns the admin into one there");
            yield return WaitForControl(person);
            Vector3 apart = person.transform.position - spot;
            Assert.Less(new Vector2(apart.x, apart.z).magnitude, 1f);
        }

        [UnityTest]
        public IEnumerator Beheaded_IsAGhost_AndTheHeadIsOnlyAnItem()
        {
            ChangesRoom = true; // The blood is warm, and warms the room.
            Mind mind = Body.Mind;
            Entity body = Body;
            Assert.IsTrue(body.GetComponent<HumanHealthController>().TrySeverZone(BodyZone.Head, true), "The head comes off");
            yield return WaitFor(() => HostEntity != null && HostEntity.IsGhost, "the player becomes a ghost");
            Assert.AreSame(mind, HostEntity.Mind);
            Assert.AreEqual(HealthState.Dead, body.GetComponent<HumanHealthController>().Snapshot.State);
        }

        [UnityTest]
        public IEnumerator ACreatureGibbed_LeavesNoCorpse_AndADustedOne_Ash()
        {
            ChangesRoom = true; // The carp's blood pours on the floor.
            CreatureBody carp = Spawn("carp", Corner(0, 1));
            CreatureBody rat = Spawn("rat", Corner(1, 0));
            yield return WaitFor(() => carp.NetworkObject.IsClientInitialized && rat.NetworkObject.IsClientInitialized, "they spawn");

            yield return Console.Expect($"gib #{carp.ObjectId}", "Gibbed");
            Assert.IsTrue(carp.Actor.IsDead && carp.Actor.IsGone, "It died, and only waits to be taken away");
            Assert.IsFalse(carp.TryServerGib(out string refusal), "It can't burst twice");
            StringAssert.Contains("already gone", refusal);
            yield return WaitFor(() => carp == null, "the burst carp is taken away", 3f);

            Vector3 where = rat.FeetPosition;
            Edit(Resolve(InspectTarget.ForObject(rat.ObjectId)), InspectBodies.DustKey, default);
            yield return WaitFor(() => rat == null, "the dusted rat is gone at once", 1f);
            Assert.IsTrue(LiesNear("AshPile", where), "a pile of ash lies where it stood");
            yield return Hold(NpcActor.CorpseItemSeconds + 0.5f);
            Assert.IsFalse(LiesNear("DeadRat", where), "and no corpse item comes after");
        }

        [UnityTest]
        public IEnumerator ABotGibbed_BreaksIntoItsParts_AndADustedOne_LeavesNone()
        {
            CreatureBody gibbed = Spawn(BotSpawns.CleanbotId, Corner(0, 0));
            CreatureBody dusted = Spawn(BotSpawns.CleanbotId, Corner(1, 1));
            yield return WaitFor(() => gibbed.NetworkObject.IsClientInitialized && dusted.NetworkObject.IsClientInitialized, "they spawn");
            Vector3 first = gibbed.transform.position;
            Vector3 second = dusted.transform.position;

            Assert.IsTrue(gibbed.TryServerGib(out string refusal), refusal);
            yield return WaitFor(() => gibbed == null, "it falls apart at its next step", 2f);
            Assert.IsTrue(LiesNear("Bucket", first) && LiesNear("ProximitySensor", first), "its bucket and sensor lie where it was");

            Assert.IsTrue(dusted.TryServerDust(out refusal), refusal);
            yield return WaitFor(() => dusted == null, "the dusted bot is gone", 1f);
            yield return Hold(0.5f);
            Assert.IsTrue(LiesNear("AshPile", second), "ash lies where it was");
            Assert.IsFalse(LiesNear("Bucket", second), "and none of its parts");
        }

        [UnityTest]
        public IEnumerator APersonDusted_IsAGhost_AndTheirSkeletonStandsInTheirPose_ThenDrops()
        {
            Mind mind = Body.Mind;
            Entity body = Body;
            Vector3 theirHead = body.GetComponent<HumanoidRigReferences>().Head.position;
            Vector3 theirHand = body.GetComponent<HumanoidRigReferences>().HandRight.position;
            Assert.IsTrue(HumanDusting.TryServerDust(body.GetComponent<HumanHealthController>(), out string refusal), refusal);
            HumanSkeleton skeleton = Object.FindObjectsByType<HumanSkeleton>(FindObjectsSortMode.None).Single();
            HumanoidRigReferences bones = skeleton.GetComponent<HumanoidRigReferences>();
            Vector3 head = bones.Head.position;
            Assert.Less(Vector3.Distance(theirHead, head), 0.02f, "its skull is where their head was");
            Assert.Less(Vector3.Distance(theirHand, bones.HandRight.position), 0.02f, "and its hand where their hand was");
            Assert.IsFalse(HumanDusting.TryServerDust(body.GetComponent<HumanHealthController>(), out refusal), "They can't be dusted twice");

            yield return WaitFor(() => HostEntity != null && HostEntity.IsGhost, "the player becomes a ghost");
            Assert.AreSame(mind, HostEntity.Mind);
            yield return WaitFor(() => body == null, "the body is taken away", 1f);
            Assert.IsTrue(skeleton.IsStanding, "The skeleton still stands");
            Assert.Less(Vector3.Distance(head, bones.Head.position), 0.05f, "as they stood");
            Assert.IsFalse(LiesNear("AshPile", head), "with no ash under it yet");
            yield return WaitFor(() => bones.Head.position.y < head.y - 1f, "it drops to the floor", 5f);
            Assert.Less(Planar(bones.Head.position - head), 2.2f, "where they stood");
            Assert.AreEqual(1, CountNear("AshPile", head), "onto a pile of ash");
            yield return Console.Expect("dust me", "no body to dust");
        }

        [UnityTest]
        public IEnumerator SomeoneDustedLyingDown_LeavesTheirSkeletonLyingAsTheyLay()
        {
            Entity dummy = SpawnBareDummy(Corner(0, 0) + (Vector3.right * 2f));
            yield return Hold(0.5f);
            dummy.GetComponent<HumanHealthController>().ForceBrainDeath();
            yield return Hold(3f);
            Vector3 theirHead = dummy.GetComponent<HumanoidRigReferences>().Head.position;
            Vector3 theirFoot = dummy.GetComponent<HumanoidRigReferences>().FootLeft.position;
            Assert.IsTrue(dummy.TryServerDust(out string refusal), refusal);
            HumanoidRigReferences bones = Object.FindObjectsByType<HumanSkeleton>(FindObjectsSortMode.None).Single().GetComponent<HumanoidRigReferences>();
            for (float until = Time.time + 1f; Time.time < until;)
            {
                Assert.Less(Vector3.Distance(theirHead, bones.Head.position), 0.05f, "its skull stays where their head lay");
                Assert.Less(Vector3.Distance(theirFoot, bones.FootLeft.position), 0.05f, "and its foot where their foot lay");
                yield return null;
            }

            yield return WaitFor(() => CountNear("AshPile", bones.Hips.position) == 1, "a pile of ash is left under it", 2f);
        }

        // health.md §4: a skeleton can't stand or drop under the shut cover, so none is left there.
        [UnityTest]
        public IEnumerator SomeoneDustedInAShutStasisBed_LeavesOnlyAsh_OnItsCover()
        {
            ChangesRoom = true;
            StasisBed bed = StasisBedScenarios.Place();
            bed.ServerSetOpen(true);
            Entity dummy = SpawnBareDummy(Corner(0, 0) + (Vector3.right * 2f));
            yield return Hold(1f);
            Assert.IsTrue(bed.ServerTryPut(dummy.gameObject), "The dummy goes on the bed");
            bed.ServerSetOpen(false);
            yield return WaitFor(() => StowRegistry.IsUnderCover(dummy.gameObject), "the cover shuts over it");
            yield return Hold(1f);

            Assert.IsTrue(dummy.TryServerDust(out string refusal), refusal);
            yield return Hold(1f);
            Assert.IsEmpty(Object.FindObjectsByType<HumanSkeleton>(FindObjectsSortMode.None), "No skeleton bursts out of the bed");
            Item ash = Object.FindObjectsByType<Item>(FindObjectsSortMode.None)
                .Single(item => item.name.StartsWith("AshPile") && Planar(item.transform.position - bed.transform.position) < 1f);
            Assert.Greater(AshInBed().y, 0.9f, "The ash lies on the cover, in sight");
            bed.ServerSetOpen(true);
            yield return Hold(1.5f);
            Assert.That(AshInBed().y, Is.InRange(0.4f, 0.55f), "and on the mattress once that opens");
            Assert.Less(Mathf.Abs(AshInBed().x), 0.45f, "not beside the bed");

            Vector3 AshInBed() => bed.transform.InverseTransformPoint(ash.transform.position);
        }

        [UnityTest]
        public IEnumerator TheBorg_WalksForItsPlayer_AndBreaksIntoItsArmsWhenItDies()
        {
            Mind mind = Body.Mind;
            CreatureBody borg = Spawn("borg", Corner(0, 0));
            Assert.IsTrue(borg.TryGetComponent(out BorgMind _), "a borg is run by its shell");
            yield return WaitFor(() => borg.NetworkObject.IsClientInitialized, "the borg spawns");
            Vector3 from = borg.transform.position;
            yield return Hold(1f);
            Assert.Less(Vector3.Distance(from, borg.transform.position), 0.1f, "With nobody in it, it stands switched off");

            yield return Console.Expect($"control #{borg.ObjectId}", "you control");
            yield return WaitForControl(borg);
            Assert.AreSame(mind, borg.Mind);
            yield return TalksOnItsBuiltInRadio(borg);
            borg.CmdDrive(Vector2.right, false);
            yield return WaitFor(() => borg.transform.position.x > from.x + 1f, "it walks the way the player goes", 3f);
            borg.CmdDrive(Vector2.zero, false);

            Vector3 where = borg.transform.position;
            yield return Console.Expect("kill me", "Player killed");
            yield return WaitFor(() => HostEntity != null && HostEntity.IsGhost, "the player becomes a ghost");
            Assert.AreSame(mind, HostEntity.Mind);
            yield return WaitFor(() => borg == null, "the dead borg falls apart", 2f);
            Assert.AreEqual(BorgMind.ArmsDropped, CountNear("RobotArm", where), "into its two arms");
        }

        // A robot needs no headset: its player talks on the station's channels and Binary, and aloud, but not on the Syndicate's (comms.md §6).
        private static IEnumerator TalksOnItsBuiltInRadio(Entity borg)
        {
            CommsSubSystem comms = SubSystems.Get<CommsSubSystem>();
            CollectionAssert.AreEqual(
                new[] { "Binary", "Public", "Command", "Engineering", "Medical", "Science", "Security", "Service", "Supply" },
                HeadsetRadio.CarriedOf(borg.gameObject, comms.GetWritableRadioChannels()).Select(channel => channel.name), "What Tab offers it");

            List<string> heard = new();
            void HearRadio(CommsMessage message) => heard.Add(message.ChannelId + " " + message.Text);
            void HearSpeech(Entity speaker, SpeechEvent speech)
            {
                if (speaker == borg) heard.Add("aloud " + speech.Text);
            }

            comms.OnCommsMessageReceived += HearRadio;
            comms.OnLocalSpeechReceived += HearSpeech;
            try
            {
                LocalSpeechEmitter voice = borg.GetComponent<LocalSpeechEmitter>();
                Assert.IsNotNull(voice, "it has a voice");
                voice.CmdSendRadio("Syndicate", "beep");
                voice.CmdSendRadio("Binary", "beep");
                voice.CmdSendRadio("Public", "beep");
                voice.CmdSpeak("beep", SpeechMode.Speak);
                yield return WaitFor(() => heard.Count >= 3, "its lines arrive", 3f);
                yield return Hold(0.3f);
                CollectionAssert.AreEquivalent(new[] { "Binary beep", "Public beep", "aloud beep" }, heard);
            }
            finally
            {
                comms.OnCommsMessageReceived -= HearRadio;
                comms.OnLocalSpeechReceived -= HearSpeech;
            }
        }

        private static IEnumerator WaitForControl(Entity body) =>
            WaitFor(() => body != null && body.HasMind && body.IsOwner && body.NetworkObject.IsClientInitialized, "the host's client has the body");

        private static CreatureBody Spawn(string kind, Vector3 floor)
        {
            Entity made = EntityKinds.ServerSpawn(kind, floor, Quaternion.identity, out string refusal);
            Assert.IsNotNull(made, refusal);
            return (CreatureBody)made;
        }

        private static Entity SpawnBareDummy(Vector3 position)
        {
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(position, Quaternion.identity);
            foreach (AttachedContainer container in dummy.GetComponent<HumanInventory>().Containers)
            {
                container.Purge();
            }

            return dummy;
        }

        /// <summary>A tile a step in from a corner of the main room: 0 is its west or south side, 1 its east or north.</summary>
        private static Vector3 Corner(int east, int north)
        {
            RectInt room = ScenarioAtmos.MainRoom;
            return new Vector3(east == 0 ? room.xMin + 1 : room.xMax - 2, 0f, north == 0 ? room.yMin + 1 : room.yMax - 2);
        }

        // An item named for its prefab within a metre and a half of where on the floor.
        private static int CountNear(string prefab, Vector3 where) =>
            Object.FindObjectsByType<Item>(FindObjectsSortMode.None).Count(item => item.name.StartsWith(prefab)
                && new Vector2(item.transform.position.x - where.x, item.transform.position.z - where.z).magnitude < 1.5f);

        private static bool LiesNear(string prefab, Vector3 where) => CountNear(prefab, where) > 0;

        private static float Planar(Vector3 offset) => new Vector2(offset.x, offset.z).magnitude;

        private static TileCoord TileCoordAt(Vector3 position) =>
            TileCoord.At(position, SubSystems.Get<TileSubSystem>().CurrentMap.MapId);

        private InspectSubject Resolve(InspectTarget target)
        {
            Assert.IsTrue(Inspector.TryResolve(target, Admin, out InspectSubject subject, Host.Owner), "The target resolves");
            return subject;
        }

        private static void Edit(InspectSubject subject, string key, InspectValue value)
        {
            Assert.IsTrue(Inspector.Engine.TryEdit(subject, key, value, out InspectRefusal refusal, out string detail),
                $"{key} goes through ({refusal}: {detail})");
        }
    }
}
