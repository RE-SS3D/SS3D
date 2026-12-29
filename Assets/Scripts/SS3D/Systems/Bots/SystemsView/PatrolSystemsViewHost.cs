using FishNet;
using FishNet.Managing;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Tile.MapEditor.SystemsView;
using UnityEngine;

namespace SS3D.Systems.Bots.SystemsView
{
    /// <summary>
    /// Offers the Patrol view's source to the map editor while a server runs. Atmos and Power do this from their
    /// subsystems' ticks; bots have no subsystem, so this stands in for one.
    /// </summary>
    [ProcessScoped("systems view host built once per process")]
    public sealed class PatrolSystemsViewHost : MonoBehaviour
    {
        private readonly SystemsViewRegistration _registration = new();
        private PatrolSystemsViewSource _source;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Spawn()
        {
            if (StandaloneSceneMarker.IsLoaded)
            {
                return;
            }

            GameObject host = new(nameof(PatrolSystemsViewHost));
            SessionScope.KeepAcrossScenes(host, typeof(PatrolSystemsViewHost));
            host.AddComponent<PatrolSystemsViewHost>();
        }

        private void Update()
        {
            // InstanceFinder logs and rescans the scenes on every miss, and this runs each frame.
            if (NetworkManager.Instances.Count > 0 && InstanceFinder.IsServerStarted)
            {
                _registration.Ensure(_source ??= PatrolSystemsViewSource.ForStation());
            }
        }
    }
}
