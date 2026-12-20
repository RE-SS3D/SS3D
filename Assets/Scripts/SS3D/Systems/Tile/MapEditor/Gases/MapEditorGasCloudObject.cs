using Coimbra;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Gases
{
    /// <summary>
    /// One cloud of gas floating over a floor tile (<see cref="MapEditorGasCloudView"/>), as wide as its moles
    /// (<see cref="MapEditorGases.CloudRadius"/>) and tinted like its main gas. It turns and bobs while it floats, swells and
    /// fades as it is let into the air, and after that shows faint only while this client has the Gases tab open.
    /// </summary>
    [AddComponentMenu("")]
    internal sealed class MapEditorGasCloudObject : MonoBehaviour
    {
        // How fast it grows or shrinks to its size: most of the way in a tenth of a second.
        private const float SizeRate = 10f;

        // Metres it bobs, how fast, and degrees a second it turns.
        private const float Bob = 0.03f;
        private const float BobSpeed = 1.1f;
        private const float TurnSpeed = 9f;

        // Being let go: seconds it takes, and how many times as wide it ends.
        private const float ReleaseSeconds = 0.8f;
        private const float ReleaseGrowth = 2.6f;

        private MapEditorGasCloudShape _shape;
        private MeshRenderer[] _puffs;
        private Vector2Int _tile;
        private float _floorY;
        private float _seed;
        private float _radius;
        private float _targetRadius;
        private Color _color = Color.white;
        private bool _isReleased;
        private bool _isVanishing;
        private bool _isShown = true;

        // Seconds into being let go, or below zero when it isn't.
        private float _releasing = -1f;

        /// <summary>An empty cloud over a tile, drawn with the session's puffs.</summary>
        public static MapEditorGasCloudObject Create(Vector2Int tile, MapEditorGasCloudShape shape)
        {
            GameObject shown = new(nameof(MapEditorGasCloudObject));
            MapEditorGasCloudObject cloud = shown.AddComponent<MapEditorGasCloudObject>();
            cloud._tile = tile;
            cloud._seed = Mathf.Repeat(tile.x * 2.3f + tile.y * 1.3f, 2f * Mathf.PI);
            cloud._shape = shape;
            cloud._puffs = shape.Build(shown.transform, Color.white);
            return cloud;
        }

        /// <param name="isLetGo">It was floating, and has just been let into the air: it swells and fades.</param>
        public void Fill(Color color, float moles, float floorY, bool isReleased, bool isLetGo)
        {
            _color = color;
            _floorY = floorY;
            _targetRadius = MapEditorGases.CloudRadius(moles);
            _isReleased = isReleased;
            _isVanishing = false;
            if (isLetGo)
                _releasing = 0f;

            Draw();
        }

        /// <summary>Erased: it shrinks away where it floats.</summary>
        public void Vanish()
        {
            _isVanishing = true;
            _releasing = -1f;
            _targetRadius = 0f;
        }

        private void Update()
        {
            float step = Time.deltaTime;
            if (_releasing >= 0f)
            {
                _releasing += step / ReleaseSeconds;
                if (_releasing >= 1f)
                    _releasing = -1f;
            }
            else
            {
                _radius = Mathf.Lerp(_radius, _targetRadius, 1f - Mathf.Exp(-SizeRate * step));
                if (_isVanishing && _radius < 0.01f)
                {
                    gameObject.Dispose(true);
                    return;
                }
            }

            Draw();
        }

        private void Draw()
        {
            bool isReleasing = _releasing >= 0f;
            float swell = isReleasing ? Mathf.Lerp(1f, ReleaseGrowth, 1f - ((1f - _releasing) * (1f - _releasing))) : 1f;
            float alpha = isReleasing ? MapEditorGasCloudShape.FloatingAlpha * (1f - _releasing)
                : _isReleased ? MapEditorGasCloudShape.ReleasedAlpha : MapEditorGasCloudShape.FloatingAlpha;

            Show(isReleasing || !_isReleased || _isVanishing || MapEditorGases.IsShowingReleased);
            _shape.Tint(_puffs, MapEditorGasCloudShape.Shade(_color, alpha));

            float bob = isReleasing ? 0f : Bob * Mathf.Sin((Time.time * BobSpeed) + _seed);
            transform.SetPositionAndRotation(
                new Vector3(_tile.x, _floorY + MapEditorGases.CloudHeight + bob, _tile.y),
                Quaternion.Euler(0f, (Time.time * TurnSpeed) + (_seed * Mathf.Rad2Deg), 0f));
            transform.localScale = Vector3.one * (_radius * swell);
        }

        // Its puffs, not itself: an inactive object runs no Update to come back.
        private void Show(bool isShown)
        {
            if (_isShown == isShown)
                return;

            _isShown = isShown;
            foreach (MeshRenderer puff in _puffs)
                puff.gameObject.SetActive(isShown);
        }
    }
}
