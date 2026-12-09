using System;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace DriverTimes2.Networking
{
    /// <summary>
    /// Creates the network stack for the A03 host/join spike and exposes a small
    /// host/join API to the runtime UI.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetworkBootstrap : MonoBehaviour
    {
        public const ushort DefaultPort = 7777;
        public const string DefaultAddress = "127.0.0.1";

        public static NetworkBootstrap Instance { get; private set; }

        [Tooltip("Network prefab list used by scenes that replicate spawned objects. Optional.")]
        [SerializeField] private NetworkPrefabsList m_NetworkPrefabs;

        private NetworkManager m_NetworkManager;
        private UnityTransport m_Transport;
        private string m_Status = "Choose Host or Join.";
        private string m_RequestedRole = string.Empty;
        private float m_SimulatedLatencySeconds;
        private bool m_IsLeaving;

        public event Action StatusChanged;

        public NetworkManager NetworkManager => m_NetworkManager;
        public UnityTransport Transport => m_Transport;
        public string Status => m_Status;

        /// <summary>
        /// Optional extra state latency for the B05 smoothing check, set by
        /// -latency &lt;milliseconds&gt;. Zero in normal play.
        /// </summary>
        public float SimulatedLatencySeconds => m_SimulatedLatencySeconds;

        /// <summary>
        /// Optional -role steering|pedals argument for automated B03 clients.
        /// Empty when the player should choose a role in the on-screen panel.
        /// </summary>
        public string RequestedRole => m_RequestedRole;

        public bool IsRunning =>
            m_NetworkManager != null &&
            (m_NetworkManager.IsListening || m_NetworkManager.IsClient || m_NetworkManager.IsServer);

        public bool IsHost => m_NetworkManager != null && m_NetworkManager.IsHost;
        public bool IsClient => m_NetworkManager != null && m_NetworkManager.IsClient;

        public int PlayerCount =>
            m_NetworkManager != null && (m_NetworkManager.IsClient || m_NetworkManager.IsServer)
                ? m_NetworkManager.ConnectedClientsIds.Count
                : 0;

        public IReadOnlyList<ulong> ConnectedClientIds =>
            m_NetworkManager != null ? m_NetworkManager.ConnectedClientsIds : Array.Empty<ulong>();

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            Application.runInBackground = true;

            CreateNetworkManager();
            CreateCameraIfMissing();

            var panel = gameObject.AddComponent<HostJoinPanel>();
            panel.Bind(this);
            ApplyCommandLine(panel);
        }

        /// <summary>
        /// Lets built players skip the buttons for automated multi-instance checks:
        /// -host [-port 7777] or -join [address] [-port 7777].
        /// </summary>
        private void ApplyCommandLine(HostJoinPanel panel)
        {
            string[] args = Environment.GetCommandLineArgs();
            string address = null;
            ushort port = DefaultPort;
            bool host = false;
            bool join = false;

            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i].ToLowerInvariant())
                {
                    case "-host":
                        host = true;
                        break;
                    case "-join":
                        join = true;
                        if (i + 1 < args.Length && !args[i + 1].StartsWith("-"))
                        {
                            address = args[++i];
                        }
                        break;
                    case "-address":
                        if (i + 1 < args.Length)
                        {
                            address = args[++i];
                        }
                        break;
                    case "-port":
                        if (i + 1 < args.Length && ushort.TryParse(args[i + 1], out ushort parsedPort) && parsedPort != 0)
                        {
                            port = parsedPort;
                            i++;
                        }
                        break;
                    case "-role":
                        if (i + 1 < args.Length && !args[i + 1].StartsWith("-"))
                        {
                            m_RequestedRole = args[++i].Trim();
                        }
                        break;
                    case "-latency":
                        if (i + 1 < args.Length &&
                            int.TryParse(args[i + 1], out int latencyMs))
                        {
                            m_SimulatedLatencySeconds = Mathf.Clamp(latencyMs, 0, 500) / 1000f;
                            i++;
                        }
                        break;
                }
            }

            if (address != null)
            {
                panel.SetAddress(address);
            }

            if (port != DefaultPort)
            {
                panel.SetPort(port);
            }

            if (host)
            {
                StartHost(port);
            }
            else if (join)
            {
                StartClient(address ?? DefaultAddress, port);
            }
        }

        private void CreateNetworkManager()
        {
            // NGO requires the NetworkManager on a root GameObject; keep the
            // transport on the same root so it survives alongside the manager.
            var managerObject = new GameObject("NetworkManager");
            m_Transport = managerObject.AddComponent<UnityTransport>();
            m_NetworkManager = managerObject.AddComponent<NetworkManager>();

            var config = new NetworkConfig
            {
                NetworkTransport = m_Transport,
                EnableSceneManagement = false,
                ConnectionApproval = false,
                TickRate = 30,
                EnableNetworkLogs = true,
            };

            if (m_NetworkPrefabs != null)
            {
                config.Prefabs.NetworkPrefabsLists.Add(m_NetworkPrefabs);
            }

            m_NetworkManager.NetworkConfig = config;

            m_NetworkManager.OnClientConnectedCallback += HandleClientConnected;
            m_NetworkManager.OnClientDisconnectCallback += HandleClientDisconnected;
            m_NetworkManager.OnTransportFailure += HandleTransportFailure;
        }

        private void CreateCameraIfMissing()
        {
            if (Camera.main != null)
            {
                return;
            }

            var cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            cameraObject.transform.SetParent(transform, false);
            cameraObject.transform.localPosition = new Vector3(0f, 1f, -10f);

            var sceneCamera = cameraObject.AddComponent<Camera>();
            sceneCamera.clearFlags = CameraClearFlags.SolidColor;
            sceneCamera.backgroundColor = new Color(0.04f, 0.05f, 0.08f, 1f);

            cameraObject.AddComponent<AudioListener>();
        }

        public bool StartHost(ushort port)
        {
            if (IsRunning)
            {
                SetStatus("Already connected. Leave the current session first.");
                return false;
            }

            if (!IsValidPort(port))
            {
                SetStatus("Enter a UDP port between 1 and 65535.");
                return false;
            }

            try
            {
                // Listen on every local interface so another instance or machine can join.
                // Force our values so Unity Transport does not also interpret -port/-ip.
                m_Transport.SetConnectionData(true, DefaultAddress, port, "0.0.0.0");

                if (!m_NetworkManager.StartHost())
                {
                    SetStatus("Host failed. Check the Console; the UDP port may already be in use.");
                    return false;
                }

                m_IsLeaving = false;
                SetStatus($"Hosting on UDP port {port}. Waiting for players...");
                return true;
            }
            catch (Exception exception)
            {
                SetStatus($"Host failed: {exception.Message}");
                return false;
            }
        }

        public bool StartClient(string address, ushort port)
        {
            if (IsRunning)
            {
                SetStatus("Already connected. Leave the current session first.");
                return false;
            }

            if (!IsValidPort(port))
            {
                SetStatus("Enter a UDP port between 1 and 65535.");
                return false;
            }

            address = string.IsNullOrWhiteSpace(address) ? DefaultAddress : address.Trim();

            try
            {
                m_Transport.SetConnectionData(true, address, port);

                if (!m_NetworkManager.StartClient())
                {
                    SetStatus("Join failed. Check the Console for transport errors.");
                    return false;
                }

                m_IsLeaving = false;
                SetStatus($"Connecting to {address}:{port}...");
                return true;
            }
            catch (Exception exception)
            {
                SetStatus($"Join failed: {exception.Message}");
                return false;
            }
        }

        public void Leave()
        {
            if (!IsRunning)
            {
                SetStatus("Not connected.");
                return;
            }

            m_IsLeaving = true;
            SetStatus("Leaving session...");
            m_NetworkManager.Shutdown();
        }

        public void SetStatus(string status)
        {
            if (m_Status == status)
            {
                return;
            }

            m_Status = status;
            StatusChanged?.Invoke();
        }

        private static bool IsValidPort(ushort port) => port != 0;

        private void Update()
        {
            if (m_IsLeaving && !IsRunning)
            {
                m_IsLeaving = false;
                SetStatus("Disconnected. Ready to host or join again.");
            }
        }

        private void HandleClientConnected(ulong clientId)
        {
            if (m_IsLeaving)
            {
                return;
            }

            if (m_NetworkManager.IsHost)
            {
                // StartHost fires this for the host itself; the host status is set by StartHost.
                if (clientId == m_NetworkManager.LocalClientId)
                {
                    return;
                }

                SetStatus($"Client {clientId} joined. Players: {PlayerCount}.");
            }
            else
            {
                SetStatus($"Connected to host as client {clientId}.");
            }
        }

        private void HandleClientDisconnected(ulong clientId)
        {
            if (m_IsLeaving)
            {
                return;
            }

            if (m_NetworkManager.IsHost)
            {
                SetStatus($"Client {clientId} disconnected. Players: {PlayerCount}.");
                return;
            }

            string reason = m_NetworkManager.DisconnectReason;
            SetStatus(string.IsNullOrEmpty(reason)
                ? "Disconnected from host."
                : $"Disconnected from host: {reason}");
        }

        private void HandleTransportFailure()
        {
            m_IsLeaving = false;
            SetStatus("Transport failure. Check the address, port and whether the host is running.");
        }

        private void OnDestroy()
        {
            if (m_NetworkManager != null)
            {
                m_NetworkManager.OnClientConnectedCallback -= HandleClientConnected;
                m_NetworkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
                m_NetworkManager.OnTransportFailure -= HandleTransportFailure;
            }

            if (Instance == this)
            {
                Instance = null;
            }
        }
    }
}
