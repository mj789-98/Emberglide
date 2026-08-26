using UnityEngine;

namespace Emberglide.World.Verbs
{
    /// <summary>
    /// Grey-box wiring glue: "when this verb lands, change the world like so."
    ///
    /// The real authoring surface is the UnityEvent on each source component, which is what
    /// Phase 5 will use to hand-build the island. This exists because the Phase 3 gate
    /// sandbox is generated from an editor script, and persistent UnityEvent listeners are
    /// painful to author from code while a serialized object reference is trivial. One relay
    /// with a handful of nullable slots is a smaller cost than a reflection helper.
    /// </summary>
    public sealed class VerbLink : MonoBehaviour
    {
        [Header("Source — whichever one is set")]
        [SerializeField] private Burnable _burnable;
        [SerializeField] private DropTarget _dropTarget;
        [SerializeField] private RoarWake _roarWake;

        [Header("Effect")]
        [SerializeField] private GateDoor _openGate;
        [SerializeField] private GameObject[] _activate;
        [SerializeField] private GameObject[] _deactivate;
        [Tooltip("Becomes findable by the roar's echo hint once this fires — a secret behind a wall should not be detectable through it.")]
        [SerializeField] private Discoverable _revealToEcho;

        private void OnEnable()
        {
            if (_burnable != null)
            {
                _burnable.Lit += OnBurnableLit;
            }

            if (_dropTarget != null)
            {
                _dropTarget.Delivered += OnDelivered;
            }

            if (_roarWake != null)
            {
                _roarWake.Woken += OnWoken;
            }
        }

        private void OnDisable()
        {
            if (_burnable != null)
            {
                _burnable.Lit -= OnBurnableLit;
            }

            if (_dropTarget != null)
            {
                _dropTarget.Delivered -= OnDelivered;
            }

            if (_roarWake != null)
            {
                _roarWake.Woken -= OnWoken;
            }
        }

        private void OnBurnableLit(Burnable _) => Fire();

        private void OnDelivered(Carryable _) => Fire();

        private void OnWoken(RoarWake _) => Fire();

        public void Fire()
        {
            if (_openGate != null)
            {
                _openGate.Open();
            }

            SetAll(_activate, true);
            SetAll(_deactivate, false);

            if (_revealToEcho != null)
            {
                _revealToEcho.MakeHintable();
            }
        }

        private static void SetAll(GameObject[] targets, bool active)
        {
            if (targets == null)
            {
                return;
            }

            foreach (GameObject target in targets)
            {
                if (target != null)
                {
                    target.SetActive(active);
                }
            }
        }

#if UNITY_EDITOR
        /// <summary>Editor-only wiring entry point, used by the Phase 3 sandbox builder.</summary>
        public void EditorWire(Burnable burnable, DropTarget dropTarget, RoarWake roarWake,
            GateDoor openGate, GameObject[] activate, GameObject[] deactivate, Discoverable revealToEcho)
        {
            _burnable = burnable;
            _dropTarget = dropTarget;
            _roarWake = roarWake;
            _openGate = openGate;
            _activate = activate;
            _deactivate = deactivate;
            _revealToEcho = revealToEcho;
            UnityEditor.EditorUtility.SetDirty(this);
        }
#endif
    }
}
