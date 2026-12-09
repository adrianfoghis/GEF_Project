using System.Text;
using DriverTimes2.Networking;
using Unity.Netcode;
using UnityEngine;

namespace DriverTimes2.Vehicles
{
    /// <summary>
    /// B03 test client: lets each player claim the steering or pedals role and
    /// forwards only that role's keyboard values to the server. The panel also
    /// shows which client owns each half of the shared car.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SharedCarHud : MonoBehaviour
    {
        private const float InputSendInterval = 1f / 30f;
        private const float StatsSampleInterval = 0.5f;
        private const float JitterSmoothing = 0.2f;

        private NetworkBootstrap m_Bootstrap;
        private SharedCarNetworkController m_Car;
        private RemoteVehicleSmoother m_Smoother;
        private SharedCarRole m_PendingRole;
        private bool m_HasPendingRole;
        private bool m_CommandLineRoleApplied;
        private float m_NextInputSendTime;
        private float m_NextStatsSampleTime;
        private float m_MeasuredRttMs;
        private float m_MeasuredJitterMs;
        private float m_LastRttSampleMs = -1f;
        private bool m_HasJitterSample;

        private GUIStyle m_TitleStyle;
        private GUIStyle m_RoleStyle;
        private GUIStyle m_ValueStyle;
        private GUIStyle m_NoticeStyle;

        private void Update()
        {
            ResolveBootstrap();

            if (m_Bootstrap == null || !m_Bootstrap.IsRunning)
            {
                ResetNetworkStats();
                m_Car = null;
                m_Smoother = null;
                m_HasPendingRole = false;
                m_CommandLineRoleApplied = false;
                return;
            }

            UpdateNetworkStats();

            if (m_Car == null)
            {
                m_Car = FindFirstObjectByType<SharedCarNetworkController>();
            }

            if (m_Smoother == null)
            {
                m_Smoother = FindFirstObjectByType<RemoteVehicleSmoother>();
            }

            if (m_Car == null || !m_Car.IsSpawned)
            {
                return;
            }

            if (m_HasPendingRole)
            {
                m_Car.RequestRoleRpc((int)m_PendingRole);
                m_HasPendingRole = false;
            }

            if (!m_CommandLineRoleApplied)
            {
                SharedCarRole requested = ParseRole(m_Bootstrap.RequestedRole);
                if (requested != SharedCarRole.None)
                {
                    m_Car.RequestRoleRpc((int)requested);
                }

                m_CommandLineRoleApplied = true;
            }

            if (m_Car.LocalRole != SharedCarRole.None && Time.unscaledTime >= m_NextInputSendTime)
            {
                m_Car.SubmitInputRpc(
                    m_Car.LocalSteering,
                    m_Car.LocalThrottle,
                    m_Car.LocalHandbrake);

                m_NextInputSendTime = Time.unscaledTime + InputSendInterval;
            }
        }

        private void ResolveBootstrap()
        {
            if (m_Bootstrap == null)
            {
                m_Bootstrap = NetworkBootstrap.Instance;
            }
        }

        /// <summary>
        /// Samples the transport round-trip time on remote clients and derives a
        /// smoothed jitter figure. The host reads each client's RTT directly
        /// because its own transport RTT is always zero.
        /// </summary>
        private void UpdateNetworkStats()
        {
            NetworkManager manager = m_Bootstrap.NetworkManager;
            if (manager == null || manager.IsServer || Time.unscaledTime < m_NextStatsSampleTime)
            {
                return;
            }

            NetworkTransport transport = manager.NetworkConfig.NetworkTransport;
            if (transport == null)
            {
                return;
            }

            m_NextStatsSampleTime = Time.unscaledTime + StatsSampleInterval;

            float rttMs = transport.GetCurrentRtt(NetworkManager.ServerClientId);
            if (m_LastRttSampleMs >= 0f)
            {
                float deltaMs = Mathf.Abs(rttMs - m_LastRttSampleMs);
                m_MeasuredJitterMs = m_HasJitterSample
                    ? Mathf.Lerp(m_MeasuredJitterMs, deltaMs, JitterSmoothing)
                    : deltaMs;
                m_HasJitterSample = true;
            }

            m_LastRttSampleMs = rttMs;
            m_MeasuredRttMs = rttMs;
        }

        private void ResetNetworkStats()
        {
            m_NextStatsSampleTime = 0f;
            m_MeasuredRttMs = 0f;
            m_MeasuredJitterMs = 0f;
            m_LastRttSampleMs = -1f;
            m_HasJitterSample = false;
        }

        private string BuildHostRttSummary()
        {
            NetworkManager manager = m_Bootstrap.NetworkManager;
            NetworkTransport transport = manager != null ? manager.NetworkConfig.NetworkTransport : null;
            if (manager == null || transport == null)
            {
                return "RTT: unavailable";
            }

            var summary = new StringBuilder();
            foreach (ulong clientId in manager.ConnectedClientsIds)
            {
                if (clientId == manager.LocalClientId)
                {
                    continue;
                }

                if (summary.Length > 0)
                {
                    summary.Append(", ");
                }

                summary.Append($"client {clientId} {transport.GetCurrentRtt(clientId)} ms");
            }

            return summary.Length == 0
                ? "RTT: no remote clients yet"
                : $"RTT (host view): {summary}";
        }

        private void OnGUI()
        {
            EnsureStyles();

            const float width = 470f;
            var panelRect = new Rect(Screen.width - width - 16f, 16f, width, 500f);
            GUI.Box(panelRect, GUIContent.none, GUI.skin.box);

            GUILayout.BeginArea(new Rect(panelRect.x + 16f, panelRect.y + 12f, panelRect.width - 32f, panelRect.height - 24f));
            GUILayout.Label("Shared car - server authoritative", m_TitleStyle);
            GUILayout.Label("B03 test: two clients claim one role each.", m_ValueStyle);
            GUILayout.Space(8f);

            if (m_Bootstrap == null || !m_Bootstrap.IsRunning)
            {
                GUILayout.Label("Host or join a session first.", m_NoticeStyle);
                GUILayout.EndArea();
                return;
            }

            if (m_Car == null || !m_Car.IsSpawned)
            {
                GUILayout.Label("Connected. Waiting for the host to spawn the car...", m_NoticeStyle);
                GUILayout.EndArea();
                return;
            }

            ulong localClientId = m_Bootstrap.NetworkManager.LocalClientId;
            bool isServer = m_Bootstrap.NetworkManager.IsServer;
            GUILayout.Label($"LOCAL CLIENT {localClientId} - {RoleName(m_Car.LocalRole)}", m_RoleStyle);
            GUILayout.Label($"Steering: {OwnerLabel(m_Car.SteeringClientId, localClientId)}", m_ValueStyle);
            GUILayout.Label($"Pedals: {OwnerLabel(m_Car.PedalsClientId, localClientId)}", m_ValueStyle);

            GUILayout.Space(10f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Take Steering", GUILayout.Height(30f)))
            {
                QueueRole(SharedCarRole.Steering);
            }

            if (GUILayout.Button("Take Pedals", GUILayout.Height(30f)))
            {
                QueueRole(SharedCarRole.Pedals);
            }

            if (GUILayout.Button("Release", GUILayout.Height(30f)))
            {
                QueueRole(SharedCarRole.None);
            }

            GUILayout.EndHorizontal();

            GUILayout.Space(10f);
            GUILayout.Label($"Status: {m_Car.RoleStatusMessage}", m_NoticeStyle);
            GUILayout.Label($"Speed: {m_Car.LocalSpeedKph,5:0.0} km/h", m_RoleStyle);
            GUILayout.Label(
                isServer
                    ? BuildHostRttSummary()
                    : $"RTT {m_MeasuredRttMs,4:0} ms   jitter {m_MeasuredJitterMs,4:0.0} ms",
                m_ValueStyle);

            if (!isServer && m_Smoother != null && m_Smoother.IsSmoothingActive)
            {
                GUILayout.Label(
                    $"Smoothing: {m_Smoother.RenderDelaySeconds * 1000f,3:0} ms visual delay   " +
                    $"simulated {m_Smoother.SimulatedLatencyMilliseconds,3:0} ms",
                    m_ValueStyle);

                if (GUILayout.Button(
                        "Cycle simulated latency (0 / 100 / 200 ms)",
                        GUILayout.Height(24f)))
                {
                    m_Smoother.CycleSimulatedLatencyMilliseconds();
                }
            }

            GUILayout.Label(
                $"Local steering {m_Car.LocalSteering,5:+0.00;-0.00;0.00}   " +
                $"throttle {m_Car.LocalThrottle,5:+0.00;-0.00;0.00}   " +
                $"handbrake {(m_Car.LocalHandbrake ? "ON" : "off")}",
                m_ValueStyle);

            GUILayout.Space(6f);
            GUILayout.Label(
                "The server drives the car. Steering and pedal values from other clients are ignored.",
                m_ValueStyle);

            GUILayout.EndArea();
        }

        private void QueueRole(SharedCarRole role)
        {
            m_PendingRole = role;
            m_HasPendingRole = true;
        }

        private static SharedCarRole ParseRole(string role)
        {
            if (string.IsNullOrWhiteSpace(role))
            {
                return SharedCarRole.None;
            }

            switch (role.Trim().ToLowerInvariant())
            {
                case "steering":
                case "steer":
                    return SharedCarRole.Steering;
                case "pedals":
                case "pedal":
                    return SharedCarRole.Pedals;
                default:
                    return SharedCarRole.None;
            }
        }

        private static string RoleName(SharedCarRole role)
        {
            switch (role)
            {
                case SharedCarRole.Steering:
                    return "STEERING";
                case SharedCarRole.Pedals:
                    return "PEDALS";
                default:
                    return "NO ROLE";
            }
        }

        private static string OwnerLabel(ulong ownerId, ulong localClientId)
        {
            if (ownerId == SharedCarNetworkController.NoClient)
            {
                return "open";
            }

            return ownerId == localClientId ? $"client {ownerId} (you)" : $"client {ownerId}";
        }

        private void EnsureStyles()
        {
            if (m_TitleStyle != null)
            {
                return;
            }

            m_TitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 18,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.92f, 0.94f, 0.98f) },
            };

            m_RoleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.42f, 0.72f, 1f) },
            };

            m_ValueStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                normal = { textColor = new Color(0.82f, 0.86f, 0.92f) },
                wordWrap = true,
            };

            m_NoticeStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Italic,
                normal = { textColor = new Color(0.98f, 0.78f, 0.42f) },
                wordWrap = true,
            };
        }
    }
}
