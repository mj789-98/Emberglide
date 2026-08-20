using UnityEngine;

namespace Emberglide.Dragon.States
{
    /// <summary>
    /// The entire failure model (GDD 5.7). No death, no health, no respawn — a hard
    /// impact costs you your momentum and your cargo, which in a game about energy
    /// management is punishment enough.
    /// </summary>
    public sealed class StunnedState : DragonStateBase
    {
        public StunnedState(DragonController dragon) : base(dragon)
        {
        }

        public override DragonStateId Id => DragonStateId.Stunned;

        public override void Enter()
        {
            base.Enter();

            Vector3 knockback = (Dragon.LastImpactNormal * 4f) + (Vector3.up * 2f);
            Motor.EnterTumble(knockback);
            Dragon.DropCarriedObject();
        }

        public override void Exit()
        {
            Motor.ExitTumble();
        }

        public override void Tick(float deltaTime)
        {
            if (TimeInState < Stage.StunDuration)
            {
                return;
            }

            Dragon.ChangeState(Motor.IsGrounded(out _) ? DragonStateId.Perched : DragonStateId.Glide);
        }
    }
}
