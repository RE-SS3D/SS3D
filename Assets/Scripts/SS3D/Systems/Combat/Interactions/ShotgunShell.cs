using UnityEngine;

namespace SS3D.Systems.Combat.Interactions
{
    /// <summary>
    /// A shotgun shell item: a live one loads into an open <see cref="BreakActionShotgun"/> (and is used up doing it), a spent one
    /// is what breaking the gun open throws out. The debug double-barrel's only ammunition (design combat.md §3).
    /// </summary>
    public sealed class ShotgunShell : MonoBehaviour
    {
        [Tooltip("A live shell loads into a gun; a spent one is only an empty case.")]
        [SerializeField] private bool _live = true;

        public bool IsLive => _live;
    }
}
