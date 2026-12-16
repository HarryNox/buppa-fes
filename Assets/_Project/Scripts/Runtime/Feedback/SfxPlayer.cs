using System;
using BuppaFes.Core;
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

    /// <summary>How big a blast sounds.</summary>
    public enum BlastSize
    {
        Small,
        Big,
        Huge,
    }

    /// <summary>
    /// Pooled one-shot audio with per-group voice limits and rate limits, so a hundred
    /// simultaneous explosions stay loud and clear instead of clipping into noise.
    /// Group volumes are set from the mix measurement in docs/m3-review.md
    /// (<c>python3 Tools/Audio/mix_check.py --render</c>): the densest scenes peak under −1 dBTP and
    /// the music sits 4–7 LU under the effects in a fight.
    /// </summary>
    public sealed class SfxPlayer : MonoBehaviour
    {
        [SerializeField] int voices = 32;

        [Header("Groups")]
        public SfxGroup Shot = new SfxGroup { Volume = 0.55f, Pitch = new Vector2(0.94f, 1.06f), MinInterval = 0.03f, MaxVoices = 4 };
        public SfxGroup Hit = new SfxGroup { Volume = 0.5f, Pitch = new Vector2(0.9f, 1.15f), MinInterval = 0.025f, MaxVoices = 4 };
        [Tooltip("Hits on the big robots (deka, boss).")]
        public SfxGroup HitHeavy = new SfxGroup { Volume = 0.5f, Pitch = new Vector2(0.92f, 1.08f), MinInterval = 0.05f, MaxVoices = 3 };
        [Tooltip("A small robot (zako, dash) blowing up.")]
        public SfxGroup Explode = new SfxGroup { Volume = 0.3f, Pitch = new Vector2(0.9f, 1.1f), MinInterval = 0.04f, MaxVoices = 6, SpatialBlend = 0.5f };
        [Tooltip("Deka kills and blasts, the boss's slam.")]
        public SfxGroup ExplodeBig = new SfxGroup { Volume = 0.3f, Pitch = new Vector2(0.92f, 1.08f), MinInterval = 0.06f, MaxVoices = 4, SpatialBlend = 0.4f };
        [Tooltip("The boss landing and falling apart.")]
        public SfxGroup ExplodeHuge = new SfxGroup { Volume = 0.4f, Pitch = new Vector2(0.95f, 1.05f), MinInterval = 0.1f, MaxVoices = 3, SpatialBlend = 0.3f };
        [Tooltip("Scrap rattling down after a kill.")]
        public SfxGroup Debris = new SfxGroup { Volume = 0.35f, Pitch = new Vector2(0.9f, 1.1f), MinInterval = 0.09f, MaxVoices = 3, SpatialBlend = 0.5f };
        public SfxGroup Shell = new SfxGroup { Volume = 0.16f, Pitch = new Vector2(0.9f, 1.2f), MinInterval = 0.05f, MaxVoices = 3 };
        public SfxGroup Hurt = new SfxGroup { Volume = 0.8f, Pitch = new Vector2(0.95f, 1.05f), MinInterval = 0.1f, MaxVoices = 2 };
        public SfxGroup WaveStart = new SfxGroup { Volume = 0.7f, Pitch = new Vector2(1f, 1f), MinInterval = 0.5f, MaxVoices = 1 };
        public SfxGroup BossAppear = new SfxGroup { Volume = 0.7f, Pitch = new Vector2(1f, 1f), MinInterval = 1f, MaxVoices = 1 };
        public SfxGroup GameOver = new SfxGroup { Volume = 0.8f, Pitch = new Vector2(1f, 1f), MinInterval = 1f, MaxVoices = 1 };
        public SfxGroup Jump = new SfxGroup { Volume = 0.8f, Pitch = new Vector2(0.96f, 1.04f), MinInterval = 0.15f, MaxVoices = 1 };
        public SfxGroup Land = new SfxGroup { Volume = 0.6f, Pitch = new Vector2(0.95f, 1.05f), MinInterval = 0.15f, MaxVoices = 1 };
        public SfxGroup Footstep = new SfxGroup { Volume = 0.6f, Pitch = new Vector2(0.92f, 1.08f), MinInterval = 0.12f, MaxVoices = 2 };

        [Header("Low health")]
        [Tooltip("Heartbeat loop under the low-health vignette.")]
        public AudioClip LowHealthLoop;
        [Range(0f, 1f)] public float LowHealthVolume = 1f;
        [Tooltip("Health fraction below which the heartbeat fades in (full at 0).")]
        [SerializeField] float lowHealthBelow = 0.3f;

        [Header("Footsteps")]
        [Tooltip("Metres walked on the ground between two footsteps.")]
        [SerializeField] float strideLength = 2.3f;
        [Tooltip("Landing speed (m/s) below which no landing thud plays (stepping off a kerb).")]
        [SerializeField] float minLandSpeed = 4f;

        AudioSource[] _sources;
        SfxGroup[] _owner;
        float[] _busyUntil;
        readonly float[] _pendingShells = new float[16];
        int _pendingShellCount;
        AudioSource _lowHealth;
        float _lowHealthLevel;
        float _stride;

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

            if (LowHealthLoop != null)
            {
                _lowHealth = gameObject.AddComponent<AudioSource>();
                _lowHealth.playOnAwake = false;
                _lowHealth.loop = true;
                _lowHealth.clip = LowHealthLoop;
                _lowHealth.volume = 0f;
                _lowHealth.spatialBlend = 0f;
                _lowHealth.priority = 32;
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
            UpdateLowHealth();
            UpdateFootsteps();
        }

        void UpdateFootsteps()
        {
            Game game = Game.Instance;
            if (game == null || game.State != GameState.Playing || game.PlayerController == null) return;
            if (!game.PlayerController.IsGrounded) return;
            Vector3 v = game.PlayerController.Velocity;
            AddStride(new Vector2(v.x, v.z).magnitude * Time.deltaTime);
        }

        /// <summary>Heartbeat that fades in as health drops below <see cref="lowHealthBelow"/>; silent once dead.</summary>
        void UpdateLowHealth()
        {
            if (_lowHealth == null) return;
            Game game = Game.Instance;
            float target = 0f;
            if (game != null && game.State == GameState.Playing && game.PlayerHealth != null && !game.PlayerHealth.IsDead)
                target = LowHealthLevel(game.PlayerHealth.Current / Mathf.Max(1f, game.PlayerHealth.Max), lowHealthBelow);
            _lowHealthLevel = Mathf.MoveTowards(_lowHealthLevel, target, Time.unscaledDeltaTime * 2f);
            _lowHealth.volume = _lowHealthLevel * LowHealthVolume;
            if (_lowHealthLevel > 0f && !_lowHealth.isPlaying) _lowHealth.Play();
            else if (_lowHealthLevel <= 0f && _lowHealth.isPlaying) _lowHealth.Stop();
        }

        /// <summary>0 at or above <paramref name="below"/> of full health, rising to 1 at 0 (at least 0.4 once it starts).</summary>
        public static float LowHealthLevel(float health01, float below)
        {
            if (below <= 0f || health01 >= below) return 0f;
            return Mathf.Lerp(0.4f, 1f, 1f - Mathf.Clamp01(health01 / below));
        }

        /// <summary>The heartbeat's current loudness (0..1 before the group volume), for tests.</summary>
        public float LowHealthLevelNow => _lowHealthLevel;

        public void PlayShot() => Play(Shot, null);
        public void PlayHit(Vector3 at, bool heavy = false) => Play(heavy ? HitHeavy : Hit, at);
        /// <summary>Casing clink, delayed so it lands after the shot like a real casing hitting the floor.</summary>
        public void PlayShellDelayed(float delay)
        {
            if (_pendingShellCount >= _pendingShells.Length) return;
            _pendingShells[_pendingShellCount++] = Time.unscaledTime + delay;
        }
        public void PlayHurt() => Play(Hurt, null);
        public void PlayWaveStart() => Play(WaveStart, null);
        public void PlayBossAppear() => Play(BossAppear, null);
        public void PlayGameOver() => Play(GameOver, null);
        public void PlayJump() => Play(Jump, null);

        public void PlayLand(float impactSpeed)
        {
            if (impactSpeed >= minLandSpeed) Play(Land, null);
        }

        /// <summary>Distance walked on the ground this frame; a footstep every <see cref="strideLength"/> metres.</summary>
        public void AddStride(float metres)
        {
            _stride += metres;
            if (_stride < strideLength) return;
            _stride -= strideLength;
            Play(Footstep, null);
        }

        /// <summary>A robot destroyed: a blast sized to the robot, with scrap rattling after it.</summary>
        public void PlayKill(Vector3 at, BlastSize size = BlastSize.Small)
        {
            switch (size)
            {
                case BlastSize.Huge: Play(ExplodeHuge, at); break;
                case BlastSize.Big: Play(ExplodeBig, at); break;
                default: Play(Explode, at); break;
            }
            Play(Debris, at);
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
