using BuppaFes.Core;
using UnityEngine;
using UnityEngine.UI;

namespace BuppaFes.UI
{
    /// <summary>
    /// Boss health at the top of the screen while a boss is on the ground. The lost part stays
    /// visible for a moment as a pale "ghost" before it drains, and a big chunk at once (the
    /// festival bomb takes 35%) shakes the bar and flashes it, so the damage reads even when the
    /// screen is full of fireworks. No allocations: the label never changes.
    /// </summary>
    public sealed class BossBar : MonoBehaviour
    {
        [SerializeField] CanvasGroup group;
        [SerializeField] RectTransform shakeRoot;
        [SerializeField] Image fill;
        [SerializeField] Image ghost;
        [SerializeField] Color fillColor = new Color(1f, 0.3f, 0.25f);
        [SerializeField] Color flashColor = Color.white;
        [Tooltip("Seconds the lost part stays before it drains.")]
        [SerializeField] float ghostHold = 0.45f;
        [Tooltip("Share of the bar the ghost drains per second.")]
        [SerializeField] float ghostDrain = 0.6f;
        [Tooltip("A drop bigger than this in one go shakes the bar.")]
        [SerializeField] float bigHit = 0.08f;

        Game _game;
        float _shown = 1f;
        float _ghost = 1f;
        float _hold;
        float _shake;
        float _flash;
        bool _visible;

        /// <summary>A boss is on the ground and the bar is up (or fading in).</summary>
        public bool IsShowing => _visible;
        /// <summary>Health shown, 0..1 (all landed bosses together).</summary>
        public float Health01 => _shown;

        void Start()
        {
            _game = Game.Instance;
            if (group != null) group.alpha = 0f;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            bool has = _game != null && _game.Enemies != null && _game.State != GameState.GameOver &&
                       _game.Enemies.TryGetBossHealth(out float hp, out float max) && Set(hp / max);
            if (!has) _visible = false;

            if (_hold > 0f) _hold -= dt;
            else _ghost = Mathf.MoveTowards(_ghost, _shown, ghostDrain * dt);
            if (_ghost < _shown) _ghost = _shown;
            _shake = Mathf.MoveTowards(_shake, 0f, dt * 2.5f);
            _flash = Mathf.MoveTowards(_flash, 0f, dt * 5f);

            if (group != null) group.alpha = Mathf.MoveTowards(group.alpha, has ? 1f : 0f, dt * 4f);
            if (fill != null)
            {
                fill.fillAmount = _shown;
                fill.color = Color.Lerp(fillColor, flashColor, _flash);
            }
            if (ghost != null) ghost.fillAmount = _ghost;
            if (shakeRoot != null)
            {
                float t = Time.unscaledTime;
                shakeRoot.anchoredPosition = new Vector2(Mathf.Sin(t * 83f) * 14f, Mathf.Sin(t * 61f) * 6f) * (_shake * _shake);
            }
        }

        /// <returns>True (so it can sit in the visibility test).</returns>
        bool Set(float health01)
        {
            health01 = Mathf.Clamp01(health01);
            if (!_visible)
            {
                // A new boss: start full, no ghost from the previous one.
                _visible = true;
                _shown = _ghost = health01;
                _hold = 0f;
                return true;
            }
            if (health01 < _shown)
            {
                if (_shown - health01 >= bigHit)
                {
                    _shake = 1f;
                    _flash = 1f;
                    _hold = ghostHold;
                }
                // Under steady fire the ghost trails behind instead of waiting forever.
                else if (_ghost - _shown < 0.002f) _hold = ghostHold;
            }
            _shown = health01;
            return true;
        }
    }
}
