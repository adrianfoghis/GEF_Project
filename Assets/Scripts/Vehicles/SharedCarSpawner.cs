using Unity.Netcode;
using DriverTimes2.Networking;
using UnityEngine;

namespace DriverTimes2.Vehicles
{
    /// <summary>
    /// B03: spawns the single server-authoritative car when the host starts.
    /// Clients receive the same object through Netcode for GameObjects.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SharedCarSpawner : MonoBehaviour
    {
        [SerializeField] private GameObject m_NetworkPrefab;
        [SerializeField] private Vector3 m_SpawnPosition = new Vector3(0f, 0.4f, 0f);
        [SerializeField] private Vector3 m_SpawnEulerAngles = Vector3.zero;

        private NetworkManager m_NetworkManager;
        private NetworkObject m_SpawnedCar;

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
                // Only the host creates the car; clients receive the spawn.
                m_SpawnedCar = null;
                return;
            }

            if (m_SpawnedCar != null && m_SpawnedCar.IsSpawned)
            {
                return;
            }

            SpawnCar();
        }

        private bool ResolveNetworkManager()
        {
            var bootstrap = NetworkBootstrap.Instance;
            m_NetworkManager = bootstrap != null ? bootstrap.NetworkManager : null;
            return m_NetworkManager != null;
        }

        private void SpawnCar()
        {
            if (m_NetworkPrefab == null)
            {
                Debug.LogError("[B03] Networked car prefab is not assigned; cannot spawn the car.", this);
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
                Debug.LogError("[B03] Networked car prefab has no NetworkObject; cannot spawn it.", this);
                Destroy(instance);
                enabled = false;
                return;
            }

            networkObject.Spawn();
            m_SpawnedCar = networkObject;
        }
    }
}
