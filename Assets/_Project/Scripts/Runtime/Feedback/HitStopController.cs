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
        [Tooltip("Real seconds between the starts of two ordinary freezes. 0.11 froze a horde fight ~40% of the time (slow motion); forced freezes (boss, bomb, big multi-kills) ignore it.")]
        [SerializeField] float minInterval = 0.25f;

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
            float scale = _timer.Tick(RealTime.Delta);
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
