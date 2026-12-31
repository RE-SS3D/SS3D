#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Transporting;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// A networked, editable image: some sides (paper has two), each an ordered list of <see cref="CanvasOp"/>
    /// edits. The server holds the edits; each side travels as one packed blob in <see cref="_sides"/>, so
    /// observers and late joiners get the page with the object, and every client draws it itself
    /// (<see cref="CanvasBaker"/>). Paper uses it now; printed photos will too (an image edit on the front).
    /// <para>
    /// Editing goes through a server session: an interaction opens the editor for one connection with one
    /// utensil (<see cref="ServerOpenEditor"/>). The client's Confirm sends only the new edits
    /// (<see cref="CmdCommit"/>), and the server checks the session, the writer's reach and grip on the utensil,
    /// the rate and size limits (<see cref="CanvasLimits"/>), and corrects the edits (<see cref="CanvasEditRules"/>)
    /// before appending them.
    /// </para>
    /// </summary>
    public sealed partial class NetworkedCanvas : NetworkBehaviour
    {
        private sealed class EditSession
        {
            public Hand Hand;
            public Entity Writer;
            public WritingUtensil Utensil;
            public byte Handwriting;
            public float Expires;
        }

        [SerializeField]
        [Range(1, 4)]
        private int _sideCount = 2;

        [Tooltip("Page size in page units. Edits are stored in these; the drawn texture size is separate.")]
        [SerializeField]
        private int _pageWidth = 1000;

        [SerializeField]
        private int _pageHeight = 1313;

        [SerializeField]
        private Color32 _paperColor = new(244, 241, 232, 255);

        private readonly SyncList<byte[]> _sides = new();

        /// <summary>
        /// Flags stamps have set on this document (approved, denied…). Cargo reads these on packing slips. Only the
        /// flags travel: who stamped stays on the server (<see cref="_stampers"/>), as examine never names them.
        /// </summary>
        private readonly SyncHashSet<string> _flags = new();

        private readonly SyncVar<string> _title = new(string.Empty);

        /// <summary>Server only: who set each flag. Never sent to clients.</summary>
        private readonly Dictionary<string, string> _stampers = new();

        /// <summary>Server only: every change to the page and who made it, for admins. Never sent to clients.</summary>
        private readonly CanvasEditLog _log = new();

        private readonly Dictionary<int, List<CanvasOp>> _decoded = new();
        private readonly Dictionary<NetworkConnection, EditSession> _sessions = new();
        private readonly List<CanvasOp> _scratchDraft = new();
        private readonly List<CanvasOp> _scratchAccepted = new();
        private readonly List<KeyValuePair<int, byte[]>> _scratchSides = new();
        private readonly List<(int Side, List<CanvasOp> Merged, byte[] Packed, CanvasOp[] Added)> _scratchMerged = new();
        private float _nextEditAllowed;
        private RectInt? _stampArea;

        /// <summary>Server only: the characters who wrote or drew on this page (not stamps). Never sent to clients or shown.</summary>
        private readonly HashSet<string> _writers = new();

        /// <summary>Quick stamps without a stamp area stay this far inside the page's edges (page units).</summary>
        private const int QuickStampMargin = 80;

        /// <summary>Client and server: a side's edits changed (index of the side).</summary>
        public event Action<int> SideChanged;

        public int SideCount => _sideCount;

        /// <summary>What the sheet is called when it isn't just paper: a printed form's name, or its copy's.</summary>
        public string Title => _title.Value;

        public ushort PageWidth => (ushort)_pageWidth;

        public ushort PageHeight => (ushort)_pageHeight;

        public Color32 PaperColor => _paperColor;

        /// <summary>Raised on the client the server opened an editor for. The UI listens.</summary>
        public static event Action<NetworkedCanvas, CanvasEditorContext> EditorOpened;

        /// <summary>Raised on that client when a Confirm is refused, with the reason to show.</summary>
        public static event Action<NetworkedCanvas, string> CommitRefused;

        /// <summary>Raised on that client when its Confirm was accepted.</summary>
        public static event Action<NetworkedCanvas> CommitAccepted;

        /// <summary>Server: a stamp set a flag on a canvas for the first time (canvas, flag, who stamped it).</summary>
        public static event Action<NetworkedCanvas, string, string> ServerFlagSet;

        /// <summary>A side's edits, decoded once per change. Empty for a side that doesn't exist yet.</summary>
        public IReadOnlyList<CanvasOp> GetOps(int side)
        {
            if (_decoded.TryGetValue(side, out List<CanvasOp> ops))
            {
                return ops;
            }

            ops = new List<CanvasOp>();
            if (side >= 0 && side < _sides.Count && !CanvasSerializer.TryUnpack(_sides[side], ops))
            {
                ops.Clear();
            }

            _decoded[side] = ops;
            return ops;
        }

        public bool IsBlank(int side) => GetOps(side).Count == 0;

        private void Awake() => _title.OnChange += HandleTitleChanged;

        public override void OnStartServer()
        {
            base.OnStartServer();
            while (_sides.Count < _sideCount)
            {
                _sides.Add(CanvasSerializer.Empty());
            }

            ServerManager.OnRemoteConnectionState += HandleRemoteConnectionState;
            SceneRegistry<NetworkedCanvas>.Register(this);
        }

        public override void OnStopServer()
        {
            SceneRegistry<NetworkedCanvas>.Unregister(this);
            ServerManager.OnRemoteConnectionState -= HandleRemoteConnectionState;
            _sessions.Clear();
            base.OnStopServer();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            _sides.OnChange += HandleSidesChanged;
            _decoded.Clear();
        }

        public override void OnStopClient()
        {
            _sides.OnChange -= HandleSidesChanged;
            base.OnStopClient();
        }

        /// <summary>
        /// Server: opens the page for <paramref name="hand"/>'s player. With a utensil they may edit until they
        /// confirm, cancel or walk off; without one the page opens to read.
        /// </summary>
        public void ServerOpenEditor(Hand hand, WritingUtensil utensil)
        {
            if (this.RefuseOnClient()) return;
            NetworkConnection conn = hand != null && hand.HandsController != null ? hand.HandsController.Owner : null;
            if (conn == null || !conn.IsValid)
            {
                return;
            }

            // A sheet stuck on a door or a crate only opens to read.
            if (PaperMount.IsStuckOn(this))
            {
                utensil = null;
            }

            Entity writer = hand.GetComponentInParent<Entity>();
            byte handwriting = Handwriting.ServerFor(writer);
            UtensilSpec spec = utensil != null ? utensil.Spec : default;
            if (utensil != null)
            {
                _sessions[conn] = new EditSession
                {
                    Hand = hand,
                    Writer = writer,
                    Utensil = utensil,
                    Handwriting = handwriting,
                    Expires = Time.unscaledTime + CanvasLimits.EditSessionSeconds,
                };
            }
            else
            {
                _sessions.Remove(conn);
            }

            TargetOpenEditor(conn, utensil != null, (byte)spec.Modes, spec.Ink, spec.StrokeWidth, spec.TextSize, spec.Stamp, handwriting);
        }

        [TargetRpc]
        private void TargetOpenEditor(NetworkConnection conn, bool canEdit, byte modes, Color32 ink, byte strokeWidth, byte textSize, byte stamp, byte handwriting)
        {
            CanvasEditorContext context = new(
                canEdit,
                canEdit ? new UtensilSpec((WritingModes)modes, ink, strokeWidth, textSize, stamp) : default,
                handwriting);
            EditorOpened?.Invoke(this, context);
        }

        /// <summary>Client: confirms the draft for one side.</summary>
        public void Commit(int side, IReadOnlyList<CanvasOp> draft)
        {
            IReadOnlyList<CanvasOp>[] drafts = new IReadOnlyList<CanvasOp>[Mathf.Max(SideCount, side + 1)];
            drafts[side] = draft;
            Commit(drafts);
        }

        /// <summary>Client: confirms every side's draft in one go (index = side; null or empty sides are skipped).</summary>
        public void Commit(IReadOnlyList<IReadOnlyList<CanvasOp>> drafts)
        {
            bool any = false;
            foreach (IReadOnlyList<CanvasOp> draft in drafts)
            {
                any |= draft != null && draft.Count > 0;
            }

            if (any)
            {
                CmdCommit(CanvasSerializer.PackCommit(drafts));
            }
        }

        /// <summary>Client: closes the editor without (further) edits.</summary>
        public void CloseEditor() => CmdCloseEditor();

        /// <summary>Server: who set a flag (a stamp's name, e.g. "approved"), if anyone has.</summary>
        public bool ServerTryGetStamper(string flag, out string stamper)
        {
            if (this.RefuseOnClient())
            {
                stamper = default;
                return false;
            }

            return _stampers.TryGetValue(flag, out stamper);
        }

        /// <summary>Whether a stamp has set <paramref name="flag"/> (client and server).</summary>
        public bool HasFlag(string flag) => _flags.Contains(flag);

        public int FlagCount => _flags.Count;

        /// <summary>Server only (empty on clients): who changed this page and how, for admins (the <c>paperlog</c> console command).</summary>
        public CanvasEditLog ServerLog => _log;

        [AuthorityCheck(AuthorityKind.Revalidated, "an edit session opened by a range-checked interaction; the server re-checks the utensil in hand and the page in reach, rate-limits, and takes ink and font from the session")]
        [ServerRpc(RequireOwnership = false)]
        private void CmdCommit(byte[] commit, NetworkConnection conn = null)
        {
            if (conn == null || !conn.IsValid)
            {
                return;
            }

            if (!_sessions.TryGetValue(conn, out EditSession session) || Time.unscaledTime > session.Expires)
            {
                _sessions.Remove(conn);
                TargetCommitResult(conn, false, "You're not writing on this any more.");
                return;
            }

            if (commit == null || commit.Length > CanvasLimits.MaxCommitBytes)
            {
                TargetCommitResult(conn, false, "That's too much at once.");
                return;
            }

            if (!CanvasRateLimiter.Shared.TryConsume(conn.ClientId, Time.unscaledTime) || Time.unscaledTime < _nextEditAllowed)
            {
                TargetCommitResult(conn, false, "Slow down.");
                return;
            }

            if (!SessionStillValid(session))
            {
                _sessions.Remove(conn);
                TargetCommitResult(conn, false, "You need the pen in hand and the page within reach.");
                return;
            }

            if (!CanvasSerializer.TryUnpackCommit(commit, _scratchSides))
            {
                TargetCommitResult(conn, false, "That didn't make sense.");
                return;
            }

            // Check every side before changing any, so a commit lands whole or not at all.
            _scratchMerged.Clear();
            foreach (KeyValuePair<int, byte[]> entry in _scratchSides)
            {
                int side = entry.Key;
                if (side >= _sides.Count || !CanvasSerializer.TryUnpack(entry.Value, _scratchDraft))
                {
                    TargetCommitResult(conn, false, "That didn't make sense.");
                    return;
                }

                IReadOnlyList<CanvasOp> committed = GetOps(side);
                if (!CanvasEditRules.TryAccept(committed, _scratchDraft, session.Utensil.Spec, session.Handwriting, PageWidth, PageHeight, _scratchAccepted, out string refusal))
                {
                    TargetCommitResult(conn, false, refusal);
                    return;
                }

                List<CanvasOp> merged = new(committed.Count + _scratchAccepted.Count);
                merged.AddRange(committed);
                merged.AddRange(_scratchAccepted);
                byte[] packed = CanvasSerializer.Pack(merged);
                if (packed.Length > CanvasLimits.MaxSideBytes)
                {
                    TargetCommitResult(conn, false, "There's no room left on this side.");
                    return;
                }

                _scratchMerged.Add((side, merged, packed, _scratchAccepted.ToArray()));
            }

            _nextEditAllowed = Time.unscaledTime + CanvasLimits.MinSecondsBetweenCanvasEdits;
            session.Expires = Time.unscaledTime + CanvasLimits.EditSessionSeconds;
            string stamper = session.Writer != null && session.Writer.Mind != null ? session.Writer.Mind.DisplayName : "someone";
            foreach ((int side, List<CanvasOp> merged, byte[] packed, CanvasOp[] added) in _scratchMerged)
            {
                _sides[side] = packed;
                _decoded[side] = merged;
                SetStampFlags(added, stamper);
                RecordWriter(added, session.Writer);
                _log.Add(session.Writer, CanvasEditLog.Describe(added, side));
                SideChanged?.Invoke(side);
            }

            TargetCommitResult(conn, true, null);
        }

        /// <summary>
        /// Server: prints <paramref name="ops"/> onto a side as they are, with no utensil or writer (forms the game
        /// makes, such as a packing slip). Trusted input: callers keep it well inside the side's caps.
        /// </summary>
        public void ServerPrint(int side, IReadOnlyList<CanvasOp> ops)
        {
            if (this.RefuseOnClient()) return;
            if (side < 0 || side >= _sides.Count || ops == null || ops.Count == 0)
            {
                return;
            }

            IReadOnlyList<CanvasOp> committed = GetOps(side);
            List<CanvasOp> merged = new(committed.Count + ops.Count);
            merged.AddRange(committed);
            merged.AddRange(ops);
            _sides[side] = CanvasSerializer.Pack(merged);
            _decoded[side] = merged;
            SetStampFlags(ops, "a printer");
            _log.Add((Entity)null, $"printed a form on {CanvasEditLog.SideName(side)}");
            SideChanged?.Invoke(side);
        }

        /// <summary>Server: names the sheet ("Paper - 'Lunch Bill'"); the name goes with its copies and is saved with the map.</summary>
        public void ServerSetTitle(string title)
        {
            if (this.RefuseOnClient()) return;
            _title.Value = title ?? string.Empty;
        }

        private void HandleTitleChanged(string old, string title, bool asServer)
        {
            if (!string.IsNullOrEmpty(title) && TryGetComponent(out Item item))
            {
                item.Rename(title);
            }
        }

        /// <summary>
        /// Server: where a quick stamp lands on the front, in page units (a printed form's "stamp here" box). Without
        /// one, quick stamps land anywhere inside the page's margins.
        /// </summary>
        public void ServerSetStampArea(RectInt area)
        {
            if (this.RefuseOnClient()) return;
            _stampArea = area;
        }

        /// <summary>
        /// Server: stamps the front once, straight away, with no page window: somewhere in the stamp area (or anywhere
        /// on the page), turned a little at random, as a stamp brought down in a hurry lands. Same rules as a
        /// Confirm from the window: the stamp's own mark, the per-player rate limit, the canvas's floor between edits,
        /// the side's caps, and the flag with the stamper's name.
        /// </summary>
        public bool ServerQuickStamp(Hand hand, WritingUtensil stamp, out string refusal)
        {
            if (this.RefuseOnClient())
            {
                refusal = default;
                return false;
            }

            refusal = null;
            if (hand == null || stamp == null || (stamp.Spec.Modes & WritingModes.Stamp) == 0 || _sides.Count == 0)
            {
                refusal = "That doesn't stamp.";
                return false;
            }

            if (PaperMount.IsStuckOn(this))
            {
                refusal = "Take it off first.";
                return false;
            }

            NetworkConnection conn = hand.HandsController != null ? hand.HandsController.Owner : null;
            bool allowed = conn == null || !conn.IsValid || CanvasRateLimiter.Shared.TryConsume(conn.ClientId, Time.unscaledTime);
            if (!allowed || Time.unscaledTime < _nextEditAllowed)
            {
                refusal = "Slow down.";
                return false;
            }

            Vector2 size = PaperSettings.Get().TryGetStamp(stamp.Spec.Stamp, out PaperStampEntry entry) ? entry.Size : new Vector2(240, 240);
            RectInt area = _stampArea ?? new RectInt(QuickStampMargin, QuickStampMargin, PageWidth - (QuickStampMargin * 2), PageHeight - (QuickStampMargin * 2));
            Vector2 point = CanvasEditRules.QuickStampPoint(area, size, PageWidth, PageHeight, UnityEngine.Random.value, UnityEngine.Random.value);
            short rotation = (short)((UnityEngine.Random.Range(-14, 15) + 360) % 360);
            _scratchDraft.Clear();
            _scratchDraft.Add(CanvasOp.StampAt(stamp.Spec.Stamp, (ushort)point.x, (ushort)point.y, rotation));

            IReadOnlyList<CanvasOp> committed = GetOps(0);
            if (!CanvasEditRules.TryAccept(committed, _scratchDraft, stamp.Spec, 0, PageWidth, PageHeight, _scratchAccepted, out refusal))
            {
                return false;
            }

            List<CanvasOp> merged = new(committed.Count + _scratchAccepted.Count);
            merged.AddRange(committed);
            merged.AddRange(_scratchAccepted);
            byte[] packed = CanvasSerializer.Pack(merged);
            if (packed.Length > CanvasLimits.MaxSideBytes)
            {
                refusal = "There's no room left on this side.";
                return false;
            }

            Entity stamper = hand.GetComponentInParent<Entity>();
            _nextEditAllowed = Time.unscaledTime + CanvasLimits.MinSecondsBetweenCanvasEdits;
            _sides[0] = packed;
            _decoded[0] = merged;
            SetStampFlags(_scratchAccepted.ToArray(), stamper != null && stamper.Mind != null ? stamper.Mind.DisplayName : "someone");
            _log.Add(stamper, "quick " + CanvasEditLog.Describe(_scratchAccepted, 0));
            SideChanged?.Invoke(0);
            return true;
        }

        /// <summary>Server: whether <paramref name="characterName"/> wrote or drew on this page (signing for a delivery, say).</summary>
        public bool ServerHasWriter(string characterName)
        {
            if (this.RefuseOnClient()) return false;
            return !string.IsNullOrWhiteSpace(characterName) && _writers.Contains(characterName.Trim());
        }

        /// <summary>Server: remembers who put writing (not just a stamp) on the page.</summary>
        private void RecordWriter(IEnumerable<CanvasOp> added, Entity writer)
        {
            if (writer == null || writer.Mind == null || string.IsNullOrWhiteSpace(writer.Mind.DisplayName))
            {
                return;
            }

            foreach (CanvasOp op in added)
            {
                if (op.Kind != CanvasOpKind.Stamp)
                {
                    _writers.Add(writer.Mind.DisplayName.Trim());
                    return;
                }
            }
        }

        /// <summary>Server: a stamp that carries a flag sets it, once, with the stamper's name. Flags can't be cleared.</summary>
        private void SetStampFlags(IEnumerable<CanvasOp> added, string stamper)
        {
            PaperSettings settings = PaperSettings.Get();
            foreach (CanvasOp op in added)
            {
                if (op.Kind == CanvasOpKind.Stamp && settings.TryGetStamp(op.Stamp, out PaperStampEntry stamp)
                    && !string.IsNullOrEmpty(stamp.Flag) && !_flags.Contains(stamp.Flag))
                {
                    _flags.Add(stamp.Flag);
                    _stampers[stamp.Flag] = stamper;
                    ServerFlagSet?.Invoke(this, stamp.Flag, stamper);
                }
            }
        }

        [AuthorityCheck(AuthorityKind.ServerDerived, "ends only the caller's own session")]
        [ServerRpc(RequireOwnership = false)]
        private void CmdCloseEditor(NetworkConnection conn = null)
        {
            if (conn != null)
            {
                _sessions.Remove(conn);
            }
        }

        [TargetRpc]
        private void TargetCommitResult(NetworkConnection conn, bool accepted, string refusal)
        {
            if (accepted)
            {
                CommitAccepted?.Invoke(this);
            }
            else
            {
                CommitRefused?.Invoke(this, refusal);
            }
        }

        /// <summary>
        /// The writer still holds the utensil and is within <see cref="CanvasLimits.MaxWriteDistance"/> of the page, measured
        /// from the writing arm's shoulder like every hand reach, and the page isn't stuck on anything.
        /// </summary>
        private bool SessionStillValid(EditSession session)
        {
            if (session.Hand == null || session.Utensil == null || PaperMount.IsStuckOn(this))
            {
                return false;
            }

            Item utensilItem = session.Utensil.GetComponent<Item>();
            bool holding = false;
            Hands hands = session.Hand.HandsController;
            if (hands != null)
            {
                foreach (Hand hand in hands.PlayerHands)
                {
                    if (hand != null && hand.ItemInHand == utensilItem)
                    {
                        holding = true;
                        break;
                    }
                }
            }

            return holding && Vector3.Distance(session.Hand.ReachOrigin, transform.position) <= CanvasLimits.MaxWriteDistance;
        }

        private void HandleRemoteConnectionState(NetworkConnection conn, RemoteConnectionStateArgs args)
        {
            if (args.ConnectionState == RemoteConnectionState.Stopped)
            {
                _sessions.Remove(conn);
                CanvasRateLimiter.Shared.Forget(conn.ClientId);
            }
        }

        private void HandleSidesChanged(SyncListOperation op, int index, byte[] oldItem, byte[] newItem, bool asServer)
        {
            if (asServer)
            {
                return;
            }

            if (op == SyncListOperation.Complete)
            {
                return;
            }

            if (index >= 0)
            {
                _decoded.Remove(index);
                SideChanged?.Invoke(index);
            }
            else
            {
                _decoded.Clear();
                for (int i = 0; i < _sideCount; i++)
                {
                    SideChanged?.Invoke(i);
                }
            }
        }
    }

    /// <summary>What the client may do in the editor the server opened.</summary>
    public readonly struct CanvasEditorContext
    {
        public readonly bool CanEdit;
        public readonly UtensilSpec Utensil;

        /// <summary>The writer's handwriting, so the draft previews in the font the server will use.</summary>
        public readonly byte Handwriting;

        public CanvasEditorContext(bool canEdit, UtensilSpec utensil, byte handwriting)
        {
            CanEdit = canEdit;
            Utensil = utensil;
            Handwriting = handwriting;
        }
    }
}
