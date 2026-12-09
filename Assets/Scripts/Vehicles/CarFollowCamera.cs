using UnityEngine;

namespace DriverTimes2.Vehicles
{
    /// <summary>
    /// B01 offline camera: follows the placeholder car from behind.
    /// Per-player mouse orbit comes later with the T-B08 camera work.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CarFollowCamera : MonoBehaviour
    {
        [SerializeField] private Transform m_Target;
        [SerializeField] private Vector3 m_Offset = new Vector3(0f, 3.8f, -8.5f);
        [SerializeField] private float m_LookHeight = 1.6f;
        [SerializeField, Min(0f)] private float m_PositionSharpness = 8f;
        [SerializeField, Min(0f)] private float m_RotationSharpness = 10f;

        /// <summary>Current follow target.</summary>
        public Transform Target => m_Target;

        /// <summary>
        /// Lets a dynamically spawned car become the camera target. The B03
        /// scene has no car in the scene file, so the server-owned car calls this
        /// when it spawns locally.
        /// </summary>
        public void SetTarget(Transform target)
        {
            m_Target = target;
        }

        private void LateUpdate()
        {
            if (m_Target == null)
            {
                return;
            }

            Vector3 desiredPosition = m_Target.TransformPoint(m_Offset);
            float positionBlend = 1f - Mathf.Exp(-m_PositionSharpness * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, desiredPosition, positionBlend);

            Vector3 lookTarget = m_Target.position + Vector3.up * m_LookHeight;
            Quaternion desiredRotation = Quaternion.LookRotation(lookTarget - transform.position, Vector3.up);
            float rotationBlend = 1f - Mathf.Exp(-m_RotationSharpness * Time.deltaTime);
            transform.rotation = Quaternion.Slerp(transform.rotation, desiredRotation, rotationBlend);
        }
    }
}
