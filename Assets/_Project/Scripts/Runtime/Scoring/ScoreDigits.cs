using UnityEngine;
using UnityEngine.UI;

namespace BuppaFes.Scoring
{
    /// <summary>
    /// Arcade-style fixed-width number: one Text per digit fed from cached "0".."9" strings, so a
    /// score that changes every frame never allocates. Leading zeros are dimmed.
    /// </summary>
    public sealed class ScoreDigits : MonoBehaviour
    {
        [Tooltip("Most significant digit first.")]
        [SerializeField] Text[] digits = new Text[0];
        [SerializeField] Color litColor = Color.white;
        [SerializeField] Color dimColor = new Color(1f, 1f, 1f, 0.22f);

        int _shown = -1;
        Color _lit;

        public int Value => _shown;
        public int DigitCount => digits.Length;

        void Awake()
        {
            _lit = litColor;
        }

        public Color LitColor
        {
            get => _lit;
            set
            {
                if (_lit == value) return;
                _lit = value;
                int v = _shown;
                _shown = -1;
                SetValue(Mathf.Max(0, v));
            }
        }

        public void SetValue(int value)
        {
            value = Mathf.Max(0, value);
            if (value == _shown) return;
            _shown = value;

            // Highest place value shown; a score past the last digit sticks at all nines.
            long top = 1;
            for (int i = 1; i < digits.Length; i++) top *= 10;
            long v = System.Math.Min(value, top * 10 - 1);

            bool leading = true;
            long div = top;
            for (int i = 0; i < digits.Length; i++)
            {
                int d = (int)(v / div % 10);
                div = System.Math.Max(1, div / 10);
                bool last = i == digits.Length - 1;
                if (d != 0 || last) leading = false;
                Text t = digits[i];
                if (t == null) continue;
                t.text = NumberText.Digits[d];
                t.color = leading ? dimColor : _lit;
            }
        }
    }
}
