using UnityEngine;

namespace BuppaFes.UI.Menus
{
    /// <summary>What a quality level means in renderer terms.</summary>
    public struct QualityPreset
    {
        /// <summary>MSAA samples (1 = off, 2, 4).</summary>
        public int Msaa;
        /// <summary>URP render scale (fraction of the screen's pixels the 3D view is drawn at).</summary>
        public float RenderScale;
    }

    /// <summary>
    /// Low / medium / high in terms of MSAA and render scale. The 3D view is the GPU cost (the M2
    /// arena measured ~6 ms of floor fill and ~4.6 ms of MSAA at 3200×1800), so the presets cap
    /// the number of pixels drawn instead of using fixed scales: on a 1080p screen medium is full
    /// resolution, on a Retina screen it is drawn at about 1080p and scaled up. The UI is always
    /// drawn at full resolution.
    /// </summary>
    public static class QualityPresets
    {
        /// <summary>Medium draws at most this many pixels (1920×1080).</summary>
        public const float MediumPixelBudget = 1920f * 1080f;
        /// <summary>Low draws at most this many pixels (about 1333×750).</summary>
        public const float LowPixelBudget = 1_000_000f;
        public const float LowMaxScale = 0.75f;
        public const float MinScale = 0.4f;

        /// <summary>Above this many pixels (2560×1440) or at Retina density the default is medium.</summary>
        public const float HighResPixels = 2560f * 1440f;
        public const float HighDpi = 160f;

        public static QualityPreset For(GraphicsQuality quality, int screenWidth, int screenHeight)
        {
            float pixels = Mathf.Max(1f, (float)screenWidth * screenHeight);
            switch (quality)
            {
                case GraphicsQuality.Low:
                    return new QualityPreset { Msaa = 1, RenderScale = Scale(LowPixelBudget, pixels, LowMaxScale) };
                case GraphicsQuality.Medium:
                    return new QualityPreset { Msaa = 2, RenderScale = Scale(MediumPixelBudget, pixels, 1f) };
                default:
                    return new QualityPreset { Msaa = 4, RenderScale = 1f };
            }
        }

        /// <summary>The quality a first-time player gets: medium on Retina / 4K-class screens, high otherwise.</summary>
        public static GraphicsQuality DefaultFor(int screenWidth, int screenHeight, float dpi)
        {
            float pixels = (float)screenWidth * screenHeight;
            return pixels > HighResPixels || dpi >= HighDpi ? GraphicsQuality.Medium : GraphicsQuality.High;
        }

        static float Scale(float budget, float pixels, float max)
        {
            float s = Mathf.Sqrt(budget / pixels);
            // Round to 5 % steps so a window resize by a few pixels doesn't rebuild the targets.
            s = Mathf.Round(s * 20f) / 20f;
            return Mathf.Clamp(s, MinScale, max);
        }
    }
}
