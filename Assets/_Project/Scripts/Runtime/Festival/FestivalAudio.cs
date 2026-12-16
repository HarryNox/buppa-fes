using UnityEngine;

namespace BuppaFes.Festival
{
    /// <summary>
    /// Festival sounds (combo steps, milestone jingles, gauge, bomb, fever, result) on a few voices
    /// of their own, so a hundred simultaneous explosions in the shared SFX pool can never steal the
    /// bomb or a jingle.
    /// </summary>
    public sealed class FestivalAudio : MonoBehaviour
    {
        [SerializeField] int voices = 8;

        [Header("Clips")]
        [Tooltip("Rising combo tones, step 1..8.")]
        public AudioClip[] ComboSteps = new AudioClip[0];
        [Tooltip("Milestone jingles: small (10, 25, 75 …), medium (every 50), large (every 100 and the bomb).")]
        public AudioClip[] Jingles = new AudioClip[0];
        public AudioClip GaugeFull;
        [Tooltip("Launch whistle and burst in one clip; the burst lands at MatsuriBomb's burst delay.")]
        public AudioClip Bomb;
        public AudioClip FeverStart;
        public AudioClip HighScore;
        public AudioClip Deny;
        public AudioClip Tick;
        public AudioClip Confirm;

        [Header("Volumes")]
        [Range(0f, 1f)] public float ComboVolume = 0.8f;
        [Range(0f, 1f)] public float JingleVolume = 0.85f;
        [Range(0f, 1f)] public float EventVolume = 1f;
        [Tooltip("The matsuri bomb's launch-and-burst clip (the loudest sound in the game).")]
        [Range(0f, 1f)] public float BombVolume = 0.5f;
        [Range(0f, 1f)] public float UiVolume = 0.6f;

        AudioSource[] _sources;
        float[] _busyUntil;
        float[] _pausedLeft;
        bool _paused;

        void Awake()
        {
            _sources = new AudioSource[voices];
            _busyUntil = new float[voices];
            _pausedLeft = new float[voices];
            for (int i = 0; i < voices; i++)
            {
                var go = new GameObject($"FestivalVoice{i}");
                go.transform.SetParent(transform, false);
                AudioSource src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                src.priority = 16;
                src.dopplerLevel = 0f;
                _sources[i] = src;
            }
        }

        public void PlayComboStep(int step)
        {
            if (ComboSteps.Length == 0) return;
            Play(ComboSteps[Mathf.Clamp(step - 1, 0, ComboSteps.Length - 1)], ComboVolume);
        }

        public void PlayJingle(int tier)
        {
            if (Jingles.Length == 0) return;
            Play(Jingles[Mathf.Clamp(tier, 0, Jingles.Length - 1)], JingleVolume);
        }

        public void PlayGaugeFull() => Play(GaugeFull, EventVolume);
        public void PlayBomb() => Play(Bomb, BombVolume);
        public void PlayFeverStart() => Play(FeverStart, EventVolume);
        public void PlayHighScore() => Play(HighScore, EventVolume);
        public void PlayDeny() => Play(Deny, UiVolume);
        public void PlayTick(float pitch) => Play(Tick, UiVolume * 0.6f, pitch);
        public void PlayConfirm() => Play(Confirm, UiVolume);

        public void Play(AudioClip clip, float volume, float pitch = 1f)
        {
            if (clip == null || _sources == null) return;
            float now = Time.unscaledTime;
            int voice = 0;
            for (int i = 0; i < _sources.Length; i++)
            {
                if (_busyUntil[i] <= now) { voice = i; break; }
                if (_busyUntil[i] < _busyUntil[voice]) voice = i;
            }
            AudioSource src = _sources[voice];
            src.Stop();
            src.clip = clip;
            src.volume = volume;
            src.pitch = pitch;
            src.Play();
            if (_paused) src.Pause();
            _busyUntil[voice] = now + clip.length / Mathf.Max(0.05f, pitch);
        }

        /// <summary>Hold every festival sound while the game is paused (the bomb's timeline waits too).</summary>
        public void SetPaused(bool paused)
        {
            if (_paused == paused || _sources == null) return;
            _paused = paused;
            float now = Time.unscaledTime;
            for (int i = 0; i < _sources.Length; i++)
            {
                if (paused) _sources[i].Pause();
                else _sources[i].UnPause();
            }
            // Paused voices stay busy: remember how much each had left and resume the count.
            for (int i = 0; i < _busyUntil.Length; i++)
            {
                if (paused)
                {
                    _pausedLeft[i] = Mathf.Max(0f, _busyUntil[i] - now);
                    _busyUntil[i] = float.MaxValue;
                }
                else
                {
                    _busyUntil[i] = now + _pausedLeft[i];
                }
            }
        }
    }
}
