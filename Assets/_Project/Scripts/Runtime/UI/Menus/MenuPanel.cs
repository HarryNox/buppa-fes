using System;
using UnityEngine;
using UnityEngine.UI;

namespace BuppaFes.UI.Menus
{
    /// <summary>
    /// A list of <see cref="MenuRow"/>s with one selected: moves with up/down, changes sliders and
    /// choices with left/right, follows the mouse and takes clicks and drags. It only reports what
    /// the player did (<see cref="Chosen"/>, <see cref="Stepped"/>, <see cref="Dragged"/>); the
    /// owner decides what that means. Fades in and out on unscaled time.
    /// </summary>
    public sealed class MenuPanel : MonoBehaviour
    {
        [SerializeField] CanvasGroup group;
        [Tooltip("The panel's own (nested) canvas: switched off while hidden so it costs nothing in play.")]
        [SerializeField] Canvas canvas;
        [SerializeField] RectTransform body;
        [SerializeField] MenuRow[] rows = Array.Empty<MenuRow>();
        [Tooltip("Optional line that explains the selected row.")]
        [SerializeField] Text help;
        [SerializeField] float fadeSpeed = 9f;

        int _selected;
        bool _open;
        float _alpha;
        MenuRow _dragging;
        string[] _help = Array.Empty<string>();

        /// <summary>The player chose a row (Enter / A / click).</summary>
        public event Action<MenuRow> Chosen;
        /// <summary>Left (-1) or right (+1) on a slider or choice row.</summary>
        public event Action<MenuRow, int> Stepped;
        /// <summary>A slider was clicked or dragged to this 0..1 value.</summary>
        public event Action<MenuRow, float> Dragged;
        /// <summary>The selection moved to another row (for the cursor sound).</summary>
        public event Action Moved;

        public bool IsOpen => _open;
        public int SelectedIndex => _selected;
        public MenuRow SelectedRow => rows.Length > 0 ? rows[_selected] : null;
        public int Count => rows.Length;
        public MenuRow this[int i] => rows[i];

        void Awake()
        {
            SetAlpha(0f);
            for (int i = 0; i < rows.Length; i++) rows[i].SetSelected(false, true);
        }

        public MenuRow Find(string id)
        {
            for (int i = 0; i < rows.Length; i++) if (rows[i].Id == id) return rows[i];
            return null;
        }

        public int IndexOf(string id)
        {
            for (int i = 0; i < rows.Length; i++) if (rows[i].Id == id) return i;
            return -1;
        }

        /// <summary>Per-row help lines, in row order (shown under the list while a row is selected).</summary>
        public void SetHelp(string[] lines)
        {
            _help = lines ?? Array.Empty<string>();
            RefreshHelp();
        }

        public void Open(int select = 0)
        {
            _open = true;
            _dragging = null;
            Select(Mathf.Clamp(select, 0, Mathf.Max(0, rows.Length - 1)), true);
            if (group != null)
            {
                group.blocksRaycasts = false; // input is read directly, never through raycasts
                group.interactable = false;
            }
        }

        public void Close()
        {
            _open = false;
            _dragging = null;
        }

        /// <summary>Close and hide at once (no fade).</summary>
        public void HideNow()
        {
            Close();
            SetAlpha(0f);
        }

        public void Select(int index, bool instant = false)
        {
            if (rows.Length == 0) return;
            index = Mathf.Clamp(index, 0, rows.Length - 1);
            for (int i = 0; i < rows.Length; i++) rows[i].SetSelected(i == index, instant);
            bool changed = index != _selected;
            _selected = index;
            RefreshHelp();
            if (changed && !instant) Moved?.Invoke();
        }

        /// <summary>Run one frame of input. Call only while the panel is the active menu.</summary>
        public void HandleInput(MenuInput input)
        {
            if (!_open || rows.Length == 0) return;

            if (input.Vertical != 0) Select((_selected + input.Vertical + rows.Length) % rows.Length);

            MenuRow row = rows[_selected];
            if (input.Horizontal != 0 && row.Kind != MenuRowKind.Button) Stepped?.Invoke(row, input.Horizontal);
            if (input.Submit) Chosen?.Invoke(row);

            if (!input.HasMouse) return;
            Vector2 mouse = input.MousePosition;

            if (_dragging != null)
            {
                if (!input.ClickHeld) _dragging = null;
                else
                {
                    float v = _dragging.SliderValueAt(mouse, false);
                    if (v >= 0f) Dragged?.Invoke(_dragging, v);
                    return;
                }
            }

            int hover = RowAt(mouse);
            if (hover >= 0 && hover != _selected && (input.MouseMoved || input.Click)) Select(hover);

            if (input.Click && hover >= 0)
            {
                MenuRow r = rows[hover];
                if (r.Kind == MenuRowKind.Slider)
                {
                    float v = r.SliderValueAt(mouse, true);
                    if (v >= 0f)
                    {
                        _dragging = r;
                        Dragged?.Invoke(r, v);
                    }
                }
                else if (r.Kind == MenuRowKind.Choice)
                {
                    int dir = ChoiceDirection(r, mouse);
                    if (dir != 0) Stepped?.Invoke(r, dir);
                    else Chosen?.Invoke(r);
                }
                else Chosen?.Invoke(r);
            }
        }

        /// <summary>A click on the ◀ end of a choice row's value steps back (-1), on the ▶ end forward
        /// (+1); anywhere else on the row (0) chooses it, which cycles the value.</summary>
        static int ChoiceDirection(MenuRow r, Vector2 mouse)
        {
            Text v = r.Value;
            if (v == null) return 0;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(v.rectTransform, mouse, null, out Vector2 local)) return 0;
            Rect rect = v.rectTransform.rect;
            if (local.x < rect.xMin || local.x > rect.xMax) return 0;
            if (local.x < rect.xMin + rect.width * 0.25f) return -1;
            if (local.x > rect.xMax - rect.width * 0.25f) return 1;
            return 0;
        }

        /// <summary>Index of the row under the screen point, or -1.</summary>
        public int RowAt(Vector2 screenPoint)
        {
            if (_alpha < 0.5f) return -1;
            for (int i = 0; i < rows.Length; i++) if (rows[i].Contains(screenPoint)) return i;
            return -1;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            float target = _open ? 1f : 0f;
            if (!Mathf.Approximately(_alpha, target))
            {
                SetAlpha(Mathf.MoveTowards(_alpha, target, dt * fadeSpeed));
                if (body != null)
                {
                    float s = Mathf.Lerp(0.94f, 1f, _alpha);
                    body.localScale = new Vector3(s, s, 1f);
                }
            }
            if (_alpha <= 0f) return;
            for (int i = 0; i < rows.Length; i++) rows[i].Tick(dt);
        }

        void SetAlpha(float a)
        {
            _alpha = a;
            if (group != null) group.alpha = a;
            if (canvas != null && canvas.enabled != a > 0f) canvas.enabled = a > 0f;
        }

        void RefreshHelp()
        {
            if (help == null) return;
            string line = _selected < _help.Length ? _help[_selected] : "";
            if (help.text != line) help.text = line;
        }
    }
}
