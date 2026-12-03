using UnityEngine;

namespace DriverTimes2.Vehicles
{
    /// <summary>
    /// B01 offline placeholder: drives the double-decker car with one keyboard.
    /// Steering and pedal roles are split into separate components in B02.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class PlaceholderCarController : MonoBehaviour
    {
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

        private Rigidbody m_Rigidbody;
        private float m_Throttle;
        private float m_Steering;
        private bool m_Handbrake;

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

        private void Awake()
        {
            m_Rigidbody = GetComponent<Rigidbody>();

            // The placeholder body is tall, so keep the mass low to reduce rollovers.
            m_Rigidbody.centerOfMass = m_CenterOfMass;
        }

        private void Update()
        {
            m_Throttle = Input.GetAxisRaw("Vertical");
            m_Steering = Input.GetAxis("Horizontal");
            m_Handbrake = Input.GetKey(KeyCode.Space);
        }

        private void FixedUpdate()
        {
            if (!HasRequiredReferences())
            {
                return;
            }

            float forwardSpeed = Vector3.Dot(m_Rigidbody.linearVelocity, transform.forward);
            float driveInput = m_Handbrake ? 0f : m_Throttle;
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

            if (m_Handbrake)
            {
                brakeTorque = m_BrakeTorque;
            }

            ApplyDrive(motorTorque, brakeTorque);
            ApplySteering(forwardSpeed);
            ApplyDownforce(forwardSpeed);
            ApplyAntiRoll(m_FrontLeftWheel, m_FrontRightWheel);
            ApplyAntiRoll(m_RearLeftWheel, m_RearRightWheel);
        }

        private void LateUpdate()
        {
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

        private void ApplySteering(float forwardSpeed)
        {
            float speedBlend = Mathf.Clamp01(Mathf.Abs(forwardSpeed) / m_MaxForwardSpeed);
            float steerAngle = m_MaxSteerAngle * (1f - m_HighSpeedSteerReduction * speedBlend) * m_Steering;

            m_FrontLeftWheel.steerAngle = steerAngle;
            m_FrontRightWheel.steerAngle = steerAngle;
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

        private bool HasRequiredReferences()
        {
            if (m_FrontLeftWheel != null &&
                m_FrontRightWheel != null &&
                m_RearLeftWheel != null &&
                m_RearRightWheel != null)
            {
                return true;
            }

            Debug.LogError("PlaceholderCarController is missing wheel collider references.", this);
            enabled = false;
            return false;
        }
    }
}
