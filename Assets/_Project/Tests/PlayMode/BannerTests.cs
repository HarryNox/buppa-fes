using System.Collections;
using System.Collections.Generic;
using BuppaFes.Combat;
using BuppaFes.Core;
using BuppaFes.Enemies;
using BuppaFes.Festival;
using BuppaFes.Scoring;
using BuppaFes.UI;
using BuppaFes.Waves;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BuppaFes.Tests
{
    /// <summary>
    /// The headlines in the middle of the screen against the real Game scene. In M3 QA four of them
    /// sat on top of each other (fever, wave clear, the bomb's kill count, a combo milestone) and
    /// "フィーバー！" ran off both sides of the screen. Here the bomb, its fever, a wave clear, a
    /// combo milestone and the boss warning all land within a second, as they do in play.
    /// </summary>
    public class BannerTests
    {
        sealed class MemoryStorage : IScoreStorage
        {
            readonly Dictionary<string, int> _values = new Dictionary<string, int>();
            public bool HasKey(string key) => _values.ContainsKey(key);
            public int GetInt(string key, int fallback) => _values.TryGetValue(key, out int v) ? v : fallback;
            public void SetInt(string key, int value) => _values[key] = value;
            public void Save() { }
        }

        /// <summary>A headline is "big" at this many canvas units and up (the small line is 72).</summary>
        const float BigFont = 90f;

        Game _game;
        FestivalDirector _director;
        EnemySystem _enemies;
        CenterBanners _banners;

        readonly List<string> _bigSeen = new List<string>();
        readonly List<string> _smallSeen = new List<string>();
        int _mostBigAtOnce;
        string _crowdest = "";
        float _widestOverflow = float.MinValue;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            FestivalDirector.StorageOverride = new MemoryStorage();
            SceneManager.LoadScene("Game");
            yield return null;
            yield return null;
            _game = Game.Instance;
            _director = FestivalDirector.Instance;
            _enemies = _game.Enemies;
            _banners = CenterBanners.Instance;
            Assert.IsNotNull(_banners, "the Game scene has the headline layer");
            _bigSeen.Clear();
            _smallSeen.Clear();
            _mostBigAtOnce = 0;
            _widestOverflow = float.MinValue;
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            FestivalDirector.StorageOverride = null;
        }

        [UnityTest]
        public IEnumerator EverythingAtOnceShowsOneBigHeadlineThatFitsTheScreen()
        {
            yield return Crowd(null);

            Assert.LessOrEqual(_mostBigAtOnce, 1, "never more than one big headline; at worst: " + _crowdest);
            Assert.LessOrEqual(_widestOverflow, 0f, "the big line always fits inside the screen");
            CollectionAssert.Contains(_bigSeen, "フィーバー！！", "fever is announced big");
            CollectionAssert.Contains(_bigSeen, "！！ボス襲来！！", "the boss warning wins the big line");
            CollectionAssert.Contains(_smallSeen, "ウェーブクリア！", "wave clear during fever is said small");
            // The milestone is the least of the five: it may go on the small line or be dropped, never big.
            Assert.IsFalse(_bigSeen.Exists(s => s.EndsWith(" コンボ！")), "the milestone never takes the big line");
        }

        [UnityTest]
        public IEnumerator HeadlinesAreClearedAtGameOver()
        {
            _game.BeginPlay();
            yield return null;
            _banners.WaveClear("ウェーブクリア！");
            _banners.Fever("フィーバー！！");
            yield return null;
            _game.PlayerHealth.Health.TakeDamage(9999f);
            yield return null;
            yield return null;
            Assert.IsFalse(_banners.Queue.Big.Active);
            Assert.IsFalse(_banners.Queue.Small.Active);
            Assert.AreEqual(0f, _banners.BigGroup.alpha);
        }

        /// <summary>Screenshots of the same moment at 16:9 and 4:3 (docs/screenshots/banners_*.png).</summary>
        [UnityTest, Explicit, Category("QA")]
        public IEnumerator EverythingAtOnceScreenshots()
        {
            yield return Crowd(Shots);
        }

        IEnumerator Shots(string moment)
        {
            yield return Shot($"banners_{moment}_16x9", 1600, 900);
            yield return Shot($"banners_{moment}_4x3", 1200, 900);
        }

        // ------------------------------------------------------------------ the pile-up

        /// <summary>
        /// Bomb → its fever → wave clear → a combo milestone → the boss warning within a second,
        /// watching the screen for three seconds after. <paramref name="shots"/> is called at the
        /// interesting moments.
        /// </summary>
        IEnumerator Crowd(System.Func<string, IEnumerator> shots)
        {
            _game.BeginPlay();
            _game.Waves.Stop();
            _enemies.ClearAll();
            _game.PlayerController.enabled = false;
            _game.PlayerController.Warp(Vector3.zero, 0f);
            SwarmSettings s = _enemies.Swarm.Settings;
            s.Zako.MoveSpeed = 0f;
            s.SpeedJitter = 0f;
            _enemies.Swarm.Settings = s;
            // The title's logo fades out as the run starts: begin once the middle of the screen is clear.
            float clear = Time.realtimeSinceStartup + 5f;
            do
            {
                yield return null;
                _mostBigAtOnce = 0;
                _bigSeen.Clear();
                Watch();
            } while (_mostBigAtOnce > 0 && Time.realtimeSinceStartup < clear);
            Assert.AreEqual(0, _mostBigAtOnce, "the title has gone");

            // The bomb, with enough in the arena for its kills to earn a fever.
            Assert.AreEqual(120, _game.Waves.SpawnBurst(120));
            _director.Meter.FillGauge();
            Assert.IsTrue(_director.TryBomb());
            float end = Time.realtimeSinceStartup + 10f;
            while (!_director.Meter.IsFever && Time.realtimeSinceStartup < end)
            {
                Watch();
                yield return null;
            }
            Assert.IsTrue(_director.Meter.IsFever, "the bomb's kills earn a fever");
            float start = Time.realtimeSinceStartup;

            // Wave clear, right after.
            yield return Watching(0.15f);
            ClearAWave();

            // A combo milestone.
            yield return Watching(0.2f);
            int milestone = -1;
            System.Action<int, int> onMilestone = (c, t) => milestone = c;
            _director.Meter.Milestone += onMilestone;
            for (int i = 0; i < 80 && milestone < 0; i++) KillOne(i % 10 - 5f, 14f + i % 3);
            _director.Meter.Milestone -= onMilestone;
            Assert.Greater(milestone, 0, "a combo milestone");
            yield return Watching(0.15f);
            if (shots != null) yield return shots("fever");

            // The boss.
            yield return Watching(0.2f);
            Assert.GreaterOrEqual(_game.Waves.LaunchBoss(), 0);
            if (shots == null) Assert.Less(Time.realtimeSinceStartup - start, 1.2f, "all of it within about a second"); // taking pictures takes time
            yield return Watching(0.15f);
            if (shots != null) yield return shots("boss");

            yield return Watching(3f);
        }

        void ClearAWave()
        {
            WaveDirector waves = _game.Waves.Director;
            bool cleared = false;
            System.Action<int> onCleared = w => cleared = true;
            _game.Waves.WaveCleared += onCleared;
            waves.Start();
            for (int i = 0; i < 200 && !cleared; i++)
            {
                waves.Tick(10f, 0);
                while (waves.SpawnedThisWave > waves.KilledThisWave) waves.NotifyKilled();
            }
            waves.Stop();
            _enemies.ClearAll();
            _game.Waves.WaveCleared -= onCleared;
            Assert.IsTrue(cleared, "a wave cleared");
        }

        void KillOne(float x, float z)
        {
            int id = _enemies.Spawn(new Vector3(x, 0f, z), 0, 0, puff: false);
            Assert.GreaterOrEqual(id, 0);
            _enemies.ApplyHit(id, 9999f, Vector3.zero, new Vector3(x, 1f, z), Vector3.back);
        }

        IEnumerator Watching(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            do
            {
                yield return null;
                Watch();
            } while (Time.realtimeSinceStartup < end);
        }

        /// <summary>
        /// Counts the big words in the middle of the screen as the player sees them: every visible
        /// text in the scene drawn at headline size, not only the ones CenterBanners owns.
        /// </summary>
        void Watch()
        {
            int big = 0;
            string names = "";
            foreach (Text t in Object.FindObjectsByType<Text>())
            {
                if (!t.isActiveAndEnabled || string.IsNullOrEmpty(t.text) || t.text.Length < 3) continue;
                if (t.canvas == null || !t.canvas.enabled || !t.canvas.rootCanvas.enabled || VisibleAlpha(t) < 0.05f) continue;
                var root = (RectTransform)t.canvas.rootCanvas.transform;
                float scale = t.rectTransform.lossyScale.x / root.lossyScale.x;
                if (t.fontSize * scale < BigFont) continue;
                // The middle of the screen (the combo counter on the right is not a headline).
                if (Mathf.Abs(root.InverseTransformPoint(t.rectTransform.position).x) > root.rect.width * 0.25f) continue;
                big++;
                names += t.text + " (" + Mathf.RoundToInt(t.fontSize * scale) + ") ";
                if (!_bigSeen.Contains(t.text)) _bigSeen.Add(t.text);
            }
            if (big > _mostBigAtOnce) _crowdest = names;
            _mostBigAtOnce = Mathf.Max(_mostBigAtOnce, big);

            if (_banners.Queue.Small.Active && _banners.SmallGroup.alpha > 0.05f && !_smallSeen.Contains(_banners.SmallText.text))
                _smallSeen.Add(_banners.SmallText.text);
            if (_banners.Queue.Big.Active)
            {
                Text bigText = _banners.BigText;
                float screen = ((RectTransform)bigText.canvas.rootCanvas.transform).rect.width;
                float drawn = bigText.preferredWidth * _banners.BigScale;
                _widestOverflow = Mathf.Max(_widestOverflow, drawn - screen);
            }
        }

        static float VisibleAlpha(Graphic g)
        {
            float a = g.color.a;
            foreach (CanvasGroup group in g.GetComponentsInParent<CanvasGroup>())
            {
                a *= group.alpha;
                if (group.ignoreParentGroups) break;
            }
            return a;
        }

        IEnumerator Shot(string name, int width, int height)
        {
            System.Type capture = System.Type.GetType("BuppaFes.Editor.AspectCapture, BuppaFes.Editor");
            if (capture == null) yield break;
            float step = Time.captureDeltaTime;
            Time.captureDeltaTime = 0f;
            float scale = Time.timeScale;
            capture.GetMethod("Capture").Invoke(null, new object[] { $"docs/screenshots/{name}.png", width, height });
            var busy = capture.GetProperty("Busy");
            float end = Time.realtimeSinceStartup + 5f;
            while ((bool)busy.GetValue(null) && Time.realtimeSinceStartup < end)
            {
                Watch();
                yield return null;
            }
            Time.captureDeltaTime = step;
            Time.timeScale = scale;
        }
    }
}
