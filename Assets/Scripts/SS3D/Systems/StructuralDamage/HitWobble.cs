using System;
using FishNet.Object;
using SS3D.Core.Behaviours;
using UnityEngine;
using Random = UnityEngine.Random;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// A heavy machine rocks from side to side and hops when it is hit. Only a look, on each client: what is drawn hangs on
    /// <see cref="_body"/>, and the machine's collider and place stay as they are. It rocks sideways whichever way the blow
    /// came, because most machines stand with their back to a wall.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HitWobble : NetworkBehaviour
    {
        /// <summary>The least a blow rocks it, against the hardest one.</summary>
        private const float WeakestBlow = 0.45f;

        /// <summary>A blow that comes this straight on (its share along the machine's side) rocks it to either side.</summary>
        private const float StraightOn = 0.25f;

        [SerializeField]
        [Tooltip("Everything of the machine that is drawn. Rocks on its bottom edge.")]
        private Transform _body;

        [SerializeField]
        [Range(0f, 15f)]
        [Tooltip("How far the hardest blow leans it (degrees).")]
        private float _lean = 4f;

        [SerializeField]
        [Range(0f, 0.2f)]
        [Tooltip("How high the hardest blow makes it jump (metres).")]
        private float _hop = 0.035f;

        [SerializeField]
        [Range(0.1f, 1.5f)]
        [Tooltip("How long until it stands still again (seconds).")]
        private float _seconds = 0.45f;

        [SerializeField]
        [Range(0.5f, 5f)]
        [Tooltip("How many times it rocks over and back meanwhile.")]
        private float _rocks = 2f;

        [SerializeField]
        [Range(0.1f, 1f)]
        [Tooltip("Half the width it stands on (metres): the edges it rocks on.")]
        private float _halfWidth = 0.4f;

        [SerializeField]
        [Min(0.1f)]
        [Tooltip("The structural force of a blow that rocks it all the way.")]
        private float _fullForce = 12f;

        private float _elapsed;

        /// <summary>How hard it was hit, and to which side: -1 to 1, + to the machine's right (its +X).</summary>
        private float _blow;

        /// <summary>
        /// Client: it was hit and starts to rock, with how hard and to which side (-1 to 1, + to the machine's right), and the
        /// server's roll for this hit (0 to 1), for what only some hits do.
        /// </summary>
        public event Action<float, float> ClientRocked;

        /// <summary>
        /// The lean and hop at <paramref name="t"/> (0 to 1) of the wobble, each a share of the most: over to the side at once,
        /// then back and forth, less each time.
        /// </summary>
        public static (float Lean, float Hop) At(float t, float rocks)
        {
            float left = 1f - Mathf.Clamp01(t);
            float lean = Mathf.Sin(t * rocks * Mathf.PI * 2f) * left * left;
            return (lean, Mathf.Abs(lean));
        }

        /// <summary>Server: a blow going <paramref name="along"/> (world, zero for a blast) landed with <paramref name="force"/>.</summary>
        public void ServerHit(Vector3 along, float force)
        {
            if (this.RefuseOnClient()) return;
            float side = Vector3.Dot(along.normalized, transform.right);
            if (Mathf.Abs(side) < StraightOn)
            {
                side = Random.value < 0.5f ? -1f : 1f;
            }

            RpcWobble(Mathf.Sign(side) * Mathf.Clamp(force / _fullForce, WeakestBlow, 1f), Random.value);
        }

        /// <summary>Puts the body where it is <paramref name="t"/> (0 to 1) into a wobble from <paramref name="blow"/> (-1 to 1).</summary>
        public void Pose(float t, float blow)
        {
            (float lean, float hop) = At(t, _rocks);
            float angle = lean * blow * _lean;
            Quaternion turn = Quaternion.AngleAxis(-angle, Vector3.forward);

            // On the edge it leans over, so it never sinks into the floor.
            Vector3 edge = new(Mathf.Sign(angle) * _halfWidth, 0f, 0f);
            Vector3 up = Vector3.up * (hop * Mathf.Abs(blow) * _hop);
            _body.SetLocalPositionAndRotation(edge - (turn * edge) + up, turn);
        }

        private void Awake() => enabled = false;

        private void LateUpdate()
        {
            _elapsed += Time.deltaTime;
            if (_elapsed < _seconds)
            {
                Pose(_elapsed / _seconds, _blow);
                return;
            }

            enabled = false;
        }

        private void OnDisable() => _body.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);

        [ObserversRpc]
        private void RpcWobble(float blow, float luck)
        {
            _blow = blow;
            _elapsed = 0f;
            enabled = true;
            ClientRocked?.Invoke(blow, luck);
        }
    }
}
