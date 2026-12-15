using System;
using UnityEngine;

namespace BuppaFes.Feedback
{
    [Serializable]
    public sealed class SfxGroup
    {
        public AudioClip[] Clips = Array.Empty<AudioClip>();
        [Range(0f, 1f)] public float Volume = 1f;
        public Vector2 Pitch = new Vector2(0.95f, 1.05f);
        [Tooltip("Minimum real seconds between two plays of this group.")]
        public float MinInterval = 0.02f;
        [Tooltip("Max simultaneous voices for this group.")]
        public int MaxVoices = 4;
        [Range(0f, 1f)] public float SpatialBlend;

        [NonSerialized] public float LastPlayTime = -10f;
        [NonSerialized] public int LastClip = -1;
    }

    /// <summary>
    /// Pooled one-shot audio with per-group voice limits and rate limits, so a hundred
    /// simultaneous explosions stay loud and clear instead of clipping into noise.
    /// </summary>
    public sealed class SfxPlayer : MonoBehaviour
    {
        [SerializeField] int voices = 32;

        [Header("Groups")]
        public SfxGroup Shot = new SfxGroup { Volume = 0.55f, Pitch = new Vector2(0.94f, 1.06f), MinInterval = 0.03f, MaxVoices = 4 };
        public SfxGroup Hit = new SfxGroup { Volume = 0.5f, Pitch = new Vector2(0.9f, 1.15f), MinInterval = 0.025f, MaxVoices = 4 };
        public SfxGroup Explode = new SfxGroup { Volume = 0.8f, Pitch = new Vector2(0.85f, 1.15f), MinInterval = 0.04f, MaxVoices = 6, SpatialBlend = 0.5f };
        public SfxGroup KillPop = new SfxGroup { Volume = 0.42f, Pitch = new Vector2(1f, 1f), MinInterval = 0.04f, MaxVoices = 4 };
        public SfxGroup Shell = new SfxGroup { Volume = 0.16f, Pitch = new Vector2(0.9f, 1.2f), MinInterval = 0.05f, MaxVoices = 3 };
        public SfxGroup Hurt = new SfxGroup { Volume = 0.8f, Pitch = new Vector2(0.95f, 1.05f), MinInterval = 0.1f, MaxVoices = 2 };
        public SfxGroup WaveStart = new SfxGroup { Volume = 0.6f, Pitch = new Vector2(1f, 1f), MinInterval = 0.5f, MaxVoices = 1 };
        public SfxGroup GameOver = new SfxGroup { Volume = 0.8f, Pitch = new Vector2(1f, 1f), MinInterval = 1f, MaxVoices = 1 };

        [Header("Kill streak pitch")]
        [Tooltip("Kills within this many seconds of each other raise the kill 'pop' pitch.")]
        [SerializeField] float streakWindow = 0.7f;
        [SerializeField] int streakMaxSteps = 12;

        AudioSource[] _sources;
        SfxGroup[] _owner;
        float[] _busyUntil;
        readonly float[] _pendingShells = new float[16];
        int _pendingShellCount;
        int _streak;
        float _lastKillTime = -10f;

        // Major pentatonic steps in semitones: rising streaks always sound "festive".
        static readonly int[] Pentatonic = { 0, 2, 4, 7, 9, 12, 14, 16, 19, 21, 24, 26, 28 };

        void Awake()
        {
            _sources = new AudioSource[voices];
            _owner = new SfxGroup[voices];
            _busyUntil = new float[voices];
            for (int i = 0; i < voices; i++)
            {
                var go = new GameObject($"Voice{i}");
                go.transform.SetParent(transform, false);
                AudioSource src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.rolloffMode = AudioRolloffMode.Linear;
                src.minDistance = 4f;
                src.maxDistance = 70f;
                src.dopplerLevel = 0f;
                _sources[i] = src;
            }
        }

        void Update()
        {
            float now = Time.unscaledTime;
            for (int i = _pendingShellCount - 1; i >= 0; i--)
            {
                if (_pendingShells[i] > now) continue;
                Play(Shell, null);
                _pendingShells[i] = _pendingShells[--_pendingShellCount];
            }
        }

        public void PlayShot() => Play(Shot, null);
        public void PlayHit(Vector3 at) => Play(Hit, at);
        /// <summary>Casing clink, delayed so it lands after the shot like a real casing hitting the floor.</summary>
        public void PlayShellDelayed(float delay)
        {
            if (_pendingShellCount >= _pendingShells.Length) return;
            _pendingShells[_pendingShellCount++] = Time.unscaledTime + delay;
        }
        public void PlayHurt() => Play(Hurt, null);
        public void PlayWaveStart() => Play(WaveStart, null);
        public void PlayGameOver() => Play(GameOver, null);

        public void PlayKill(Vector3 at)
        {
            Play(Explode, at);

            float now = Time.unscaledTime;
            _streak = now - _lastKillTime <= streakWindow ? Mathf.Min(_streak + 1, streakMaxSteps) : 0;
            _lastKillTime = now;
            int semis = Pentatonic[Mathf.Min(_streak, Pentatonic.Length - 1)];
            Play(KillPop, null, Mathf.Pow(2f, semis / 12f));
        }

        /// <returns>True if a voice was started.</returns>
        public bool Play(SfxGroup group, Vector3? position, float pitchMultiplier = 1f)
        {
            if (group == null || group.Clips == null || group.Clips.Length == 0) return false;

            float now = Time.unscaledTime;
            if (now - group.LastPlayTime < group.MinInterval) return false;

            int playing = 0;
            int oldestOwned = -1;
            for (int i = 0; i < _sources.Length; i++)
            {
                if (_owner[i] != group || _busyUntil[i] <= now) continue;
                playing++;
                if (oldestOwned < 0 || _busyUntil[i] < _busyUntil[oldestOwned]) oldestOwned = i;
            }

            int voice;
            if (playing >= group.MaxVoices) voice = oldestOwned; // steal our own oldest voice
            else voice = FindFreeVoice(now);
            if (voice < 0) return false;

            int clipIndex = PickClip(group);
            AudioClip clip = group.Clips[clipIndex];
            if (clip == null) return false;

            AudioSource src = _sources[voice];
            float pitch = UnityEngine.Random.Range(group.Pitch.x, group.Pitch.y) * pitchMultiplier;
            src.Stop();
            src.clip = clip;
            src.volume = group.Volume;
            src.pitch = pitch;
            src.spatialBlend = position.HasValue ? group.SpatialBlend : 0f;
            if (position.HasValue) src.transform.position = position.Value;
            src.Play();

            _owner[voice] = group;
            _busyUntil[voice] = now + clip.length / Mathf.Max(0.05f, pitch);
            group.LastPlayTime = now;
            group.LastClip = clipIndex;
            return true;
        }

        int FindFreeVoice(float now)
        {
            int oldest = -1;
            for (int i = 0; i < _sources.Length; i++)
            {
                if (_busyUntil[i] <= now) return i;
                if (oldest < 0 || _busyUntil[i] < _busyUntil[oldest]) oldest = i;
            }
            return oldest;
        }

        static int PickClip(SfxGroup group)
        {
            int n = group.Clips.Length;
            if (n == 1) return 0;
            // Avoid repeating the same variation twice in a row.
            int pick = UnityEngine.Random.Range(0, n - 1);
            if (pick >= group.LastClip && group.LastClip >= 0) pick++;
            return Mathf.Clamp(pick, 0, n - 1);
        }
    }
}
