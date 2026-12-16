using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using BuppaFes.Core;
using BuppaFes.Enemies;
using BuppaFes.UI.Menus;
using UnityEngine;
using UnityEngine.Scripting;

namespace BuppaFes.Diagnostics
{
    /// <summary>
    /// Performance bench for player builds; nothing is created otherwise (and never in the Editor).
    /// <para>WebGL: only when the page URL carries <c>?bench</c> (e.g. <c>index.html?bench&amp;fps</c>).
    /// The page drives it with <c>unityInstance.SendMessage("WebBench", method, arg)</c>:</para>
    /// <list type="bullet">
    /// <item><c>Horde "150"</c>: keep at least that many robots alive (topped up in a ring around the
    /// arena, every kind mixed in, boss included) and keep the player alive, so a full-load scene can be measured for as long as needed.
    /// <c>"0"</c> stops.</item>
    /// <item><c>Quality "Low" | "Medium" | "High"</c>: same as picking it in the settings menu.</item>
    /// </list>
    /// <para>Desktop: only when started with <c>-bench</c>. It then starts a run by itself and keeps
    /// <c>-bench-horde N</c> robots alive (default 150); <c>-bench-quality Low|Medium|High</c>,
    /// <c>-bench-shot file.png</c> (taken after <c>-bench-shot-after</c> seconds of play, default 8)
    /// and <c>-bench-quit-after S</c> make an unattended check of a built player. The shot is rendered
    /// offscreen (main camera plus the HUD), so it works while the window is hidden or the screen is
    /// locked, when macOS stops drawing the window:
    /// <c>BuppaFes.app/Contents/MacOS/BuppaFes -bench -bench-shot /tmp/a.png -bench-quit-after 15</c>.</para>
    /// Once a second it logs <c>[WebBench] alive=… fps=… worst=…ms quality=… scale=… msaa=…</c>
    /// to the browser console, and <c>[WebBench] state=…</c> as soon as the game state changes.
    /// </summary>
    public sealed class WebBench : MonoBehaviour
    {
        const string ObjectName = "WebBench";

        int _horde;
        GameState _lastState = (GameState)(-1);
        float _windowStart;
        int _frames;
        float _worst;

        // Desktop (-bench) only.
        int _autoHorde;
        string _shotPath;
        float _shotAfter = 8f, _quitAfter = -1f, _playingSince = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (Application.isEditor) return;
            string[] args = Environment.GetCommandLineArgs();
            bool web = Application.platform == RuntimePlatform.WebGLPlayer &&
                       Regex.IsMatch(Application.absoluteURL ?? "", @"[?&]bench\b");
            bool desktop = Application.platform != RuntimePlatform.WebGLPlayer && Array.IndexOf(args, "-bench") >= 0;
            if (!web && !desktop) return;
            var go = new GameObject(ObjectName);
            DontDestroyOnLoad(go);
            WebBench bench = go.AddComponent<WebBench>();
            if (desktop)
            {
                bench._autoHorde = int.TryParse(Arg(args, "-bench-horde"), out int n) ? n : 150;
                bench._shotPath = Arg(args, "-bench-shot");
                if (float.TryParse(Arg(args, "-bench-shot-after"), out float after)) bench._shotAfter = after;
                if (float.TryParse(Arg(args, "-bench-quit-after"), out float quit)) bench._quitAfter = quit;
                string quality = Arg(args, "-bench-quality");
                if (quality != null) bench.Quality(quality);
            }
            Debug.Log("[WebBench] ready");
        }

        /// <summary>
        /// Points the main camera, HUD included, at a texture for a couple of ordinary frames (so URP
        /// draws it the usual way, post-processing and all) and saves the result as PNG.
        /// </summary>
        internal static System.Collections.IEnumerator CaptureOffscreen(string path)
        {
            Camera cam = Camera.main;
            if (cam == null) yield break;
            int w = Screen.width, h = Screen.height;
            // URP sizes its intermediate buffers from the target: an 8-bit target would mean no HDR,
            // so bloom and tone mapping would not look like the real window.
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.DefaultHDR, RenderTextureReadWrite.Linear);
            // Overlay canvases aren't drawn by a camera; hand them to this one for the shot.
            var moved = new List<Canvas>();
            foreach (Canvas c in FindObjectsByType<Canvas>())
            {
                if (!c.isRootCanvas || c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                c.renderMode = RenderMode.ScreenSpaceCamera;
                c.worldCamera = cam;
                c.planeDistance = cam.nearClipPlane + 0.05f;
                moved.Add(c);
            }
            RenderTexture previous = cam.targetTexture;
            cam.targetTexture = rt;
            yield return null;
            yield return null;

            var hdr = new Texture2D(w, h, TextureFormat.RGBAHalf, false, true);
            RenderTexture active = RenderTexture.active;
            RenderTexture.active = rt;
            hdr.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            RenderTexture.active = active;
            Color[] px = hdr.GetPixels();
            for (int i = 0; i < px.Length; i++) px[i] = px[i].gamma; // linear -> sRGB, as the screen shows it
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.SetPixels(px);
            tex.Apply();
            Destroy(hdr);
            cam.targetTexture = previous;
            foreach (Canvas c in moved) c.renderMode = RenderMode.ScreenSpaceOverlay;
            rt.Release();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Destroy(tex);
            Destroy(rt);
            Debug.Log($"[WebBench] screenshot {path}");
        }

        /// <summary>
        /// Keeps <see cref="_horde"/> robots alive in the same mix a late wave brings: one boss,
        /// a tenth drum tanks, a fifth chargers, the rest grunts.
        /// </summary>
        void TopUpHorde(Game game)
        {
            EnemySwarm swarm = game.Enemies.Swarm;
            if (swarm.CountOf(EnemyKind.Boss) == 0) game.Waves.LaunchBoss();
            TopUp(game, swarm, EnemyKind.Deka, _horde / 10);
            TopUp(game, swarm, EnemyKind.Dash, _horde / 5);
            int missing = _horde - game.Enemies.AliveCount;
            if (missing > 0) game.Waves.SpawnBurst(missing, EnemyKind.Zako);
        }

        static void TopUp(Game game, EnemySwarm swarm, EnemyKind kind, int target)
        {
            int missing = target - swarm.CountOf(kind);
            if (missing > 0) game.Waves.SpawnBurst(missing, kind);
        }

        static string Arg(string[] args, string name)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        [Preserve]
        public void Horde(string count)
        {
            int.TryParse(count, out _horde);
            Debug.Log($"[WebBench] horde={_horde}");
        }

        [Preserve]
        public void Quality(string name)
        {
            if (System.Enum.TryParse(name, true, out GraphicsQuality q)) SettingsApplier.Settings.SetQuality(q);
            Debug.Log($"[WebBench] quality={SettingsApplier.Settings.Quality}");
        }

        void Update()
        {
            Game game = Game.Instance;
            if (_autoHorde > 0 && game != null && game.State == GameState.Ready)
            {
                game.BeginPlay();
                _horde = _autoHorde;
                _autoHorde = 0;
            }
            if (game != null && game.State == GameState.Playing && _playingSince < 0f) _playingSince = Time.unscaledTime;
            if (_playingSince >= 0f)
            {
                float played = Time.unscaledTime - _playingSince;
                if (_shotPath != null && played >= _shotAfter)
                {
                    StartCoroutine(CaptureOffscreen(_shotPath));
                    _shotPath = null;
                }
                if (_quitAfter > 0f && played >= _quitAfter) Application.Quit();
            }
            if (_horde > 0 && game != null && game.State == GameState.Playing)
            {
                TopUpHorde(game);
                game.PlayerHealth.Health.Heal(game.PlayerHealth.Max);
            }

            if (game != null && game.State != _lastState)
            {
                _lastState = game.State;
                Debug.Log($"[WebBench] state={_lastState} lock={CursorLock.IsLocked}");
            }

            float dt = Time.unscaledDeltaTime;
            _frames++;
            if (dt > _worst) _worst = dt;
            float now = Time.unscaledTime;
            if (now - _windowStart < 1f) return;
            QualityPreset preset = SettingsApplier.CurrentPreset;
            Debug.Log($"[WebBench] alive={(game != null ? game.Enemies.AliveCount : 0)} " +
                      $"fps={_frames / (now - _windowStart):0.0} worst={_worst * 1000f:0.0}ms " +
                      $"state={(game != null ? game.State.ToString() : "-")} lock={CursorLock.IsLocked} " +
                      $"quality={SettingsApplier.Settings.Quality} scale={SettingsApplier.ActiveRenderScale:0.00} " +
                      $"msaa={SettingsApplier.ActiveMsaa} screen={Screen.width}x{Screen.height} preset={preset.RenderScale:0.00}");
            _windowStart = now;
            _frames = 0;
            _worst = 0f;
        }
    }
}
