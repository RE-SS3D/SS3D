using UnityEngine;

namespace SS3D.Systems.Botany
{
    /// <summary>
    /// What stands in a tray, in motion (botany.md §2): a plant sprouts, grows into its next look, and sinks away when it is taken
    /// out; its weeds come up and go tuft by tuft. Presentation only; it runs no frame while nothing moves.
    /// </summary>
    public sealed class TrayGreenery : MonoBehaviour
    {
        private const float SproutSeconds = 1.6f;

        /// <summary>A new look starts at the height the last one had, and takes this long to its own.</summary>
        private const float GrowSeconds = 5f;
        private const float ClearSeconds = 0.35f;
        private const float RustleSeconds = 0.9f;
        private const float RustleDegrees = 7f;
        private const float RustleTurns = 3f;

        private const float TuftUpSeconds = 2.5f;
        private const float TuftDownSeconds = 0.3f;

        /// <summary>Between one tuft and the next, when several go at once.</summary>
        private const float TuftStagger = 0.12f;

        /// <summary>What a tray has when it comes into being isn't news: until then all of it just stands there.</summary>
        private const float SettleSeconds = 0.5f;

        private const float LeastScale = 0.25f;
        private const float MostScale = 1.6f;
        private const int BitsPerPlant = 14;
        private const int BitsPerTuft = 5;

        [Tooltip("Where the plant stands.")]
        [SerializeField] private MeshFilter _plant;

        [Tooltip("Its weeds, in the order they come up.")]
        [SerializeField] private MeshFilter[] _tufts = System.Array.Empty<MeshFilter>();

        [Tooltip("The leaves that fly when something is pulled or picked.")]
        [SerializeField] private ParticleSystem _bits;

        [Tooltip("How high the soil or the water's bottom lies, metres: what grows here grows from there.")]
        [SerializeField] private float _soilHeight = 0.25f;

        private float[] _tuftScales;
        private float[] _tuftWaits;
        private MeshRenderer _plantRenderer;
        private int _tuftsWanted;
        private float _madeAt;

        // The plant's growth from _from to _to over _seconds.
        private float _from = 1f;
        private float _to = 1f;
        private float _at = 1f;
        private float _seconds = 1f;
        private float _rustle;

        /// <summary>Where the plant stands, for what hangs on it.</summary>
        public Transform Plant => _plant != null ? _plant.transform : null;

        /// <summary>How tall the plant stands now, as a share of its look's own height.</summary>
        public float PlantScale => Mathf.LerpUnclamped(_from, _to, Ease(_at));

        /// <summary>Tufts that show, coming up and going too.</summary>
        public int TuftsShown
        {
            get
            {
                int shown = 0;
                for (int i = 0; i < _tufts.Length; i++)
                {
                    shown += _tuftScales[i] > 0f ? 1 : 0;
                }

                return shown;
            }
        }

        private bool IsSettling => Time.time - _madeAt < SettleSeconds;

        private void Awake()
        {
            _madeAt = Time.time;
            _tuftScales = new float[_tufts.Length];
            _tuftWaits = new float[_tufts.Length];
            _plantRenderer = _plant.GetComponent<MeshRenderer>();
            for (int i = 0; i < _tufts.Length; i++)
            {
                PlaceTuft(i);
            }

            enabled = false;
        }

        /// <summary>Shows <paramref name="look"/>, or no plant, and as many tufts as <paramref name="weeds"/> (0 to 1) of all it has.</summary>
        public void Show(PlantSpecies.Look look, float weeds)
        {
            ShowPlant(look);
            ShowWeeds(Mathf.CeilToInt(Mathf.Clamp01(weeds) * _tufts.Length));
        }

        /// <summary>Moves all of it on by <paramref name="seconds"/>.</summary>
        public void Advance(float seconds)
        {
            bool moving = AdvancePlant(seconds);
            for (int i = 0; i < _tufts.Length; i++)
            {
                moving |= AdvanceTuft(i, seconds);
            }

            enabled = moving;
        }

        private static float Ease(float at) => at * at * (3f - (2f * at));

        private void Update() => Advance(Time.deltaTime);

        private void ShowPlant(PlantSpecies.Look look)
        {
            Mesh was = _plant.sharedMesh;
            bool isClearing = _to <= 0f;
            if (look.Mesh == (isClearing ? null : was))
            {
                return;
            }

            if (look.Mesh == null)
            {
                Fly(BitsPerPlant, Tall(was) * PlantScale);
                Grow(PlantScale, 0f, ClearSeconds);
                return;
            }

            float height = was != null && !isClearing ? Tall(was) * PlantScale : 0f;
            _plant.sharedMesh = look.Mesh;
            _plantRenderer.sharedMaterials = look.Materials ?? System.Array.Empty<Material>();
            if (height <= 0f)
            {
                Grow(0f, 1f, SproutSeconds);
                return;
            }

            // Picked back to a smaller look, it was handled; grown into a taller one, it only stirs.
            float share = height / Tall(look.Mesh);
            if (share > 1f)
            {
                Fly(BitsPerPlant, height);
            }

            _rustle = RustleSeconds;
            Grow(Mathf.Clamp(share, LeastScale, MostScale), 1f, share > 1f ? ClearSeconds : GrowSeconds);
        }

        private void Grow(float from, float to, float seconds)
        {
            _from = from;
            _to = to;
            _seconds = seconds;
            _at = IsSettling ? 1f : 0f;
            _rustle = IsSettling ? 0f : _rustle;
            enabled = true;
            AdvancePlant(0f);
        }

        private bool AdvancePlant(float seconds)
        {
            _at = Mathf.Min(1f, _at + (seconds / _seconds));
            _rustle = Mathf.Max(0f, _rustle - seconds);
            float scale = PlantScale;
            float left = _rustle / RustleSeconds;
            Quaternion lean = Quaternion.Euler(0f, 0f, Mathf.Sin((1f - left) * RustleTurns * 2f * Mathf.PI) * RustleDegrees * left);
            Vector3 soil = Vector3.up * _soilHeight;
            _plant.transform.SetLocalPositionAndRotation(soil - (lean * (soil * scale)), lean);
            _plant.transform.localScale = Vector3.one * scale;
            if (_at >= 1f && _to <= 0f)
            {
                _plant.sharedMesh = null;
                _plantRenderer.sharedMaterials = System.Array.Empty<Material>();
            }

            return _at < 1f || _rustle > 0f;
        }

        private void ShowWeeds(int tufts)
        {
            if (tufts == _tuftsWanted)
            {
                return;
            }

            int going = 0;
            for (int i = _tufts.Length - 1; i >= tufts; i--)
            {
                _tuftWaits[i] = _tuftScales[i] > 0f ? going++ * TuftStagger : 0f;
            }

            for (int i = 0; i < tufts; i++)
            {
                _tuftWaits[i] = 0f;
            }

            _tuftsWanted = tufts;
            enabled = true;
            if (IsSettling)
            {
                Advance(TuftUpSeconds);
            }
        }

        private bool AdvanceTuft(int tuft, float seconds)
        {
            float to = tuft < _tuftsWanted ? 1f : 0f;
            if (_tuftScales[tuft] == to)
            {
                return false;
            }

            if (_tuftWaits[tuft] > 0f)
            {
                _tuftWaits[tuft] -= seconds;
                return true;
            }

            if (to == 0f && _tuftScales[tuft] == 1f)
            {
                Fly(BitsPerTuft, 0.1f, _tufts[tuft].sharedMesh.bounds.center);
            }

            _tuftScales[tuft] = Mathf.MoveTowards(_tuftScales[tuft], to, seconds / (to > 0f ? TuftUpSeconds : TuftDownSeconds));
            PlaceTuft(tuft);
            return _tuftScales[tuft] != to;
        }

        // Up out of the soil where it stands, from the point it grows at.
        private void PlaceTuft(int tuft)
        {
            float scale = Ease(_tuftScales[tuft]);
            Transform at = _tufts[tuft].transform;
            Vector3 root = _tufts[tuft].sharedMesh.bounds.center;
            root.y = _soilHeight;
            at.localPosition = root * (1f - scale);
            at.localScale = Vector3.one * scale;
            _tufts[tuft].gameObject.SetActive(scale > 0f);
        }

        private float Tall(Mesh mesh) => Mathf.Max(0.02f, mesh.bounds.max.y - _soilHeight);

        private void Fly(int bits, float height) => Fly(bits, height, new Vector3(0f, _soilHeight + (height * 0.5f), 0f));

        private void Fly(int bits, float height, Vector3 from)
        {
            if (_bits == null || IsSettling)
            {
                return;
            }

            ParticleSystem.ShapeModule shape = _bits.shape;
            shape.position = from;
            shape.scale = new Vector3(0.25f, Mathf.Max(0.05f, height * 0.6f), 0.25f);
            _bits.Emit(bits);
        }
    }
}
