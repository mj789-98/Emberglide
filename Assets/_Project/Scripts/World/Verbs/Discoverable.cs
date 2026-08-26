using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Emberglide.World.Verbs
{
    /// <summary>
    /// A one-time find (GDD 6.3) and the thing the roar's echo hint points at (GDD 5.4).
    ///
    /// Phase 3 only needs it to answer "is there anything undiscovered near here, and which
    /// way". The XP value rides along now so Phase 4 can wire the growth loop to an event
    /// that already fires, rather than re-touching every placed object on the island.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Discoverable : MonoBehaviour
    {
        public static readonly List<Discoverable> Active = new();

        public enum Kind
        {
            Landmark = 0,
            Secret = 1,
            Relic = 2
        }

        [SerializeField] private Kind _kind = Kind.Secret;
        [Tooltip("GDD 6.3: landmark 150, secret 100, relic 75. Phase 4 consumes this.")]
        [SerializeField] private int _xpValue = 100;
        [Tooltip("Discovered by flying within this distance. 0 means something else discovers it.")]
        [SerializeField] private float _discoveryRadius = 12f;
        [Tooltip("Hidden from the echo hint until this is lit or opened. A secret behind a thorn wall should not be findable through the wall.")]
        [SerializeField] private bool _startsHinted = true;

        [SerializeField] private UnityEvent _onDiscovered;

        public event Action<Discoverable> Discovered;

        public Kind DiscoveryKind => _kind;
        public int XpValue => _xpValue;
        public float DiscoveryRadius => _discoveryRadius;
        public bool IsDiscovered { get; private set; }

        /// <summary>The echo hint only points at things that are both undiscovered and reachable.</summary>
        public bool IsHintable { get; private set; }

        private void Awake()
        {
            IsHintable = _startsHinted;
        }

        private void OnEnable()
        {
            Active.Add(this);
        }

        private void OnDisable()
        {
            Active.Remove(this);
        }

        /// <summary>Wire this to a Burnable's onLit to make a secret findable only once its wall is gone.</summary>
        public void MakeHintable()
        {
            IsHintable = true;
        }

        public void Discover()
        {
            if (IsDiscovered)
            {
                return;
            }

            IsDiscovered = true;
            IsHintable = false;
            _onDiscovered?.Invoke();
            Discovered?.Invoke(this);
        }
    }
}
