using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace BuppaFes.Editor
{
    /// <summary>
    /// Play-mode screenshot at an exact resolution, HUD included, laid out for that resolution.
    /// The Game view of a batch-mode editor cannot be resized, and capturing the camera with the
    /// overlay UI drawn on top lays the UI out for the editor's screen and then stretches it. Here the
    /// overlay canvases are moved, for a few frames, onto a UI-only camera that renders into a
    /// render texture of the requested size, so every CanvasScaler sees that size. Everything is put
    /// back afterwards.
    /// Call from a script eval while playing: <c>BuppaFes.Editor.AspectCapture.Capture("docs/x.png", 1024, 768)</c>,
    /// then wait until <see cref="Busy"/> is false (a few frames).
    /// </summary>
    public static class AspectCapture
    {
        sealed class Saved
        {
            public Canvas Canvas;
            public RenderMode Mode;
            public Camera Camera;
            public float Plane;
            public int Layer;
        }

        static readonly List<Saved> s_saved = new List<Saved>();
        static Camera s_uiCamera;
        static RenderTexture s_target;
        static string s_path;
        static int s_frames;

        public static bool Busy => s_uiCamera != null;
        public static string LastResult { get; private set; } = "";

        public static string Capture(string path, int width, int height)
        {
            if (!EditorApplication.isPlaying) return "not playing";
            if (Busy) return "busy";

            s_path = path;
            s_target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "AspectCapture" };

            var go = new GameObject("AspectCaptureUiCamera") { hideFlags = HideFlags.DontSave };
            s_uiCamera = go.AddComponent<Camera>();
            s_uiCamera.clearFlags = CameraClearFlags.SolidColor;
            s_uiCamera.backgroundColor = new Color(0f, 0f, 0f, 0f); // composited over the world below
            s_uiCamera.cullingMask = 1 << 5; // UI
            s_uiCamera.orthographic = true;
            s_uiCamera.nearClipPlane = 0.1f;
            s_uiCamera.farClipPlane = 50f;
            s_uiCamera.depth = 100f;
            s_uiCamera.targetTexture = s_target;
            UniversalAdditionalCameraData data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            data.renderShadows = false;

            s_saved.Clear();
            foreach (Canvas c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include))
            {
                if (!c.isRootCanvas || c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                s_saved.Add(new Saved { Canvas = c, Mode = c.renderMode, Camera = c.worldCamera, Plane = c.planeDistance, Layer = c.gameObject.layer });
                c.gameObject.layer = 5; // the capture camera only sees UI (the game HUD's root is on Default)
                c.renderMode = RenderMode.ScreenSpaceCamera;
                c.worldCamera = s_uiCamera;
                c.planeDistance = 10f;
            }

            s_frames = 0;
            EditorApplication.update += Tick;
            LastResult = "pending";
            return $"capturing {width}x{height} -> {path} ({s_saved.Count} canvases)";
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying)
            {
                Finish("play mode ended");
                return;
            }
            // Let the canvases and their scalers lay out for the new size first.
            if (++s_frames < 4) return;

            foreach (Saved s in s_saved)
            {
                if (s.Canvas == null) continue;
                foreach (CanvasScaler scaler in s.Canvas.GetComponents<CanvasScaler>())
                    typeof(CanvasScaler).GetMethod("Handle", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(scaler, null);
            }
            Canvas.ForceUpdateCanvases();

            Camera main = Camera.main;
            if (main == null)
            {
                Finish("no main camera");
                return;
            }

            // The world into its own target; the UI (transparent background) is laid over it.
            var world = new RenderTexture(s_target.width, s_target.height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture oldTarget = main.targetTexture;
            main.targetTexture = world;
            main.Render();
            main.targetTexture = oldTarget;
            s_uiCamera.Render();

            Texture2D tex = Read(world, TextureFormat.RGB24);
            Texture2D ui = Read(s_target, TextureFormat.RGBA32);
            Color32[] w = tex.GetPixels32();
            Color32[] u = ui.GetPixels32();
            for (int i = 0; i < w.Length; i++)
            {
                // UI/Default blends premultiplied (One, OneMinusSrcAlpha), so the UI target holds
                // premultiplied colour and coverage in alpha.
                int inv = 255 - u[i].a;
                w[i] = new Color32((byte)Mathf.Min(255, u[i].r + w[i].r * inv / 255), (byte)Mathf.Min(255, u[i].g + w[i].g * inv / 255),
                    (byte)Mathf.Min(255, u[i].b + w[i].b * inv / 255), 255);
            }
            tex.SetPixels32(w);
            tex.Apply();
            string dir = Path.GetDirectoryName(s_path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllBytes(s_path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(ui);
            world.Release();
            Object.DestroyImmediate(world);
            Finish("saved " + s_path);
        }

        static Texture2D Read(RenderTexture rt, TextureFormat format)
        {
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, format, false, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            return tex;
        }

        static void Finish(string result)
        {
            EditorApplication.update -= Tick;
            foreach (Saved s in s_saved)
            {
                if (s.Canvas == null) continue;
                s.Canvas.renderMode = s.Mode;
                s.Canvas.worldCamera = s.Camera;
                s.Canvas.planeDistance = s.Plane;
                s.Canvas.gameObject.layer = s.Layer;
            }
            s_saved.Clear();
            if (s_uiCamera != null) Object.DestroyImmediate(s_uiCamera.gameObject);
            s_uiCamera = null;
            if (s_target != null)
            {
                s_target.Release();
                Object.DestroyImmediate(s_target);
            }
            s_target = null;
            LastResult = result;
        }
    }
}
