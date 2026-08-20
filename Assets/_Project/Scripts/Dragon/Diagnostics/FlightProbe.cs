#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Emberglide.Dragon.Diagnostics
{
    /// <summary>
    /// Drives the dragon with a scripted input sequence and measures the result.
    ///
    /// This exists because the GDD 5.1 Phase 1 gate — "can I cross the island with chained
    /// dive-soar without flapping" — is otherwise a matter of opinion. A synthetic gamepad
    /// lets the flight model be measured rather than argued about, and gives the tuning
    /// constants regression cover once they start moving.
    ///
    /// Editor-only by construction: the whole file compiles out of a player build.
    /// </summary>
    public sealed class FlightProbe : MonoBehaviour
    {
        /// <summary>One held input, for a fixed duration.</summary>
        public struct Step
        {
            public float Duration;
            public Vector2 Stick;
            public bool Flap;
            public string Note;
        }

        private const string kScratchFolder = "_Scratch";

        private readonly List<Step> _script = new();
        private readonly List<string> _rows = new();
        private readonly HashSet<DragonStateId> _statesSeen = new();

        private DragonController _dragon;
        private Gamepad _pad;
        private string _label;

        private int _index;
        private float _stepElapsed;
        private float _elapsed;

        private Vector3 _startPosition;
        private float _peakSpeed;
        private float _minSpeed = float.MaxValue;
        private float _peakAltitude;
        private bool _running;

        public static Step Hold(float seconds, float stickX, float stickY, bool flap = false, string note = null)
        {
            return new Step { Duration = seconds, Stick = new Vector2(stickX, stickY), Flap = flap, Note = note };
        }

        /// <summary>Attaches a probe to the live dragon and starts the script. Play mode only.</summary>
        public static FlightProbe Run(string label, params Step[] steps)
        {
            if (!Application.isPlaying)
            {
                Debug.LogError("FlightProbe requires Play mode.");
                return null;
            }

            DragonController dragon = Object.FindFirstObjectByType<DragonController>();
            if (dragon == null)
            {
                Debug.LogError("FlightProbe found no DragonController in the scene.");
                return null;
            }

            FlightProbe existing = dragon.GetComponent<FlightProbe>();
            if (existing != null)
            {
                Destroy(existing);
            }

            FlightProbe probe = dragon.gameObject.AddComponent<FlightProbe>();
            probe._label = label;
            probe._script.AddRange(steps);
            probe.Begin(dragon);
            return probe;
        }

        /// <summary>Pure glide with no input — establishes the baseline glide ratio.</summary>
        public static FlightProbe RunGlideBaseline(float seconds)
        {
            return Run("GlideBaseline", Hold(seconds, 0f, 0f, note: "hands-off"));
        }

        /// <summary>
        /// The mechanic the whole design rests on: trade altitude for speed, then speed back
        /// for altitude, repeatedly, without ever flapping. Compare its distance-per-altitude
        /// against the glide baseline — if chaining is not better, Pillar 1 does not work.
        /// </summary>
        public static FlightProbe RunDiveSoarChain(int cycles, float diveSeconds, float soarSeconds)
        {
            var steps = new List<Step>();
            for (int i = 0; i < cycles; i++)
            {
                steps.Add(Hold(diveSeconds, 0f, -1f, note: "dive" + (i + 1)));
                steps.Add(Hold(soarSeconds, 0f, 1f, note: "soar" + (i + 1)));
            }

            return Run("DiveSoarChain_x" + cycles, steps.ToArray());
        }

        private void Begin(DragonController dragon)
        {
            _dragon = dragon;
            _startPosition = dragon.transform.position;
            _peakAltitude = _startPosition.y;
            _pad = InputSystem.AddDevice<Gamepad>("FlightProbePad");
            _running = true;

            _rows.Add("time,step,state,speed,altitude,distanceXZ,stamina");

            if (_script.Count > 0)
            {
                PushInput(_script[0]);
            }

            Debug.Log("FlightProbe " + _label + " started: " + _script.Count + " steps.");
        }

        private void FixedUpdate()
        {
            if (!_running || _dragon == null)
            {
                return;
            }

            float dt = Time.fixedDeltaTime;
            _elapsed += dt;
            _stepElapsed += dt;

            Sample();

            if (_index >= _script.Count || _stepElapsed < _script[_index].Duration)
            {
                return;
            }

            _index++;
            _stepElapsed = 0f;

            if (_index >= _script.Count)
            {
                Finish();
                return;
            }

            PushInput(_script[_index]);
        }

        private void Sample()
        {
            DragonMotor motor = _dragon.Motor;
            Vector3 position = _dragon.transform.position;

            _peakSpeed = Mathf.Max(_peakSpeed, motor.Speed);
            _minSpeed = Mathf.Min(_minSpeed, motor.Speed);
            _peakAltitude = Mathf.Max(_peakAltitude, position.y);
            _statesSeen.Add(_dragon.CurrentState);

            string note = _index < _script.Count ? _script[_index].Note : "done";

            _rows.Add(_elapsed.ToString("0.00") + "," + note + "," + _dragon.CurrentState + ","
                      + motor.Speed.ToString("0.00") + "," + position.y.ToString("0.00") + ","
                      + HorizontalDistance(position).ToString("0.00") + ","
                      + _dragon.Stamina.Normalised.ToString("0.00"));
        }

        private float HorizontalDistance(Vector3 position)
        {
            return Vector2.Distance(
                new Vector2(_startPosition.x, _startPosition.z),
                new Vector2(position.x, position.z));
        }

        private void PushInput(Step step)
        {
            if (_pad == null)
            {
                return;
            }

            var state = new GamepadState { leftStick = step.Stick };
            state = state.WithButton(GamepadButton.South, step.Flap);
            InputSystem.QueueStateEvent(_pad, state);
        }

        private void Finish()
        {
            _running = false;

            Vector3 end = _dragon.transform.position;
            float distance = HorizontalDistance(end);
            float altitudeLost = _startPosition.y - end.y;

            // The headline number: metres travelled per metre of altitude spent. Higher is
            // better, and it is the only fair way to compare a glide against a dive-soar chain.
            string ratio = altitudeLost > 0.01f
                ? (distance / altitudeLost).ToString("0.00") + ":1"
                : "gained altitude";

            var summary = new StringBuilder();
            summary.AppendLine("FlightProbe " + _label + " complete");
            summary.AppendLine("  duration        " + _elapsed.ToString("0.0") + " s");
            summary.AppendLine("  altitude        " + _startPosition.y.ToString("0.0") + " -> "
                               + end.y.ToString("0.0") + " m (lost " + altitudeLost.ToString("0.0")
                               + ", peak " + _peakAltitude.ToString("0.0") + ")");
            summary.AppendLine("  distance (XZ)   " + distance.ToString("0.0") + " m");
            summary.AppendLine("  EFFECTIVE RATIO " + ratio);
            summary.AppendLine("  speed           min " + _minSpeed.ToString("0.0") + " / peak "
                               + _peakSpeed.ToString("0.0") + " m/s");
            summary.AppendLine("  states          " + string.Join(", ", _statesSeen));
            summary.AppendLine("  csv             " + WriteCsv());

            Debug.Log(summary.ToString());

            RemovePad();
            Destroy(this);
        }

        private string WriteCsv()
        {
            string folder = Path.Combine(Application.dataPath, kScratchFolder);
            Directory.CreateDirectory(folder);

            string path = Path.Combine(folder, "probe_" + _label + ".csv");
            File.WriteAllLines(path, _rows);
            return path;
        }

        private void RemovePad()
        {
            if (_pad == null)
            {
                return;
            }

            InputSystem.RemoveDevice(_pad);
            _pad = null;
        }

        private void OnDestroy()
        {
            RemovePad();
        }
    }
}
#endif
