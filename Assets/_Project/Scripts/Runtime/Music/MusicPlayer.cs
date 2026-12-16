using System;
using UnityEngine;

namespace BuppaFes.Music
{
    public enum MusicCue
    {
        None,
        Title,
        Battle,
        Fever,
        Boss,
        Result,
    }

    [Serializable]
    public sealed class MusicTrack
    {
        public AudioClip Clip;
        public float Bpm = 120f;
        public int BeatsPerBar = 4;
        [Range(0f, 1f)] public float Volume = 1f;
    }

    /// <summary>Where a tempo switch landed, for logs and tests.</summary>
    public struct MusicSwitchReport
    {
        public MusicCue From;
        public MusicCue To;
        /// <summary>DSP time the new track starts (and the old one starts fading).</summary>
        public double Dsp;
        public long FromSample;
        public long ToSample;
        public double FromBeatPhase;
        public double ToBeatPhase;
        public long FromBeat;
        public long ToBeat;
    }

    /// <summary>
    /// Background music on two decks. Every start is scheduled on the audio clock
    /// (<see cref="AudioSource.PlayScheduled"/>) so position is known to the sample:
    /// <see cref="SwitchInTempo"/> swaps battle ⇄ fever on the next beat at the same bar, and
    /// <see cref="Play"/> crossfades any cue from its start (the result theme plays after a game
    /// over; the title screen plays the title cue). Music runs on the audio clock, so hit-stop and
    /// slow-mo never bend it. <see cref="SetPaused"/> stops it for the pause menu and shifts the
    /// timeline by the paused time so beat positions and scheduled fades stay correct.
    /// The decks ignore <see cref="AudioListener.volume"/> and <see cref="AudioListener.pause"/>
    /// (those carry the effects volume and the effects pause); <see cref="SettingsVolume"/> is the
    /// player's music level.
    /// </summary>
    public sealed class MusicPlayer : MonoBehaviour
    {
        [Header("Tracks")]
        [SerializeField] MusicTrack title = new MusicTrack();
        [SerializeField] MusicTrack battle = new MusicTrack { Bpm = 150f };
        [SerializeField] MusicTrack fever = new MusicTrack { Bpm = 168f };
        [SerializeField] MusicTrack boss = new MusicTrack { Bpm = 140f };
        [SerializeField] MusicTrack result = new MusicTrack { Bpm = 100f };

        [Header("Mix")]
        [Range(0f, 1f)] public float MasterVolume = 0.6f;
        [Tooltip("Every start is scheduled this far ahead so the audio thread never misses it.")]
        [SerializeField] float scheduleLead = 0.1f;
        [Tooltip("Old track fade after a tempo switch (seconds).")]
        [SerializeField] float switchFade = 0.15f;
        [Tooltip("Crossfade between unrelated cues (seconds).")]
        [SerializeField] float crossFade = 0.8f;
        [SerializeField] float duckSpeed = 3f;

        /// <summary>The player's music volume from the settings (master × BGM), 0..1.</summary>
        [NonSerialized] public float SettingsVolume = 1f;

        sealed class Deck
        {
            public AudioSource Source;
            public MusicCue Cue;
            public MusicTrack Track;
            public TrackTiming Timing;
            public double StartDsp;
            public long StartSample;
            public double FadeFrom = double.MaxValue;
            public double FadeTo = double.MaxValue;
            public float GainFrom = 1f;
            public float GainTo = 1f;
            public bool StopAfterFade;
            public float Gain = 1f;
        }

        Deck _a;
        Deck _b;
        Deck _current;
        float _duck = 1f;
        float _duckTarget = 1f;
        long _lastBeat = -1;
        bool _paused;
        double _pausedAt;

        public MusicCue Current => _current != null ? _current.Cue : MusicCue.None;
        public MusicSwitchReport LastSwitch { get; private set; }
        public int SwitchCount { get; private set; }
        public bool IsPaused => _paused;

        /// <summary>A beat of the current track has started (index within the loop).</summary>
        public event Action<long> Beat;

        public MusicTrack TrackFor(MusicCue cue) => cue switch
        {
            MusicCue.Title => title,
            MusicCue.Battle => battle,
            MusicCue.Fever => fever,
            MusicCue.Boss => boss,
            MusicCue.Result => result,
            _ => null,
        };

        void Awake()
        {
            _a = CreateDeck("DeckA");
            _b = CreateDeck("DeckB");
            // Battle and fever must be ready the instant fever starts.
            Preload(battle);
            Preload(fever);
        }

        Deck CreateDeck(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            AudioSource src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = true;
            src.spatialBlend = 0f;
            src.priority = 0;
            src.bypassReverbZones = true;
            src.dopplerLevel = 0f;
            src.ignoreListenerVolume = true; // the listener volume is the effects volume
            src.ignoreListenerPause = true;  // paused here, with the timeline shifted
            return new Deck { Source = src };
        }

        static void Preload(MusicTrack t)
        {
            if (t != null && t.Clip != null && t.Clip.loadState == AudioDataLoadState.Unloaded) t.Clip.LoadAudioData();
        }

        // ------------------------------------------------------------------ control

        /// <summary>
        /// Start <paramref name="cue"/> from its top, crossfading out whatever plays now. With a
        /// <paramref name="delay"/> the old track starts fading at once (over
        /// <paramref name="fadeOut"/> seconds, or the fade-in / crossfade time when negative) and the
        /// new one comes in after the delay, e.g. the result theme after the game-over sting.
        /// </summary>
        public void Play(MusicCue cue, float fadeIn = 0f, float delay = 0f, float fadeOut = -1f)
        {
            if (_current != null && _current.Cue == cue) return;
            MusicTrack track = TrackFor(cue);
            if (track == null || track.Clip == null)
            {
                Stop(crossFade);
                return;
            }
            Preload(track);

            double now = AudioSettings.dspTime;
            double start = now + scheduleLead + Mathf.Max(0f, delay);
            Deck next = Other(_current);
            StartDeck(next, cue, track, start, 0);
            if (fadeIn > 0f) SetFade(next, start, fadeIn, 0f, 1f, false);
            if (_current != null)
            {
                float outTime = fadeOut >= 0f ? fadeOut : (fadeIn > 0f ? fadeIn : crossFade);
                SetFade(_current, delay > 0f ? now : start, outTime, _current.Gain, 0f, true);
            }
            _current = next;
        }

        /// <summary>
        /// Switch to another arrangement of the playing song on the next beat, at the same bar
        /// position (battle ⇄ fever). Falls back to <see cref="Play"/> when the two loops differ in
        /// length or nothing is playing.
        /// </summary>
        public void SwitchInTempo(MusicCue cue)
        {
            if (_current != null && _current.Cue == cue) return;
            MusicTrack track = TrackFor(cue);
            if (_current == null || track == null || track.Clip == null)
            {
                Play(cue);
                return;
            }

            TrackTiming to = Timing(track);
            if (!BeatSync.Compatible(_current.Timing, to))
            {
                Play(cue);
                return;
            }

            double now = AudioSettings.dspTime;
            TrackTiming from = _current.Timing;
            long pos = UnwrappedPosition(_current, now);
            long lead = (long)Math.Ceiling(scheduleLead * from.SampleRate);
            long boundary = BeatSync.NextBeat(pos, from, lead);
            double switchDsp = now + (boundary - pos) / (double)from.SampleRate;
            if (switchDsp < _current.StartDsp) switchDsp = _current.StartDsp; // not even started yet
            long fromSample = BeatSync.Wrap(boundary, from.LoopSamples);
            long toSample = BeatSync.MapPosition(fromSample, from, to);

            Deck next = Other(_current);
            StartDeck(next, cue, track, switchDsp, toSample);
            SetFade(_current, switchDsp, switchFade, _current.Gain, 0f, true);

            LastSwitch = new MusicSwitchReport
            {
                From = _current.Cue,
                To = cue,
                Dsp = switchDsp,
                FromSample = fromSample,
                ToSample = toSample,
                FromBeatPhase = BeatSync.BeatPhase(fromSample, from),
                ToBeatPhase = BeatSync.BeatPhase(toSample, to),
                FromBeat = BeatSync.BeatIndex(fromSample, from),
                ToBeat = BeatSync.BeatIndex(toSample, to),
            };
            SwitchCount++;
            _current = next;
        }

        /// <summary>Fade everything out.</summary>
        public void Stop(float fade = 0.5f)
        {
            double now = AudioSettings.dspTime;
            if (_a.Cue != MusicCue.None) SetFade(_a, now, Mathf.Max(0.01f, fade), _a.Gain, 0f, true);
            if (_b.Cue != MusicCue.None) SetFade(_b, now, Mathf.Max(0.01f, fade), _b.Gain, 0f, true);
            _current = null;
        }

        /// <summary>
        /// Stop the music where it is (pause menu) or carry on from the same sample. The scheduled
        /// timeline (start times, fades, a cue waiting to start) moves by the paused time.
        /// </summary>
        public void SetPaused(bool paused)
        {
            if (paused == _paused) return;
            _paused = paused;
            double now = AudioSettings.dspTime;
            if (paused)
            {
                _pausedAt = now;
                if (_a.Cue != MusicCue.None) _a.Source.Pause();
                if (_b.Cue != MusicCue.None) _b.Source.Pause();
                return;
            }
            double shift = now - _pausedAt;
            ResumeDeck(_a, shift);
            ResumeDeck(_b, shift);
        }

        void ResumeDeck(Deck d, double shift)
        {
            if (d.Cue == MusicCue.None) return;
            bool waiting = d.StartDsp > _pausedAt; // scheduled but not yet audible when paused
            d.StartDsp += shift;
            if (d.FadeFrom != double.MaxValue)
            {
                d.FadeFrom += shift;
                d.FadeTo += shift;
            }
            if (waiting)
            {
                d.Source.Stop();
                d.Source.timeSamples = (int)BeatSync.Wrap(d.StartSample, d.Track.Clip.samples);
                d.Source.PlayScheduled(d.StartDsp);
            }
            else d.Source.UnPause();
            if (d.StopAfterFade) d.Source.SetScheduledEndTime(d.FadeTo + 0.05);
        }

        /// <summary>Lower the music (1 = full) while paused or under a big blast.</summary>
        public void Duck(float level) => _duckTarget = Mathf.Clamp01(level);

        /// <summary>The level <see cref="Duck"/> is easing towards (1 = not ducked).</summary>
        public float DuckTarget => _duckTarget;

        /// <summary>Drop to <paramref name="level"/> at once; it eases back when <see cref="Duck"/> goes to 1.</summary>
        public void DuckNow(float level)
        {
            _duck = Mathf.Min(_duck, Mathf.Clamp01(level));
        }

        // ------------------------------------------------------------------ position

        /// <summary>Sample position of the current track right now (0 when silent).</summary>
        public long PositionSamples => _current != null ? BeatSync.Wrap(UnwrappedPosition(_current, AudioSettings.dspTime), _current.Timing.LoopSamples) : 0;

        /// <summary>0 on the beat → 1 just before the next (for visual pulses).</summary>
        public float BeatPhase01 => _current != null && AudioSettings.dspTime >= _current.StartDsp
            ? (float)BeatSync.BeatPhase(PositionSamples, _current.Timing)
            : 0f;

        /// <summary>How far the playing source's reported position is from the scheduled timeline (ms).
        /// The source updates once per audio buffer, so a few tens of ms are normal jitter; a beat
        /// slip would show as hundreds.</summary>
        public double MeasureDriftMs()
        {
            if (_current == null || _current.Source.clip == null) return 0.0;
            double now = AudioSettings.dspTime;
            if (now < _current.StartDsp) return 0.0;
            long expected = BeatSync.Wrap(UnwrappedPosition(_current, now), _current.Timing.LoopSamples);
            long actual = _current.Source.timeSamples;
            long diff = actual - expected;
            long loop = _current.Timing.LoopSamples;
            if (diff > loop / 2) diff -= loop;
            else if (diff < -loop / 2) diff += loop;
            return diff * 1000.0 / _current.Timing.SampleRate;
        }

        public bool IsSourcePlaying => _current != null && _current.Source.isPlaying;

        static long UnwrappedPosition(Deck d, double dsp)
        {
            if (dsp <= d.StartDsp) return d.StartSample;
            return d.StartSample + (long)Math.Round((dsp - d.StartDsp) * d.Timing.SampleRate);
        }

        // ------------------------------------------------------------------ decks

        Deck Other(Deck d) => d == _a ? _b : _a;

        static TrackTiming Timing(MusicTrack t) =>
            new TrackTiming(t.Clip.frequency, t.Bpm, t.BeatsPerBar, t.Clip.samples);

        void StartDeck(Deck d, MusicCue cue, MusicTrack track, double dsp, long sample)
        {
            AudioSource src = d.Source;
            src.Stop();
            src.clip = track.Clip;
            src.timeSamples = (int)BeatSync.Wrap(sample, track.Clip.samples);
            d.Cue = cue;
            d.Track = track;
            d.Timing = Timing(track);
            d.StartDsp = dsp;
            d.StartSample = sample;
            d.Gain = 1f;
            d.GainFrom = d.GainTo = 1f;
            d.FadeFrom = d.FadeTo = double.MaxValue;
            d.StopAfterFade = false;
            src.volume = Volume(d);
            src.PlayScheduled(dsp);
        }

        static void SetFade(Deck d, double from, float seconds, float gainFrom, float gainTo, bool stop)
        {
            d.FadeFrom = from;
            d.FadeTo = from + Math.Max(0.01, seconds);
            d.GainFrom = gainFrom;
            d.GainTo = gainTo;
            d.StopAfterFade = stop;
            if (stop) d.Source.SetScheduledEndTime(d.FadeTo + 0.05);
            else d.Gain = gainFrom; // a fade-in starts silent
        }

        float Volume(Deck d) => d.Track == null ? 0f : d.Track.Volume * MasterVolume * SettingsVolume * d.Gain * _duck;

        void Update()
        {
            if (_paused) return; // the timeline is frozen; fades and beats resume with it
            float dt = Time.unscaledDeltaTime;
            _duck = Mathf.MoveTowards(_duck, _duckTarget, dt * duckSpeed);
            double now = AudioSettings.dspTime;
            UpdateDeck(_a, now);
            UpdateDeck(_b, now);

            if (_current != null && now >= _current.StartDsp)
            {
                long beat = BeatSync.BeatIndex(PositionSamples, _current.Timing);
                if (beat != _lastBeat)
                {
                    _lastBeat = beat;
                    Beat?.Invoke(beat);
                }
            }
        }

        void UpdateDeck(Deck d, double now)
        {
            if (d.Cue == MusicCue.None) return;
            if (now >= d.FadeFrom)
            {
                double k = Math.Min(1.0, (now - d.FadeFrom) / (d.FadeTo - d.FadeFrom));
                d.Gain = Mathf.Lerp(d.GainFrom, d.GainTo, (float)k);
                if (k >= 1.0)
                {
                    d.FadeFrom = d.FadeTo = double.MaxValue;
                    if (d.StopAfterFade)
                    {
                        d.Source.Stop();
                        d.Cue = MusicCue.None;
                        d.Track = null;
                        return;
                    }
                }
            }
            d.Source.volume = Volume(d);
        }
    }
}
