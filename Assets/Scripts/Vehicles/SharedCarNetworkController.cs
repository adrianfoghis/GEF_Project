using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace DriverTimes2.Vehicles
{
    /// <summary>
    /// B03 server-authoritative shared car. Steering and pedals are separate
    /// roles; each role owner sends its local input to the server, the server
    /// validates it and drives the real car, and clients receive the resulting
    /// transform and wheel state.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    [RequireComponent(typeof(NetworkTransform))]
    [RequireComponent(typeof(NetworkRigidbody))]
    [RequireComponent(typeof(PlaceholderCarController))]
    public sealed class SharedCarNetworkController : NetworkBehaviour
    {
        public const ulong NoClient = ulong.MaxValue;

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
        private string m_RoleStatusMessage = "Waiting for the host to spawn the car.";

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

        public override void OnNetworkSpawn()
        {
            m_Car = GetComponent<PlaceholderCarController>();
            m_SteeringInput = GetComponent<SteeringInput>();
            m_PedalsInput = GetComponent<PedalsInput>();

            if (m_Car == null)
            {
                Debug.LogError("[B03] Networked car has no PlaceholderCarController.", this);
                enabled = false;
                return;
            }

            if (IsServer)
            {
                m_SteeringClientId.Value = NoClient;
                m_PedalsClientId.Value = NoClient;
                m_ServerSteering = 0f;
                m_ServerThrottle = 0f;
                m_ServerHandbrake = false;

                m_Car.UseServerNetworkInput();
                m_Car.SetServerNetworkInput(0f, 0f, false);
                NetworkManager.OnClientDisconnectCallback += HandleClientDisconnected;
                m_RoleStatusMessage = "Server ready. Pick Steering or Pedals on two clients.";
            }
            else
            {
                // NetworkRigidbody makes remote cars kinematic. Stop local physics
                // and show the state produced by the server instead.
                m_Car.UseClientNetworkState();
                m_Car.ApplyReplicatedState(m_SteerAngle.Value, m_WheelSpinDegrees.Value);
            }

            var camera = FindFirstObjectByType<CarFollowCamera>();
            if (camera != null)
            {
                var smoother = GetComponent<RemoteVehicleSmoother>();
                camera.SetTarget(smoother != null ? smoother.RenderTransform : transform);
            }
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer)
            {
                NetworkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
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
                m_SteerAngle.Value = m_Car.SteerAngle;
                m_WheelSpinDegrees.Value = m_Car.WheelSpinDegrees;
            }
            else
            {
                m_Car.ApplyReplicatedState(m_SteerAngle.Value, m_WheelSpinDegrees.Value);
            }
        }

        /// <summary>
        /// Requests one of the two roles for the sending client. The server keeps
        /// at most one client per role; requesting a different role releases the
        /// old one, and requesting an occupied role is refused.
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

            if (requestedRole != SharedCarRole.None &&
                requestedRole != SharedCarRole.Steering &&
                requestedRole != SharedCarRole.Pedals)
            {
                SendRoleStatus(sender, "Unknown role requested.");
                return;
            }

            if (requestedRole == SharedCarRole.Steering &&
                m_SteeringClientId.Value != NoClient &&
                m_SteeringClientId.Value != sender)
            {
                SendRoleStatus(sender, $"Steering is already held by client {m_SteeringClientId.Value}.");
                return;
            }

            if (requestedRole == SharedCarRole.Pedals &&
                m_PedalsClientId.Value != NoClient &&
                m_PedalsClientId.Value != sender)
            {
                SendRoleStatus(sender, $"Pedals are already held by client {m_PedalsClientId.Value}.");
                return;
            }

            ReleaseRolesFor(sender);

            if (requestedRole == SharedCarRole.Steering)
            {
                m_SteeringClientId.Value = sender;
            }
            else if (requestedRole == SharedCarRole.Pedals)
            {
                m_PedalsClientId.Value = sender;
            }

            m_Car.SetServerNetworkInput(m_ServerSteering, m_ServerThrottle, m_ServerHandbrake);

            string message = requestedRole == SharedCarRole.None
                ? "Role released."
                : $"You are now the {requestedRole.ToString().ToLowerInvariant()} player.";
            SendRoleStatus(sender, message);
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

        private void ReleaseRolesFor(ulong clientId)
        {
            bool changed = false;

            if (m_SteeringClientId.Value == clientId)
            {
                m_SteeringClientId.Value = NoClient;
                m_ServerSteering = 0f;
                changed = true;
            }

            if (m_PedalsClientId.Value == clientId)
            {
                m_PedalsClientId.Value = NoClient;
                m_ServerThrottle = 0f;
                m_ServerHandbrake = false;
                changed = true;
            }

            if (changed)
            {
                m_Car.SetServerNetworkInput(m_ServerSteering, m_ServerThrottle, m_ServerHandbrake);
            }
        }

        private void HandleClientDisconnected(ulong clientId)
        {
            ReleaseRolesFor(clientId);
        }

        private void SendRoleStatus(ulong clientId, string message)
        {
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
