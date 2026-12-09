using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace DriverTimes2.Vehicles
{
    /// <summary>
    /// B03/B06/B07 server-authoritative shared car. B07 spawns one car per team;
    /// the server assigns each connected player a team and role by join order,
    /// and only the assigned owner can drive the matching half of that team car.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    [RequireComponent(typeof(NetworkTransform))]
    [RequireComponent(typeof(NetworkRigidbody))]
    [RequireComponent(typeof(PlaceholderCarController))]
    public sealed class SharedCarNetworkController : NetworkBehaviour
    {
        public const ulong NoClient = ulong.MaxValue;

        [SerializeField] private CarTeam m_Team = CarTeam.Team1;

        private readonly NetworkVariable<CarTeam> m_TeamId = new NetworkVariable<CarTeam>(
            CarTeam.None,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<ulong> m_SteeringClientId = new NetworkVariable<ulong>(
            NoClient,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<ulong> m_PedalsClientId = new NetworkVariable<ulong>(
            NoClient,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<float> m_SteerAngle = new NetworkVariable<float>(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<float> m_WheelSpinDegrees = new NetworkVariable<float>(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private PlaceholderCarController m_Car;
        private SteeringInput m_SteeringInput;
        private PedalsInput m_PedalsInput;
        private float m_ServerSteering;
        private float m_ServerThrottle;
        private bool m_ServerHandbrake;
        private string m_RoleStatusMessage = "Waiting for server role assignment.";
        private bool m_SubscribedToAssignments;
        private CarFollowCamera m_FollowCamera;
        private bool m_CameraBoundToLocalRole;

        public CarTeam Team => m_TeamId.Value == CarTeam.None ? m_Team : m_TeamId.Value;
        public ulong SteeringClientId => m_SteeringClientId.Value;
        public ulong PedalsClientId => m_PedalsClientId.Value;
        public float ReplicatedSteerAngle => m_SteerAngle.Value;
        public float ReplicatedWheelSpinDegrees => m_WheelSpinDegrees.Value;
        public string RoleStatusMessage => m_RoleStatusMessage;

        /// <summary>Live steering value sampled from this instance's keyboard role.</summary>
        public float LocalSteering => m_SteeringInput != null ? m_SteeringInput.Steering : 0f;

        /// <summary>Live pedal value sampled from this instance's keyboard role.</summary>
        public float LocalThrottle => m_PedalsInput != null ? m_PedalsInput.Throttle : 0f;

        /// <summary>Live handbrake value sampled from this instance's keyboard role.</summary>
        public bool LocalHandbrake => m_PedalsInput != null && m_PedalsInput.Handbrake;

        /// <summary>Signed speed reported by the local car controller.</summary>
        public float LocalSpeedKph => m_Car != null ? m_Car.SpeedKph : 0f;

        /// <summary>Configures the team before the car is spawned by the server.</summary>
        public void ConfigureTeam(CarTeam team)
        {
            m_Team = team;
        }

        public override void OnNetworkSpawn()
        {
            m_Car = GetComponent<PlaceholderCarController>();
            m_SteeringInput = GetComponent<SteeringInput>();
            m_PedalsInput = GetComponent<PedalsInput>();

            if (m_Car == null)
            {
                Debug.LogError("[B06] Networked car has no PlaceholderCarController.", this);
                enabled = false;
                return;
            }

            if (IsServer)
            {
                m_TeamId.Value = m_Team;
                m_SteeringClientId.Value = NoClient;
                m_PedalsClientId.Value = NoClient;
                m_ServerSteering = 0f;
                m_ServerThrottle = 0f;
                m_ServerHandbrake = false;

                m_Car.UseServerNetworkInput();
                m_Car.SetServerNetworkInput(0f, 0f, false);

                NetworkManager.OnClientConnectedCallback += HandleClientConnected;
                NetworkManager.OnClientDisconnectCallback += HandleClientDisconnected;

                SubscribeToAssignments();
                RefreshAssignedOwners();
                m_RoleStatusMessage = $"Server ready. {Team} is waiting for assigned players.";
            }
            else
            {
                // NetworkRigidbody makes remote cars kinematic. Stop local physics
                // and show the state produced by the server instead.
                m_Car.UseClientNetworkState();
                m_Car.ApplyReplicatedState(m_SteerAngle.Value, m_WheelSpinDegrees.Value);
            }

            TryBindCamera();
        }

        public override void OnNetworkDespawn()
        {
            m_CameraBoundToLocalRole = false;

            if (IsServer && NetworkManager != null)
            {
                NetworkManager.OnClientConnectedCallback -= HandleClientConnected;
                NetworkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
                UnsubscribeFromAssignments();
            }
        }

        private void Update()
        {
            if (!IsSpawned || m_Car == null)
            {
                return;
            }

            if (IsServer)
            {
                // Late-bind in case the assignment object spawned after this car.
                SubscribeToAssignments();
                RefreshAssignedOwners();

                m_SteerAngle.Value = m_Car.SteerAngle;
                m_WheelSpinDegrees.Value = m_Car.WheelSpinDegrees;
            }
            else
            {
                m_Car.ApplyReplicatedState(m_SteerAngle.Value, m_WheelSpinDegrees.Value);
            }

            // The assignment can arrive after the car spawns, so keep looking
            // until this client is bound to its own team car.
            if (!m_CameraBoundToLocalRole)
            {
                TryBindCamera();
            }
        }

        /// <summary>
        /// B06 uses server-side join-order assignment. Manual role requests are
        /// accepted only when they match the server-assigned slot for this car.
        /// </summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestRoleRpc(int requestedRoleValue, RpcParams rpcParams = default)
        {
            if (!IsServer)
            {
                return;
            }

            ulong sender = rpcParams.Receive.SenderClientId;
            var requestedRole = (SharedCarRole)requestedRoleValue;

            if (requestedRole == SharedCarRole.None)
            {
                SendRoleStatus(sender, "Roles are assigned by the server in B06. Rejoin to get a different slot.");
                return;
            }

            if (SessionRoleAssignment.Instance == null)
            {
                SendRoleStatus(sender, "Role assignment is not ready yet.");
                return;
            }

            if (!SessionRoleAssignment.Instance.TryGetAssignment(sender, out PlayerAssignmentEntry assignment))
            {
                SendRoleStatus(sender, "No role slot is assigned to this client. The session supports 4 players.");
                return;
            }

            if (assignment.Team != Team || assignment.Role != requestedRole)
            {
                SendRoleStatus(sender, $"Server assigned you to {assignment.Team} {assignment.Role}. Manual role swaps are disabled.");
                return;
            }

            RefreshAssignedOwners();
            SendRoleStatus(sender, $"Assigned: {assignment.Team} {assignment.Role}.");
        }

        /// <summary>
        /// Continuous role input. Unreliable delivery is intentional: stale input
        /// is replaced by the next packet and only the server applies it.
        /// </summary>
        [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Everyone)]
        public void SubmitInputRpc(float steering, float throttle, bool handbrake, RpcParams rpcParams = default)
        {
            if (!IsServer)
            {
                return;
            }

            ulong sender = rpcParams.Receive.SenderClientId;
            bool isSteeringOwner = m_SteeringClientId.Value == sender;
            bool isPedalsOwner = m_PedalsClientId.Value == sender;

            if (!isSteeringOwner && !isPedalsOwner)
            {
                return;
            }

            if (isSteeringOwner)
            {
                m_ServerSteering = Mathf.Clamp(steering, -1f, 1f);
            }

            if (isPedalsOwner)
            {
                m_ServerThrottle = Mathf.Clamp(throttle, -1f, 1f);
                m_ServerHandbrake = handbrake;
            }

            m_Car.SetServerNetworkInput(m_ServerSteering, m_ServerThrottle, m_ServerHandbrake);
        }

        public SharedCarRole GetRoleForClient(ulong clientId)
        {
            if (m_SteeringClientId.Value == clientId)
            {
                return SharedCarRole.Steering;
            }

            if (m_PedalsClientId.Value == clientId)
            {
                return SharedCarRole.Pedals;
            }

            return SharedCarRole.None;
        }

        public SharedCarRole LocalRole =>
            IsSpawned && NetworkManager != null
                ? GetRoleForClient(NetworkManager.LocalClientId)
                : SharedCarRole.None;

        private void HandleClientConnected(ulong clientId)
        {
            RefreshAssignedOwners();
        }

        private void HandleClientDisconnected(ulong clientId)
        {
            RefreshAssignedOwners();
        }

        private void HandleAssignmentsChanged(NetworkListEvent<PlayerAssignmentEntry> changeEvent)
        {
            RefreshAssignedOwners();
        }

        private void SubscribeToAssignments()
        {
            if (m_SubscribedToAssignments || SessionRoleAssignment.Instance == null)
            {
                return;
            }

            SessionRoleAssignment.Instance.Assignments.OnListChanged += HandleAssignmentsChanged;
            m_SubscribedToAssignments = true;
        }

        private void UnsubscribeFromAssignments()
        {
            if (!m_SubscribedToAssignments || SessionRoleAssignment.Instance == null)
            {
                m_SubscribedToAssignments = false;
                return;
            }

            SessionRoleAssignment.Instance.Assignments.OnListChanged -= HandleAssignmentsChanged;
            m_SubscribedToAssignments = false;
        }

        private void RefreshAssignedOwners()
        {
            if (!IsServer)
            {
                return;
            }

            ulong steeringOwner = NoClient;
            ulong pedalsOwner = NoClient;

            if (SessionRoleAssignment.Instance != null)
            {
                SessionRoleAssignment.Instance.TryGetClientForSlot(Team, SharedCarRole.Steering, out steeringOwner);
                SessionRoleAssignment.Instance.TryGetClientForSlot(Team, SharedCarRole.Pedals, out pedalsOwner);
            }

            if (m_SteeringClientId.Value != steeringOwner)
            {
                m_SteeringClientId.Value = steeringOwner;
                m_ServerSteering = 0f;
            }

            if (m_PedalsClientId.Value != pedalsOwner)
            {
                m_PedalsClientId.Value = pedalsOwner;
                m_ServerThrottle = 0f;
                m_ServerHandbrake = false;
            }

            m_Car.SetServerNetworkInput(m_ServerSteering, m_ServerThrottle, m_ServerHandbrake);
        }

        private void TryBindCamera()
        {
            if (m_FollowCamera == null)
            {
                m_FollowCamera = FindFirstObjectByType<CarFollowCamera>();
                if (m_FollowCamera == null)
                {
                    return;
                }
            }

            // B07 still has one local follow camera (B08 makes it independent
            // per player). Bind it to the car this client is assigned to; Team 1
            // is only the initial fallback while the assignment is unknown.
            SharedCarRole localRole = LocalRole;
            bool isLocalTeamCar = localRole != SharedCarRole.None;

            if (!isLocalTeamCar)
            {
                bool shouldUseFallback =
                    m_FollowCamera.Target == null && Team == CarTeam.Team1;
                if (!shouldUseFallback)
                {
                    return;
                }
            }

            var smoother = GetComponent<RemoteVehicleSmoother>();
            m_FollowCamera.SetTarget(smoother != null ? smoother.RenderTransform : transform);
            m_CameraBoundToLocalRole = isLocalTeamCar;
        }

        private void SendRoleStatus(ulong clientId, string message)
        {
            if (NetworkManager == null)
            {
                m_RoleStatusMessage = message;
                return;
            }

            if (clientId == NetworkManager.LocalClientId)
            {
                m_RoleStatusMessage = message;
                return;
            }

            RoleStatusRpc(message, RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams)]
        private void RoleStatusRpc(string message, RpcParams rpcParams = default)
        {
            m_RoleStatusMessage = message;
        }
    }
}
