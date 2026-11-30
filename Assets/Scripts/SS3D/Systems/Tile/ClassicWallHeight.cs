using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// The "Classic walls" view setting. RE:SS3D's wall meshes are the classic SS3D walls stretched 1.25× in height
    /// (2.585 m against 2.068 m, every vertex), so squashing them back to <see cref="Squash"/> shows the classic
    /// walls exactly. Purely what this player sees: the player setting pushes <see cref="SetEnabled"/>, the server
    /// never turns it on, and nothing is synced.
    /// <para>
    /// On a wall, window, girder or door wall cap (<see cref="ClassicWallMode.Squash"/>) it scales this transform's
    /// height, colliders included, so clicks above a classic wall don't land on the invisible tall one. On something
    /// mounted near the top of a wall (<see cref="ClassicWallMode.Lower"/>, the light fixtures) it moves the children
    /// down by the height the walls lose, keeping the same gap under the cap. Mounts at eye level fit under a classic
    /// wall as they are and don't carry this.
    /// </para>
    /// </summary>
    public sealed class ClassicWallHeight : MonoBehaviour
    {
        /// <summary>Classic wall height over RE:SS3D wall height.</summary>
        public const float Squash = 0.8f;

        /// <summary>RE:SS3D's wall height, from SteelWalls.fbx.</summary>
        public const float TallWallHeight = 2.585f;

        /// <summary>How far the top of a wall comes down in classic mode.</summary>
        public const float Drop = TallWallHeight * (1f - Squash);

        private static readonly HashSet<ClassicWallHeight> Active = new();

        [SerializeField]
        private ClassicWallMode _mode = ClassicWallMode.Squash;

        private bool _applied;

        /// <summary>Whether this player sees classic walls.</summary>
        public static bool Enabled { get; private set; }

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
                wall.Apply(on);
            }
        }

        private void OnEnable()
        {
            Active.Add(this);
            Apply(Enabled);
        }

        private void OnDisable() => Active.Remove(this);

        private void Apply(bool on)
        {
            if (on == _applied)
            {
                return;
            }

            _applied = on;
            if (_mode == ClassicWallMode.Squash)
            {
                Vector3 scale = transform.localScale;
                scale.y = on ? scale.y * Squash : scale.y / Squash;
                transform.localScale = scale;
                return;
            }

            float shift = on ? -Drop : Drop;
            foreach (Transform child in transform)
            {
                child.localPosition += new Vector3(0f, shift, 0f);
            }
        }
    }

    public enum ClassicWallMode
    {
        /// <summary>A wall-height piece: squashed to classic height.</summary>
        Squash,

        /// <summary>Mounted near the top of a wall: its children come down with the wall top.</summary>
        Lower,
    }
}
