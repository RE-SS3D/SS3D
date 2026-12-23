using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Inputs;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:peer-parity (contributor-scale debt L3): a value that decides an outcome is the server's, and
    /// a remote client reads the same one. Four rules that once came out differently on a client are read on both sides: worn
    /// gear (6db5f403e), the combat stance after a quick aim (99169db7c), the held-fire rate under lag (898b4670d) and the
    /// wading speed (e7108a903). The fifth, wind, is mppm:wind-door-lag's.
    /// </summary>
    public sealed class PeerParityAutomation : IRemoteProofSteps
    {
        private const float FireSeconds = 2.5f;

        /// <summary>Well under the scripts' 150 ms round trip.</summary>
        private const float QuickAimSeconds = 0.07f;

        /// <summary>Share of the gun's own rate the held fire must reach: a frame or so per shot is lost, a round trip isn't.</summary>
        private const float MinFireShare = 0.6f;

        /// <summary>Stands well over the film around the body, so it wades.</summary>
        private const float FloodLitres = 1200f;

        private const float WadeTolerance = 0.05f;

        private const string Gear = "gear";
        private const string Flood = "flood";
        private const string Client = "client";
        private const string Wade = "wade";
        private const string Shot = "shot";

        public bool Handles(string opcode) => opcode is "run_peer_parity" or "check_peer_parity";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "run_peer_parity" => RunClient(timeoutSeconds),
            "check_peer_parity" => Check(timeoutSeconds),
            _ => throw new InvalidOperationException($"PeerParityAutomation has no step {opcode}"),
        };

        /// <summary>
        /// Client: once the server has dressed and armed its body, notes whether it reads the suit as worn, aims and lets go
        /// within a round trip, then holds the trigger. Afterwards it stands in the server's flood and notes its wading speed.
        /// </summary>
        private static IEnumerator RunClient(float timeoutSeconds)
        {
            yield return Wait(() => File.Exists(PathOf(Gear)), timeoutSeconds, "the server to dress and arm this body");
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity own))
                throw new InvalidOperationException("run_peer_parity: no body of its own");

            yield return Wait(() => HeldGun(own) != null && HeldGun(own).IsAutomatic && !Slot(own, ContainerType.ExoSuit).Empty,
                timeoutSeconds, "the suit and the automatic rifle to arrive here");
            bool sealedSuit = own.GetComponent<EvaGearController>().WearsSealedSuit;

            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Mouse mouse = InputSystem.AddDevice<Mouse>("PeerParityMouse");
            try
            {
                yield return AimAndFire(own, mouse, timeoutSeconds);
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
            }

            Write(Client, sealedSuit ? "1" : "0");

            yield return Wait(() => File.Exists(PathOf(Flood)), timeoutSeconds, "the server's flood");
            HumanoidLivingController walk = own.GetComponent<HumanoidLivingController>();
            yield return Wait(() => walk.WadeSpeedFactor < 1f - (2f * WadeTolerance), timeoutSeconds, "the flood drawn here");
            yield return new WaitForSeconds(2f);
            Write(Wade, walk.WadeSpeedFactor.ToString("R", CultureInfo.InvariantCulture));
        }

        private static IEnumerator AimAndFire(Entity own, Mouse mouse, float timeoutSeconds)
        {
            InteractionController controller = own.GetComponent<InteractionController>();
            HumanoidBodyStateMachine body = own.GetComponent<HumanoidBodyStateMachine>();

            // Lowered a few ticks after it is raised, so the server sees both but the synced stance hasn't come back yet: the
            // case that was lost.
            // With Harm already on: from Help the intent's own echo asks for the stance again and hides a lost one.
            controller.RequestToggleIntent();
            yield return Wait(() => body.CombatMode == HumanoidCombatMode.Melee, timeoutSeconds, "the Harm stance");
            yield return new WaitForSeconds(0.5f);
            Press(mouse, right: true);
            yield return Wait(() => controller.IsAimingGun, timeoutSeconds, () => $"the quick aim ({AimState(own, mouse)})");
            yield return new WaitForSeconds(QuickAimSeconds);
            if (body.CombatMode == HumanoidCombatMode.Ranged)
                throw new InvalidOperationException("run_peer_parity: the stance came back before the aim ended; the run has no lag");

            Press(mouse);
            yield return Wait(() => !controller.IsAimingGun, timeoutSeconds, "the quick aim's end");
            yield return new WaitForSeconds(1.5f);
            Write("lowered", controller.CurrentIntent.ToString());
            yield return Wait(() => File.Exists(PathOf("stance-read")), timeoutSeconds, "the server to read the stance");

            Press(mouse, right: true);
            yield return Wait(() => controller.IsAimingGun && body.CombatMode == HumanoidCombatMode.Ranged, timeoutSeconds, "the gun raised");

            // One shot: its cooldown ends once. The server's reply, a round trip later, must not start it again.
            RangedWeaponItemExtension gun = HeldGun(own);
            Press(mouse, right: true, left: true);
            yield return Wait(() => gun.IsOnCooldown, timeoutSeconds, "the single shot");
            Press(mouse, right: true);
            yield return Wait(() => !gun.IsOnCooldown, timeoutSeconds, "the single shot's cooldown");
            bool restarted = false;
            for (float start = Time.time; Time.time - start < 1f;)
            {
                restarted |= gun.IsOnCooldown;
                yield return null;
            }

            Write(Shot, restarted ? "1" : "0");
            yield return new WaitForSeconds(0.5f);
            Press(mouse, right: true, left: true);
            yield return new WaitForSeconds(FireSeconds);
            Press(mouse);
            yield return new WaitForSeconds(1f);
        }

        /// <summary>Everything that decides whether a held right button aims, for the timeout's message.</summary>
        private static string AimState(Entity own, Mouse mouse) =>
            $"may aim {AimHold.MayAim(own.GetComponent<Hands>(), own.GetComponent<CombatInteractionNetwork>())}, "
            + $"over the interface {InputInterface.IsPointerOverInterface()}, typing {InputInterface.IsCapturingText}, "
            + $"button down {mouse.rightButton.isPressed}, current mouse {Mouse.current?.name} at {Mouse.current?.position.ReadValue()} of {Screen.width}x{Screen.height}, focused {UnityEngine.Application.isFocused}, "
            + $"stance {own.GetComponent<HumanoidBodyStateMachine>().CombatMode}, controller enabled {own.GetComponent<InteractionController>().enabled}";

        private static void Press(Mouse mouse, bool right = false, bool left = false)
        {
            MouseState state = new() { position = new Vector2(Screen.width * 0.5f, Screen.height * 0.6f) };
            InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Right, right).WithButton(MouseButton.Left, left));
        }

        /// <summary>Server: sets the four cases up on the remote body, reads its own values and compares the client's.</summary>
        private static IEnumerator Check(float timeoutSeconds)
        {
            foreach (string stale in new[] { Gear, Flood, Client, Wade, Shot, "lowered", "stance-read" })
                File.Delete(PathOf(stale));

            Entity remote = null;
            yield return Wait(() => TryGetRemoteBody(out remote), timeoutSeconds, "the client's body");
            int clientId = remote.Owner.ClientId;
            EntityInvincibility.SetServer(clientId, true);
            try
            {
                List<string> failures = new();
                RangedWeaponItemExtension gun = Equip(remote);
                yield return new WaitForSeconds(1f);
                Write(Gear, "");
                yield return CheckStance(remote, failures, timeoutSeconds);
                yield return CheckFireRate(gun, failures, timeoutSeconds);
                bool sealedHere = remote.GetComponent<EvaGearController>().WearsSealedSuit;
                bool sealedThere = File.ReadAllText(PathOf(Client)) == "1";
                if (!sealedHere || !sealedThere)
                    failures.Add($"inventory: a hardsuit is worn; sealed on the server {sealedHere}, on the client {sealedThere}");

                yield return CheckWading(remote, failures, timeoutSeconds);
                if (failures.Count > 0)
                    throw new InvalidOperationException("check_peer_parity: " + string.Join(" | ", failures));

                TestSignal.Emit(remote, "PeerParity");
            }
            finally
            {
                EntityInvincibility.SetServer(clientId, false);
            }
        }

        private static RangedWeaponItemExtension Equip(Entity remote)
        {
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            AttachedContainer suit = Slot(remote, ContainerType.ExoSuit);
            suit.Purge();
            items.SpawnItemInContainer(Items.SyndicateHardsuit, suit);

            Hands hands = remote.GetComponent<Hands>();
            foreach (HandSide side in new[] { HandSide.Left, HandSide.Right })
                TwoHandedWeaponRules.FindHand(hands, side).Container.Purge();

            Hand right = TwoHandedWeaponRules.FindHand(hands, HandSide.Right);
            hands.ServerSelectHand(right);
            Item rifle = items.SpawnItemInContainer(Items.M4, right.Container);
            RangedWeaponItemExtension gun = rifle.GetComponent<RangedWeaponItemExtension>();
            gun.ServerSetAutomatic(true);
            return gun;
        }

        private static IEnumerator CheckStance(Entity remote, List<string> failures, float timeoutSeconds)
        {
            HumanoidBodyStateMachine body = remote.GetComponent<HumanoidBodyStateMachine>();
            bool raised = false;
            yield return Wait(() =>
            {
                raised |= body.CombatMode == HumanoidCombatMode.Ranged;
                return File.Exists(PathOf("lowered"));
            }, timeoutSeconds, "the client's quick aim");

            string intent = File.ReadAllText(PathOf("lowered"));
            if (!raised)
                failures.Add("stance: the server never raised the gun, so the quick aim proved nothing");
            else if (intent != nameof(IntentType.Harm) || body.CombatMode != HumanoidCombatMode.Melee)
                failures.Add($"stance: after a quick aim the client is in {intent} and the server holds {body.CombatMode}");

            Write("stance-read", "");
        }

        private static IEnumerator CheckFireRate(RangedWeaponItemExtension gun, List<string> failures, float timeoutSeconds)
        {
            yield return Wait(() => File.Exists(PathOf(Shot)), timeoutSeconds, "the client's single shot");
            if (File.ReadAllText(PathOf(Shot)) != "0")
                failures.Add("fire rate: the server's reply to a shot started the client's cooldown again");

            int loaded = gun.RoundsRemaining;
            int last = loaded;
            float first = 0f;
            float latest = 0f;
            yield return Wait(() =>
            {
                if (gun.RoundsRemaining != last)
                {
                    first = last == loaded ? Time.time : first;
                    latest = Time.time;
                    last = gun.RoundsRemaining;
                }

                return File.Exists(PathOf(Client));
            }, timeoutSeconds, "the client's held fire");

            int shots = loaded - last;
            float rate = shots > 1 ? (shots - 1) / Mathf.Max(0.01f, latest - first) : 0f;
            float own = 1f / gun.Profile.FireCooldownSeconds;
            string measured = FormattableString.Invariant($"{shots} shots at {rate:F1}/s, the gun's own rate is {own:F1}/s");
            Debug.Log($"[peer-parity] held fire: {measured}");
            if (rate < own * MinFireShare)
                failures.Add($"fire rate: {measured}");
        }

        private static IEnumerator CheckWading(Entity remote, List<string> failures, float timeoutSeconds)
        {
            SubSystems.Get<FloorLiquidSubSystem>().Moves.Pour(remote.transform.position, MatterSite.External(MatterAccount.Admin),
                CoreReagents.Water, FloodLitres);
            yield return new WaitForSeconds(4f);
            Write(Flood, "");
            yield return Wait(() => File.Exists(PathOf(Wade)), timeoutSeconds, "the client's wading speed");
            float there = float.Parse(File.ReadAllText(PathOf(Wade)), CultureInfo.InvariantCulture);

            // A host draws the liquid too, which hid the bug; a dedicated server draws none.
            FloorLiquidView.Clear();
            float here = remote.GetComponent<HumanoidLivingController>().WadeSpeedFactor;
            string measured = FormattableString.Invariant($"{here:F3} on the server, {there:F3} on the client");
            Debug.Log($"[peer-parity] wading speed: {measured}");
            if (Mathf.Abs(here - there) > WadeTolerance)
                failures.Add($"wading speed: {measured}");

            SubSystems.Get<FloorLiquidSubSystem>().ServerClear();
        }

        private static RangedWeaponItemExtension HeldGun(Entity own) =>
            TwoHandedWeaponRules.TryGetWieldedRangedWeapon(own.GetComponent<Hands>(), out _, out RangedWeaponItemExtension gun) ? gun : null;

        private static AttachedContainer Slot(Entity body, ContainerType type) =>
            body.GetComponent<HumanInventory>().Containers.First(container => container.ContainerType == type);

        private static bool TryGetRemoteBody(out Entity remote)
        {
            remote = SubSystems.Get<EntitySubSystem>().SpawnedPlayers
                .FirstOrDefault(body => body != null && !body.IsOwner && body.Owner.IsActive && body.Owner.LoadedStartScenes());
            return remote != null;
        }

        private static string PathOf(string step) =>
            Path.Combine(SS3D.Application.MultiplayerPlayModePlayer.ResultDirectory, $"peer-parity-{step}.txt");

        /// <summary>Written aside and moved, so the other side never reads half a file.</summary>
        private static void Write(string step, string text)
        {
            string path = PathOf(step);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path + ".part", text);
            File.Move(path + ".part", path);
        }

        private static IEnumerator Wait(Func<bool> done, float timeoutSeconds, string what) => Wait(done, timeoutSeconds, () => what);

        private static IEnumerator Wait(Func<bool> done, float timeoutSeconds, Func<string> what)
        {
            float start = Time.time;
            while (!done())
            {
                if (Time.time - start > timeoutSeconds)
                    throw new TimeoutException($"peer-parity: timed out waiting for {what()}");

                yield return null;
            }
        }
    }
}
