using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace DriverTimes2.Networking
{
    /// <summary>
    /// A04 sync spike: a server-authoritative cube that orbits a fixed point.
    /// The server moves the transform; <see cref="NetworkTransform"/> replicates
    /// the pose and interpolates it on remote clients.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    [RequireComponent(typeof(NetworkTransform))]
    public sealed class MovingTestCube : NetworkBehaviour
    {
        [Header("Motion (evaluated on the server)")]
        [SerializeField] private Vector3 m_Center = new Vector3(0f, 1.5f, 0f);
        [SerializeField] private float m_Radius = 3f;
        [SerializeField] private float m_AngularSpeed = 1.2f;

        private NetworkTransform m_NetworkTransform;
        private float m_Elapsed;

        private void Awake()
        {
            m_NetworkTransform = GetComponent<NetworkTransform>();
        }

        public override void OnNetworkSpawn()
        {
            if (m_NetworkTransform != null)
            {
                // Smooth remote motion between network ticks.
                m_NetworkTransform.Interpolate = true;
            }

            if (!IsServer)
            {
                return;
            }

            m_Elapsed = 0f;
            ApplyPose(0f);
        }

        private void Update()
        {
            if (!IsSpawned || !IsServer)
            {
                return;
            }

            m_Elapsed += Time.deltaTime;
            ApplyPose(m_Elapsed);
        }

        private void ApplyPose(float elapsed)
        {
            float angle = elapsed * m_AngularSpeed;
            var offset = new Vector3(Mathf.Sin(angle) * m_Radius, 0f, Mathf.Cos(angle) * m_Radius);
            transform.SetPositionAndRotation(
                m_Center + offset,
                Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f));
        }
    }
}
