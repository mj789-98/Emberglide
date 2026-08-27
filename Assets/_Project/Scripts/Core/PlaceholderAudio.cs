using UnityEngine;

namespace Emberglide.Core
{
    /// <summary>
    /// Synthesised placeholder sounds, generated at runtime.
    ///
    /// GDD 12.3 records that the Phase 3 verb gate cannot honestly be judged in silence -- the
    /// criterion is "at least three DISTINCT uses" per verb, and distinctness is a judgement
    /// made with a controller in hand. A roar you cannot hear is hard to call distinct from
    /// anything.
    ///
    /// Generated rather than sourced on purpose. Phase 7 owns real audio (GDD 4.2 sets a
    /// quality bar these do not meet and are not trying to), so anything bought or downloaded
    /// now is work thrown away twice: once choosing it, once replacing it. Synthesis costs
    /// nothing, adds no download weight, and is unmistakably placeholder -- which is the point.
    /// Nobody will ship these by accident.
    /// </summary>
    public static class PlaceholderAudio
    {
        private const int kSampleRate = 44100;

        /// <summary>
        /// A roar: descending growl with a noisy edge, so it reads as a creature rather than a
        /// sine tone. Deliberately unmusical.
        /// </summary>
        public static AudioClip Roar()
        {
            return Build("PlaceholderRoar", 1.1f, (t, duration) =>
            {
                float progress = t / duration;

                // Pitch falls across the roar, which is most of what makes a sound read as big.
                float frequency = Mathf.Lerp(180f, 70f, progress);
                float tone = Mathf.Sin(t * frequency * Mathf.PI * 2f);

                // A second voice a fifth up thickens it without turning it into a chord.
                tone += 0.4f * Mathf.Sin(t * frequency * 1.5f * Mathf.PI * 2f);

                float grit = (Random.value - 0.5f) * 0.5f;
                float envelope = Mathf.Sin(Mathf.Clamp01(progress) * Mathf.PI);

                return (tone + grit) * envelope * 0.35f;
            });
        }

        /// <summary>A flame loop: filtered noise with a slow flutter. Loops seamlessly.</summary>
        public static AudioClip Flame()
        {
            float smoothed = 0f;

            AudioClip clip = Build("PlaceholderFlame", 1f, (t, duration) =>
            {
                // One-pole low pass over white noise gives a roar-of-fire rather than a hiss.
                smoothed = Mathf.Lerp(smoothed, Random.value - 0.5f, 0.22f);

                float flutter = 0.7f + (0.3f * Mathf.Sin(t * 7f * Mathf.PI * 2f));

                // Fade the seam so the loop point is not a click.
                float progress = t / duration;
                float seam = Mathf.Min(1f, Mathf.Min(progress, 1f - progress) * 40f);

                return smoothed * flutter * seam * 0.6f;
            });

            clip.name = "PlaceholderFlame";
            return clip;
        }

        /// <summary>A short thud, for grabbing and for impacts.</summary>
        public static AudioClip Thud()
        {
            return Build("PlaceholderThud", 0.18f, (t, duration) =>
            {
                float progress = t / duration;
                float tone = Mathf.Sin(t * Mathf.Lerp(120f, 55f, progress) * Mathf.PI * 2f);
                float envelope = Mathf.Exp(-progress * 9f);
                return (tone + ((Random.value - 0.5f) * 0.6f)) * envelope * 0.5f;
            });
        }

        /// <summary>A soft airy beat, for a wingbeat cue.</summary>
        public static AudioClip WingBeat()
        {
            float smoothed = 0f;

            return Build("PlaceholderWingBeat", 0.32f, (t, duration) =>
            {
                smoothed = Mathf.Lerp(smoothed, Random.value - 0.5f, 0.35f);
                float progress = t / duration;

                // Swells then falls, like air being moved rather than something being struck.
                float envelope = Mathf.Sin(Mathf.Clamp01(progress) * Mathf.PI);
                envelope *= envelope;

                return smoothed * envelope * 0.5f;
            });
        }

        /// <summary>A rising chime, for a discovery.</summary>
        public static AudioClip Chime()
        {
            return Build("PlaceholderChime", 0.5f, (t, duration) =>
            {
                float progress = t / duration;
                float frequency = Mathf.Lerp(520f, 900f, progress);
                float tone = Mathf.Sin(t * frequency * Mathf.PI * 2f);
                return tone * Mathf.Exp(-progress * 4f) * 0.3f;
            });
        }

        /// <summary>Fills a mono clip from a per-sample function of (time, duration).</summary>
        private static AudioClip Build(string name, float seconds, System.Func<float, float, float> sample)
        {
            int count = Mathf.Max(1, Mathf.RoundToInt(seconds * kSampleRate));
            var data = new float[count];

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)kSampleRate;
                data[i] = Mathf.Clamp(sample(t, seconds), -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(name, count, 1, kSampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
