using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace DriverTimes2.Vehicles
{
    /// <summary>
    /// B06: server-authoritative role assignment by join order.
    /// The first four connected clients fill the four fixed slots:
    /// Team 1 Steering, Team 1 Pedals, Team 2 Steering, Team 2 Pedals.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SessionRoleAssignment : NetworkBehaviour
    {
        public static SessionRoleAssignment Instance { get; private set; }

        public const int MaxPlayers = 4;

        private static readonly PlayerAssignmentEntry[] SlotTemplate =
        {
            new PlayerAssignmentEntry(SharedCarNetworkController.NoClient, CarTeam.Team1, SharedCarRole.Steering),
            new PlayerAssignmentEntry(SharedCarNetworkController.NoClient, CarTeam.Team1, SharedCarRole.Pedals),
            new PlayerAssignmentEntry(SharedCarNetworkController.NoClient, CarTeam.Team2, SharedCarRole.Steering),
            new PlayerAssignmentEntry(SharedCarNetworkController.NoClient, CarTeam.Team2, SharedCarRole.Pedals),
        };

        private readonly NetworkList<PlayerAssignmentEntry> m_Assignments = new NetworkList<PlayerAssignmentEntry>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkList<PlayerAssignmentEntry> Assignments => m_Assignments;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[B06] Duplicate SessionRoleAssignment ignored.", this);
                return;
            }

            Instance = this;
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                InitializeSlots();
                NetworkManager.OnClientConnectedCallback += HandleClientConnected;
                NetworkManager.OnClientDisconnectCallback += HandleClientDisconnected;
                AssignExistingClients();
            }
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer && NetworkManager != null)
            {
                NetworkManager.OnClientConnectedCallback -= HandleClientConnected;
                NetworkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
            }
        }

        public override void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            base.OnDestroy();
        }

        private void InitializeSlots()
        {
            m_Assignments.Clear();
            for (int i = 0; i < SlotTemplate.Length; i++)
            {
                m_Assignments.Add(SlotTemplate[i]);
            }
        }

        private void AssignExistingClients()
        {
            foreach (ulong clientId in NetworkManager.ConnectedClientsIds)
            {
                AssignClientIfNeeded(clientId);
            }
        }

        private void HandleClientConnected(ulong clientId)
        {
            AssignClientIfNeeded(clientId);
        }

        private void HandleClientDisconnected(ulong clientId)
        {
            // B06 only requires assignment by join order. Clearing the slot keeps
            // state honest and makes reconnect/manual testing predictable; G01/G02
            // will define full disconnect race behavior later.
            for (int i = 0; i < m_Assignments.Count; i++)
            {
                PlayerAssignmentEntry entry = m_Assignments[i];
                if (entry.ClientId != clientId)
                {
                    continue;
                }

                entry.ClientId = SharedCarNetworkController.NoClient;
                m_Assignments[i] = entry;
                Debug.Log($"[B06] Cleared assignment slot {entry.Team} {entry.Role} (client {clientId} disconnected).", this);
                return;
            }
        }

        private void AssignClientIfNeeded(ulong clientId)
        {
            if (TryGetAssignment(clientId, out _))
            {
                return;
            }

            for (int i = 0; i < m_Assignments.Count; i++)
            {
                PlayerAssignmentEntry entry = m_Assignments[i];
                if (entry.ClientId != SharedCarNetworkController.NoClient)
                {
                    continue;
                }

                entry.ClientId = clientId;
                m_Assignments[i] = entry;
                Debug.Log($"[B06] Assigned client {clientId} to {entry.Team} {entry.Role}.", this);
                return;
            }

            Debug.LogWarning($"[B06] No free role slot for client {clientId}; session supports {MaxPlayers} players.", this);
        }

        public bool TryGetAssignment(ulong clientId, out PlayerAssignmentEntry assignment)
        {
            for (int i = 0; i < m_Assignments.Count; i++)
            {
                PlayerAssignmentEntry entry = m_Assignments[i];
                if (entry.ClientId == clientId)
                {
                    assignment = entry;
                    return true;
                }
            }

            assignment = default;
            return false;
        }

        public bool TryGetClientForSlot(CarTeam team, SharedCarRole role, out ulong clientId)
        {
            for (int i = 0; i < m_Assignments.Count; i++)
            {
                PlayerAssignmentEntry entry = m_Assignments[i];
                if (entry.Team == team && entry.Role == role)
                {
                    clientId = entry.ClientId;
                    return clientId != SharedCarNetworkController.NoClient;
                }
            }

            clientId = SharedCarNetworkController.NoClient;
            return false;
        }

        public PlayerAssignmentEntry GetSlot(int index)
        {
            if (index < 0 || index >= m_Assignments.Count)
            {
                return default;
            }

            return m_Assignments[index];
        }

        public int SlotCount => m_Assignments.Count;

        public string BuildSummary(ulong localClientId)
        {
            if (m_Assignments.Count == 0)
            {
                return "Assignments: waiting for server...";
            }

            System.Text.StringBuilder builder = new System.Text.StringBuilder();
            for (int i = 0; i < m_Assignments.Count; i++)
            {
                PlayerAssignmentEntry entry = m_Assignments[i];
                if (i > 0)
                {
                    builder.Append('\n');
                }

                builder.Append(entry.Team);
                builder.Append(' ');
                builder.Append(entry.Role);
                builder.Append(": ");
                builder.Append(FormatOwner(entry.ClientId, localClientId));
            }

            return builder.ToString();
        }

        public static string FormatOwner(ulong ownerId, ulong localClientId)
        {
            if (ownerId == SharedCarNetworkController.NoClient)
            {
                return "open";
            }

            return ownerId == localClientId ? $"client {ownerId} (you)" : $"client {ownerId}";
        }
    }
}
