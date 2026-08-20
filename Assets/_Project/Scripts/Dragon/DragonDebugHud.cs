using Emberglide.Dragon.Diagnostics;
using UnityEngine;

namespace Emberglide.Dragon
{
    /// <summary>
    /// Phase 1 tuning readout. IMGUI on purpose — this is a developer tool that must never
    /// ship, not the TextMesh Pro HUD from GDD 11.4. Delete or strip at Phase 7.
    /// </summary>
    public sealed class DragonDebugHud : MonoBehaviour
    {
        [SerializeField] private DragonController _dragon;
        [SerializeField] private DragonInputDebug _inputDebug;
        [SerializeField] private bool _visible = true;

        private GUIStyle _style;
        private float _peakSpeed;
        private float _smoothedFps;

        private void Update()
        {
            _smoothedFps = Mathf.Lerp(_smoothedFps, 1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime), 0.05f);

            if (_dragon != null)
            {
                _peakSpeed = Mathf.Max(_peakSpeed, _dragon.Motor.Speed);
            }
        }

        private void OnGUI()
        {
            if (!_visible || _dragon == null || _dragon.Stage == null)
            {
                return;
            }

            _style ??= new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                normal = { textColor = Color.white }
            };

            DragonStageData stage = _dragon.Stage;
            DragonMotor motor = _dragon.Motor;

            GUILayout.BeginArea(new Rect(16f, 16f, 420f, 330f));
            GUILayout.Label($"State      {_dragon.CurrentState}", _style);
            GUILayout.Label($"Stage      {stage.Stage}  ({stage.BodyLengthMetres:0.0} m)", _style);
            GUILayout.Label($"Speed      {motor.Speed:0.0} m/s   ({motor.SpeedRatio:0.00}x cruise)", _style);
            GUILayout.Label($"Peak       {_peakSpeed:0.0} m/s   (terminal {stage.DiveTerminalSpeed:0})", _style);
            GUILayout.Label($"Altitude   {_dragon.transform.position.y:0} m", _style);
            GUILayout.Label($"Pitch      {motor.PitchDegrees:0}°   Bank {motor.BankDegrees:0}°", _style);
            GUILayout.Label($"Stamina    {_dragon.Stamina.Normalised * 100f:0}%", _style);
            GUILayout.Label($"Lift       {(_dragon.IsInLift ? $"+{_dragon.LiftClimbRate:0.0} m/s" : "-")}", _style);
            GUILayout.Label($"FPS        {_smoothedFps:0}", _style);

            if (_inputDebug != null)
            {
                GUILayout.Space(8f);
                GUILayout.Label($"Stick      ({_inputDebug.Steer.x:0.00}, {_inputDebug.Steer.y:0.00})", _style);
                GUILayout.Label(
                    $"Buttons    FLAP {Lamp(_inputDebug.FlapHeld)}  FIRE {Lamp(_inputDebug.FireHeld)}" +
                    $"  ROAR {Lamp(_inputDebug.RoarFlashing)}  GRAB {Lamp(_inputDebug.GrabFlashing)}", _style);
            }

            GUILayout.EndArea();
        }

        /// <summary>Filled lamp for a live input, hollow for idle. Readable at arm's length on a phone.</summary>
        private static string Lamp(bool on)
        {
            return on ? "[#]" : "[ ]";
        }

        public void ResetPeak()
        {
            _peakSpeed = 0f;
        }
    }
}
