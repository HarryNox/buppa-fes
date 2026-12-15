using UnityEngine;

namespace BuppaFes.UI.Menus
{
    /// <summary>
    /// The three menu sounds (cursor, select, back). One 2D source that keeps playing while the
    /// game's audio is paused, and follows the effects volume (the listener volume).
    /// </summary>
    public sealed class MenuSounds : MonoBehaviour
    {
        [SerializeField] AudioClip cursor;
        [SerializeField] AudioClip select;
        [SerializeField] AudioClip back;
        [SerializeField, Range(0f, 1f)] float volume = 0.7f;

        AudioSource _source;
        float _lastCursor = -1f;

        void Awake()
        {
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.ignoreListenerPause = true;
            _source.priority = 8;
            _source.bypassReverbZones = true;
            _source.dopplerLevel = 0f;
        }

        public void Cursor()
        {
            // Holding a direction repeats fast; don't machine-gun the tick.
            float now = Time.unscaledTime;
            if (now - _lastCursor < 0.05f) return;
            _lastCursor = now;
            Play(cursor, 0.55f);
        }

        public void Select() => Play(select, 1f);
        public void Back() => Play(back, 0.9f);

        void Play(AudioClip clip, float scale)
        {
            if (clip != null && _source != null) _source.PlayOneShot(clip, volume * scale);
        }
    }
}
