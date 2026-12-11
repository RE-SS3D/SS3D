using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>An open container wide enough to dip a <see cref="Mop"/> in: the bucket, not a mug.</summary>
    [RequireComponent(typeof(SubstanceContainer))]
    public sealed class MopBucket : MonoBehaviour
    {
    }
}
