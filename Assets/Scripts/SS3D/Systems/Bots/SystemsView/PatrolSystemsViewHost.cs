using FishNet;
using SS3D.Systems.Tile.MapEditor.SystemsView;
using UnityEngine;

namespace SS3D.Systems.Bots.SystemsView
{
    /// <summary>
    /// Offers the Patrol view's source to the map editor while a server runs. Atmos and Power do this from their
    /// subsystems' ticks; bots have no subsystem, so this stands in for one.
    /// </summary>
    public sealed class PatrolSystemsViewHost : MonoBehaviour
    {
        private readonly SystemsViewRegistration _registration = new();
        private PatrolSystemsViewSource _source;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Spawn()
        {
            GameObject host = new(nameof(PatrolSystemsViewHost));
            DontDestroyOnLoad(host);
            host.AddComponent<PatrolSystemsViewHost>();
        }

        private void Update()
        {
            if (InstanceFinder.IsServerStarted)
            {
                _registration.Ensure(_source ??= PatrolSystemsViewSource.ForStation());
            }
        }
    }
}
