using UnityEngine;
using UnityEngine.Rendering;

namespace BuppaFes.Festival
{
    /// <summary>
    /// Fever's gold grade: a global post-processing volume (gold color filter, brighter bloom, warm
    /// vignette) faded in and out by weight and nudged on every beat of the music.
    /// </summary>
    [RequireComponent(typeof(Volume))]
    public sealed class FeverLook : MonoBehaviour
    {
        [SerializeField] float fadeIn = 0.35f;
        [SerializeField] float fadeOut = 0.9f;
        [Tooltip("Extra weight on each beat (decays within the beat).")]
        [SerializeField] float beatPulse = 0.18f;

        Volume _volume;
        float _weight;
        float _pulse;

        public bool Active { get; set; }
        public float Weight => _weight;

        void Awake()
        {
            _volume = GetComponent<Volume>();
            _volume.weight = 0f;
            _volume.enabled = false;
        }

        /// <summary>Call on each music beat.</summary>
        public void OnBeat() => _pulse = 1f;

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            float target = Active ? 1f : 0f;
            _weight = Mathf.MoveTowards(_weight, target, dt / (Active ? fadeIn : fadeOut));
            _pulse = Mathf.MoveTowards(_pulse, 0f, dt * 4f);

            float w = Mathf.Clamp01(_weight * (1f - beatPulse + beatPulse * _pulse));
            _volume.enabled = w > 0.001f;
            _volume.weight = w;
        }
    }
}
