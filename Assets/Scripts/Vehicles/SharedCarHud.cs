using System.Text;
using DriverTimes2.Networking;
using Unity.Netcode;
using UnityEngine;

namespace DriverTimes2.Vehicles
{
    /// <summary>
    /// B07 test client: shows the two team cars, the server-assigned team/role
    /// slots, and forwards only the local player's assigned control half to the
    /// matching team car.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SharedCarHud : MonoBehaviour
    {
        private const float InputSendInterval = 1f / 30f;
        private const float StatsSampleInterval = 0.5f;
        private const float JitterSmoothing = 0.2f;

        private NetworkBootstrap m_Bootstrap;
        private SessionRoleAssignment m_Assignment;
        private SharedCarNetworkController[] m_Cars = System.Array.Empty<SharedCarNetworkController>();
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
                m_Assignment = null;
                m_Cars = System.Array.Empty<SharedCarNetworkController>();
                m_Car = null;
                m_Smoother = null;
                m_HasPendingRole = false;
                m_CommandLineRoleApplied = false;
                return;
            }

            UpdateNetworkStats();
            ResolveAssignment();
            ResolveLocalCar();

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

        private void ResolveAssignment()
        {
            if (m_Assignment == null)
            {
                m_Assignment = SessionRoleAssignment.Instance;
            }
        }

        private void ResolveLocalCar()
        {
            SharedCarNetworkController[] cars = FindObjectsByType<SharedCarNetworkController>(FindObjectsSortMode.None);
            m_Cars = cars;
            if (cars.Length == 0)
            {
                m_Car = null;
                m_Smoother = null;
                return;
            }

            ulong localClientId = m_Bootstrap.NetworkManager != null
                ? m_Bootstrap.NetworkManager.LocalClientId
                : SharedCarNetworkController.NoClient;

            SharedCarNetworkController fallback = null;
            for (int i = 0; i < cars.Length; i++)
            {
                SharedCarNetworkController car = cars[i];
                if (car == null || !car.IsSpawned)
                {
                    continue;
                }

                if (fallback == null || car.Team == CarTeam.Team1)
                {
                    fallback = car;
                }

                if (car.GetRoleForClient(localClientId) != SharedCarRole.None)
                {
                    m_Car = car;
                    m_Smoother = car.GetComponent<RemoteVehicleSmoother>();
                    return;
                }
            }

            // No local assignment yet: show Team 1 by default while the session
            // assignment is still replicating.
            if (m_Car == null || !m_Car.IsSpawned)
            {
                m_Car = fallback;
                m_Smoother = m_Car != null ? m_Car.GetComponent<RemoteVehicleSmoother>() : null;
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

            const float width = 500f;
            var panelRect = new Rect(Screen.width - width - 16f, 16f, width, 560f);
            GUI.Box(panelRect, GUIContent.none, GUI.skin.box);

            GUILayout.BeginArea(new Rect(panelRect.x + 16f, panelRect.y + 12f, panelRect.width - 32f, panelRect.height - 24f));
            GUILayout.Label("Shared cars - server authoritative", m_TitleStyle);
            GUILayout.Label("B07: one car per team, roles assigned by join order.", m_ValueStyle);
            GUILayout.Space(8f);

            if (m_Bootstrap == null || !m_Bootstrap.IsRunning)
            {
                GUILayout.Label("Host or join a session first.", m_NoticeStyle);
                GUILayout.EndArea();
                return;
            }

            NetworkManager manager = m_Bootstrap.NetworkManager;
            ulong localClientId = manager != null ? manager.LocalClientId : SharedCarNetworkController.NoClient;
            bool isServer = manager != null && manager.IsServer;

            GUILayout.Label($"LOCAL CLIENT {localClientId}", m_RoleStyle);
            DrawAssignments(localClientId);
            DrawCars(localClientId);

            GUILayout.Space(8f);
            if (m_Car == null || !m_Car.IsSpawned)
            {
                GUILayout.Label("Connected. Waiting for the host to spawn the car...", m_NoticeStyle);
                GUILayout.EndArea();
                return;
            }

            PlayerAssignmentEntry localAssignment = default;
            bool hasLocalAssignment = m_Assignment != null && m_Assignment.TryGetAssignment(localClientId, out localAssignment);

            GUILayout.Label($"CAR: {m_Car.Team}", m_RoleStyle);
            GUILayout.Label($"Steering: {SessionRoleAssignment.FormatOwner(m_Car.SteeringClientId, localClientId)}", m_ValueStyle);
            GUILayout.Label($"Pedals: {SessionRoleAssignment.FormatOwner(m_Car.PedalsClientId, localClientId)}", m_ValueStyle);

            GUILayout.Space(10f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Request assigned role", GUILayout.Height(30f)))
            {
                QueueRole(hasLocalAssignment ? localAssignment.Role : SharedCarRole.None);
            }

            if (GUILayout.Button("Release (refused)", GUILayout.Height(30f)))
            {
                QueueRole(SharedCarRole.None);
            }

            GUILayout.EndHorizontal();

            GUILayout.Space(10f);
            if (hasLocalAssignment)
            {
                GUILayout.Label($"Assigned role: {localAssignment.Team} {localAssignment.Role}", m_NoticeStyle);
            }
            else
            {
                GUILayout.Label("Assigned role: none (session full or assignment pending).", m_NoticeStyle);
            }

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
                "The server drives the car. Only the server-assigned player for this team/role can control that half.",
                m_ValueStyle);

            GUILayout.EndArea();
        }

        private void DrawAssignments(ulong localClientId)
        {
            if (m_Assignment == null || m_Assignment.SlotCount == 0)
            {
                GUILayout.Label("Assignments: waiting for server...", m_ValueStyle);
                return;
            }

            GUILayout.Label("Session assignments:", m_ValueStyle);
            for (int i = 0; i < m_Assignment.SlotCount; i++)
            {
                PlayerAssignmentEntry entry = m_Assignment.GetSlot(i);
                GUILayout.Label(
                    $"  {entry.Team} {entry.Role}: {SessionRoleAssignment.FormatOwner(entry.ClientId, localClientId)}",
                    m_ValueStyle);
            }
        }

        private void DrawCars(ulong localClientId)
        {
            int spawnedCount = 0;
            for (int i = 0; i < m_Cars.Length; i++)
            {
                if (m_Cars[i] != null && m_Cars[i].IsSpawned)
                {
                    spawnedCount++;
                }
            }

            GUILayout.Space(6f);
            GUILayout.Label($"Team cars in session: {spawnedCount}/2", m_ValueStyle);

            for (int i = 0; i < m_Cars.Length; i++)
            {
                SharedCarNetworkController car = m_Cars[i];
                if (car == null || !car.IsSpawned)
                {
                    continue;
                }

                GUILayout.Label(
                    $"  {car.Team}: steering {SessionRoleAssignment.FormatOwner(car.SteeringClientId, localClientId)}, " +
                    $"pedals {SessionRoleAssignment.FormatOwner(car.PedalsClientId, localClientId)}",
                    m_ValueStyle);
            }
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
