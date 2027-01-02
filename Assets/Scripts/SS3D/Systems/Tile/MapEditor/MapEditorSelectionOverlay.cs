using Coimbra;
using SS3D.Systems.Tile.MapEditor.SystemsView;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>
    /// The select tool's cells drawn on the grid: a translucent fill with a bright edge along the outside of the set,
    /// one layer for the selection and one for what is being dragged (the marquee, or the selection on its way).
    /// Uses the area overlay's shader, which draws over the world, so a cell shows even behind a wall. Round the set
    /// stands a faint curtain with a bright rail along its top, so the selection still reads when walls and machines
    /// hide the floor it lies on.
    /// </summary>
    public sealed class MapEditorSelectionOverlay : IDisposable
    {
        private const string ShaderPath = "MapEditor/AreaOverlay";
        private const float Lift = 0.03f;
        private const float EdgeWidth = 0.14f;
        private const float RailWidth = 0.08f;

        /// <summary>How tall the curtain round a set stands: about a wall's height.</summary>
        private const float CurtainHeight = 2.6f;

        private static readonly Vector2Int[] Neighbours =
        {
            new(0, 1), new(0, -1), new(1, 0), new(-1, 0),
        };

        private readonly SystemsViewMeshBuilder _builder = new();
        private readonly List<Mesh> _meshes = new();
        private Material _material;
        private GameObject _root;
        private Layer _selection;
        private Layer _preview;
        private Layer _marks;

        /// <summary>What a dragged set looks like.</summary>
        public enum PreviewStyle
        {
            /// <summary>The box being dragged out.</summary>
            Marquee,

            /// <summary>The selection on its way to a new place.</summary>
            Move,

            /// <summary>A box too big to take.</summary>
            Refused,

            /// <summary>The tile open in the admin inspector: red, as an inspected object's outline is.</summary>
            Inspected,
        }

        public void ShowSelection(IReadOnlyCollection<Vector2Int> cells)
        {
            if (!EnsureRoot())
                return;

            Fill(_selection ??= NewLayer("Selection"), cells,
                new Color(0.25f, 0.62f, 1f, 0.38f), new Color(0.6f, 0.85f, 1f, 1f), new Color(0.3f, 0.65f, 1f, 0.2f));
        }

        public void ShowPreview(IReadOnlyCollection<Vector2Int> cells, PreviewStyle style)
        {
            if (!EnsureRoot())
                return;

            (Color fill, Color edge, Color curtain) = style switch
            {
                PreviewStyle.Move => (new Color(0.35f, 0.92f, 0.4f, 0.36f), new Color(0.65f, 1f, 0.68f, 1f), new Color(0.4f, 0.95f, 0.45f, 0.2f)),
                PreviewStyle.Refused or PreviewStyle.Inspected => (new Color(1f, 0.3f, 0.3f, 0.32f), new Color(1f, 0.5f, 0.5f, 1f), new Color(1f, 0.35f, 0.35f, 0.18f)),
                _ => (new Color(1f, 1f, 1f, 0.22f), new Color(1f, 1f, 1f, 1f), new Color(1f, 1f, 1f, 0.14f)),
            };
            Fill(_preview ??= NewLayer("Preview"), cells, fill, edge, curtain);
        }

        /// <summary>A saved tile group where it would land, each cell in the colour of what it brings.</summary>
        public void ShowGroup(IReadOnlyDictionary<Vector2Int, TileGroupCellKind> cells)
        {
            if (!EnsureRoot())
                return;

            Fill(_preview ??= NewLayer("Preview"), new HashSet<Vector2Int>(cells.Keys), cell => TileGroupColors.Of(cells[cell]),
                new Color(0.65f, 1f, 0.68f, 1f), new Color(0.4f, 0.95f, 0.45f, 0.2f));
        }

        /// <summary>Where a shuttle would stand: green, its door brighter, and red on the tiles something is in the way on.</summary>
        public void ShowLanding(IReadOnlyCollection<Vector2Int> cells, ISet<Vector2Int> blocked, Vector2Int door, bool isUsable)
        {
            if (!EnsureRoot())
                return;

            Fill(_preview ??= NewLayer("Preview"), cells,
                cell => blocked.Contains(cell) ? new Color(1f, 0.25f, 0.25f, 0.6f) : new Color(0.35f, 0.92f, 0.4f, cell == door ? 0.8f : 0.3f),
                isUsable ? new Color(0.65f, 1f, 0.68f, 1f) : new Color(1f, 0.5f, 0.5f, 1f),
                isUsable ? new Color(0.4f, 0.95f, 0.45f, 0.2f) : new Color(1f, 0.35f, 0.35f, 0.18f));
        }

        /// <summary>Cells to choose one of (a shuttle's docking door): amber, the chosen one green.</summary>
        public void ShowMarks(IReadOnlyCollection<Vector2Int> cells, Vector2Int? chosen)
        {
            if (!EnsureRoot())
                return;

            Fill(_marks ??= NewLayer("Marks"), cells,
                cell => cell == chosen ? new Color(0.36f, 0.95f, 0.48f, 0.7f) : new Color(1f, 0.74f, 0.25f, 0.6f),
                new Color(1f, 1f, 1f, 1f), new Color(1f, 0.74f, 0.25f, 0.24f));
        }

        public void ClearMarks() => Hide(_marks);

        public void ClearPreview() => Hide(_preview);

        public void ClearSelection() => Hide(_selection);

        public void Dispose()
        {
            foreach (Mesh mesh in _meshes)
            {
                if (mesh != null)
                    UnityEngine.Object.Destroy(mesh);
            }

            _meshes.Clear();
            if (_root != null)
                _root.Dispose(true);
            if (_material != null)
                UnityEngine.Object.Destroy(_material);
            _root = null;
            _material = null;
            _selection = null;
            _preview = null;
            _marks = null;
        }

        private bool EnsureRoot()
        {
            if (_root != null)
                return true;

            Shader shader = Resources.Load<Shader>(ShaderPath);
            if (shader == null)
                return false;

            _material = new Material(shader) { name = "MapEditorSelection", hideFlags = HideFlags.DontSave };
            _root = new GameObject("MapEditorSelection") { hideFlags = HideFlags.DontSave };
            return true;
        }

        private Layer NewLayer(string name)
        {
            GameObject go = new(name) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = new Vector3(0f, Lift, 0f);
            MeshFilter filter = go.AddComponent<MeshFilter>();
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return new Layer(go, filter);
        }

        private void Fill(Layer layer, IReadOnlyCollection<Vector2Int> cells, Color fill, Color edge, Color curtain) =>
            Fill(layer, cells, _ => fill, edge, curtain);

        private void Fill(Layer layer, IReadOnlyCollection<Vector2Int> cells, Func<Vector2Int, Color> fill, Color edge, Color curtain)
        {
            if (cells == null || cells.Count == 0)
            {
                Hide(layer);
                return;
            }

            HashSet<Vector2Int> set = cells as HashSet<Vector2Int> ?? new HashSet<Vector2Int>(cells);
            _builder.Clear();
            foreach (Vector2Int cell in set)
            {
                Vector3 centre = new(cell.x, 0f, cell.y);
                _builder.AddSquare(centre, 0.5f, fill(cell));
                foreach (Vector2Int neighbour in Neighbours)
                {
                    if (set.Contains(cell + neighbour))
                        continue;

                    // The cell's edge on that side, as a band along it.
                    Vector3 middle = centre + new Vector3(neighbour.x, 0f, neighbour.y) * 0.5f;
                    Vector3 along = new Vector3(Mathf.Abs(neighbour.y), 0f, Mathf.Abs(neighbour.x)) * 0.5f;
                    _builder.AddBand(middle - along, middle + along, EdgeWidth, edge);

                    // The same edge stood up as a curtain, with a rail along its top.
                    Vector3 up = Vector3.up * CurtainHeight;
                    _builder.AddQuad(middle - along, middle + along, middle + along + up, middle - along + up, curtain);
                    _builder.AddBand(middle - along + up, middle + along + up, RailWidth, edge);
                }
            }

            Mesh mesh = _builder.ToMesh("MapEditorSelection");
            if (layer.Filter.sharedMesh != null)
            {
                _meshes.Remove(layer.Filter.sharedMesh);
                UnityEngine.Object.Destroy(layer.Filter.sharedMesh);
            }

            layer.Filter.sharedMesh = mesh;
            _meshes.Add(mesh);
            layer.Object.SetActive(true);
        }

        private static void Hide(Layer layer)
        {
            if (layer != null && layer.Object != null)
                layer.Object.SetActive(false);
        }

        private sealed class Layer
        {
            public Layer(GameObject gameObject, MeshFilter filter)
            {
                Object = gameObject;
                Filter = filter;
            }

            public GameObject Object { get; }
            public MeshFilter Filter { get; }
        }
    }
}
