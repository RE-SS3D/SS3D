using System;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>What becomes of a liquid left lying on a floor.</summary>
    public enum FloorLiquidDrying : byte
    {
        /// <summary>It is gone after a while, and leaves nothing.</summary>
        DriesUp = 0,

        /// <summary>It dries where it lies and stays, darker and dull, until someone cleans it.</summary>
        Stains = 1,

        /// <summary>It stays wet until someone cleans it.</summary>
        Stays = 2,
    }

    /// <summary>How badly a liquid on a floor slips whoever moves over it (cleaning.md §3).</summary>
    public enum FloorLiquidSlip : byte
    {
        None = 0,

        /// <summary>Slips a runner; walking is safe, and so are galoshes.</summary>
        Water = 1,

        /// <summary>Slips a walker too, galoshes or not.</summary>
        Lube = 2,

        /// <summary>As lube, and the body slides on.</summary>
        Ice = 3,
    }

    /// <summary>
    /// How a reagent looks and behaves once it lies on a floor (<c>SS3D.Systems.Liquids</c>). One that nobody has tuned is
    /// drawn in its own colour and otherwise acts like water.
    /// </summary>
    [Serializable]
    public sealed class FloorLiquidTraits
    {
        // Of a reagent's own colour: how see-through it lies where deep and where thin, and how much lighter it is there.
        private const float OwnOpacity = 0.75f;
        private const float OwnThinOpacity = 0.45f;
        private const float OwnThinLighter = 0.25f;

        [Header("Look")]
        [Tooltip("Draw it in the two colours below; off, in the reagent's own colour.")]
        [SerializeField] private bool _hasColours;

        [Tooltip("Its colour where it lies deep. Alpha: how much of the floor it hides.")]
        [SerializeField] private Color _deep = new(0.4f, 0.6f, 0.9f, 0.75f);

        [Tooltip("Its colour where it runs thin, along its edge. Alpha: how much of the floor it hides.")]
        [SerializeField] private Color _thin = new(0.6f, 0.75f, 0.95f, 0.45f);

        [Tooltip("How strongly lights shine on it.")]
        [Range(0f, 1f)] [SerializeField] private float _gloss = 0.6f;

        [Tooltip("How many lumps float in it.")]
        [Range(0f, 1f)] [SerializeField] private float _lumps;

        [Tooltip("How mixed its lumps are: 0 all of its own colour, 1 a fleck of every colour near it, peach to green, and "
                 + "fine flecks between, as /tg/'s vomit.")]
        [Range(0f, 1f)] [SerializeField] private float _speckle;

        [Tooltip("How brightly it glows on its own, in times its colour.")]
        [Range(0f, 4f)] [SerializeField] private float _glow;

        [Tooltip("Rainbow swirls in it, as oil on a wet floor. Over half, all over it; under, only along its thin edge.")]
        [Range(0f, 1f)] [SerializeField] private float _sheen;

        [Tooltip("Bubbles popping on it while it is fresh, more along its edge, gone as it starts to dry: a fizzy drink.")]
        [Range(0f, 1f)] [SerializeField] private float _fizz;

        [Tooltip("Droplets lying just past its edge, as if it was flung there: blood.")]
        [Range(0f, 1f)] [SerializeField] private float _spatter;

        [Tooltip("How much darker its rim goes as it dries, ahead of the rest of it. Only what stains dries.")]
        [Range(0f, 1f)] [SerializeField] private float _ring;

        [Tooltip("How much darker than other stains it dries: blood dries near black.")]
        [Range(0f, 1f)] [SerializeField] private float _driesDarker;

        [Tooltip("Long soft streaks of its thin colour through it, as if smeared: a gel.")]
        [Range(0f, 1f)] [SerializeField] private float _streaks;

        [Tooltip("How much it holds together as one sheet rather than breaking into patches where it runs thin.")]
        [Range(0f, 1f)] [SerializeField] private float _cohesion;

        [Header("Movement")]
        [Tooltip("How thick a film it lies in, in times the catalog's (which is blood's): a thin one covers more floor a litre.")]
        [Range(0.2f, 3f)] [SerializeField] private float _thickness = 0.5f;

        [Tooltip("How fast it runs on, in times the catalog's (which is blood's). Wind drives what runs slowly more slowly too.")]
        [Range(0.02f, 1.5f)] [SerializeField] private float _flow = 1.3f;

        [Tooltip("Water slips a runner, as in /tg/, where only water wets a floor; the rest don't (owner, 2026-12-14). Lube and ice slip a walker too.")]
        [SerializeField] private FloorLiquidSlip _slip = FloorLiquidSlip.None;

        [Header("Drying")]
        [SerializeField] private FloorLiquidDrying _drying = FloorLiquidDrying.DriesUp;

        [Tooltip("Seconds a tile covered in it takes to dry up, or to dry where it lies. Unused if it stays wet.")]
        [Min(1f)] [SerializeField] private float _drySeconds = 120f;

        [Header("Examine")]
        [Tooltip("Anyone knows it by sight, so examine names it. Off, examine gives only its colour (chemistry.md §7).")]
        [SerializeField] private bool _isKnownBySight;

        public FloorLiquidTraits()
        {
        }

        /// <summary>For tests: how it moves and dries, and whether it slips.</summary>
        public FloorLiquidTraits(
            float thickness,
            float flow,
            FloorLiquidDrying drying = FloorLiquidDrying.Stays,
            float drySeconds = 120f,
            FloorLiquidSlip slip = FloorLiquidSlip.None)
        {
            _thickness = thickness;
            _flow = flow;
            _drying = drying;
            _drySeconds = drySeconds;
            _slip = slip;
        }

        /// <summary>Someone gave it colours for a floor; one without lies in the reagent's own.</summary>
        public bool HasColours => _hasColours;

        public float Gloss => _gloss;

        public float Lumps => _lumps;

        public float Speckle => _speckle;

        public float Glow => _glow;

        public float Sheen => _sheen;

        public float Fizz => _fizz;

        public float Spatter => _spatter;

        public float Ring => _ring;

        public float DriesDarker => _driesDarker;

        public float Streaks => _streaks;

        public float Cohesion => _cohesion;

        public float Thickness => _thickness;

        public float Flow => _flow;

        public FloorLiquidSlip Slip => _slip;

        public FloorLiquidDrying Drying => _drying;

        public float DrySeconds => Mathf.Max(_drySeconds, 1f);

        public bool IsKnownBySight => _isKnownBySight;

        /// <summary>Its colour where deep, alpha being how much of the floor it hides; <paramref name="own"/> is the reagent's.</summary>
        public Color Deep(Color own) => _hasColours ? _deep : new Color(own.r, own.g, own.b, OwnOpacity);

        /// <summary>Its colour where thin, as <see cref="Deep"/>.</summary>
        public Color Thin(Color own)
        {
            if (_hasColours)
            {
                return _thin;
            }

            Color lighter = Color.Lerp(own, Color.white, OwnThinLighter);
            return new Color(lighter.r, lighter.g, lighter.b, OwnThinOpacity);
        }
    }
}
