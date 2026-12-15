using BuppaFes.Core;
using UnityEngine;

namespace BuppaFes.Feedback
{
    /// <summary>
    /// Owns Time.timeScale: combines the game's base scale (pause / slow-mo) with hit-stop freezes.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class HitStopController : MonoBehaviour
    {
        [SerializeField] float frozenScale = 0.02f;
        [SerializeField] float minInterval = 0.11f;

        readonly HitStopTimer _timer = new HitStopTimer();

        public HitStopTimer Timer => _timer;

        void Awake()
        {
            _timer.FrozenScale = frozenScale;
            _timer.MinInterval = minInterval;
        }

        public bool Request(float seconds, bool force = false) => _timer.Request(seconds, force);

        void Update()
        {
            float scale = _timer.Tick(Time.unscaledDeltaTime);
            float baseScale = Game.Instance != null ? Game.Instance.BaseTimeScale : 1f;
            Time.timeScale = baseScale * scale;
        }

        void OnDisable()
        {
            _timer.Cancel();
            Time.timeScale = 1f;
        }
    }
}
