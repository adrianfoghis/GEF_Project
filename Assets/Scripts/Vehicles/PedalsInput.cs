using UnityEngine;

namespace DriverTimes2.Vehicles
{
    /// <summary>
    /// Pedals half of the shared-car controls. Owns throttle, brake, reverse and
    /// the handbrake, but never steering.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PedalsInput : MonoBehaviour
    {
        [Tooltip("Input Manager axis read by the pedals player. Vertical covers W/S, the up/down arrows and a gamepad stick.")]
        [SerializeField] private string m_ThrottleAxisName = "Vertical";

        [Tooltip("Handbrake belongs to the pedals role.")]
        [SerializeField] private KeyCode m_HandbrakeKey = KeyCode.Space;

        /// <summary>Throttle command in the range -1 (brake/reverse) to 1 (accelerate).</summary>
        public float Throttle { get; private set; }

        /// <summary>True while the pedals player holds the handbrake key.</summary>
        public bool Handbrake { get; private set; }

        private void Update()
        {
            Throttle = Input.GetAxisRaw(m_ThrottleAxisName);
            Handbrake = Input.GetKey(m_HandbrakeKey);
        }

        private void OnDisable()
        {
            Throttle = 0f;
            Handbrake = false;
        }
    }
}
