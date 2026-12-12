using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Screens;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:gun-holds: the host's body holds a rifle from the hip in one hand, grips it with both and lets go,
    /// switches it to automatic and moves it to the other hand, then aims two pistols together and fires them, while a remote
    /// client watches each of those arrive (the grip and dual-wield flags, the snapshot's one-handed aim, the rifle's fire selector
    /// and each pistol's replicated rounds). The host runs them in the test room, facing away from the client it fires past.
    /// </summary>
    public sealed class GunHoldsAutomation : IRemoteProofSteps
    {
        private const string M4 = "b25f51097d8c9b35ba76f8697fefa2ca";
        private const string Stechkin = "bafabc47401d80ecf9713c038311eeec";

        /// <summary>How long each hold is kept, so a client that samples every frame sees it.</summary>
        private const float HoldSeconds = 3f;

        private const int Shots = 3;

        /// <summary>The aim pitch the watching client sends, so the host starts only once it watches (degrees).</summary>
        private const float WatchingPitch = -41f;

        private static readonly Vector3 HostSpot = new(-1.5f, 0f, 0f);
        private static readonly Vector3 ClientSpot = new(1.5f, 0f, 0f);

        /// <summary>Where the host aims: ahead of it, the side away from the client.</summary>
        private static readonly Vector3 AimSpot = new(-4f, 1f, 0f);

        private static readonly string[] Stages = { "hip", "gripped", "let go", "auto", "auto in the other hand", "two guns", "fired" };

        /// <summary>The stage at which the two pistols are in the hands, whose rounds the last stage counts down from.</summary>
        private const int TwoGunsStage = 5;

        public bool Handles(string opcode) => opcode is "hold_guns" or "assert_gun_holds_seen";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "hold_guns" => HoldGuns(timeoutSeconds),
            "assert_gun_holds_seen" => AssertSeen(timeoutSeconds),
            _ => throw new InvalidOperationException($"GunHoldsAutomation has no step {opcode}"),
        };

        /// <summary>
        /// Host: once the client watches, its own body holds a rifle from the hip, grips it and lets go, switches it to automatic and
        /// moves it to the other hand (the setting goes with the gun), then aims two pistols together and fires them
        /// <see cref="Shots"/> times, each gun spending one round a shot.
        /// </summary>
        private static IEnumerator HoldGuns(float timeoutSeconds)
        {
            Entity client = null;
            yield return Wait(() => (client = WatchingClient()) != null, timeoutSeconds, "hold_guns: the client to watch");
            Entity own = OwnBody();
            StandAt(own, HostSpot, Vector3.left);
            StandAt(client, ClientSpot, Vector3.left);
            Hands hands = own.GetComponent<Hands>();
            Hand right = TwoHandedWeaponRules.FindHand(hands, HandSide.Right);
            Hand left = TwoHandedWeaponRules.FindHand(hands, HandSide.Left);
            EmptyHands(hands);
            hands.ServerSelectHand(right);
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            InteractionController interactions = own.GetComponent<InteractionController>();
            if (interactions.CurrentIntent != IntentType.Harm)
            {
                interactions.RequestToggleIntent();
            }

            // The intent's echo re-applies the unaimed stance, so the aim below waits for it to land.
            yield return new WaitForSeconds(0.5f);
            Require(right.Container.AddItem(items.SpawnItem(M4, own.transform.position, Quaternion.identity)), "hold_guns: the rifle goes in the hand");
            // Aimed, as the right button holds it: in Harm an unaimed gun is carried, swings and does not fire. The stance stays
            // Ranged while a gun is wielded, and an emptied hand lowers it.
            HumanoidBodyStateMachine body = own.GetComponent<HumanoidBodyStateMachine>();
            yield return null;
            body.CmdSetCombatMode(HumanoidCombatMode.Ranged);
            yield return new WaitForSeconds(HoldSeconds);
            Require(hands.ServerSetTwoHandGrip(true), "hold_guns: the other hand goes on the rifle");
            yield return new WaitForSeconds(HoldSeconds);
            Require(hands.ServerSetTwoHandGrip(false), "hold_guns: the other hand lets go");
            yield return new WaitForSeconds(HoldSeconds);
            RangedWeaponItemExtension rifle = right.ItemInHand.GetComponent<RangedWeaponItemExtension>();
            rifle.ServerSetAutomatic(true);
            Require(rifle.IsAutomatic, "hold_guns: the rifle's selector goes to auto");
            yield return new WaitForSeconds(HoldSeconds);
            Require(right.Container.TransferItemToOther(right.ItemInHand, Vector2Int.zero, left.Container), "hold_guns: the rifle goes to the other hand");
            yield return new WaitForSeconds(HoldSeconds);

            EmptyHands(hands);
            yield return new WaitForSeconds(0.5f);
            Item first = items.SpawnItem(Stechkin, own.transform.position, Quaternion.identity);
            Item second = items.SpawnItem(Stechkin, own.transform.position, Quaternion.identity);
            Require(right.Container.AddItem(first) && left.Container.AddItem(second), "hold_guns: a pistol goes in each hand");
            hands.ServerSelectHand(right);
            yield return new WaitForSeconds(1f);
            Require(hands.ServerSetDualWield(true), "hold_guns: the two pistols are aimed together");
            body.CmdSetCombatMode(HumanoidCombatMode.Ranged);
            yield return new WaitForSeconds(HoldSeconds);

            RangedWeaponItemExtension firstGun = first.GetComponent<RangedWeaponItemExtension>();
            RangedWeaponItemExtension secondGun = second.GetComponent<RangedWeaponItemExtension>();
            int firstRounds = firstGun.RoundsRemaining;
            int secondRounds = secondGun.RoundsRemaining;
            CombatInteractionNetwork combat = own.GetComponent<CombatInteractionNetwork>();
            using (AimingMouse mouse = new())
            {
                for (int shot = 0; shot < Shots; shot++)
                {
                    yield return mouse.PointAt(AimSpot);
                    combat.TryRunRangedFirePrimary();
                    yield return new WaitForSeconds(0.8f);
                }
            }

            string spent = $"{firstRounds - firstGun.RoundsRemaining} and {secondRounds - secondGun.RoundsRemaining} rounds";
            Require(firstRounds - firstGun.RoundsRemaining == Shots && secondRounds - secondGun.RoundsRemaining == Shots,
                $"hold_guns: each pistol spends a round a shot, {Shots} each; they spent {spent}");
            yield return new WaitForSeconds(HoldSeconds);
            hands.ServerSetDualWield(false);
            if (interactions.CurrentIntent == IntentType.Harm)
            {
                interactions.RequestToggleIntent();
            }

            EmptyHands(hands);
            TestSignal.Emit(own, "GunHoldsShown", spent);
        }

        /// <summary>
        /// Client: watches the host's body and sees each hold in turn (<see cref="Stages"/>), from the replicated hands, flags,
        /// snapshot and the rifle's fire selector, then each pistol's rounds fall by the shots fired.
        /// </summary>
        private static IEnumerator AssertSeen(float timeoutSeconds)
        {
            Entity own = OwnBody();
            Entity host = null;
            yield return Wait(() => (host = SubSystems.Get<EntitySubSystem>().SpawnedPlayers.FirstOrDefault(body => body != null && body != own)) != null,
                timeoutSeconds, "assert_gun_holds_seen: the host's body");
            own.GetComponent<HumanoidBodyStateMachine>().SubmitAim(own.transform.eulerAngles.y, WatchingPitch);

            Hands hands = host.GetComponent<Hands>();
            Hand leftHand = TwoHandedWeaponRules.FindHand(hands, HandSide.Left);
            HumanoidBodyStateMachine state = host.GetComponent<HumanoidBodyStateMachine>();
            List<string> seen = new();
            RangedWeaponItemExtension first = null;
            RangedWeaponItemExtension second = null;
            int firstRounds = 0;
            int secondRounds = 0;
            float start = Time.time;
            while (seen.Count < Stages.Length)
            {
                RangedWeaponItemExtension rifleGun = HeldRifle(hands);
                bool rifle = rifleGun != null;
                bool reached = seen.Count switch
                {
                    0 => rifle && !hands.TwoHandGrip && state.Snapshot.OneHandedAim,
                    1 => rifle && hands.TwoHandGrip && TwoHandedWeaponRules.TryGetGrippedWeapon(hands, out _, out _) && !state.Snapshot.OneHandedAim,
                    2 => rifle && !hands.TwoHandGrip && state.Snapshot.OneHandedAim,
                    3 => rifle && rifleGun.IsAutomatic,
                    4 => rifle && rifleGun.IsAutomatic && leftHand.ItemInHand != null && leftHand.ItemInHand.gameObject == rifleGun.gameObject,
                    TwoGunsStage => hands.DualWield && DualWieldRules.TryGet(hands, out _, out first, out _, out second),
                    _ => first != null && second != null && first.DisplayedRounds <= firstRounds - Shots && second.DisplayedRounds <= secondRounds - Shots,
                };
                if (reached)
                {
                    if (seen.Count == TwoGunsStage)
                    {
                        firstRounds = first.DisplayedRounds;
                        secondRounds = second.DisplayedRounds;
                    }

                    seen.Add(Stages[seen.Count]);
                }

                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"assert_gun_holds_seen: saw [{string.Join(", ", seen)}], not \"{Stages[seen.Count]}\": grip {hands.TwoHandGrip}, "
                        + $"dual {hands.DualWield}, one-handed aim {state.Snapshot.OneHandedAim}, pistol hold {state.Snapshot.PistolHold}, "
                        + $"rifle automatic {rifle && rifleGun.IsAutomatic}");
                }

                yield return null;
            }

            TestSignal.Emit(host, "GunHoldsSeen", $"{string.Join(", ", seen)}; rounds {first.DisplayedRounds} and {second.DisplayedRounds}");
        }

        /// <summary>The rifle in either of <paramref name="hands"/>, or null.</summary>
        private static RangedWeaponItemExtension HeldRifle(Hands hands)
        {
            foreach (Hand hand in hands.PlayerHands)
            {
                if (hand.ItemInHand != null && hand.ItemInHand.TryGetComponent(out RangedWeaponItemExtension gun)
                    && gun.Profile.HoldStyle == WeaponHoldStyle.Rifle)
                {
                    return gun;
                }
            }

            return null;
        }

        /// <summary>Server: the remote body that has said it watches (its aim pitch), or null.</summary>
        private static Entity WatchingClient() => SubSystems.Get<EntitySubSystem>().SpawnedPlayers.FirstOrDefault(body => body != null && !body.IsOwner
            && body.TryGetComponent(out HumanoidBodyStateMachine state) && Mathf.Abs(state.AimPitch - WatchingPitch) < 0.5f);

        private static void EmptyHands(Hands hands)
        {
            hands.ServerSetDualWield(false);
            hands.ServerSetTwoHandGrip(false);
            foreach (Hand hand in hands.PlayerHands)
            {
                if (hand.ItemInHand != null)
                {
                    hand.ItemInHand.Delete();
                }
            }
        }

        private static void Require(bool condition, string what)
        {
            if (!condition)
            {
                throw new InvalidOperationException(what);
            }
        }

        private static void StandAt(Entity body, Vector3 at, Vector3 facing)
        {
            at.y = body.transform.position.y;
            BodyMover.ServerTeleport(body.gameObject, at, Quaternion.LookRotation(facing));
        }

        private static Entity OwnBody()
        {
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity))
            {
                throw new InvalidOperationException("GunHoldsAutomation: this process has no body");
            }

            return entity;
        }

        private static IEnumerator Wait(Func<bool> condition, float timeoutSeconds, string label)
        {
            float start = Time.time;
            while (!condition())
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"Timed out after {timeoutSeconds}s waiting for {label}");
                }

                yield return null;
            }
        }

        /// <summary>
        /// A cursor nobody holds, so the host's shots go where the step aims and never at the client; the real mice are off until
        /// this is disposed (as in <c>HeadLookAutomation</c>).
        /// </summary>
        private sealed class AimingMouse : IDisposable
        {
            private readonly List<Mouse> _real = InputSystem.devices.OfType<Mouse>().Where(mouse => mouse.enabled).ToList();
            private readonly InputSettings.BackgroundBehavior _background = InputSystem.settings.backgroundBehavior;
            private readonly InputSettings.EditorInputBehaviorInPlayMode _editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            private readonly Mouse _mouse;
            private readonly Camera _camera;

            public AimingMouse()
            {
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                _real.ForEach(mouse => InputSystem.DisableDevice(mouse));
                _mouse = InputSystem.AddDevice<Mouse>("GunHoldsAutomationMouse");
                _mouse.MakeCurrent();
                _camera = SubSystems.Get<CameraSubSystem>().PlayerCamera.GetComponent<Camera>();
            }

            /// <summary>Puts the cursor over <paramref name="spot"/> and lets two frames pass, so the aim has it.</summary>
            public IEnumerator PointAt(Vector3 spot)
            {
                for (int frame = 0; frame < 2; frame++)
                {
                    InputSystem.QueueStateEvent(_mouse, new MouseState { position = _camera.WorldToScreenPoint(spot) });
                    yield return null;
                }
            }

            public void Dispose()
            {
                InputSystem.RemoveDevice(_mouse);
                _real.ForEach(mouse => InputSystem.EnableDevice(mouse));
                InputSystem.settings.backgroundBehavior = _background;
                InputSystem.settings.editorInputBehaviorInPlayMode = _editor;
            }
        }
    }
}
