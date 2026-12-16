using BuppaFes.Core;
using BuppaFes.Scoring;
using UnityEngine;
using UnityEngine.UI;

namespace BuppaFes.UI
{
    /// <summary>
    /// The headlines in the middle of the screen — wave start and clear, the boss warning, fever,
    /// the matsuri bomb, combo milestones, weapon pickups — through one <see cref="BannerQueue"/>:
    /// at most one big headline (above the crosshair) and one small line (below it).
    /// Text is scaled down to fit the width of the screen at any aspect, the pop-in included.
    /// Runs on unscaled time (hit-stop and slow motion don't hold a headline up), held while paused,
    /// cleared at game over.
    /// </summary>
    public sealed class CenterBanners : MonoBehaviour
    {
        public static CenterBanners Instance { get; private set; }

        [Tooltip("The canvas the headlines are laid out in (its width is the screen's in canvas units).")]
        [SerializeField] RectTransform area;
        [SerializeField] float sideMargin = 90f;

        [Header("Big headline")]
        [SerializeField] CanvasGroup bigGroup;
        [SerializeField] Text bigText;
        [SerializeField] Outline bigOutline;

        [Header("Small line")]
        [SerializeField] CanvasGroup smallGroup;
        [SerializeField] Text smallText;
        [SerializeField] Outline smallOutline;
        [SerializeField] int smallFontSize = 72;

        static readonly Color Gold = new Color(1f, 0.86f, 0.3f);
        static readonly Color WaveOutline = new Color(0.45f, 0.08f, 0.25f, 1f);
        static readonly Color FeverOutline = new Color(0.55f, 0.15f, 0.02f, 1f);
        static readonly Color DarkOutline = new Color(0.12f, 0.03f, 0.16f, 1f);

        public BannerQueue Queue { get; } = new BannerQueue();

        int _bigSerial = -1, _smallSerial = -1;
        float _bigFit = 1f, _smallFit = 1f;
        float _areaWidth;
        Game _game;

        void Awake()
        {
            Instance = this;
            if (bigGroup != null) bigGroup.alpha = 0f;
            if (smallGroup != null) smallGroup.alpha = 0f;
        }

        void Start()
        {
            _game = Game.Instance;
            if (_game != null) _game.StateChanged += OnState;
        }

        void OnDestroy()
        {
            if (_game != null) _game.StateChanged -= OnState;
            if (Instance == this) Instance = null;
        }

        void OnState(GameState state)
        {
            if (state == GameState.GameOver || state == GameState.Ready) Queue.Clear();
        }

        /// <summary>Put these characters into the font atlas now, so the first headline does not hitch.</summary>
        public void Warm(string characters)
        {
            FontWarmup.Warm(bigText, characters);
            FontWarmup.Warm(smallText, characters);
        }

        // ------------------------------------------------------------------ what can be shown

        // Wave news is still true a couple of seconds late (the next wave waits for the intermission).
        public void WaveStart(string text) => Show(text, BannerPriority.WaveStart, 1.6f, 120, Gold, WaveOutline, 1.5f);
        public void WaveClear(string text) => Show(text, BannerPriority.WaveClear, 1.6f, 120, Gold, WaveOutline, 2.5f);
        public void BossWarning(string text) => Show(text, BannerPriority.BossWarning, 1.8f, 130, new Color(1f, 0.38f, 0.32f), WaveOutline, 3f);
        public void Fever(string text) => Show(text, BannerPriority.Fever, 1.9f, 150, Gold, FeverOutline, 1.5f, BannerStyle.Rainbow);
        public void Bomb(string text, float seconds) => Show(text, BannerPriority.Bomb, seconds, 136, Color.white, DarkOutline, 1f, BannerStyle.Rainbow);
        public void Milestone(string text, int tier, Color color) =>
            Show(text, BannerPriority.Milestone + Mathf.Clamp(tier, 0, 2), tier == 2 ? 2f : 1.4f, tier == 2 ? 132 : tier == 1 ? 116 : 100, color, DarkOutline, 0.9f);
        public void Weapon(string text, Color color) =>
            Show(text, BannerPriority.Weapon, 1.3f, 0, color, DarkOutline, 0.8f, BannerStyle.Solid, BannerSize.Small);

        void Show(string text, int priority, float seconds, int fontSize, Color color, Color outline, float maxWait,
            BannerStyle style = BannerStyle.Solid, BannerSize size = BannerSize.Big)
        {
            Queue.Show(new BannerRequest
            {
                Text = text,
                Priority = priority,
                Size = size,
                Seconds = seconds,
                CanShrink = true,
                MaxWait = maxWait,
                Style = style,
                Color = color,
                Outline = outline,
                FontSize = fontSize,
            });
        }

        // ------------------------------------------------------------------ drawing

        void Update()
        {
            // Held while paused (the pause menu covers them), so nothing is missed behind it.
            float dt = _game != null && _game.State == GameState.Paused ? 0f : Time.unscaledDeltaTime;
            Queue.Tick(dt);
            float width = area != null ? area.rect.width : 1920f;
            if (!Mathf.Approximately(width, _areaWidth))
            {
                _areaWidth = width;
                _bigSerial = _smallSerial = -1; // refit at the new width
            }
            Draw(Queue.Big, bigGroup, bigText, bigOutline, ref _bigSerial, ref _bigFit, false);
            Draw(Queue.Small, smallGroup, smallText, smallOutline, ref _smallSerial, ref _smallFit, true);
        }

        void Draw(in BannerSlot slot, CanvasGroup group, Text text, Outline outline, ref int serial, ref float fit, bool small)
        {
            if (group == null || text == null) return;
            if (!slot.Active)
            {
                if (group.alpha != 0f) group.alpha = 0f;
                serial = -1;
                return;
            }
            BannerRequest r = slot.Request;
            if (slot.Serial != serial)
            {
                serial = slot.Serial;
                text.text = r.Text;
                text.fontSize = small || r.FontSize <= 0 ? smallFontSize : r.FontSize;
                text.color = r.Color;
                if (outline != null) outline.effectColor = r.Outline;
                // Widest the line may be: the screen minus the margins (the outline is a few units more).
                float available = Mathf.Max(100f, _areaWidth - 2f * sideMargin);
                fit = available / Mathf.Max(1f, text.preferredWidth + 16f);
            }

            float t = slot.T;
            // Solid from the first frame (the pop-in is the entrance), fades out at the end.
            float alpha = t > 0.78f ? (1f - t) / 0.22f : 1f;
            group.alpha = Mathf.Clamp01(alpha);

            // Slam in from big, settle, then a gentle throb; never wider than the screen.
            float popFrom = small ? 1.2f : 2.2f; // the small line stays small, even as it lands
            float pop = t < 0.12f ? Mathf.Lerp(popFrom, 1f, t / 0.12f) : 1f + (r.Style == BannerStyle.Rainbow ? 0.04f * Mathf.Sin(Time.unscaledTime * 18f) : 0f);
            float scale = Mathf.Min(pop * Mathf.Min(1f, fit), fit);
            group.transform.localScale = new Vector3(scale, scale, 1f);

            if (r.Style == BannerStyle.Rainbow)
            {
                float h = Mathf.Repeat(Time.unscaledTime * 0.9f, 1f);
                text.color = Color.HSVToRGB(h, 0.72f, 1f); // saturated enough to read over the bomb's white-out
            }
        }

        /// <summary>The scale the big line is drawn at now (tests: never wider than the screen).</summary>
        public float BigScale => bigGroup != null ? bigGroup.transform.localScale.x : 0f;
        public Text BigText => bigText;
        public Text SmallText => smallText;
        public CanvasGroup BigGroup => bigGroup;
        public CanvasGroup SmallGroup => smallGroup;
    }
}
