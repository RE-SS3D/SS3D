using SS3D.Systems.Npc;
using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>
    /// What everyone sees of an engineering borg (<see cref="BorgMind"/>): powered, head up and lights on, while a player is in
    /// it and it lives; slumped and dark otherwise. Its Animator's <c>Power</c> bool; <see cref="NpcAnimationDriver"/> drives
    /// the rest.
    /// </summary>
    public sealed class BorgLook : MonoBehaviour
    {
        private static readonly int Power = Animator.StringToHash("Power");

        [SerializeField]
        private Animator _animator;

        private CreatureBody _body;
        private NpcHealth _health;

        private void Awake()
        {
            _body = GetComponent<CreatureBody>();
            _health = GetComponent<NpcHealth>();
        }

        private void Update()
        {
            if (_animator != null && _animator.isActiveAndEnabled)
            {
                _animator.SetBool(Power, _body.HasMind && !_health.IsDead);
            }
        }
    }
}
