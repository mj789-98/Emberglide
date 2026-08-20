using UnityEngine;

namespace Emberglide.Dragon.States
{
    /// <summary>
    /// Base for every dragon state (GDD 5.1). States declare their intent to the motor
    /// each frame and request transitions; they never move the dragon themselves.
    /// </summary>
    public abstract class DragonStateBase
    {
        protected readonly DragonController Dragon;

        private float _enteredAt;

        protected DragonStateBase(DragonController dragon)
        {
            Dragon = dragon;
        }

        public abstract DragonStateId Id { get; }

        protected DragonStageData Stage => Dragon.Stage;
        protected DragonMotor Motor => Dragon.Motor;
        protected DragonInput Input => Dragon.Input;
        protected DragonStamina Stamina => Dragon.Stamina;
        protected float TimeInState => Time.time - _enteredAt;

        public virtual void Enter()
        {
            _enteredAt = Time.time;
        }

        public virtual void Exit()
        {
        }

        public abstract void Tick(float deltaTime);

        /// <summary>
        /// Shared airborne transitions, so each flight state does not re-implement them
        /// and quietly drift out of agreement with its siblings.
        /// </summary>
        protected bool TryCommonAirborneTransitions()
        {
            Vector2 steer = Input.Steer;

            if (steer.y < -DragonFlightConstants.DiveEntryStick)
            {
                Dragon.ChangeState(DragonStateId.Dive);
                return true;
            }

            if (Input.FlapHeld && !Stamina.IsExhausted)
            {
                Dragon.ChangeState(DragonStateId.Flap);
                return true;
            }

            if (Dragon.TryDetectLanding())
            {
                return true;
            }

            return false;
        }
    }
}
