using System;
using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
using SS3D.Data.Generated;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Construction;
using SS3D.Systems.Engineering;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>
    /// The lever that runs every belt with its link number (/tg/ <c>conveyor_switch</c>): a click starts them, or stops them
    /// either way they go; the menu runs them backwards. Levers with the same number move together. A multitool sets how fast.
    /// </summary>
    [RequireComponent(typeof(MachineLink))]
    public sealed class ConveyorLever : InteractionTargetNetworkBehaviour, IUseTarget, IMachinePanel, IExamineContentProvider, IPlacementRule,
        IEditableSetup
    {
        /// <summary>
        /// /tg/ <c>conveyor_speed</c>, seconds a tile. The least is the default, as there: a belt's full speed, /tg/'s 0.2 s and
        /// ours 0.5.
        /// </summary>
        internal const float Fastest = 1f / ConveyorRules.Speed;
        private const float Slowest = 20f;

        /// <summary>How many steps make a second: the window's buttons send steps.</summary>
        private const int StepsPerSecond = 10;

        private const float Tilt = 22f;
        private const float DegreesPerSecond = 220f;

        [SerializeField] private Transform _handle;

        private readonly SyncVar<sbyte> _position = new();
        private readonly SyncVar<float> _tileSeconds = new(Fastest);
        private readonly List<ConveyorBelt> _belts = new();
        private readonly List<ConveyorLever> _levers = new();
        private float _shown;

        // Set by a map load before the object is on the network.
        private float _setUpSeconds = Fastest;
        private IInteraction[] _interactions;

        /// <summary>1 forward, −1 backwards, 0 off.</summary>
        public int Setting => _position.Value;

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[]
            {
                new MachineUseVerb("throw", 30, InteractionIconLookup.Power, () => Setting == 0 ? "Start conveyor" : "Stop conveyor",
                    _ => ServerSet(Setting == 0 ? 1 : 0)),
                new MachineMenuVerb("reverse", 20, InteractionIconLookup.Return, () => "Run backwards", _ => ServerSet(-1),
                    _ => Setting >= 0),
                new MachineToolVerb("speed", 40, InteractionIconLookup.Configure, () => "Set speed",
                    use => GetComponent<IToolPanel>().ServerOpen(use), held => MaintenancePanel.IsHolding(held, Items.Multitool)),
            };

        string IPlacementRule.RefusalOn(PlacedTileObject floor, Transform builder) => ConveyorBuilding.LeverRefusal(floor, builder);

        void IPlacementRule.ServerBuiltOn(PlacedTileObject floor, Transform builder) => ConveyorBuilding.ServerLeverBuilt(floor, builder);

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            sections.Add(new ExamineSection(Setting == 0 ? "It's switched off." : Setting > 0 ? "It's set to run forward."
                : "It's set to run backwards."));
            sections.Add(new ExamineSection($"It's set to move {_tileSeconds.Value:0.#} seconds per belt. A multitool changes it."));
        }

        string IMachinePanel.PanelTitle => "CONVEYOR SWITCH";

        string IMachinePanel.PanelTool => Items.Multitool;

        string IMachinePanel.DescribePanel(List<PanelRow> rows)
        {
            rows.Add(new PanelRow("Seconds per belt", _tileSeconds.Value.ToString("0.0"), new PanelButton("-1", -StepsPerSecond),
                new PanelButton("-0.1", -1), new PanelButton("+0.1", 1), new PanelButton("+1", StepsPerSecond)));
            return "Speed of the conveyor belts";
        }

        void IMachinePanel.ServerPanelAction(int action)
        {
            float steps = Mathf.Round(_tileSeconds.Value * StepsPerSecond) + action;
            Set(steps / StepsPerSecond);
        }

        string IPersistentSetup.SetupKey => "conveyor.lever";

        string IEditableSetup.SetupTitle => "Conveyor switch";

        string IPersistentSetup.CaptureSetup() => Mathf.Approximately(_setUpSeconds, Fastest) ? null : JsonUtility.ToJson(Describe());

        void IPersistentSetup.RestoreSetup(string json) =>
            Set(string.IsNullOrEmpty(json) ? Fastest : JsonUtility.FromJson<LeverSetup>(json).tileSeconds);

        object IEditableSetup.DescribeSetup() => Describe();

        bool IEditableSetup.ShowsSetupField(string field) => true;

        void IEditableSetup.ApplyEditedSetup(object setup) => Set(((LeverSetup)setup).tileSeconds);

        private LeverSetup Describe() => new() { tileSeconds = _setUpSeconds };

        private void Set(float seconds)
        {
            _setUpSeconds = Mathf.Clamp(seconds, Fastest, Slowest);
            if (IsSpawned && IsServerInitialized)
            {
                _tileSeconds.Value = _setUpSeconds;
                ServerSetPace();
            }
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _tileSeconds.Value = _setUpSeconds;
        }

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            _shown = Setting;
            Pose();
        }

        /// <summary>Server: throws this lever and every other with its number to <paramref name="setting"/>, and runs their belts.</summary>
        public void ServerSet(int setting)
        {
            if (this.RefuseOnClient()) return;
            sbyte position = (sbyte)Math.Sign(setting);
            _position.Value = position;
            ServerRun();
            DisposalEffects.Play(TrashRoomAudioTrackIds.Lever, transform.position);
        }

        /// <summary>Its belts, and the other levers with its number, take up its setting and its speed.</summary>
        private void ServerRun()
        {
            ServerSetPace();
            foreach (ConveyorLever lever in _levers)
            {
                lever._position.Value = _position.Value;
            }

            foreach (ConveyorBelt belt in _belts)
            {
                belt.ServerSetRun(Setting, Fastest / _tileSeconds.Value);
            }
        }

        /// <summary>
        /// Only its speed, for its belts and the other levers: one just put down over a running line is off, and the line runs
        /// on until a lever is thrown.
        /// </summary>
        private void ServerSetPace()
        {
            MachineLink link = GetComponent<MachineLink>();
            link.Collect(_levers);
            foreach (ConveyorLever lever in _levers)
            {
                lever._tileSeconds.Value = lever._setUpSeconds = _tileSeconds.Value;
            }

            link.Collect(_belts);
            foreach (ConveyorBelt belt in _belts)
            {
                belt.ServerSetPace(Fastest / _tileSeconds.Value);
            }
        }

        private void Update()
        {
            if (_shown != Setting)
            {
                _shown = Mathf.MoveTowards(_shown, Setting, DegreesPerSecond / Tilt * Time.deltaTime);
                Pose();
            }
        }

        private void Pose()
        {
            if (_handle != null)
            {
                _handle.localRotation = Quaternion.Euler(_shown * Tilt, 0f, 0f);
            }
        }

        [Serializable]
        private sealed class LeverSetup
        {
            [SetupField("Seconds per belt", Min = Fastest, Max = Slowest, Step = 1f / StepsPerSecond, Unit = "s")]
            public float tileSeconds = Fastest;
        }
    }
}
