#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Systems.Area;
using UnityEngine;

namespace SS3D.Systems.Audio
{
    /// <summary>
    /// Marks a machine as humming while its <see cref="IAmbientLoopState"/> says it runs. Client-local
    /// and carries no <see cref="AudioSource"/>: <see cref="AmbientLoopSubSystem"/> lends one of its
    /// voices to the nearest few. Added by <c>AudioContentPrefabRecipes</c>.
    /// </summary>
    public sealed class AmbientLoopSource : MonoBehaviour
    {
        private static readonly List<AmbientLoopSource> _sources = new();

        [SerializeField]
        private AmbientLoopKind _kind;

        private IAmbientLoopState _state;
        private IAmbientLoopArea _area;

        /// <summary>Every enabled source on this machine.</summary>
        public static IReadOnlyList<AmbientLoopSource> Sources => _sources;

        public AmbientLoopKind Kind => _kind;

        public bool IsRunning => _state != null && _state.IsLoopRunning;

        /// <summary>Where the machine sounds from (<see cref="AmbientLoopSettings.FrontOffset"/>).</summary>
        public Vector3 EmitPosition =>
            transform.position + transform.forward * AmbientLoopTrackIds.Get(_kind).FrontOffset;

        /// <summary>The Area this machine serves, when it knows one (<see cref="IAmbientLoopArea"/>).</summary>
        public bool TryGetArea(out AreaId areaId)
        {
            areaId = default;
            return _area != null && _area.TryGetLoopArea(out areaId);
        }

        /// <summary>
        /// Adds one at runtime to <paramref name="host"/>, whose <see cref="IAmbientLoopState"/> it follows: for what is
        /// rarely heard and too many to carry one each on the prefab (pipes).
        /// </summary>
        public static AmbientLoopSource Attach(GameObject host, AmbientLoopKind kind)
        {
            AmbientLoopSource source = host.AddComponent<AmbientLoopSource>();
            source._kind = kind;
            return source;
        }

        private void OnEnable()
        {
            _state ??= GetComponentInParent<IAmbientLoopState>();
            _area ??= GetComponentInParent<IAmbientLoopArea>();
            _sources.Add(this);
        }

        private void OnDisable()
        {
            _sources.Remove(this);
        }
    }
}
