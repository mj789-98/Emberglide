using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Emberglide.Dragon
{
    /// <summary>
    /// The GDD 14 control scheme. Actions are built in code rather than from an
    /// .inputactions asset so the bindings live in version control as readable C#
    /// and Phase 1 needs no asset wiring. On-screen touch controls bind to the same
    /// actions in Phase 6.
    /// </summary>
    public sealed class DragonInput : IDisposable
    {
        private readonly InputAction _steer;
        private readonly InputAction _flap;
        private readonly InputAction _fire;
        private readonly InputAction _roar;
        private readonly InputAction _grab;
        private readonly InputAction _sprint;

        public DragonInput()
        {
            _steer = new InputAction("Steer", InputActionType.Value, expectedControlType: "Vector2");
            _steer.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a")
                .With("Right", "<Keyboard>/d");
            _steer.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow")
                .With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow")
                .With("Right", "<Keyboard>/rightArrow");
            _steer.AddBinding("<Gamepad>/leftStick");

            _flap = new InputAction("Flap", InputActionType.Button);
            _flap.AddBinding("<Keyboard>/space");
            _flap.AddBinding("<Gamepad>/buttonSouth");

            _fire = new InputAction("Fire", InputActionType.Button);
            _fire.AddBinding("<Mouse>/leftButton");
            _fire.AddBinding("<Gamepad>/rightTrigger");

            _roar = new InputAction("Roar", InputActionType.Button);
            _roar.AddBinding("<Keyboard>/r");
            _roar.AddBinding("<Gamepad>/buttonNorth");

            _grab = new InputAction("Grab", InputActionType.Button);
            _grab.AddBinding("<Keyboard>/e");
            _grab.AddBinding("<Gamepad>/buttonEast");

            _sprint = new InputAction("Sprint", InputActionType.Button);
            _sprint.AddBinding("<Keyboard>/leftShift");
            _sprint.AddBinding("<Gamepad>/leftStickPress");
        }

        /// <summary>x = roll/turn, y = pitch. Pulling down past a threshold enters Dive.</summary>
        public Vector2 Steer => _steer.ReadValue<Vector2>();

        public bool FlapHeld => _flap.IsPressed();
        public bool FirePressed => _fire.IsPressed();
        public bool RoarPressed => _roar.WasPressedThisFrame();
        public bool GrabPressed => _grab.WasPressedThisFrame();
        public bool SprintHeld => _sprint.IsPressed();

        public void Enable()
        {
            _steer.Enable();
            _flap.Enable();
            _fire.Enable();
            _roar.Enable();
            _grab.Enable();
            _sprint.Enable();
        }

        public void Disable()
        {
            _steer.Disable();
            _flap.Disable();
            _fire.Disable();
            _roar.Disable();
            _grab.Disable();
            _sprint.Disable();
        }

        public void Dispose()
        {
            _steer.Dispose();
            _flap.Dispose();
            _fire.Dispose();
            _roar.Dispose();
            _grab.Dispose();
            _sprint.Dispose();
        }
    }
}
