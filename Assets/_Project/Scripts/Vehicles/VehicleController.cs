using RealDrive.Core;
using UnityEngine;

namespace RealDrive.Vehicles
{
    /// <summary>
    /// Owns the vehicle simulation order. All physics runs in FixedUpdate (fixed timestep, frame-rate independent):
    /// input -> pedals -> gearbox -> engine -> steering/brakes -> wheels -> anti-roll -> aero -> sample.
    /// Visual wheels are updated separately in LateUpdate.
    /// </summary>
    [RequireComponent(typeof(Rigidbody), typeof(VehicleInputHandler))]
    public sealed class VehicleController : MonoBehaviour
    {
        const float AirDensity = 1.2f;

        [SerializeField] CarDefinition definition;
        [SerializeField, Tooltip("Order: FrontLeft, FrontRight, RearLeft, RearRight")] WheelSlot[] wheels = new WheelSlot[4];

        Rigidbody _rb;
        VehicleInputHandler _input;
        VehicleEngine _engine;
        VehicleTransmission _transmission;
        VehicleSteering _steering;
        VehicleBraking _braking;
        VehicleSuspension _suspension;
        VehicleWheelController _wheelController;
        float _wheelbase, _track, _handbrake;
        bool _showReverse;
        bool _ready;

        public CarDefinition Definition => definition;
        public VehicleTelemetry Telemetry { get; private set; }
        public bool HeadlightsOn { get; private set; }
        public void SetHeadlights(bool on) { HeadlightsOn = on; }
        public bool LeftIndicator { get; private set; }
        public bool RightIndicator { get; private set; }
        public bool Hazards { get; private set; }
        public System.Collections.Generic.IReadOnlyList<WheelSlot> Wheels => wheels;
        public bool EngineRunning => _engine != null && _engine.Running;

        public void Configure(CarDefinition def, WheelSlot[] slots)
        {
            definition = def;
            wheels = slots;
        }

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _input = GetComponent<VehicleInputHandler>();

            string error = definition == null ? "no CarDefinition assigned" : definition.Validate();
            if (error == null) error = ValidateWheels();
            if (error != null)
            {
                Debug.LogError($"[VehicleController] {name}: {error}. Vehicle disabled.", this);
                enabled = false;
                return;
            }

            _rb.mass = definition.mass;
            _rb.centerOfMass = definition.centerOfMass;
            _rb.angularDamping = definition.angularDamping;
            _rb.linearDamping = 0f;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            _rb.sleepThreshold = 0f; // wheel torque must never be applied to a sleeping body
            _rb.solverIterations = 10;
            _rb.solverVelocityIterations = 4;

            _engine = new VehicleEngine(definition);
            _transmission = new VehicleTransmission(definition);
            _steering = new VehicleSteering(definition);
            _braking = new VehicleBraking(definition);
            _suspension = new VehicleSuspension(definition);
            _wheelController = new VehicleWheelController(definition, wheels, transform);
            _wheelController.Configure(_suspension);

            Vector3 fl = transform.InverseTransformPoint(wheels[0].collider.transform.position);
            Vector3 fr = transform.InverseTransformPoint(wheels[1].collider.transform.position);
            Vector3 rl = transform.InverseTransformPoint(wheels[2].collider.transform.position);
            _wheelbase = Mathf.Abs(fl.z - rl.z);
            _track = Mathf.Abs(fl.x - fr.x);
            _ready = true;
        }

        string ValidateWheels()
        {
            if (wheels == null || wheels.Length != 4) return "exactly 4 wheel slots are required";
            for (int i = 0; i < 4; i++)
            {
                if (wheels[i] == null || wheels[i].collider == null) return $"wheel {i} has no WheelCollider";
                if (wheels[i].position != (WheelPosition)i) return $"wheel {i} must be {(WheelPosition)i}";
            }
            return null;
        }

        void FixedUpdate()
        {
            if (!_ready) return;
            float dt = Time.fixedDeltaTime;
            DriveInput inp = _input.Current;
            HandleCommands(_input.ConsumeCommands());

            Vector3 velocity = _rb.linearVelocity;
            float forwardSpeed = Vector3.Dot(velocity, transform.forward);
            float speed = velocity.magnitude;

            // Pedals (forward/reverse logic) and gearbox
            PedalResult pedals = PedalLogic.Resolve(inp.Throttle, inp.Brake, forwardSpeed, _transmission.IsReverse);
            _transmission.SetReverse(pedals.Reverse);
            _transmission.Step(dt, _engine.Rpm, pedals.Throttle);

            // Engine
            float ratio = _transmission.TotalRatio;
            float clutch = _transmission.Clutch;
            if (ratio != 0f && forwardSpeed * Mathf.Sign(ratio) < -2f) clutch = 0f; // rolling against the selected gear
            float drivelineRpm = _wheelController.DrivenWheelRpm() * Mathf.Abs(ratio);
            _engine.Step(dt, pedals.Throttle, drivelineRpm, clutch);
            float wheelTorque = _engine.Torque * clutch * ratio * definition.drivetrainEfficiency;

            // Steering
            float steer = _steering.Step(dt, inp.Steering, speed);
            VehicleSteering.Ackermann(steer, _wheelbase, _track, out float left, out float right);

            // Brakes
            _handbrake = Mathf.MoveTowards(_handbrake, inp.Handbrake ? 1f : 0f, dt * 8f);
            bool hold = pedals.Throttle < 0.01f && pedals.Brake < 0.01f && speed < 0.6f;
            _braking.Compute(pedals.Brake, _handbrake, hold, out float brakeFront, out float brakeRear);

            // Wheels, suspension, aero
            _wheelController.Apply(wheelTorque, pedals.Throttle, brakeFront, brakeRear, left, right, _handbrake);
            _suspension.ApplyAntiRoll(_rb, wheels[0].collider, wheels[1].collider, definition.antiRollFront);
            _suspension.ApplyAntiRoll(_rb, wheels[2].collider, wheels[3].collider, definition.antiRollRear);
            ApplyAeroAndResistance(velocity, speed, dt);

            _wheelController.Sample();
            // R is only shown (HUD, reverse light) while the car really rolls backwards, not when the brake is merely held at a standstill
            _showReverse = VehicleGearDisplay.ShowReverse(_transmission.IsReverse, forwardSpeed, _showReverse);
            int shownGear = _transmission.IsReverse ? (_showReverse ? -1 : 1) : _transmission.Gear;
            Telemetry = new VehicleTelemetry
            {
                SpeedKmh = speed * 3.6f,
                ForwardSpeed = forwardSpeed,
                Rpm = _engine.Rpm,
                Rpm01 = Mathf.Clamp01(_engine.Rpm / definition.redlineRpm),
                RpmArc = Mathf.InverseLerp(definition.idleRpm, definition.limiterRpm, _engine.Rpm),
                Gear = shownGear,
                BrakeInput = inp.Brake,
                IsShifting = _transmission.IsShifting,
                Mode = _transmission.Mode,
                Throttle = pedals.Throttle,
                Brake = pedals.Brake,
                Handbrake = _handbrake,
                SteerAngle = steer,
                LimiterActive = _engine.LimiterActive,
                EngineRunning = _engine.Running,
                MaxForwardSlip = _wheelController.MaxForwardSlip,
                MaxSidewaysSlip = _wheelController.MaxSidewaysSlip,
                GroundedWheels = _wheelController.GroundedCount,
            };
        }

        void LateUpdate()
        {
            if (_ready) _wheelController.UpdateVisuals(Time.deltaTime);
        }

        void HandleCommands(DriveCommands c)
        {
            if (c == DriveCommands.None) return;
            if ((c & DriveCommands.ToggleTransmission) != 0) _transmission.ToggleMode();
            if (_transmission.Mode == TransmissionMode.Manual)
            {
                if ((c & DriveCommands.ShiftUp) != 0) _transmission.ShiftUp();
                if ((c & DriveCommands.ShiftDown) != 0) _transmission.ShiftDown();
            }
            if ((c & DriveCommands.ToggleEngine) != 0) _engine.SetRunning(!_engine.Running);
            if ((c & DriveCommands.ToggleHeadlights) != 0) HeadlightsOn = !HeadlightsOn;
            if ((c & DriveCommands.LeftIndicator) != 0) { LeftIndicator = !LeftIndicator; RightIndicator = false; Hazards = false; }
            if ((c & DriveCommands.RightIndicator) != 0) { RightIndicator = !RightIndicator; LeftIndicator = false; Hazards = false; }
            if ((c & DriveCommands.Hazards) != 0) { Hazards = !Hazards; LeftIndicator = RightIndicator = false; }
            if ((c & DriveCommands.ResetVehicle) != 0) ResetUpright();
        }

        void ApplyAeroAndResistance(Vector3 velocity, float speed, float dt)
        {
            if (speed < 0.01f) return;
            float drag = 0.5f * AirDensity * definition.dragArea * speed * speed;
            float rolling = definition.rollingResistance * _rb.mass * 9.81f;
            // Resistance must never reverse the motion within one step.
            float maxStop = _rb.mass * speed / dt;
            float resist = Mathf.Min(drag + rolling, maxStop);
            _rb.AddForce(-velocity / speed * resist, ForceMode.Force);
            if (_wheelController.GroundedCount > 0)
                _rb.AddForce(-transform.up * (definition.downforce * speed * speed), ForceMode.Force);
        }

        /// <summary>Moves the car to a pose (e.g. a spawn point) and stops it. Used by spawn teleport and out-of-bounds return.</summary>
        public void TeleportTo(Vector3 position, Quaternion rotation)
        {
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            _rb.position = position;
            _rb.rotation = Quaternion.Euler(0f, rotation.eulerAngles.y, 0f);
            transform.SetPositionAndRotation(_rb.position, _rb.rotation);
        }

        /// <summary>Surface under the wheel that touches the ground most recently (asphalt if airborne).</summary>
        public SurfaceType CurrentSurface
        {
            get
            {
                foreach (var w in wheels) if (w != null && w.grounded) return w.surface;
                return SurfaceType.Asphalt;
            }
        }

        /// <summary>Puts the car back on its wheels at its current position and stops it.</summary>
        public void ResetUpright()
        {
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            _rb.position += Vector3.up * 1.0f;
            _rb.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        }
    }
}
