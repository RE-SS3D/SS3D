using UnityEngine;

namespace SS3D.Systems.Combat.Interactions
{
    /// <summary>
    /// A gun's tracer and how it looks: each ballistic shot draws a line (<see cref="BulletTracerVfx"/>) that runs from the muzzle
    /// to where the round went. Presentation only: the shot is a hitscan and has already landed. The inspector previews it in the
    /// Scene view while the gun's prefab is open.
    /// </summary>
    [RequireComponent(typeof(RangedWeaponItemExtension))]
    public sealed class ShotTracer : MonoBehaviour
    {
        [Tooltip("Colour of the leading end of the line.")]
        [SerializeField] private Color _headColor = new(1f, 0.9f, 0.55f, 1f);
        [Tooltip("Colour of the trailing end; its alpha fades the tail out.")]
        [SerializeField] private Color _tailColor = new(1f, 0.65f, 0.2f, 0.5f);
        [Tooltip("Width of the line, in metres.")]
        [SerializeField] private float _width = 0.03f;
        [Tooltip("Width of the trailing end as a share of the width: 1 is an even line, 0 narrows to a point.")]
        [Range(0f, 1f)] [SerializeField] private float _tailWidth = 1f;
        [Tooltip("How soft the edges are: 0 is a hard line, 1 fades all the way from the middle.")]
        [Range(0f, 1f)] [SerializeField] private float _softness = 0.3f;
        [Tooltip("Length of the line, in metres.")]
        [SerializeField] private float _length = 2.8f;
        [Tooltip("How fast the line travels, in metres per second.")]
        [SerializeField] private float _speed = 90f;

        public Color HeadColor => _headColor;

        public Color TailColor => _tailColor;

        public float Width => _width;

        public float TailWidth => _tailWidth;

        public float Softness => _softness;

        public float Length => _length;

        public float Speed => _speed;

        public void Show(Vector3 from, Vector3 to) => BulletTracerVfx.Play(this, from, to);
    }
}
