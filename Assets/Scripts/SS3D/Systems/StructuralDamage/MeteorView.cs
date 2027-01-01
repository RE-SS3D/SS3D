using Coimbra;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>Client: a rock tumbling in from space until it hits. Only a look: the server breaks the hull.</summary>
    public sealed class MeteorView : MonoBehaviour
    {
        /// <summary><c>Resources</c> path of the rock (SS3D-Art <c>Models/World/Meteor.blend</c>).</summary>
        public const string PrefabPath = "StructuralDamage/Meteor";

        private const float DegreesPerSecond = 220f;

        private MeteorBroadcast _flight;
        private Vector3 _axis;
        private float _flown;

        /// <summary>The rock's scale for the blast it makes: a larger one is seen to be larger.</summary>
        public static float SizeFor(float yield) => Mathf.Clamp(yield / 60f, 0.8f, 2f);

        public static void Fly(in MeteorBroadcast flight)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || flight.Seconds <= 0f)
            {
                return;
            }

            GameObject prefab = Resources.Load<GameObject>(PrefabPath);
            if (prefab == null)
            {
                return;
            }

            GameObject rock = Instantiate(prefab, flight.From, Random.rotation);
            rock.transform.localScale *= flight.Size;
            MeteorView view = rock.AddComponent<MeteorView>();
            view._flight = flight;
            view._axis = Random.onUnitSphere;
        }

        private void Update()
        {
            _flown += Time.deltaTime;
            float share = _flown / _flight.Seconds;
            if (share >= 1f)
            {
                gameObject.Dispose(true);
                return;
            }

            transform.position = Vector3.Lerp(_flight.From, _flight.To, share);
            transform.Rotate(_axis, DegreesPerSecond * Time.deltaTime, Space.World);
        }
    }
}
