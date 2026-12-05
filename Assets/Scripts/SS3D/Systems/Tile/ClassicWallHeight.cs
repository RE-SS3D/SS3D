using System;
using System.Collections.Generic;
using SS3D.Systems.Tile.Connections;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// The "Classic walls" view setting. RE:SS3D's wall meshes are the classic SS3D walls stretched 1.25× in height
    /// (2.585 m against 2.068 m, every vertex), so squashing them back to <see cref="Squash"/> shows the classic
    /// walls exactly. Purely what this player sees: the player setting pushes <see cref="SetEnabled"/>, a dedicated
    /// server never turns it on, and nothing is synced.
    /// <para>
    /// Visual only, on every machine (a host included): colliders, and so everything that hits, blocks, reaches or
    /// is thrown over a wall, keep RE:SS3D's full height whatever any player picks. On a wall, window, girder or door
    /// wall cap (<see cref="ClassicWallMode.Squash"/>) each mesh is swapped for a squashed copy (made once per mesh
    /// and shared), and swapped again after the wall changes shape. On a light fixture
    /// (<see cref="ClassicWallMode.Lower"/>) the children, at any depth, that carry no collider (the fixture's mesh and
    /// its light) come down by the height the walls lose; <see cref="VisualOffsetOf"/> lets gameplay that reads a renderer
    /// (a bulb's glass) undo that. Mounts at eye level fit under a classic wall as they are and don't carry this.
    /// A fixture on a wall that is classic height already (the dual-grid walls) comes down whatever the player picks
    /// (<see cref="SetOnShortWall"/>).
    /// </para>
    /// </summary>
    public sealed class ClassicWallHeight : MonoBehaviour, IAdjacencyViewListener
    {
        /// <summary>Classic wall height over RE:SS3D wall height.</summary>
        public const float Squash = 0.8f;

        /// <summary>RE:SS3D's wall height, from SteelWalls.fbx.</summary>
        public const float TallWallHeight = 2.585f;

        /// <summary>How far the top of a wall comes down in classic mode.</summary>
        public const float Drop = TallWallHeight * (1f - Squash);

        private static readonly HashSet<ClassicWallHeight> Active = new();
        private static readonly Dictionary<Mesh, Mesh> SquashedBySource = new();
        private static readonly Dictionary<Mesh, Mesh> SourceBySquashed = new();

        [SerializeField]
        private ClassicWallMode _mode = ClassicWallMode.Squash;

        private bool _applied;
        private bool _onShortWall;
        private readonly List<Transform> _lowered = new();

        /// <summary>Whether this player sees classic walls.</summary>
        public static bool Enabled { get; private set; }

        /// <summary>After the setting changes, with the new value; for visuals built from code (wall panelling).</summary>
        public static event Action<bool> Changed;

        public ClassicWallMode Mode => _mode;

#if UNITY_EDITOR
        /// <summary>Editor recipes.</summary>
        public void EditorSet(ClassicWallMode mode) => _mode = mode;
#endif

        /// <summary>Turns classic walls on or off for everything already in the world and anything spawned later.</summary>
        public static void SetEnabled(bool on)
        {
            if (Enabled == on)
            {
                return;
            }

            Enabled = on;
            foreach (ClassicWallHeight wall in Active)
            {
                wall.Apply(on || wall._onShortWall);
            }

            Changed?.Invoke(on);
        }

        /// <summary>
        /// How far this player's view moves <paramref name="component"/>'s visuals from where gameplay has them: down
        /// by <see cref="Drop"/> on a lowered fixture, else zero. Subtract it from a renderer's position or bounds.
        /// </summary>
        public static Vector3 VisualOffsetOf(Component component)
        {
            ClassicWallHeight height = component != null ? component.GetComponentInParent<ClassicWallHeight>() : null;
            return height != null && height._mode == ClassicWallMode.Lower && height._applied ? new Vector3(0f, -Drop, 0f) : Vector3.zero;
        }

        /// <summary>
        /// A fixture (<see cref="ClassicWallMode.Lower"/>) whose wall is classic height already: it comes down as on a
        /// classic wall whether or not this player picked them. Set by the mount's placement (<c>WallMountStandoff</c>).
        /// </summary>
        public void SetOnShortWall(bool onShortWall)
        {
            if (_mode != ClassicWallMode.Lower || _onShortWall == onShortWall)
            {
                return;
            }

            _onShortWall = onShortWall;
            if (isActiveAndEnabled)
            {
                Apply(Enabled || onShortWall);
            }
        }

        /// <summary>The wall took a new shape mesh: squash it too.</summary>
        public void OnAdjacencyApplied(byte connections)
        {
            if (_mode == ClassicWallMode.Squash)
            {
                SquashMeshes(_applied);
            }
        }

        private void OnEnable()
        {
            Active.Add(this);
            Apply(Enabled || _onShortWall);
        }

        private void OnDisable() => Active.Remove(this);

        private void Apply(bool on)
        {
            if (_mode == ClassicWallMode.Squash)
            {
                // Always re-run: a mesh may have been swapped since (shape changes, damage overlays).
                _applied = on;
                SquashMeshes(on);
                return;
            }

            if (on == _applied)
            {
                return;
            }

            _applied = on;
            if (on)
            {
                _lowered.Clear();
                LowerVisualsUnder(transform);
            }
            else
            {
                foreach (Transform child in _lowered)
                {
                    if (child != null)
                    {
                        child.localPosition += new Vector3(0f, Drop, 0f);
                    }
                }

                _lowered.Clear();
            }
        }

        /// <summary>
        /// Lowers each child that has no collider anywhere under it. A child that has one is looked through, so a fixture
        /// wrapped in a root object (its mesh and light beside its reach volume) still comes down; a child that is a
        /// collider itself stays.
        /// </summary>
        private void LowerVisualsUnder(Transform parent)
        {
            foreach (Transform child in parent)
            {
                if (child.GetComponentInChildren<Collider>(true) == null)
                {
                    _lowered.Add(child);
                    child.localPosition += new Vector3(0f, -Drop, 0f);
                }
                else if (child.GetComponent<Collider>() == null)
                {
                    LowerVisualsUnder(child);
                }
            }
        }

        private void SquashMeshes(bool on)
        {
            foreach (MeshFilter filter in GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh current = filter.sharedMesh;
                if (current == null || filter.GetComponentInParent<ClassicHeightIgnore>(true) != null)
                {
                    continue;
                }

                Mesh source = SourceBySquashed.TryGetValue(current, out Mesh original) ? original : current;
                Mesh wanted = on ? Squashed(source) : source;
                if (wanted != null && wanted != current)
                {
                    filter.sharedMesh = wanted;
                }
            }
        }

        /// <summary>
        /// The mesh at classic height: y scaled by <see cref="Squash"/>. Pieces sit on the floor (y = 0) and only ever
        /// turn about y, so scaling in mesh space is the same as scaling the wall. One copy per source mesh.
        /// </summary>
        private static Mesh Squashed(Mesh source)
        {
            if (SquashedBySource.TryGetValue(source, out Mesh squashed))
            {
                return squashed;
            }

            if (!source.isReadable)
            {
                Debug.LogWarning($"[ClassicWallHeight] {source.name} isn't readable (enable Read/Write on its model); it stays tall.");
                SquashedBySource[source] = source;
                return source;
            }

            squashed = Instantiate(source);
            squashed.name = source.name + " (classic)";
            Vector3[] vertices = squashed.vertices;
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i].y *= Squash;
            }

            // Normals take the inverse scale, tangents the scale itself.
            Vector3[] normals = squashed.normals;
            for (int i = 0; i < normals.Length; i++)
            {
                normals[i] = new Vector3(normals[i].x, normals[i].y / Squash, normals[i].z).normalized;
            }

            Vector4[] tangents = squashed.tangents;
            for (int i = 0; i < tangents.Length; i++)
            {
                Vector3 t = new Vector3(tangents[i].x, tangents[i].y * Squash, tangents[i].z).normalized;
                tangents[i] = new Vector4(t.x, t.y, t.z, tangents[i].w);
            }

            squashed.vertices = vertices;
            if (normals.Length > 0)
            {
                squashed.normals = normals;
            }

            if (tangents.Length > 0)
            {
                squashed.tangents = tangents;
            }

            squashed.RecalculateBounds();
            SquashedBySource[source] = squashed;
            SourceBySquashed[squashed] = source;
            return squashed;
        }
    }

    public enum ClassicWallMode
    {
        /// <summary>A wall-height piece: its meshes are squashed to classic height.</summary>
        Squash,

        /// <summary>Mounted near the top of a wall: its visible children come down with the wall top.</summary>
        Lower,
    }
}
