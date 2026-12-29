using System;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// A machine's window: whole until the machine has taken enough damage, then only what is left of it in the frame.
    /// It follows the machine's replicated integrity stage (<see cref="StructuralIntegrityPresenter"/>), so a late joiner
    /// sees it broken too and nothing more is sent. <see cref="StructuralDamageSubSystem"/> throws the glass out as it goes.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MachineGlass : MonoBehaviour
    {
        /// <summary>How far before the window its glass bursts (m), so the machine doesn't hide it.</summary>
        private const float BurstBefore = 0.12f;

        [SerializeField]
        private MeshFilter _whole;

        [SerializeField]
        [Tooltip("What stays in the frame once the window is broken.")]
        private MeshFilter _broken;

        [SerializeField]
        [Tooltip("How damaged the machine is when its window goes. Cracked is about a third of its integrity left, as in /tg/; Damaged, two thirds.")]
        private StructuralIntegrityStage _breaksAt = StructuralIntegrityStage.Cracked;

        /// <summary>Server: the machine was hit with its window broken, by the hit that broke it too.</summary>
        public event Action ServerHitOpen;

        /// <summary>Where the glass flies from when the window breaks.</summary>
        public Vector3 BurstPoint =>
            _whole.transform.TransformPoint(_whole.sharedMesh.bounds.center) + (transform.forward * BurstBefore);

        public bool IsBrokenAt(StructuralIntegrityStage stage) => stage >= _breaksAt;

        /// <summary>Server: tells whoever keeps something behind the window that a hit shook it loose.</summary>
        public void ServerNotifyHitOpen() => ServerHitOpen?.Invoke();

        public void Apply(StructuralIntegrityStage stage)
        {
            bool broken = IsBrokenAt(stage);
            _whole.gameObject.SetActive(!broken);
            _broken.gameObject.SetActive(broken);
        }
    }
}
