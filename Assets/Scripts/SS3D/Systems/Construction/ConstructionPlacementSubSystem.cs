using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Assembly;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inputs;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Screens;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.TileMapCreator;
using UnityEngine;

namespace SS3D.Systems.Construction
{
    /// <summary>
    /// Held-item cell actions (D3 of 2026-11_construction-mvp1, revised D14): steel sheets on a hull hole, the
    /// one cell with no object to hover, and cable on open plating or a catwalk. The owning client shows a ghost of the result under the cursor
    /// through <see cref="ConstructionGhostPresenter"/>, with the fail reason and an "n / m" cost tag; a click sends
    /// one ServerRpc with the cell and step. Girders, floor tiles and wreckage are interactions on the
    /// hovered floor or plating (<see cref="AssemblyStepRule.IsCellAction"/>). The server checks rule, reach,
    /// materials and <see cref="BuildChecker"/>, runs the step on a timer with the same cancel rules as
    /// <see cref="DelayedInteraction"/>, and spends materials only at completion. Steps on existing objects
    /// (weld, plate, pry) are ordinary interactions, see <see cref="ConstructionInteractions"/>.
    /// Lives on the NetworkSystemsHub (added by <c>ConstructionHubRecipe</c>).
    /// </summary>
    public sealed partial class ConstructionPlacementSubSystem : NetworkSubSystem, IWorldClickHandler
    {
        private const float CheckInterval = 0.2f;
        private const float RejectShowSeconds = 1.5f;

        private sealed class PendingCellAction
        {
            public int Id;
            public NetworkConnection Connection;
            public AssemblyStepRule Rule;
            public Vector3 Grid;
            public Hands Hands;
            public Hand Hand;
            public Item Item;
            public float StartTime;
            public float LastCheck;
            public Vector3 StartBody;
            public IDamageNotifier Damage;
            public bool Damaged;
            public int CueId;
            public InteractionController Controller;

            public void HandleDamaged() => Damaged = true;
        }

        // Server
        private readonly Dictionary<NetworkConnection, PendingCellAction> _pending = new();
        private readonly List<NetworkConnection> _pendingScratch = new();
        private int _nextActionId = 1;

        // Client
        private readonly List<AssemblyStepRule> _cellRules = new();
        private readonly ConstructionGhostPresenter _ghost = new();
        private AssemblyStepRule _ghostRule;
        private Vector3 _ghostGrid;
        private bool _ghostValid;
        private Camera _camera;
        private int _clientActionId = -1;
        private int _clientRingId = DelayedProgressFeedback.NoRing;
        private int _clientRingKey;
        private string _rejectMessage;
        private Vector3 _rejectGrid;
        private float _rejectUntil;

        /// <summary>True while the owning client has a cell action on the timer.</summary>
        public bool HasLocalAction => _clientActionId >= 0;

        /// <summary>True while a ghost is shown under the cursor, valid or not.</summary>
        public bool HasGhost => _ghostRule != null;

        public override void OnStartServer()
        {
            base.OnStartServer();
            AssemblyToolAudio.BeginWorkCue = HandleBeginWorkCue;
            AssemblyToolAudio.EndWorkCue = ServerEndWorkCue;
            AssemblyToolAudio.CompleteWorkBurst = ServerPlayCompleteBurst;
        }

        public override void OnStopServer()
        {
            if (AssemblyToolAudio.BeginWorkCue == HandleBeginWorkCue)
            {
                AssemblyToolAudio.BeginWorkCue = null;
            }

            if (AssemblyToolAudio.EndWorkCue == ServerEndWorkCue)
            {
                AssemblyToolAudio.EndWorkCue = null;
            }

            if (AssemblyToolAudio.CompleteWorkBurst == ServerPlayCompleteBurst)
            {
                AssemblyToolAudio.CompleteWorkBurst = null;
            }

            foreach (PendingCellAction action in _pending.Values)
            {
                ReleaseDamage(action);
            }

            _pending.Clear();
            base.OnStopServer();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            InteractionController.WorldClickHandler = this;
        }

        public override void OnStopClient()
        {
            HideGhost();
            ClearWorkCues();
            ReleaseClickHandler();
            base.OnStopClient();
        }

        protected override void OnDestroyed()
        {
            HideGhost();
            ClearWorkCues();
            ReleaseClickHandler();
            base.OnDestroyed();
        }

        private void ReleaseClickHandler()
        {
            if (ReferenceEquals(InteractionController.WorldClickHandler, this))
            {
                InteractionController.WorldClickHandler = null;
            }
        }

        private void Update()
        {
            if (IsServerInitialized)
            {
                UpdateServerActions();
            }

            if (IsClientInitialized)
            {
                UpdateGhost();
                UpdateWorkCues();
            }
        }

        #region Client

        /// <summary>
        /// Primary click with a ghost up. <see cref="InteractionController"/> asks first, before any target
        /// interaction; the ghost is hidden while the hovered target has one. Returns true when the click is used.
        /// </summary>
        public bool TryHandlePrimaryClick()
        {
            if (this.RefuseOffClient()) return false;
            if (_ghostRule == null)
            {
                return false;
            }

            if (!_ghostValid || HasLocalAction)
            {
                return true;
            }

            if (!TryGetLocalHand(out Hands _, out Hand hand, out Item _))
            {
                return true;
            }

            // Held loops (kneel, wall work) are the server's replicated body state; anything else plays here at once.
            int clip = InteractionAnimation.ChooseClip(_ghostRule.Clip);
            InteractionController owner = InteractionController.Local;
            if (!InteractionAnimation.IsHold(clip) && owner != null)
            {
                owner.BeginOwnerHandAction(clip, _ghostGrid);
            }

            _clientRingKey = DelayedProgressFeedback.KeyFor(hand.GameObject.transform);
            _clientRingId = DelayedProgressFeedback.Begin(_clientRingKey, null, _ghostGrid, _ghostRule.Seconds);
            _clientActionId = 0;
            if (ConstructionRecipes.TryGetStep(_ghostRule, out ConstructionStep step))
            {
                CmdRequestCellAction((byte)step, _ghostGrid);
            }

            return true;
        }

        /// <summary>The Cancel key. Returns true when a cell action was running.</summary>
        public bool TryCancelLocal()
        {
            if (this.RefuseOffClient()) return false;
            if (!HasLocalAction)
            {
                return false;
            }

            DelayedProgressFeedback.Cancel(_clientRingId, DelayedCancelReason.Manual);
            ClearClientAction();
            CmdCancelCellAction();
            return true;
        }

        private void UpdateGhost()
        {
            if (!TryResolveGhost(out AssemblyStepRule rule, out Vector3 grid, out TileObjectSo result, out string message, out bool valid))
            {
                HideGhost();
                return;
            }

            // A server-only refusal (outside the station) stays on the cell for a moment.
            if (_rejectMessage != null && Time.time < _rejectUntil && grid == _rejectGrid)
            {
                message = _rejectMessage;
                valid = false;
            }

            _ghostRule = rule;
            _ghostGrid = grid;
            _ghostValid = valid;
            _ghost.Show(result, grid, message, valid, ResolveCamera());
        }

        private bool TryResolveGhost(out AssemblyStepRule rule, out Vector3 grid, out TileObjectSo result, out string message, out bool valid)
        {
            rule = null;
            grid = default;
            result = null;
            message = null;
            valid = false;

            InteractionController controller = InteractionController.Local;
            if (controller == null || controller.CurrentIntent != IntentType.Help || HasLocalAction
                || controller.HasActiveDelayedInteraction || controller.HoveredTargetHasInteraction
                || InputInterface.IsPointerOverInterface())
            {
                return false;
            }

            if (SubSystems.TryGet(out MapEditorSubSystem mapEditor) && mapEditor.IsActive)
            {
                return false;
            }

            if (SubSystems.TryGet(out ArmedInteractionSubSystem armed) && armed.IsArmed)
            {
                return false;
            }

            if (!TryGetLocalHand(out Hands hands, out Hand _, out Item item)
                || !ConstructionInputs.TryGet(item, out ConstructionInput input))
            {
                return false;
            }

            ConstructionRecipes.ForInput(input, cellActions: true, _cellRules);
            if (_cellRules.Count == 0 || !SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null)
            {
                return false;
            }

            Camera camera = ResolveCamera();
            if (camera == null)
            {
                return false;
            }

            grid = TileHelper.GetPointedPosition(true, camera);
            grid.y = 0f;
            TileMap map = tiles.CurrentMap;

            foreach (AssemblyStepRule candidate in _cellRules)
            {
                if (!ConstructionCellRules.Matches(map, candidate, grid, tiles.HasWreckage))
                {
                    continue;
                }

                rule = candidate;
                result = ResolveResult(tiles, candidate);
                // Area ids are server-only; the server repeats the station check.
                message = ConstructionCellRules.Validate(map, candidate, grid, result, checkStation: IsServerInitialized, tiles.HasWreckage)
                    ?? CheckHolder(candidate, hands, item, grid);
                valid = message == null;
                message = FormatGhostText(candidate, item, message);
                return true;
            }

            return false;
        }

        private void HideGhost()
        {
            _ghostRule = null;
            _ghostValid = false;
            _ghost.Hide();
        }

        private Camera ResolveCamera()
        {
            if (_camera != null && _camera.isActiveAndEnabled)
            {
                return _camera;
            }

            Actor playerCamera = SubSystems.TryGet(out CameraSubSystem cameras) ? cameras.PlayerCamera : null;
            _camera = playerCamera != null ? playerCamera.GetComponent<Camera>() : Camera.main;
            return _camera;
        }

        private static bool TryGetLocalHand(out Hands hands, out Hand hand, out Item item)
        {
            hands = null;
            hand = null;
            item = null;
            InteractionController controller = InteractionController.Local;
            if (controller == null)
            {
                return false;
            }

            hands = controller.GetComponentInChildren<Hands>();
            hand = hands != null ? hands.SelectedHand : null;
            item = hand != null ? hand.ItemInHand : null;
            return item != null;
        }

        [TargetRpc]
        private void TargetCellActionStarted(NetworkConnection connection, int actionId)
        {
            _clientActionId = actionId;
        }

        [TargetRpc]
        private void TargetCellActionRejected(NetworkConnection connection, string message)
        {
            if (_clientRingId != DelayedProgressFeedback.NoRing)
            {
                DelayedProgressFeedback.Clear(_clientRingKey);
            }

            ClearClientAction();
            _rejectMessage = message;
            _rejectGrid = _ghostGrid;
            _rejectUntil = Time.time + RejectShowSeconds;
        }

        [TargetRpc]
        private void TargetCellActionEnded(NetworkConnection connection, int actionId, bool completed, byte reason)
        {
            if (completed)
            {
                DelayedProgressFeedback.Complete(_clientRingId);
            }
            else
            {
                DelayedProgressFeedback.Cancel(_clientRingId, (DelayedCancelReason)reason);
            }

            ClearClientAction();
        }

        private void ClearClientAction()
        {
            _clientActionId = -1;
            _clientRingId = DelayedProgressFeedback.NoRing;
        }

        #endregion

        #region Server

        [AuthorityCheck(AuthorityKind.Revalidated, "caller's own hand; reach, rule, materials, BuildChecker")]
        [ServerRpc(RequireOwnership = false)]
        private void CmdRequestCellAction(byte step, Vector3 grid, NetworkConnection conn = null)
        {
            if (conn == null)
            {
                return;
            }

            AssemblyStepRule rule = ConstructionRecipes.Get((ConstructionStep)step);
            if (rule == null || !rule.IsCellAction)
            {
                TargetCellActionRejected(conn, "Unknown step");
                return;
            }

            grid = TileHelper.GetClosestPosition(grid);
            grid.y = 0f;

            if (_pending.TryGetValue(conn, out PendingCellAction previous))
            {
                EndAction(previous, completed: false, DelayedCancelReason.Manual);
            }

            if (!TryResolveConnectionHand(conn, out Hands hands, out Hand hand, out Item item))
            {
                TargetCellActionRejected(conn, "Nothing in hand");
                return;
            }

            string failure = ServerValidate(rule, grid, hands, item, out _);
            if (failure != null)
            {
                TargetCellActionRejected(conn, failure);
                return;
            }

            PendingCellAction action = new()
            {
                Id = _nextActionId++,
                Connection = conn,
                Rule = rule,
                Grid = grid,
                Hands = hands,
                Hand = hand,
                Item = item,
                StartTime = Time.time,
                LastCheck = Time.time,
                StartBody = hands.transform.position,
                Damage = hands.GetComponentInParent<IDamageNotifier>(),
            };

            if (action.Damage != null)
            {
                action.Damage.ServerDamaged += action.HandleDamaged;
            }

            _pending[conn] = action;
            action.Controller = hands.GetComponentInParent<InteractionController>();
            if (action.Controller != null)
            {
                action.Controller.ServerBeginStepAnimation(rule.Clip, grid);
            }
            action.CueId = ServerBeginWorkCue(grid + Vector3.up * 0.1f, hands.transform.position,
                ConstructionInputs.InputOf(rule), AssemblyWorkCueClassifier.ClassifyVfx(rule),
                AssemblyWorkCueClassifier.ShouldHideHeldItem(rule) ? item.NetworkObject : null, rule.Seconds);
            TargetCellActionStarted(conn, action.Id);
        }

        [AuthorityCheck(AuthorityKind.ServerDerived, "cancels only the caller's own pending step")]
        [ServerRpc(RequireOwnership = false)]
        private void CmdCancelCellAction(NetworkConnection conn = null)
        {
            if (conn != null && _pending.TryGetValue(conn, out PendingCellAction action))
            {
                EndAction(action, completed: false, DelayedCancelReason.Manual);
            }
        }

        private void UpdateServerActions()
        {
            if (_pending.Count == 0)
            {
                return;
            }

            _pendingScratch.Clear();
            _pendingScratch.AddRange(_pending.Keys);
            float now = Time.time;

            foreach (NetworkConnection conn in _pendingScratch)
            {
                if (!_pending.TryGetValue(conn, out PendingCellAction action))
                {
                    continue;
                }

                if (action.Hands == null || action.Hand == null || !conn.IsActive)
                {
                    EndAction(action, completed: false, DelayedCancelReason.Interrupted);
                    continue;
                }

                if (action.Damaged)
                {
                    EndAction(action, completed: false, DelayedCancelReason.Hurt);
                    continue;
                }

                if (!InteractionExtensions.CharacterMoveCheck(action.StartBody, action.Hands.transform.position))
                {
                    EndAction(action, completed: false, DelayedCancelReason.Moved);
                    continue;
                }

                bool due = now - action.StartTime >= action.Rule.Seconds;
                if (!due && now - action.LastCheck < CheckInterval)
                {
                    continue;
                }

                action.LastCheck = now;

                if (!action.Hand.CanContinueInteraction())
                {
                    EndAction(action, completed: false, DelayedCancelReason.KnockedDown);
                    continue;
                }

                string failure = ServerValidate(action.Rule, action.Grid, action.Hands, action.Hand.ItemInHand, out TileObjectSo result);
                if (failure != null || action.Hand.ItemInHand != action.Item)
                {
                    EndAction(action, completed: false, ReasonFor(action, failure));
                    continue;
                }

                if (!due)
                {
                    continue;
                }

                bool applied = false;
                if (SubSystems.TryGet(out TileSubSystem tiles) && tiles.CurrentMap != null)
                {
                    TileAssemblyHost cellHost = TileAssemblyHost.ForCell(action.Rule.FromNode, action.Grid,
                        tiles.CurrentMap, tiles.HasWreckage, checkStation: true);
                    AssemblyStepInteraction.ItemAssemblyInput input = new(action.Item);
                    applied = AssemblyEngine.TryExecute(cellHost, action.Rule, input, action.Hand);
                    if (applied)
                    {
                        ConstructionToolAudio.ServerPlayPlaced(action.Rule, action.Grid);
                        ServerPlayCompleteBurst(action.Grid + Vector3.up * 0.25f, action.Hands.transform.position,
                            AssemblyWorkCueClassifier.ClassifyVfx(action.Rule));
                        if (tiles.CurrentMap.TryGetTileLocation(action.Rule.Layer, action.Grid, out ITileLocation built)
                            && built.TryGetPlacedObject(out PlacedTileObject placed) && placed != null
                            && placed.TryGetComponent(out IHandPlaced handPlaced))
                        {
                            handPlaced.ServerPlacedBy(action.Hands.GetComponentInParent<Entity>());
                        }
                    }
                }

                EndAction(action, applied, DelayedCancelReason.Interrupted);
            }
        }

        private DelayedCancelReason ReasonFor(PendingCellAction action, string failure)
        {
            if (action.Hand.ItemInHand != action.Item)
            {
                return DelayedCancelReason.MissingMaterials;
            }

            return failure == NotEnoughMessage(action.Rule) ? DelayedCancelReason.MissingMaterials : DelayedCancelReason.Interrupted;
        }

        private void EndAction(PendingCellAction action, bool completed, DelayedCancelReason reason)
        {
            ReleaseDamage(action);
            if (action.Controller != null)
            {
                action.Controller.ServerEndStepAnimation();
            }

            ServerEndWorkCue(action.CueId);
            _pending.Remove(action.Connection);
            if (action.Connection != null && action.Connection.IsActive)
            {
                TargetCellActionEnded(action.Connection, action.Id, completed, (byte)reason);
            }
        }

        private static void ReleaseDamage(PendingCellAction action)
        {
            if (action.Damage != null)
            {
                action.Damage.ServerDamaged -= action.HandleDamaged;
                action.Damage = null;
            }
        }

        private string ServerValidate(AssemblyStepRule rule, Vector3 grid, Hands hands, Item item, out TileObjectSo result)
        {
            result = null;
            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null)
            {
                return "No map";
            }

            ConstructionInput expected = ConstructionInputs.InputOf(rule);
            if (!ConstructionInputs.TryGet(item, out ConstructionInput input) || input != expected)
            {
                return $"Needs {ConstructionInputs.Label(expected)}";
            }

            result = ResolveResult(tiles, rule);
            return ConstructionCellRules.Validate(tiles.CurrentMap, rule, grid, result, checkStation: true, tiles.HasWreckage)
                ?? CheckHolder(rule, hands, item, grid);
        }

        private static bool TryResolveConnectionHand(NetworkConnection conn, out Hands hands, out Hand hand, out Item item)
        {
            hands = conn.FirstObject != null ? conn.FirstObject.GetComponentInChildren<Hands>() : null;
            hand = hands != null ? hands.SelectedHand : null;
            item = hand != null ? hand.ItemInHand : null;
            return item != null;
        }

        #endregion

        #region Shared

        private static TileObjectSo ResolveResult(TileSubSystem tiles, AssemblyStepRule rule)
        {
            string resultName = ConstructionApply.ResultNameFor(rule, (string)null, tiles);
            return string.IsNullOrEmpty(resultName) ? null : tiles.GetAsset(resultName) as TileObjectSo;
        }

        /// <summary>
        /// Reach (the hand holding the item: its shoulder and its own reach, like every hand interaction) and materials, from
        /// the holder's side. Null when fine.
        /// </summary>
        private static string CheckHolder(AssemblyStepRule rule, Hands hands, Item item, Vector3 grid)
        {
            Hand hand = hands.SelectedHand;
            if (hand == null || !ConstructionCellRules.InReach(hand.ReachOrigin, grid, hand.GetInteractionRange().Horizontal))
            {
                return "Out of reach";
            }

            if (rule.ConsumesMaterial && item.StackCount < rule.Count)
            {
                return NotEnoughMessage(rule);
            }

            return null;
        }

        private static string NotEnoughMessage(AssemblyStepRule rule) => $"Not enough {ConstructionInputs.Label(ConstructionInputs.InputOf(rule))}";

        /// <summary>"Patch hull · 1 / 20 steel sheets", or the fail reason in place of the verb.</summary>
        private static string FormatGhostText(AssemblyStepRule rule, Item item, string failure)
        {
            string head = failure ?? rule.Verb;
            if (!rule.ConsumesMaterial || rule.Count <= 0)
            {
                return head;
            }

            return $"{head} · {rule.Count} / {item.StackCount} {ConstructionInputs.Label(ConstructionInputs.InputOf(rule))}";
        }

        #endregion
    }
}
