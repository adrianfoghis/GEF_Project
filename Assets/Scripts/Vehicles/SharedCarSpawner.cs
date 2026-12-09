using System;
using Unity.Netcode;
using DriverTimes2.Networking;
using UnityEngine;

namespace DriverTimes2.Vehicles
{
    /// <summary>
    /// B07: spawns session role assignment and one server-authoritative car per
    /// team when the host starts. Each car is configured with its team before it
    /// is spawned so the server can route that team's role input to it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SharedCarSpawner : MonoBehaviour
    {
        [Serializable]
        public struct TeamSpawnPoint
        {
            public CarTeam Team;
            public Vector3 Position;
            public Vector3 EulerAngles;
        }

        [Header("Session state (B06)")]
        [SerializeField] private GameObject m_SessionStatePrefab;

        [Header("Cars")]
        [SerializeField] private GameObject m_NetworkPrefab;

        [Tooltip("One spawn point per team car. Positions are world-space.")]
        [SerializeField]
        private TeamSpawnPoint[] m_TeamSpawns =
        {
            new TeamSpawnPoint
            {
                Team = CarTeam.Team1,
                Position = new Vector3(0f, 0.4f, 0f),
                EulerAngles = Vector3.zero,
            },
            new TeamSpawnPoint
            {
                Team = CarTeam.Team2,
                Position = new Vector3(-8f, 0.4f, 0f),
                EulerAngles = Vector3.zero,
            },
        };

        private NetworkManager m_NetworkManager;
        private NetworkObject[] m_SpawnedCars;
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
                m_SpawnedCars = null;
                m_SpawnedSessionState = null;
                return;
            }

            EnsureSessionState();
            EnsureCars();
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
                Debug.LogError("[B07] Session state prefab is not assigned; cannot spawn role assignment.", this);
                enabled = false;
                return;
            }

            GameObject instance = Instantiate(m_SessionStatePrefab);
            var networkObject = instance.GetComponent<NetworkObject>();
            if (networkObject == null)
            {
                Debug.LogError("[B07] Session state prefab has no NetworkObject; cannot spawn it.", this);
                Destroy(instance);
                enabled = false;
                return;
            }

            networkObject.Spawn();
            m_SpawnedSessionState = networkObject;
        }

        private void EnsureCars()
        {
            if (m_TeamSpawns == null || m_TeamSpawns.Length == 0)
            {
                Debug.LogError("[B07] No team spawn points are configured; cannot spawn the cars.", this);
                enabled = false;
                return;
            }

            if (m_SpawnedCars == null || m_SpawnedCars.Length != m_TeamSpawns.Length)
            {
                m_SpawnedCars = new NetworkObject[m_TeamSpawns.Length];
            }

            for (int i = 0; i < m_TeamSpawns.Length; i++)
            {
                NetworkObject existing = m_SpawnedCars[i];
                if (existing != null && existing.IsSpawned)
                {
                    continue;
                }

                m_SpawnedCars[i] = SpawnCar(m_TeamSpawns[i]);
                if (m_SpawnedCars[i] == null)
                {
                    enabled = false;
                    return;
                }
            }
        }

        private NetworkObject SpawnCar(TeamSpawnPoint spawnPoint)
        {
            if (m_NetworkPrefab == null)
            {
                Debug.LogError("[B07] Networked car prefab is not assigned; cannot spawn the cars.", this);
                return null;
            }

            GameObject instance = Instantiate(
                m_NetworkPrefab,
                spawnPoint.Position,
                Quaternion.Euler(spawnPoint.EulerAngles));
            instance.name = $"B03_NetworkedCar ({spawnPoint.Team})";

            var networkObject = instance.GetComponent<NetworkObject>();
            if (networkObject == null)
            {
                Debug.LogError("[B07] Networked car prefab has no NetworkObject; cannot spawn it.", this);
                Destroy(instance);
                return null;
            }

            var sharedCar = instance.GetComponent<SharedCarNetworkController>();
            if (sharedCar != null)
            {
                sharedCar.ConfigureTeam(spawnPoint.Team);
            }
            else
            {
                Debug.LogError($"[B07] Car prefab has no SharedCarNetworkController; {spawnPoint.Team} cannot be controlled.", this);
            }

            networkObject.Spawn();
            return networkObject;
        }
    }
}
