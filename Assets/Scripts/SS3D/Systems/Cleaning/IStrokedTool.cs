using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>A long-handled tool a body pushes over the floor (<see cref="MopStroke"/>): the mop, the push broom.</summary>
    internal interface IStrokedTool
    {
        /// <summary>Its mesh, which leaves the hand's hold to follow the stroke.</summary>
        Transform Visual { get; }

        /// <summary>Where its head meets the floor and where its shaft ends, in the mesh's own space.</summary>
        Vector3 Head { get; }

        /// <inheritdoc cref="Head"/>
        Vector3 Top { get; }

        /// <summary>Seconds a stroke on one tile takes.</summary>
        float Seconds { get; }
    }
}
