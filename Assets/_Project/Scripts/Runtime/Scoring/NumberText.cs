using System.Collections.Generic;

namespace BuppaFes.Scoring
{
    /// <summary>
    /// Cached decimal strings so HUD counters never allocate while playing. 0..9999 are built by
    /// <see cref="Warm"/> while the scene loads (about 0.4 MB, once per session); anything larger is
    /// cached the first time it is shown.
    /// </summary>
    public static class NumberText
    {
        public const int Prebuilt = 10000;
        static string[] s_small;
        static readonly Dictionary<int, string> s_large = new Dictionary<int, string>(64);

        public static readonly string[] Digits = { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9" };

        /// <summary>Build the 0..9999 table now (call while loading, not mid-play).</summary>
        public static void Warm()
        {
            if (s_small != null) return;
            s_small = new string[Prebuilt];
            for (int i = 0; i < Prebuilt; i++) s_small[i] = i.ToString();
        }

        public static string Get(int value)
        {
            if (value >= 0 && value < Prebuilt)
            {
                Warm();
                return s_small[value];
            }
            if (!s_large.TryGetValue(value, out string s))
            {
                s = value.ToString();
                s_large[value] = s;
            }
            return s;
        }
    }

    /// <summary>
    /// Strings formatted from an int (e.g. "25 KILL!"). 0..<c>prebuildUpTo</c> are built in the
    /// constructor so showing them never allocates; larger values are built once on first use.
    /// </summary>
    public sealed class FormattedNumbers
    {
        readonly string _prefix;
        readonly string _suffix;
        readonly string[] _prebuilt;
        readonly Dictionary<int, string> _cache = new Dictionary<int, string>(16);

        public FormattedNumbers(string prefix, string suffix, int prebuildUpTo = -1)
        {
            _prefix = prefix;
            _suffix = suffix;
            _prebuilt = new string[System.Math.Max(0, prebuildUpTo + 1)];
            for (int i = 0; i < _prebuilt.Length; i++) _prebuilt[i] = prefix + NumberText.Get(i) + suffix;
        }

        public string Get(int value)
        {
            if (value >= 0 && value < _prebuilt.Length) return _prebuilt[value];
            if (!_cache.TryGetValue(value, out string s))
            {
                s = _prefix + NumberText.Get(value) + _suffix;
                _cache[value] = s;
            }
            return s;
        }
    }
}
