using System;
using UnityEngine;

namespace Emberglide.Core
{
    /// <summary>
    /// On-device performance readout for the Phase 2 sign-off (GDD 12): "holds the selected
    /// frame rate flying at max speed across the island".
    ///
    /// Average fps is the wrong number to judge that on — a build that averages 60 while
    /// hitching to 20 every few seconds feels broken. The 1% low is what players actually
    /// notice, so it is reported alongside the worst single frame in the window.
    ///
    /// Ships in device builds on purpose; it is the only way to read these numbers without a
    /// tethered profiler. Remove at Phase 7.
    /// </summary>
    public sealed class PerformanceHud : MonoBehaviour
    {
        private const int kSampleCount = 600;

        [SerializeField] private bool _visible = true;
        [Tooltip("Seconds of warm-up ignored after load, so shader compilation does not pollute the numbers.")]
        [SerializeField] private float _warmupSeconds = 3f;

        private readonly float[] _frameTimes = new float[kSampleCount];
        private readonly float[] _sorted = new float[kSampleCount];

        private int _writeIndex;
        private int _filled;
        private float _elapsed;
        private float _worstFrameMs;

        private GUIStyle _style;

        private void Update()
        {
            // Evaluate warm-up against the time BEFORE this frame. Otherwise the very frame
            // that crosses the threshold gets recorded — and on a cold start that frame is
            // the multi-second shader-compilation hitch, which then dominates "worst".
            bool warm = _elapsed >= _warmupSeconds;
            _elapsed += Time.unscaledDeltaTime;

            if (!warm)
            {
                return;
            }

            float ms = Time.unscaledDeltaTime * 1000f;
            _frameTimes[_writeIndex] = ms;
            _writeIndex = (_writeIndex + 1) % kSampleCount;
            _filled = Mathf.Min(_filled + 1, kSampleCount);
            _worstFrameMs = Mathf.Max(_worstFrameMs, ms);
        }

        private void OnGUI()
        {
            if (!_visible || _filled < 10)
            {
                return;
            }

            _style ??= new GUIStyle(GUI.skin.label)
            {
                fontSize = 15,
                normal = { textColor = Color.white }
            };

            Array.Copy(_frameTimes, _sorted, _filled);
            Array.Sort(_sorted, 0, _filled);

            float total = 0f;
            for (int i = 0; i < _filled; i++)
            {
                total += _sorted[i];
            }

            float meanMs = total / _filled;
            // Sorted ascending, so the slowest 1% sits at the top of the array.
            float onePercentLowMs = _sorted[Mathf.Min(_filled - 1, Mathf.FloorToInt(_filled * 0.99f))];

            float width = 330f;
            GUILayout.BeginArea(new Rect(Screen.width - width - 16f, 16f, width, 220f));
            GUILayout.Label($"PERF   target {Application.targetFrameRate} fps / {PerformanceSettings.Quality}", _style);
            GUILayout.Label($"  mean      {1000f / meanMs:0} fps   ({meanMs:0.0} ms)", _style);
            GUILayout.Label($"  1% low    {1000f / onePercentLowMs:0} fps   ({onePercentLowMs:0.0} ms)", _style);
            GUILayout.Label($"  worst     {1000f / _worstFrameMs:0} fps   ({_worstFrameMs:0.0} ms)", _style);
            GUILayout.Label($"  samples   {_filled}", _style);
            GUILayout.Label($"  mono heap {GC.GetTotalMemory(false) / (1024f * 1024f):0.0} MB", _style);
#if ENABLE_PROFILER
            GUILayout.Label($"  total     {UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / (1024f * 1024f):0} MB", _style);
#else
            GUILayout.Label("  total     (development build only)", _style);
#endif
            GUILayout.EndArea();
        }

        /// <summary>Clears the window. Call before a measured run so warm-up hitches are excluded.</summary>
        public void ResetSamples()
        {
            _writeIndex = 0;
            _filled = 0;
            _worstFrameMs = 0f;
            _elapsed = 0f;
        }
    }
}
