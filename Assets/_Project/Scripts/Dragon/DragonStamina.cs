using UnityEngine;

namespace Emberglide.Dragon
{
    /// <summary>
    /// Flap stamina (GDD 5.1). Regenerates while gliding, fills instantly in a thermal
    /// or on a perch. A plain C# class rather than a MonoBehaviour — it is state, not
    /// a scene object.
    /// </summary>
    public sealed class DragonStamina
    {
        private float _current;
        private float _max;

        /// <summary>
        /// Fraction of max stamina that must be regenerated before a depleted dragon may
        /// flap again. Hysteresis on the latch below: with a plain threshold the state
        /// machine flickered Flap-&gt;Glide-&gt;Flap every alternate physics tick (a single
        /// regen tick lifted _current over 0.01), and the climb/sink delta between the two
        /// states read as a rapid up-down vibration at speed.
        ///
        /// PUBLIC because the HUD draws a marker here and labels it "you can flap again at
        /// this point". Held privately it was duplicated as a second literal in StaminaHud
        /// across an assembly boundary, where retuning one silently made the other lie.
        /// </summary>
        public const float RecoverRatio = 0.25f;

        private bool _exhausted;

        public DragonStamina(float max)
        {
            _max = Mathf.Max(1f, max);
            _current = _max;
            _exhausted = false;
        }

        public float Current => _current;
        public float Max => _max;
        public float Normalised => _current / _max;

        /// <summary>Latched exhaustion: true from the moment the bar empties until it recovers past <see cref="RecoverRatio"/>.</summary>
        public bool IsExhausted => _exhausted;

        public void SetMax(float max, bool keepRatio = true)
        {
            float ratio = keepRatio ? Normalised : 1f;
            _max = Mathf.Max(1f, max);
            _current = _max * ratio;
            _exhausted = false;
        }

        /// <summary>Returns false if the latch is set (depleted) or the bar is otherwise dry.</summary>
        public bool TrySpend(float amountPerSecond, float deltaTime)
        {
            if (_exhausted)
            {
                return false;
            }

            _current = Mathf.Max(0f, _current - (amountPerSecond * deltaTime));
            if (_current <= 0.01f)
            {
                _exhausted = true;
            }

            return true;
        }

        public void Regenerate(float amountPerSecond, float deltaTime)
        {
            _current = Mathf.Min(_max, _current + (amountPerSecond * deltaTime));
            if (_current >= _max * RecoverRatio)
            {
                _exhausted = false;
            }
        }

        public void Refill()
        {
            _current = _max;
            _exhausted = false;
        }
    }
}
