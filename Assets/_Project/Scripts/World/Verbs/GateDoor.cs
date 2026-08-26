using UnityEngine;

namespace Emberglide.World.Verbs
{
    /// <summary>
    /// A slab that slides open when something tells it to — the gate a brazier opens, the
    /// causeway a Storm pylon raises (GDD 5.5). Deliberately the dumbest possible mechanism:
    /// Phase 3 needs the verbs to visibly change the world, not an animation system.
    /// </summary>
    public sealed class GateDoor : MonoBehaviour
    {
        [Tooltip("Local-space movement from closed to fully open.")]
        [SerializeField] private Vector3 _openOffset = new Vector3(0f, 6f, 0f);
        [SerializeField] private float _secondsToOpen = 2f;

        private Vector3 _closedPosition;
        private float _progress;
        private bool _opening;

        public bool IsOpen => _progress >= 1f;

        private void Awake()
        {
            _closedPosition = transform.localPosition;
        }

        public void Open()
        {
            _opening = true;
        }

        public void Close()
        {
            _opening = false;
        }

        private void Update()
        {
            float target = _opening ? 1f : 0f;
            if (Mathf.Approximately(_progress, target))
            {
                return;
            }

            _progress = Mathf.MoveTowards(_progress, target, Time.deltaTime / Mathf.Max(0.01f, _secondsToOpen));
            transform.localPosition = _closedPosition + (_openOffset * Mathf.SmoothStep(0f, 1f, _progress));
        }
    }
}
