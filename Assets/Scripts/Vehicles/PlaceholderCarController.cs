using UnityEngine;

namespace DriverTimes2.Vehicles
{
    /// <summary>
    /// Drives the double-decker car from two separate role inputs. Steering comes
    /// only from <see cref="SteeringInput"/>; throttle, brake, reverse and handbrake
    /// come only from <see cref="PedalsInput"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(SteeringInput))]
    [RequireComponent(typeof(PedalsInput))]
    public sealed class PlaceholderCarController : MonoBehaviour
    {
        /// <summary>
        /// Where the controller gets its commands from. Offline scenes keep the
        /// default <see cref="LocalRoles"/> mode; the networked car switches to
        /// server input or client visual state when it spawns.
        /// </summary>
        public enum ControlMode
        {
            LocalRoles,
            ServerNetworkInput,
            ClientNetworkState,
        }

        [Header("Role inputs")]
        [SerializeField] private SteeringInput m_SteeringInput;
        [SerializeField] private PedalsInput m_PedalsInput;

        [Header("Wheel colliders")]
        [SerializeField] private WheelCollider m_FrontLeftWheel;
        [SerializeField] private WheelCollider m_FrontRightWheel;
        [SerializeField] private WheelCollider m_RearLeftWheel;
        [SerializeField] private WheelCollider m_RearRightWheel;

        [Header("Wheel visuals")]
        [SerializeField] private Transform m_FrontLeftVisual;
        [SerializeField] private Transform m_FrontRightVisual;
        [SerializeField] private Transform m_RearLeftVisual;
        [SerializeField] private Transform m_RearRightVisual;

        [Header("Driving")]
        [SerializeField, Min(0f)] private float m_MotorTorque = 1400f;
        [SerializeField, Min(0f)] private float m_BrakeTorque = 3500f;
        [SerializeField, Min(0f)] private float m_MaxForwardSpeed = 25f;
        [SerializeField, Min(0f)] private float m_MaxReverseSpeed = 8f;
        [SerializeField, Range(1f, 60f)] private float m_MaxSteerAngle = 32f;
        [SerializeField, Range(0f, 1f)] private float m_HighSpeedSteerReduction = 0.55f;
        [SerializeField, Min(0f)] private float m_AntiRollForce = 7000f;
        [SerializeField, Min(0f)] private float m_Downforce = 1.5f;
        [SerializeField] private Vector3 m_CenterOfMass = new Vector3(0f, 0.45f, 0f);

        [Header("Replicated smoothing")]
        [Tooltip("How quickly remote wheel and steering visuals catch up to the last replicated state.")]
        [SerializeField, Min(0f)] private float m_ReplicatedStateSharpness = 18f;

        private Rigidbody m_Rigidbody;
        private ControlMode m_ControlMode = ControlMode.LocalRoles;
        private float m_NetworkSteering;
        private float m_NetworkThrottle;
        private bool m_NetworkHandbrake;
        private float m_WheelSpinDegrees;
        private float m_ReplicatedSteerAngle;
        private float m_ReplicatedWheelSpinDegrees;
        private float m_TargetSteerAngle;
        private float m_TargetWheelSpinDegrees;
        private float m_LastReplicatedWheelSpinDegrees;
        private float m_LastSpinDelta;
        private bool m_HasReplicatedState;

        /// <summary>Signed speed along the car's forward axis in km/h.</summary>
        public float SpeedKph
        {
            get
            {
                if (m_Rigidbody == null)
                {
                    return 0f;
                }

                return Vector3.Dot(m_Rigidbody.linearVelocity, transform.forward) * 3.6f;
            }
        }

        /// <summary>Current mode used by the controller.</summary>
        public ControlMode CurrentControlMode => m_ControlMode;

        /// <summary>Front wheel steer angle last applied by the controller.</summary>
        public float SteerAngle { get; private set; }

        /// <summary>Accumulated wheel rotation used by networked clients for visuals.</summary>
        public float WheelSpinDegrees => m_WheelSpinDegrees;

        private void Awake()
        {
            m_Rigidbody = GetComponent<Rigidbody>();

            // The placeholder body is tall, so keep the mass low to reduce rollovers.
            m_Rigidbody.centerOfMass = m_CenterOfMass;

            // Serialized references are wired in the prefab; fall back to the local
            // components so a hand-built car still gets both required roles.
            if (m_SteeringInput == null)
            {
                m_SteeringInput = GetComponent<SteeringInput>();
            }

            if (m_PedalsInput == null)
            {
                m_PedalsInput = GetComponent<PedalsInput>();
            }
        }

        /// <summary>
        /// Restores the offline behaviour where both role components are read
        /// directly on this instance.
        /// </summary>
        public void UseLocalRoles()
        {
            m_ControlMode = ControlMode.LocalRoles;
            m_HasReplicatedState = false;
        }

        /// <summary>
        /// Called on the authoritative instance so the car is driven only by
        /// commands validated and forwarded by <see cref="SharedCarNetworkController"/>.
        /// </summary>
        public void UseServerNetworkInput()
        {
            m_ControlMode = ControlMode.ServerNetworkInput;
            m_NetworkSteering = 0f;
            m_NetworkThrottle = 0f;
            m_NetworkHandbrake = false;
            m_HasReplicatedState = false;
        }

        /// <summary>
        /// Called on remote instances. The rigidbody is kinematic there, so the
        /// controller stops simulating and only applies replicated visuals.
        /// </summary>
        public void UseClientNetworkState()
        {
            m_ControlMode = ControlMode.ClientNetworkState;
            m_HasReplicatedState = false;
            m_ReplicatedSteerAngle = 0f;
            m_ReplicatedWheelSpinDegrees = 0f;
            m_TargetSteerAngle = 0f;
            m_TargetWheelSpinDegrees = 0f;
            m_LastReplicatedWheelSpinDegrees = 0f;
            m_LastSpinDelta = 0f;
        }

        /// <summary>
        /// Applies input received by the server. The values are clamped again here
        /// so a malformed message can never command an extreme steering or torque.
        /// </summary>
        public void SetServerNetworkInput(float steering, float throttle, bool handbrake)
        {
            if (m_ControlMode != ControlMode.ServerNetworkInput)
            {
                return;
            }

            m_NetworkSteering = Mathf.Clamp(steering, -1f, 1f);
            m_NetworkThrottle = Mathf.Clamp(throttle, -1f, 1f);
            m_NetworkHandbrake = handbrake;
        }

        /// <summary>
        /// Applies the server's steer and wheel rotation to a remote instance.
        /// The target is stored here and smoothed in <see cref="Update"/> so wheel
        /// visuals do not step at the network tick rate.
        /// </summary>
        public void ApplyReplicatedState(float steerAngle, float wheelSpinDegrees)
        {
            if (m_ControlMode != ControlMode.ClientNetworkState)
            {
                return;
            }

            m_TargetSteerAngle = steerAngle;

            if (m_HasReplicatedState)
            {
                // The server wraps wheel spin to 0..360. Accumulate a signed delta
                // into an unwrapped target so smoothing follows the direction of
                // travel even when the visual lags by more than half a turn. The
                // shortest angle is ambiguous above 180 degrees per update, so
                // prefer the direction the wheel was already spinning.
                float delta = Mathf.DeltaAngle(m_LastReplicatedWheelSpinDegrees, wheelSpinDegrees);

                if (delta < -90f && m_LastSpinDelta > 0f)
                {
                    delta += 360f;
                }
                else if (delta > 90f && m_LastSpinDelta < 0f)
                {
                    delta -= 360f;
                }

                m_TargetWheelSpinDegrees += delta;

                if (Mathf.Abs(delta) > 0.01f)
                {
                    m_LastSpinDelta = delta;
                }
            }
            else
            {
                m_TargetWheelSpinDegrees = wheelSpinDegrees;
                m_ReplicatedSteerAngle = steerAngle;
                m_ReplicatedWheelSpinDegrees = wheelSpinDegrees;
                m_HasReplicatedState = true;
                ApplyReplicatedVisualState();
            }

            m_LastReplicatedWheelSpinDegrees = wheelSpinDegrees;
        }

        private void Update()
        {
            if (m_ControlMode != ControlMode.ClientNetworkState || !m_HasReplicatedState)
            {
                return;
            }

            float sharpness = Mathf.Max(0.01f, m_ReplicatedStateSharpness);
            float blend = 1f - Mathf.Exp(-sharpness * Time.deltaTime);
            m_ReplicatedSteerAngle = Mathf.LerpAngle(m_ReplicatedSteerAngle, m_TargetSteerAngle, blend);
            m_ReplicatedWheelSpinDegrees = Mathf.Lerp(
                m_ReplicatedWheelSpinDegrees,
                m_TargetWheelSpinDegrees,
                blend);

            // Keep the unwrapped accumulator small so float precision stays good
            // during long drives. Both angles move by the same amount.
            if (Mathf.Abs(m_ReplicatedWheelSpinDegrees) >= 720f)
            {
                float shift = Mathf.Round(m_ReplicatedWheelSpinDegrees / 360f) * 360f;
                m_ReplicatedWheelSpinDegrees -= shift;
                m_TargetWheelSpinDegrees -= shift;
            }

            ApplyReplicatedVisualState();
        }

        private void ApplyReplicatedVisualState()
        {
            SteerAngle = m_ReplicatedSteerAngle;
            m_WheelSpinDegrees = Mathf.Repeat(m_ReplicatedWheelSpinDegrees, 360f);

            if (m_FrontLeftWheel != null)
            {
                m_FrontLeftWheel.steerAngle = m_ReplicatedSteerAngle;
            }

            if (m_FrontRightWheel != null)
            {
                m_FrontRightWheel.steerAngle = m_ReplicatedSteerAngle;
            }

            ApplyWheelVisualRotation(m_FrontLeftVisual, m_ReplicatedSteerAngle, m_WheelSpinDegrees);
            ApplyWheelVisualRotation(m_FrontRightVisual, m_ReplicatedSteerAngle, m_WheelSpinDegrees);
            ApplyWheelVisualRotation(m_RearLeftVisual, 0f, m_WheelSpinDegrees);
            ApplyWheelVisualRotation(m_RearRightVisual, 0f, m_WheelSpinDegrees);
        }

        private void FixedUpdate()
        {
            if (m_ControlMode == ControlMode.ClientNetworkState || !HasRequiredReferences())
            {
                return;
            }

            float steering;
            float throttle;
            bool handbrake;

            if (m_ControlMode == ControlMode.ServerNetworkInput)
            {
                steering = m_NetworkSteering;
                throttle = m_NetworkThrottle;
                handbrake = m_NetworkHandbrake;
            }
            else
            {
                steering = m_SteeringInput.Steering;
                throttle = m_PedalsInput.Throttle;
                handbrake = m_PedalsInput.Handbrake;
            }

            float forwardSpeed = Vector3.Dot(m_Rigidbody.linearVelocity, transform.forward);
            float driveInput = handbrake ? 0f : throttle;
            float brakeTorque = 0f;
            float motorTorque = 0f;

            if (driveInput > 0.01f)
            {
                if (forwardSpeed < -0.5f)
                {
                    brakeTorque = m_BrakeTorque * driveInput;
                }
                else
                {
                    motorTorque = CalculateMotorTorque(driveInput, forwardSpeed, m_MaxForwardSpeed);
                }
            }
            else if (driveInput < -0.01f)
            {
                if (forwardSpeed > 0.5f)
                {
                    brakeTorque = m_BrakeTorque * -driveInput;
                }
                else
                {
                    motorTorque = CalculateMotorTorque(driveInput, forwardSpeed, m_MaxReverseSpeed);
                }
            }

            if (handbrake)
            {
                brakeTorque = m_BrakeTorque;
            }

            ApplyDrive(motorTorque, brakeTorque);
            ApplySteering(forwardSpeed, steering);
            ApplyDownforce(forwardSpeed);
            ApplyAntiRoll(m_FrontLeftWheel, m_FrontRightWheel);
            ApplyAntiRoll(m_RearLeftWheel, m_RearRightWheel);
            UpdateWheelSpin(forwardSpeed);
        }

        private void LateUpdate()
        {
            if (m_ControlMode == ControlMode.ClientNetworkState)
            {
                // Remote wheel visuals are driven by ApplyReplicatedState.
                return;
            }

            UpdateWheelVisual(m_FrontLeftWheel, m_FrontLeftVisual);
            UpdateWheelVisual(m_FrontRightWheel, m_FrontRightVisual);
            UpdateWheelVisual(m_RearLeftWheel, m_RearLeftVisual);
            UpdateWheelVisual(m_RearRightWheel, m_RearRightVisual);
        }

        private float CalculateMotorTorque(float driveInput, float forwardSpeed, float speedLimit)
        {
            float speedRatio = Mathf.Clamp01(Mathf.Abs(forwardSpeed) / speedLimit);
            return driveInput * m_MotorTorque * (1f - speedRatio);
        }

        private void ApplyDrive(float motorTorque, float brakeTorque)
        {
            // Rear-wheel drive keeps the simple placeholder predictable.
            m_RearLeftWheel.motorTorque = motorTorque;
            m_RearRightWheel.motorTorque = motorTorque;

            m_FrontLeftWheel.brakeTorque = brakeTorque;
            m_FrontRightWheel.brakeTorque = brakeTorque;
            m_RearLeftWheel.brakeTorque = brakeTorque;
            m_RearRightWheel.brakeTorque = brakeTorque;
        }

        private void ApplySteering(float forwardSpeed, float steering)
        {
            float speedBlend = Mathf.Clamp01(Mathf.Abs(forwardSpeed) / m_MaxForwardSpeed);
            float steerAngle = m_MaxSteerAngle * (1f - m_HighSpeedSteerReduction * speedBlend) * steering;
            SteerAngle = steerAngle;

            m_FrontLeftWheel.steerAngle = steerAngle;
            m_FrontRightWheel.steerAngle = steerAngle;
        }

        private void UpdateWheelSpin(float forwardSpeed)
        {
            float radius = m_FrontLeftWheel != null ? m_FrontLeftWheel.radius : 0.36f;
            if (radius > 0.001f)
            {
                m_WheelSpinDegrees = Mathf.Repeat(
                    m_WheelSpinDegrees + forwardSpeed / radius * Mathf.Rad2Deg * Time.fixedDeltaTime,
                    360f);
            }
        }

        private void ApplyDownforce(float forwardSpeed)
        {
            m_Rigidbody.AddForce(-transform.up * (m_Downforce * forwardSpeed * forwardSpeed), ForceMode.Force);
        }

        private void ApplyAntiRoll(WheelCollider leftWheel, WheelCollider rightWheel)
        {
            bool leftGrounded = leftWheel.GetGroundHit(out WheelHit leftHit);
            bool rightGrounded = rightWheel.GetGroundHit(out WheelHit rightHit);

            float leftTravel = leftGrounded
                ? (-leftWheel.transform.InverseTransformPoint(leftHit.point).y - leftWheel.radius) / leftWheel.suspensionDistance
                : 1f;
            float rightTravel = rightGrounded
                ? (-rightWheel.transform.InverseTransformPoint(rightHit.point).y - rightWheel.radius) / rightWheel.suspensionDistance
                : 1f;

            float antiRollForce = (leftTravel - rightTravel) * m_AntiRollForce;

            if (leftGrounded)
            {
                m_Rigidbody.AddForceAtPosition(-leftWheel.transform.up * antiRollForce, leftWheel.transform.position);
            }

            if (rightGrounded)
            {
                m_Rigidbody.AddForceAtPosition(rightWheel.transform.up * antiRollForce, rightWheel.transform.position);
            }
        }

        private static void UpdateWheelVisual(WheelCollider wheel, Transform visual)
        {
            if (wheel == null || visual == null)
            {
                return;
            }

            wheel.GetWorldPose(out Vector3 position, out Quaternion rotation);
            visual.SetPositionAndRotation(position, rotation);
        }

        private static void ApplyWheelVisualRotation(Transform visual, float steerAngle, float wheelSpinDegrees)
        {
            if (visual == null)
            {
                return;
            }

            // The visual roots start unrotated. Steer around Y first, then spin
            // around X, which matches the WheelCollider's pose for this prefab.
            visual.localRotation = Quaternion.Euler(wheelSpinDegrees, steerAngle, 0f);
        }

        private bool HasRequiredReferences()
        {
            if (m_FrontLeftWheel != null &&
                m_FrontRightWheel != null &&
                m_RearLeftWheel != null &&
                m_RearRightWheel != null)
            {
                if (m_SteeringInput != null && m_PedalsInput != null)
                {
                    return true;
                }

                Debug.LogError(
                    "PlaceholderCarController needs both a SteeringInput and a PedalsInput component.",
                    this);
                enabled = false;
                return false;
            }

            Debug.LogError("PlaceholderCarController is missing wheel collider references.", this);
            enabled = false;
            return false;
        }
    }
}
