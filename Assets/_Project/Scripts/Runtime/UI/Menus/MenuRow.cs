using UnityEngine;
using UnityEngine.UI;

namespace BuppaFes.UI.Menus
{
    public enum MenuRowKind
    {
        /// <summary>Does something when chosen.</summary>
        Button,
        /// <summary>A 0..1 bar changed with left/right or by dragging.</summary>
        Slider,
        /// <summary>One of a few values (left/right or choose to cycle; on/off switches too).</summary>
        Choice,
    }

    /// <summary>
    /// One line of a menu: a label, an optional value (with a bar for sliders) and the highlight
    /// shown while it is selected. Built by the scene builder; <see cref="MenuPanel"/> drives it.
    /// </summary>
    public sealed class MenuRow : MonoBehaviour
    {
        [SerializeField] string id;
        [SerializeField] MenuRowKind kind;
        [SerializeField] Text label;
        [SerializeField] Text value;
        [SerializeField] Image highlight;
        [Tooltip("Slider: the track the fill runs along (also the drag area).")]
        [SerializeField] RectTransform sliderTrack;
        [SerializeField] Image sliderFill;
        [Tooltip("Choice: arrows either side of the value, shown while selected.")]
        [SerializeField] Graphic[] arrows;

        [SerializeField] Color labelColor = Color.white;
        [SerializeField] Color selectedLabelColor = new Color(0.16f, 0.05f, 0.2f);
        [SerializeField] Color highlightColor = new Color(1f, 0.82f, 0.3f);

        float _value01;
        float _glow;
        bool _selected;

        public string Id => id;
        public MenuRowKind Kind => kind;
        public RectTransform Rect => (RectTransform)transform;
        public RectTransform SliderTrack => sliderTrack;
        public Text Label => label;
        public Text Value => value;
        public float Value01 => _value01;
        public bool Selected => _selected;

        public void SetLabel(string text)
        {
            if (label != null && label.text != text) label.text = text;
        }

        public void SetValueText(string text)
        {
            if (value != null && value.text != text) value.text = text;
        }

        public void SetValue01(float v)
        {
            _value01 = Mathf.Clamp01(v);
            if (sliderFill != null) sliderFill.fillAmount = _value01;
        }

        public void SetSelected(bool on, bool instant = false)
        {
            _selected = on;
            if (instant) _glow = on ? 1f : 0f;
            Refresh();
        }

        /// <summary>Animate the highlight (unscaled time, so it runs while the game is paused).</summary>
        public void Tick(float dt)
        {
            float target = _selected ? 1f : 0f;
            if (Mathf.Approximately(_glow, target)) return;
            _glow = Mathf.MoveTowards(_glow, target, dt * 9f);
            Refresh();
        }

        void Refresh()
        {
            if (highlight != null)
            {
                Color c = highlightColor;
                c.a *= _glow;
                highlight.color = c;
                float s = Mathf.Lerp(0.96f, 1f, _glow);
                highlight.rectTransform.localScale = new Vector3(s, 1f, 1f);
            }
            Color text = Color.Lerp(labelColor, selectedLabelColor, _glow);
            if (label != null) label.color = text;
            if (value != null) value.color = text;
            if (arrows != null)
                for (int i = 0; i < arrows.Length; i++)
                    if (arrows[i] != null) arrows[i].color = new Color(text.r, text.g, text.b, _glow);
        }

        /// <summary>Is the screen point over this row (overlay canvas: no camera)?</summary>
        public bool Contains(Vector2 screenPoint) =>
            gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(Rect, screenPoint, null);

        /// <summary>Slider value under the screen point, or -1 when the point is not on the track.</summary>
        public float SliderValueAt(Vector2 screenPoint, bool requireInside)
        {
            if (sliderTrack == null) return -1f;
            if (requireInside && !RectTransformUtility.RectangleContainsScreenPoint(sliderTrack, screenPoint, null)) return -1f;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(sliderTrack, screenPoint, null, out Vector2 local)) return -1f;
            Rect r = sliderTrack.rect;
            return Mathf.Clamp01((local.x - r.xMin) / Mathf.Max(1f, r.width));
        }
    }
}
