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

        public DragonStamina(float max)
        {
            _max = Mathf.Max(1f, max);
            _current = _max;
        }

        public float Current => _current;
        public float Max => _max;
        public float Normalised => _current / _max;
        public bool IsExhausted => _current <= 0.01f;

        public void SetMax(float max, bool keepRatio = true)
        {
            float ratio = keepRatio ? Normalised : 1f;
            _max = Mathf.Max(1f, max);
            _current = _max * ratio;
        }

        /// <summary>Returns false if there was nothing left to spend.</summary>
        public bool TrySpend(float amountPerSecond, float deltaTime)
        {
            if (IsExhausted)
            {
                return false;
            }

            _current = Mathf.Max(0f, _current - (amountPerSecond * deltaTime));
            return true;
        }

        public void Regenerate(float amountPerSecond, float deltaTime)
        {
            _current = Mathf.Min(_max, _current + (amountPerSecond * deltaTime));
        }

        public void Refill()
        {
            _current = _max;
        }
    }
}
