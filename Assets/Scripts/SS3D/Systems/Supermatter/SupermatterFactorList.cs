namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// One headline number broken into named parts, as /tg/'s factor lists (<c>internal_energy_factors</c>,
    /// <c>damage_factors</c> …) that the monitor shows line by line. The names are fixed; each step
    /// overwrites the values, so stepping allocates nothing.
    /// </summary>
    public sealed class SupermatterFactorList
    {
        private readonly string[] _names;
        private readonly float[] _values;

        public SupermatterFactorList(params string[] names)
        {
            _names = names;
            _values = new float[names.Length];
        }

        public int Count => _names.Length;

        public string NameAt(int index) => _names[index];

        public float ValueAt(int index) => _values[index];

        public float this[int index]
        {
            get => _values[index];
            set => _values[index] = value;
        }

        /// <summary>The value of the factor called <paramref name="name"/>, or 0 if there's none.</summary>
        public float Get(string name)
        {
            for (int i = 0; i < _names.Length; i++)
            {
                if (_names[i] == name)
                    return _values[i];
            }

            return 0f;
        }

        public float Sum()
        {
            float sum = 0f;
            for (int i = 0; i < _values.Length; i++)
                sum += _values[i];

            return sum;
        }

        public void Clear() => System.Array.Clear(_values, 0, _values.Length);
    }
}
