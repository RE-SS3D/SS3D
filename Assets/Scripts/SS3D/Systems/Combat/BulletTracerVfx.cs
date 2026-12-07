using Coimbra;
using SS3D.Systems.Combat.Interactions;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// One tracer in flight: a line that runs from the muzzle to the round's end point and is gone. Client-local, with no
    /// collider; how it looks comes from the gun's <see cref="ShotTracer"/>. The inspector's preview draws with the same
    /// <see cref="Dress"/> and <see cref="Place"/>, so it shows what a shot shows.
    /// </summary>
    public sealed class BulletTracerVfx : MonoBehaviour
    {
        /// <summary>A shot at something against the muzzle has no path to show.</summary>
        private const float MinDistance = 0.5f;

        /// <summary>The longest step of the flight: a hitch must not skip the whole line.</summary>
        private const float MaxStepSeconds = 1f / 30f;

        private static readonly int SoftnessId = Shader.PropertyToID("_Softness");
        private static Material SharedMaterial;
        private static MaterialPropertyBlock SharedBlock;

        private LineRenderer _line;
        private Vector3 _from;
        private Vector3 _direction;
        private float _distance;
        private float _head;
        private float _length;
        private float _speed;

        public static void Play(ShotTracer look, Vector3 from, Vector3 to)
        {
            Vector3 path = to - from;
            float distance = path.magnitude;
            if (!MuzzleFlashVfx.IsSupported || distance < MinDistance)
            {
                return;
            }

            GameObject host = new("BulletTracer");
            LineRenderer line = host.AddComponent<LineRenderer>();
            if (!Dress(line, look))
            {
                host.Dispose(true);
                return;
            }

            BulletTracerVfx tracer = host.AddComponent<BulletTracerVfx>();
            tracer._line = line;
            tracer._from = from;
            tracer._direction = path / distance;
            tracer._distance = distance;
            tracer._length = look.Length;
            tracer._speed = look.Speed;
            // Part way out on the first frame it is drawn, so the shortest shot still shows.
            tracer._head = Mathf.Min(distance, look.Length * 0.5f);
            Place(line, from, tracer._direction, distance, tracer._head, tracer._length);
        }

        /// <summary>Gives <paramref name="line"/> the look of <paramref name="look"/>; false when the shader is missing.</summary>
        public static bool Dress(LineRenderer line, ShotTracer look)
        {
            if (SharedMaterial == null)
            {
                Shader shader = Resources.Load<Shader>("Combat/BulletTracer");
                if (shader == null)
                {
                    return false;
                }

                SharedMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }

            line.sharedMaterial = SharedMaterial;
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.numCapVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.startWidth = look.Width * look.TailWidth;
            line.endWidth = look.Width;
            line.startColor = look.TailColor;
            line.endColor = look.HeadColor;
            SharedBlock ??= new MaterialPropertyBlock();
            SharedBlock.SetFloat(SoftnessId, look.Softness);
            line.SetPropertyBlock(SharedBlock);
            return true;
        }

        /// <summary>
        /// Lays <paramref name="line"/> along the shot as a tracer <paramref name="length"/> long whose leading end is
        /// <paramref name="head"/> metres out: it grows out of the muzzle and runs into the end point.
        /// </summary>
        public static void Place(LineRenderer line, Vector3 from, Vector3 direction, float distance, float head, float length)
        {
            line.SetPosition(0, from + (direction * Mathf.Clamp(head - length, 0f, distance)));
            line.SetPosition(1, from + (direction * Mathf.Clamp(head, 0f, distance)));
        }

        private void Update()
        {
            _head += _speed * Mathf.Min(Time.deltaTime, MaxStepSeconds);
            if (_speed <= 0f || _head - _length >= _distance)
            {
                gameObject.Dispose(true);
                return;
            }

            Place(_line, _from, _direction, _distance, _head, _length);
        }
    }
}
