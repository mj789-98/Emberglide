using UnityEngine;

namespace Emberglide.Core
{
    /// <summary>
    /// Applies the GDD 4.1 frame rate and quality policy. Both values are user-selectable
    /// and independent; on first launch they are defaulted from a crude device tier probe.
    /// </summary>
    public static class PerformanceSettings
    {
        private const string kFrameRateKey = "emberglide.framerate";
        private const string kQualityKey = "emberglide.quality";

        public static FrameRateOption FrameRate { get; private set; } = FrameRateOption.Thirty;
        public static QualityTier Quality { get; private set; } = QualityTier.Medium;

        /// <summary>
        /// Reads the stored preferences (or probes the device on first launch) and applies them.
        /// Runs before the first scene loads so cold-start never spends a frame at the wrong rate.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Initialise()
        {
            DetectDefaults(out FrameRateOption defaultRate, out QualityTier defaultQuality);

            FrameRate = (FrameRateOption)PlayerPrefs.GetInt(kFrameRateKey, (int)defaultRate);
            Quality = (QualityTier)PlayerPrefs.GetInt(kQualityKey, (int)defaultQuality);

            Apply();
        }

        public static void SetFrameRate(FrameRateOption option)
        {
            FrameRate = option;
            PlayerPrefs.SetInt(kFrameRateKey, (int)option);
            Apply();
        }

        public static void SetQuality(QualityTier tier)
        {
            Quality = tier;
            PlayerPrefs.SetInt(kQualityKey, (int)tier);
            Apply();
        }

        private static void Apply()
        {
            // GDD 11.1: vSync off, target rate driven explicitly in code.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = (int)FrameRate;

            int levels = QualitySettings.names.Length;
            if (levels > 0)
            {
                int index = Mathf.Clamp((int)Quality, 0, levels - 1);
                QualitySettings.SetQualityLevel(index, applyExpensiveChanges: true);
            }
        }

        /// <summary>
        /// Crude device tier probe. Deliberately conservative: the cost of guessing too high
        /// is a throttling phone and a one-star review, the cost of guessing too low is a
        /// settings toggle the player can find.
        /// </summary>
        private static void DetectDefaults(out FrameRateOption rate, out QualityTier quality)
        {
#if UNITY_EDITOR || UNITY_STANDALONE
            // Flight feel is tuned at 60 in the editor (GDD 4.1).
            rate = FrameRateOption.Sixty;
            quality = QualityTier.High;
#else
            int memoryMb = SystemInfo.systemMemorySize;
            int cores = SystemInfo.processorCount;

            if (memoryMb >= 7000 && cores >= 8)
            {
                rate = FrameRateOption.Sixty;
                quality = QualityTier.High;
            }
            else if (memoryMb >= 5000 && cores >= 6)
            {
                rate = FrameRateOption.Thirty;
                quality = QualityTier.Medium;
            }
            else
            {
                rate = FrameRateOption.Thirty;
                quality = QualityTier.Low;
            }
#endif
        }
    }
}
