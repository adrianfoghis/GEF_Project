using Unity.Netcode;
using UnityEngine;

namespace DriverTimes2.Networking
{
    /// <summary>
    /// A04 sync spike: spawns the moving test cube once when the local peer is the
    /// host. Netcode for GameObjects replicates the spawned object to every client.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TestCubeSpawner : MonoBehaviour
    {
        [SerializeField] private GameObject m_NetworkPrefab;

        private NetworkManager m_NetworkManager;
        private NetworkObject m_SpawnedCube;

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
                // The server owns the cube; clients only receive the spawn.
                m_SpawnedCube = null;
                return;
            }

            if (m_SpawnedCube != null && m_SpawnedCube.IsSpawned)
            {
                return;
            }

            SpawnCube();
        }

        private bool ResolveNetworkManager()
        {
            var bootstrap = NetworkBootstrap.Instance;
            m_NetworkManager = bootstrap != null ? bootstrap.NetworkManager : null;
            return m_NetworkManager != null;
        }

        private void SpawnCube()
        {
            if (m_NetworkPrefab == null)
            {
                Debug.LogError("[A04] Test cube prefab is not assigned; cannot spawn the test object.", this);
                enabled = false;
                return;
            }

            GameObject instance = Instantiate(m_NetworkPrefab);
            var networkObject = instance.GetComponent<NetworkObject>();
            if (networkObject == null)
            {
                Debug.LogError("[A04] Test cube prefab has no NetworkObject; cannot spawn it.", this);
                Destroy(instance);
                enabled = false;
                return;
            }

            networkObject.Spawn();
            m_SpawnedCube = networkObject;
        }
    }
}
