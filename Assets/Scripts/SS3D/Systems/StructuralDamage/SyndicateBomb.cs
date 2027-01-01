using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Audio;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using SS3D.Systems.Gamemodes;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// The Syndicate bomb (explosives-destruction.md §6): a floor device too heavy to lift. It is dragged into
    /// place, its timer set (90 seconds or more), armed, and bolted down with a wrench so nobody can drag it off
    /// or let the wind take it. While armed it beeps loudly enough to hear from the next room, and it ends in
    /// the largest blast in the game. Screwdriver then wirecutters defuse it, as on the nuke. Rules live in
    /// <see cref="SyndicateBombState"/>; this is the server adapter and the client readout.
    /// </summary>
    /// <remarks>
    /// The bomb is an <see cref="Item"/> (map editor, admin <c>spawn</c>, save) flagged too heavy to lift, with a
    /// <see cref="Draggable"/> beside it. Operatives get it from <see cref="SyndicateBombBeacon"/>.
    /// </remarks>
    public sealed class SyndicateBomb : InteractionTargetNetworkBehaviour, IExamineContentProvider, IDragLock
    {
        public const float ArmSeconds = 2f;
        public const float WrenchSeconds = 3f;
        public const float OpenPanelSeconds = 5f;
        public const float CutWiresSeconds = 10f;

        /// <summary>
        /// Provisional tuning: the biggest blast in the game, meant to take out a whole department. The force keeps
        /// going through each wall it breaks, so walls (100) fall out to 16 tiles, reinforced walls (160) to 14, and
        /// the hull (plenum, 200) opens to space out to 13.
        /// </summary>
        public const float BlastYield = 600f;
        public const float BlastFalloff = 30f;

        /// <summary>Loud enough to carry into the rooms next door.</summary>
        public const float BeepRange = 25f;

        private readonly SyncVar<bool> _armed = new();
        private readonly SyncVar<bool> _panelOpen = new();
        private readonly SyncVar<bool> _anchored = new();
        private readonly SyncVar<bool> _spent = new();
        private readonly SyncVar<double> _deadline = new();
        private readonly SyncVar<float> _timerSeconds = new(SyndicateBombState.MinTimerSeconds);

        [SerializeField] private string _wrenchSoundId;
        [SerializeField] private Light _lamp;

        // Client only.
        private double _nextBeepAt;
        private float _lampOffAt;

        public SyndicateBombState State => new(_armed.Value, _panelOpen.Value, _anchored.Value, _spent.Value, _deadline.Value, _timerSeconds.Value);

        public float Remaining => State.Remaining(Now);

        public bool DragLocked => !State.CanMove;

        private double Now
        {
            get
            {
                NetworkObject network = GetComponent<NetworkObject>();
                FishNet.Managing.Timing.TimeManager clock = network != null ? network.TimeManager : null;
                return clock != null ? clock.TicksToTime(clock.Tick) : 0d;
            }
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent e) =>
            new IInteraction[]
            {
                new TimerInteraction(this, +1), new TimerInteraction(this, -1), new ArmInteraction(this),
                new WrenchInteraction(this), new OpenPanelInteraction(this), new CutWiresInteraction(this),
            };

        public override void OnStartServer()
        {
            base.OnStartServer();
            // A bomb restored bolted down is held from the start.
            HoldBolted();
        }

        private void Update()
        {
            if (!GetComponent<NetworkObject>().IsSpawned)
            {
                return;
            }

            if (IsServerInitialized)
            {
                if (State.ShouldDetonate(Now))
                {
                    Detonate();
                    return;
                }
            }

            if (IsClientInitialized)
            {
                TickBeep();
            }
        }

        /// <summary>Client: beep and flash the lamp while armed, faster toward zero, from the synced deadline.</summary>
        private void TickBeep()
        {
            SyndicateBombState state = State;
            double now = Now;
            if (_lamp != null)
            {
                _lamp.enabled = state.Armed && Time.time < _lampOffAt;
            }

            if (!state.Armed || state.Spent)
            {
                _nextBeepAt = 0d;
                return;
            }

            if (now < _nextBeepAt)
            {
                return;
            }

            _nextBeepAt = now + SyndicateBombState.BeepInterval(state.Remaining(now));
            _lampOffAt = Time.time + 0.12f;
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSourceLocal(AudioType.Sfx, NukeAudioTrackIds.BombTick, transform.position, NetworkObject,
                    volume: 0.9f, minRange: 2f, maxRange: BeepRange);
            }
        }

        private void PlayAtBomb(string clipId, float maxRange, float volume = 0.7f)
        {
            if (IsServerInitialized && !string.IsNullOrEmpty(clipId) && SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, clipId, transform.position, NetworkObject,
                    volume: volume, minRange: 1f, maxRange: maxRange);
            }
        }

        public bool ServerChangeTimer(int steps)
        {
            if (this.RefuseOnClient()) return false;
            SyndicateBombState state = State;
            if (!state.CanSetTimer || steps == 0)
            {
                return false;
            }

            float seconds = SyndicateBombState.ClampTimer(state.TimerSeconds + steps * SyndicateBombState.TimerStepSeconds);
            if (Mathf.Approximately(seconds, state.TimerSeconds))
            {
                return false;
            }

            Apply(state.WithTimer(seconds));
            return true;
        }

        public bool ServerArm(string ckey)
        {
            if (this.RefuseOnClient()) return false;
            if (!State.CanArm)
            {
                return false;
            }

            Apply(State.ArmedAt(Now));
            GamemodeEventLog.Write(this, "Syndicate bomb armed by {ckey} at {location}, detonation in {seconds} s",
                ckey ?? "?", GamemodeEventLog.Where(transform.position), State.TimerSeconds);
            PlayAtBomb(NukeAudioTrackIds.ArmBeep, 12f);
            return true;
        }

        /// <summary>Server: it was bolted down and armed elsewhere (CentCom's, cargo.md §6b), with <paramref name="seconds"/> to go.</summary>
        public void ServerSetTicking(float seconds)
        {
            if (this.RefuseOnClient()) return;
            Apply(State.WithAnchored(true).WithTimer(seconds).ArmedAt(Now));
            GamemodeEventLog.Write(this, "Syndicate bomb arrived armed at {location}, detonation in {seconds} s",
                GamemodeEventLog.Where(transform.position), State.TimerSeconds);
        }

        public bool ServerSetAnchored(bool anchored)
        {
            if (this.RefuseOnClient()) return false;
            SyndicateBombState state = State;
            if (anchored ? !state.CanAnchor : !state.CanUnanchor)
            {
                return false;
            }

            Draggable draggable = GetComponent<Draggable>();
            if (anchored && draggable != null && draggable.Dragged)
            {
                return false;
            }

            Apply(state.WithAnchored(anchored));

            PlayAtBomb(_wrenchSoundId, 8f);
            return true;
        }

        public bool ServerOpenPanel()
        {
            if (this.RefuseOnClient()) return false;
            if (!State.CanOpenPanel(Now))
            {
                return false;
            }

            Apply(State.WithPanelOpen());
            return true;
        }

        public bool ServerCutWires(string ckey)
        {
            if (this.RefuseOnClient()) return false;
            if (!State.CanCutWires(Now))
            {
                return false;
            }

            Apply(State.Defused());
            GamemodeEventLog.Write(this, "Syndicate bomb defused by {ckey} at {location}", ckey ?? "?", GamemodeEventLog.Where(transform.position));
            PlayAtBomb(NukeAudioTrackIds.WireCut, 8f);
            PlayAtBomb(NukeAudioTrackIds.Disarmed, 20f);
            return true;
        }

        /// <summary>Server entry, not a ServerRpc: see <c>Nuke.Detonate</c> for why.</summary>
        public void Detonate()
        {
            if (this.RefuseOnClient()) return;
            if (_spent.Value)
            {
                return;
            }

            Apply(State.Detonated());
            GamemodeEventLog.Write(this, "Syndicate bomb detonated at {location}", GamemodeEventLog.Where(transform.position));
            if (SubSystems.TryGet(out TileSubSystem tiles) && tiles.CurrentMap != null && tiles.QueryService != null
                && SubSystems.TryGet(out StructuralDamageSubSystem damage))
            {
                TileCoord tile = MapPoint.Near(transform.position).Tile;
                damage.ResolveBlast(tile, BlastYield, BlastFalloff);
            }

            // Its own blast may have deleted it already.
            ItemLifecycle.ServerDelete(GetComponent<Item>());
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            SyndicateBombState state = State;
            if (state.Spent)
            {
                return;
            }

            sections.Add(new ExamineSection(state.Armed
                ? ExamineText.Get(ExamineSyndicateBombKeys.Armed, ExamineSyndicateBombKeys.ArmedFallback,
                    NukeDeviceState.FormatTime(state.Remaining(Now)))
                : ExamineText.Get(ExamineSyndicateBombKeys.Safe, ExamineSyndicateBombKeys.SafeFallback,
                    NukeDeviceState.FormatTime(state.TimerSeconds))));
            sections.Add(new ExamineSection(state.Anchored
                ? ExamineText.Get(ExamineSyndicateBombKeys.Bolted, ExamineSyndicateBombKeys.BoltedFallback)
                : ExamineText.Get(ExamineSyndicateBombKeys.Loose, ExamineSyndicateBombKeys.LooseFallback)));
            if (state.Armed && state.PanelOpen)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineSyndicateBombKeys.PanelOpen,
                    ExamineSyndicateBombKeys.PanelOpenFallback)));
            }
        }

        /// <summary>Server: bolted down, the bomb is held in place, so wind and shoves don't move it; loose, it is an ordinary heavy item.</summary>
        private void HoldBolted()
        {
            if (IsServerInitialized)
            {
                GetComponent<Item>().ServerSetHold(ItemHolds.Bolted, _anchored.Value);
            }
        }

        private void Apply(SyndicateBombState state)
        {
            _armed.Value = state.Armed;
            _panelOpen.Value = state.PanelOpen;
            _anchored.Value = state.Anchored;
            HoldBolted();
            _spent.Value = state.Spent;
            _deadline.Value = state.Deadline;
            _timerSeconds.Value = state.TimerSeconds;
        }

        private static bool IsTool(InteractionEvent e, string itemId)
        {
            Item tool = e.Source as Item;
            return tool != null && tool.Asset != null && tool.Asset.Id == itemId;
        }

        private static InteractionNarration Narration(string key, InteractionEvent e, ActionVisibility level = ActionVisibility.Close) =>
            new(key, (byte)level, InteractionNarration.ActorOf(e), InteractionNarration.TargetOf(e), null);

        private static Sprite BombIcon => InteractionIconLookup.Power;

        private sealed class TimerInteraction : IInteraction
        {
            private readonly SyndicateBomb _bomb;
            private readonly int _steps;
            public TimerInteraction(SyndicateBomb bomb, int steps) { _bomb = bomb; _steps = steps; }
            public int Priority => 10;
            public string GetName(InteractionEvent e)
            {
                float next = SyndicateBombState.ClampTimer(_bomb.State.TimerSeconds + _steps * SyndicateBombState.TimerStepSeconds);
                return $"Set timer to {NukeDeviceState.FormatTime(next)}";
            }
            public InteractionId Id => InteractionId.Of(GetType(), _steps > 0 ? "SyndicateBombTimerUp" : "SyndicateBombTimerDown");
            public Sprite GetIcon(InteractionEvent e) => BombIcon;
            public bool CanInteract(InteractionEvent e) => _bomb != null && e.Source is Hand
                && (_steps > 0 ? _bomb.State.CanRaiseTimer : _bomb.State.CanLowerTimer) && InteractionExtensions.RangeCheck(e);
            public bool Start(InteractionEvent e, InteractionReference reference)
            {
                if (CanInteract(e))
                {
                    _bomb.ServerChangeTimer(_steps);
                }

                return false;
            }
        }

        private sealed class ArmInteraction : DelayedInteraction, IInteraction, INarratedInteraction
        {
            private readonly SyndicateBomb _bomb;
            public ArmInteraction(SyndicateBomb bomb) { _bomb = bomb; Delay = ArmSeconds; CheckInterval = 0.1f; }
            public int Priority => 40;
            public override string GetName(InteractionEvent e) => $"Arm bomb ({NukeDeviceState.FormatTime(_bomb.State.TimerSeconds)})";
            public override Sprite GetIcon(InteractionEvent e) => BombIcon;
            public override bool CanInteract(InteractionEvent e) => _bomb != null && e.Source is Hand
                && _bomb.State.CanArm && InteractionExtensions.RangeCheck(e);
            protected override void StartDelayed(InteractionEvent e, InteractionReference reference) => _bomb.ServerArm(GamemodeEventLog.CkeyOf(e));
            public override void Cancel(InteractionEvent e, InteractionReference reference) { }
            public bool TryGetNarration(InteractionEvent e, out InteractionNarration narration)
            {
                narration = Narration(ActionMessageKeys.NukeArm, e, ActionVisibility.Public);
                return narration.Actor != null;
            }
        }

        private sealed class WrenchInteraction : DelayedInteraction, IInteraction, IToolInteraction, IHeldItemInteraction, INarratedInteraction
        {
            private readonly SyndicateBomb _bomb;
            public WrenchInteraction(SyndicateBomb bomb) { _bomb = bomb; Delay = WrenchSeconds; CheckInterval = 0.1f; }
            public int Priority => 40;
            public override string GetName(InteractionEvent e) => _bomb.State.Anchored ? "Unbolt from floor" : "Bolt to floor";
            public override Sprite GetIcon(InteractionEvent e) => InteractionIconLookup.Wrench;
            public override bool CanInteract(InteractionEvent e)
            {
                if (_bomb == null || !IsTool(e, Items.Wrench) || !InteractionExtensions.RangeCheck(e))
                {
                    return false;
                }

                SyndicateBombState state = _bomb.State;
                Draggable draggable = _bomb.GetComponent<Draggable>();
                return state.Anchored ? state.CanUnanchor : state.CanAnchor && (draggable == null || !draggable.Dragged);
            }
            protected override void StartDelayed(InteractionEvent e, InteractionReference reference) =>
                _bomb.ServerSetAnchored(!_bomb.State.Anchored);
            public override void Cancel(InteractionEvent e, InteractionReference reference) { }
            public bool TryGetNarration(InteractionEvent e, out InteractionNarration narration)
            {
                narration = Narration(_bomb.State.Anchored ? ActionMessageKeys.Unbolt : ActionMessageKeys.BoltDown, e);
                return narration.Actor != null;
            }
        }

        private sealed class OpenPanelInteraction : DelayedInteraction, IInteraction, IToolInteraction, INarratedInteraction
        {
            private readonly SyndicateBomb _bomb;
            public OpenPanelInteraction(SyndicateBomb bomb) { _bomb = bomb; Delay = OpenPanelSeconds; CheckInterval = 0.1f; }
            public int Priority => 40;
            public override string GetName(InteractionEvent e) => "Unscrew wiring panel";
            public override Sprite GetIcon(InteractionEvent e) => InteractionIconLookup.Open;
            public override bool CanInteract(InteractionEvent e) => _bomb != null && IsTool(e, Items.ScrewdriverBlue)
                && _bomb.State.CanOpenPanel(_bomb.Now) && InteractionExtensions.RangeCheck(e);
            protected override void StartDelayed(InteractionEvent e, InteractionReference reference) => _bomb.ServerOpenPanel();
            public override bool Start(InteractionEvent e, InteractionReference reference)
            {
                bool running = base.Start(e, reference);
                if (running)
                {
                    _bomb.PlayAtBomb(NukeAudioTrackIds.Panel, 8f);
                }

                return running;
            }
            public override void Cancel(InteractionEvent e, InteractionReference reference) { }
            public bool TryGetNarration(InteractionEvent e, out InteractionNarration narration)
            {
                narration = Narration(ActionMessageKeys.NukeOpenPanel, e);
                return narration.Actor != null;
            }
        }

        private sealed class CutWiresInteraction : DelayedInteraction, IInteraction, IToolInteraction, INarratedInteraction
        {
            private readonly SyndicateBomb _bomb;
            public CutWiresInteraction(SyndicateBomb bomb) { _bomb = bomb; Delay = CutWiresSeconds; CheckInterval = 0.1f; }
            public int Priority => 40;
            public override string GetName(InteractionEvent e) => "Cut the wires (defuse)";
            public override Sprite GetIcon(InteractionEvent e) => InteractionIconLookup.Power;
            public override bool CanInteract(InteractionEvent e) => _bomb != null && IsTool(e, Items.Wirecutters)
                && _bomb.State.CanCutWires(_bomb.Now) && InteractionExtensions.RangeCheck(e);
            protected override void StartDelayed(InteractionEvent e, InteractionReference reference) => _bomb.ServerCutWires(GamemodeEventLog.CkeyOf(e));
            public override void Cancel(InteractionEvent e, InteractionReference reference) { }
            public bool TryGetNarration(InteractionEvent e, out InteractionNarration narration)
            {
                narration = Narration(ActionMessageKeys.NukeCutWires, e, ActionVisibility.Public);
                return narration.Actor != null;
            }
        }
    }
}
