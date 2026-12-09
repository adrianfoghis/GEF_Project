using Unity.Netcode;
using DriverTimes2.Networking;
using UnityEngine;

namespace DriverTimes2.Vehicles
{
    /// <summary>
    /// B06: spawns session role assignment and the server-authoritative Team 1
    /// car when the host starts. B07 adds a second car/spawn point for Team 2.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SharedCarSpawner : MonoBehaviour
    {
        [Header("Session state (B06)")]
        [SerializeField] private GameObject m_SessionStatePrefab;

        [Header("Car")]
        [SerializeField] private GameObject m_NetworkPrefab;
        [SerializeField] private Vector3 m_SpawnPosition = new Vector3(0f, 0.4f, 0f);
        [SerializeField] private Vector3 m_SpawnEulerAngles = Vector3.zero;
        [SerializeField] private CarTeam m_Team = CarTeam.Team1;

        private NetworkManager m_NetworkManager;
        private NetworkObject m_SpawnedCar;
        private NetworkObject m_SpawnedSessionState;

        private void Start()
        {
            ResolveNetworkManager();
        }

        private void Update()
        {
            if (m_NetworkManager == null && !ResolveNetworkManager())
            {
                return;
            }

            if (!m_NetworkManager.IsListening || !m_NetworkManager.IsServer)
            {
                // Only the host creates networked objects; clients receive spawns.
                m_SpawnedCar = null;
                m_SpawnedSessionState = null;
                return;
            }

            EnsureSessionState();
            EnsureCar();
        }

        private bool ResolveNetworkManager()
        {
            var bootstrap = NetworkBootstrap.Instance;
            m_NetworkManager = bootstrap != null ? bootstrap.NetworkManager : null;
            return m_NetworkManager != null;
        }

        private void EnsureSessionState()
        {
            if (SessionRoleAssignment.Instance != null)
            {
                return;
            }

            if (m_SpawnedSessionState != null && m_SpawnedSessionState.IsSpawned)
            {
                return;
            }

            if (m_SessionStatePrefab == null)
            {
                Debug.LogError("[B06] Session state prefab is not assigned; cannot spawn role assignment.", this);
                enabled = false;
                return;
            }

            GameObject instance = Instantiate(m_SessionStatePrefab);
            var networkObject = instance.GetComponent<NetworkObject>();
            if (networkObject == null)
            {
                Debug.LogError("[B06] Session state prefab has no NetworkObject; cannot spawn it.", this);
                Destroy(instance);
                enabled = false;
                return;
            }

            networkObject.Spawn();
            m_SpawnedSessionState = networkObject;
        }

        private void EnsureCar()
        {
            if (m_SpawnedCar != null && m_SpawnedCar.IsSpawned)
            {
                return;
            }

            if (m_NetworkPrefab == null)
            {
                Debug.LogError("[B06] Networked car prefab is not assigned; cannot spawn the car.", this);
                enabled = false;
                return;
            }

            GameObject instance = Instantiate(
                m_NetworkPrefab,
                m_SpawnPosition,
                Quaternion.Euler(m_SpawnEulerAngles));

            var networkObject = instance.GetComponent<NetworkObject>();
            if (networkObject == null)
            {
                Debug.LogError("[B06] Networked car prefab has no NetworkObject; cannot spawn it.", this);
                Destroy(instance);
                enabled = false;
                return;
            }

            var sharedCar = instance.GetComponent<SharedCarNetworkController>();
            if (sharedCar != null)
            {
                sharedCar.ConfigureTeam(m_Team);
            }

            networkObject.Spawn();
            m_SpawnedCar = networkObject;
        }
    }
}
