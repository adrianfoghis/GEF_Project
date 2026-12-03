using UnityEngine;

namespace DriverTimes2.Vehicles
{
    /// <summary>
    /// Steering half of the shared-car controls. Owns only left/right steering so
    /// the Pedals player cannot take over the wheel (and vice versa).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SteeringInput : MonoBehaviour
    {
        [Tooltip("Input Manager axis read by the steering player. Horizontal covers A/D, the left/right arrows and a gamepad stick.")]
        [SerializeField] private string m_AxisName = "Horizontal";

        [Tooltip("Read the axis without smoothing. Leave off for the smooth B01 steering feel.")]
        [SerializeField] private bool m_UseRawInput;

        /// <summary>Steering command in the range -1 (left) to 1 (right).</summary>
        public float Steering { get; private set; }

        private void Update()
        {
            Steering = m_UseRawInput ? Input.GetAxisRaw(m_AxisName) : Input.GetAxis(m_AxisName);
        }

        private void OnDisable()
        {
            Steering = 0f;
        }
    }
}
