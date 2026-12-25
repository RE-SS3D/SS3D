using SS3D.Core;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>An open container wide enough to dip a <see cref="Mop"/> in: the bucket, not a mug.</summary>
    [RequireComponent(typeof(SubstanceContainer))]
    public sealed class MopBucket : MonoBehaviour, ICustodialTool
    {
        private SubstanceContainer _container;

        public string LocatorName
        {
            get
            {
                float full = Container.CurrentVolumeMl / (Container.CurrentVolumeMl + Container.RemainingVolumeMl);
                return $"{(TryGetComponent(out JanitorialCart _) ? "Janitorial cart" : "Bucket")}, {Mathf.RoundToInt(100f * full)}% full";
            }
        }

        public Vector3 LocatorPosition => transform.position;

        private SubstanceContainer Container => _container != null ? _container : _container = GetComponent<SubstanceContainer>();

        private void OnEnable() => SceneRegistry<ICustodialTool>.Register(this);

        private void OnDisable() => SceneRegistry<ICustodialTool>.Unregister(this);
    }
}
