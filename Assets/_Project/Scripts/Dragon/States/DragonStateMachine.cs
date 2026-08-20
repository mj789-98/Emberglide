using System;
using System.Collections.Generic;

namespace Emberglide.Dragon.States
{
    /// <summary>
    /// Owns the dragon's current state and the transitions between them.
    /// Transitions are deferred to the end of the tick so a state can never be
    /// exited halfway through its own update.
    /// </summary>
    public sealed class DragonStateMachine
    {
        private readonly Dictionary<DragonStateId, DragonStateBase> _states = new();

        private DragonStateBase _current;
        private DragonStateId? _pending;

        public event Action<DragonStateId, DragonStateId> StateChanged;

        public DragonStateId CurrentId => _current?.Id ?? DragonStateId.Glide;

        public void Register(DragonStateBase state)
        {
            _states[state.Id] = state;
        }

        public void Start(DragonStateId id)
        {
            _current = _states[id];
            _current.Enter();
        }

        public void Request(DragonStateId id)
        {
            if (_current != null && _current.Id == id)
            {
                return;
            }

            _pending = id;
        }

        public void Tick(float deltaTime)
        {
            _current?.Tick(deltaTime);
            ResolvePending();
        }

        private void ResolvePending()
        {
            if (_pending == null)
            {
                return;
            }

            DragonStateId next = _pending.Value;
            _pending = null;

            if (!_states.TryGetValue(next, out DragonStateBase state) || state == _current)
            {
                return;
            }

            DragonStateId previous = _current?.Id ?? next;
            _current?.Exit();
            _current = state;
            _current.Enter();

            StateChanged?.Invoke(previous, next);
        }
    }
}
