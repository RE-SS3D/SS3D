using System;
using System.Collections.Generic;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Audio;
using SS3D.Systems.Examine;
using SS3D.Systems.Selection;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// A pipe that can burst (atmospherics.md §8): plain and heat-exchange pipes carry it, devices don't. It holds no state of
    /// its own; <see cref="PipeFaultView"/> tells it how it is doing. Straining it hisses. Ruptured it draws a torn stub on
    /// each side it connects to instead of its whole mesh, and gas jets from them.
    /// </summary>
    [RequireComponent(typeof(PlacedTileObject), typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class RupturablePipe : MonoBehaviour, IExamineContentProvider, IAmbientLoopState, IGasLeakVfxSource,
        IAdjacencyViewListener
    {
        private static readonly Direction[] Sides = { Direction.North, Direction.East, Direction.South, Direction.West };

        /// <summary>A pipe joined to nothing lies north to south.</summary>
        private const byte Unconnected = (1 << (int)Direction.North) | (1 << (int)Direction.South);

        [SerializeField]
        [Tooltip("The torn end of the pipe coming from the north; turned a quarter for the east.")]
        private Mesh _stub;

        [SerializeField]
        [Tooltip("The same from the south, turned for the west, on lines that lie off the tile's centre. Empty: the other one, turned.")]
        private Mesh _farStub;

        private readonly List<CanisterHole> _holes = new();
        private readonly List<GameObject> _stubs = new();
        private PipeFault _fault;
        private byte _connections;
        private AmbientLoopSource _strainLoop;
        private AmbientLoopSource _leakLoop;

        public event Action OnLeakChanged;

        public PipeFaultStage Stage => _fault.Stage;

        public bool IsRuptured => _fault.Stage == PipeFaultStage.Ruptured;

        public bool IsLoopRunning => IsRuptured ? _fault.Flow > 0 : _fault.Stage == PipeFaultStage.Straining;

        public byte Gas => _fault.Gas;

        public bool IsBurst => false;

        public float ValveFlow => 0f;

        public float LeakFlow => IsRuptured ? _fault.Flow / 255f : 0f;

        public Transform ValveNozzle => transform;

        public IReadOnlyList<CanisterHole> Holes => _holes;

        public float JetScale => 1f;

        public Vector3 BurstOffset => Vector3.zero;

        /// <summary>Takes on <paramref name="fault"/>; the default is a sound pipe. Cheap when its stage is the same.</summary>
        public void Show(PipeFault fault)
        {
            PipeFaultStage before = _fault.Stage;
            _fault = fault;
            OnLeakChanged?.Invoke();
            if (before == fault.Stage)
                return;

            SwapLoop();
            if (fault.Stage == PipeFaultStage.Ruptured)
            {
                if (!TryGetComponent(out CanisterLeakVfx _))
                    gameObject.AddComponent<CanisterLeakVfx>();
                DrawTorn();
            }
            else if (before == PipeFaultStage.Ruptured)
            {
                DrawWhole();
            }
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (IsRuptured)
                sections.Add(new ExamineSection(ExamineText.Get(ExaminePipeKeys.Ruptured, ExaminePipeKeys.RupturedFallback)));
            else if (_fault.Stage == PipeFaultStage.Straining)
                sections.Add(new ExamineSection(ExamineText.Get(ExaminePipeKeys.Straining, ExaminePipeKeys.StrainingFallback)));
        }

        // The view has just drawn the whole shape over the stubs.
        public void OnAdjacencyApplied(byte connections)
        {
            _connections = connections;
            if (IsRuptured)
                DrawTorn();
        }

        // One source per sound: a voice keeps the loudness it started with.
        private void SwapLoop()
        {
            SetLoop(ref _strainLoop, AmbientLoopKind.PipeStrain, _fault.Stage == PipeFaultStage.Straining);
            SetLoop(ref _leakLoop, AmbientLoopKind.GasLeak, IsRuptured);
        }

        private void SetLoop(ref AmbientLoopSource loop, AmbientLoopKind kind, bool on)
        {
            if (loop == null && on)
                loop = AmbientLoopSource.Attach(gameObject, kind);

            if (loop != null)
                loop.enabled = on;
        }

        // The pipe itself becomes the first stub, so hover, examine and the welder still find it; children are the others.
        private void DrawTorn()
        {
            if (_stub == null)
                return;

            int used = 0;
            _holes.Clear();
            byte connections = HasSide(_connections) ? _connections : Unconnected;
            foreach (Direction side in Sides)
            {
                if ((connections & (1 << (int)side)) == 0)
                    continue;

                Mesh mesh = StubFor(side, out float angle);
                Quaternion turn = Quaternion.Euler(0f, angle, 0f);
                if (used == 0)
                {
                    GetComponent<MeshFilter>().sharedMesh = mesh;
                    transform.localRotation = turn;
                }
                else
                {
                    GameObject stub = StubChild(used - 1);
                    stub.GetComponent<MeshFilter>().sharedMesh = mesh;
                    stub.transform.localRotation = Quaternion.Inverse(transform.localRotation) * turn;
                    stub.SetActive(true);
                }

                _holes.Add(TornEnd(mesh, Quaternion.Inverse(transform.localRotation) * turn));
                used++;
            }

            for (int i = Mathf.Max(0, used - 1); i < _stubs.Count; i++)
                _stubs[i].SetActive(false);

            // New children: the floor cover and view range have to hide and show them with the pipe, and the cursor find them.
            GetComponent<PlacedTileObject>().RefreshHostVisibility();
            if (TryGetComponent(out Selectable selectable))
                selectable.RefreshPickRenderers();
        }

        private void DrawWhole()
        {
            foreach (GameObject stub in _stubs)
                stub.SetActive(false);

            _holes.Clear();
            if (TryGetComponent(out TileAdjacencyView view))
                view.Refresh();
        }

        private Mesh StubFor(Direction side, out float angle)
        {
            bool far = side is Direction.South or Direction.West;
            bool turned = side is Direction.East or Direction.West;
            angle = (turned ? 90f : 0f) + (far && _farStub == null ? 180f : 0f);
            return far && _farStub != null ? _farStub : _stub;
        }

        // Where the gas comes out: the end nearest the tile's centre, towards it and up.
        private static CanisterHole TornEnd(Mesh mesh, Quaternion turn)
        {
            Bounds bounds = mesh.bounds;
            bool near = Mathf.Abs(bounds.min.z) < Mathf.Abs(bounds.max.z);
            var end = new Vector3(bounds.center.x, bounds.center.y, near ? bounds.min.z : bounds.max.z);
            return new CanisterHole
            {
                LocalPoint = turn * end,
                LocalNormal = (turn * (near ? Vector3.back : Vector3.forward) + Vector3.up).normalized,
            };
        }

        private GameObject StubChild(int index)
        {
            if (index < _stubs.Count)
                return _stubs[index];

            var stub = new GameObject("TornEnd");
            stub.transform.SetParent(transform, false);
            stub.AddComponent<MeshFilter>();
            MeshRenderer own = GetComponent<MeshRenderer>();
            MeshRenderer copy = stub.AddComponent<MeshRenderer>();
            copy.sharedMaterials = own.sharedMaterials;
            copy.shadowCastingMode = own.shadowCastingMode;
            copy.renderingLayerMask = own.renderingLayerMask;
            _stubs.Add(stub);
            return stub;
        }

        private static bool HasSide(byte connections)
        {
            foreach (Direction side in Sides)
            {
                if ((connections & (1 << (int)side)) != 0)
                    return true;
            }

            return false;
        }
    }
}
