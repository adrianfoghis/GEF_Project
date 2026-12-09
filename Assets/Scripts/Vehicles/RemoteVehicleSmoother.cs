using DriverTimes2.Networking;
using Unity.Netcode;
using UnityEngine;

namespace DriverTimes2.Vehicles
{
    /// <summary>
    /// B05: remote clients render the car through a timestamped pose buffer.
    /// The networked root always follows the server for physics and future gameplay
    /// checks, while the visual root is interpolated with a fixed small delay so
    /// replicated tick stepping and jitter never reach the screen.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(NetworkObject))]
    public sealed class RemoteVehicleSmoother : NetworkBehaviour
    {
        [Header("Visual hierarchy")]
        [SerializeField] private Transform m_VisualRoot;

        [Header("Buffered interpolation")]
        [Tooltip("How far behind the newest replicated pose the visual car is rendered. Roughly two network ticks.")]
        [SerializeField, Range(0f, 0.5f)] private float m_InterpolationDelaySeconds = 0.05f;

        [Tooltip("How long motion may be projected forward when a state update is late.")]
        [SerializeField, Range(0f, 0.5f)] private float m_MaxExtrapolationSeconds = 0.1f;

        [Tooltip("Safety cap so extrapolation can never throw the car far away.")]
        [SerializeField, Min(0f)] private float m_MaxExtrapolationDistance = 2.5f;

        [SerializeField, Range(0.1f, 3f)] private float m_BufferHistorySeconds = 1f;
        [SerializeField, Range(0.005f, 0.1f)] private float m_MinimumSampleIntervalSeconds = 0.03f;

        [Header("Visual follow")]
        [Tooltip("How quickly the visible car converges on the delayed pose. Higher is snappier, lower is smoother.")]
        [SerializeField, Min(0f)] private float m_FollowSharpness = 28f;

        [Header("Teleport handling")]
        [Tooltip("A larger jump in one frame is treated as a reset/teleport and snaps immediately.")]
        [SerializeField, Min(0.1f)] private float m_SnapDistance = 4f;

        [Tooltip("A larger rotation jump in one frame is treated as a reset/teleport and snaps immediately.")]
        [SerializeField, Range(1f, 180f)] private float m_SnapAngleDegrees = 75f;

        private readonly VehiclePoseBuffer m_Buffer = new VehiclePoseBuffer();
        private float m_SimulatedLatencySeconds;
        private bool m_CanSmooth;
        private bool m_HasLastRootPose;
        private Vector3 m_LastRootPosition;
        private Quaternion m_LastRootRotation;

        /// <summary>Transform the camera and all visible car geometry should follow.</summary>
        public Transform RenderTransform => m_VisualRoot != null ? m_VisualRoot : transform;

        /// <summary>Total visual delay currently applied by the buffer, in seconds.</summary>
        public float RenderDelaySeconds =>
            Mathf.Max(0f, m_InterpolationDelaySeconds + m_SimulatedLatencySeconds);

        /// <summary>Extra delay selected by the test controls, in milliseconds.</summary>
        public int SimulatedLatencyMilliseconds => Mathf.RoundToInt(m_SimulatedLatencySeconds * 1000f);

        /// <summary>True on remote clients while the visual root is being smoothed.</summary>
        public bool IsSmoothingActive => IsSpawned && !IsServer && m_CanSmooth;

        private void Awake()
        {
            if (m_VisualRoot == null)
            {
                Transform child = transform.Find("VisualRoot");
                if (child != null)
                {
                    m_VisualRoot = child;
                }
            }

            m_CanSmooth = m_VisualRoot != null && m_VisualRoot != transform;
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            if (IsServer)
            {
                if (m_VisualRoot != null)
                {
                    m_VisualRoot.localPosition = Vector3.zero;
                    m_VisualRoot.localRotation = Quaternion.identity;
                    m_VisualRoot.localScale = Vector3.one;
                }

                return;
            }

            NetworkBootstrap bootstrap = NetworkBootstrap.Instance;
            if (bootstrap != null)
            {
                m_SimulatedLatencySeconds = Mathf.Clamp(bootstrap.SimulatedLatencySeconds, 0f, 0.5f);
            }

            ResetBufferToCurrentPose();
        }

        public override void OnNetworkDespawn()
        {
            m_Buffer.Clear();
            m_HasLastRootPose = false;
            base.OnNetworkDespawn();
        }

        private void Update()
        {
            if (!IsSpawned || IsServer || !m_CanSmooth)
            {
                return;
            }

            // A teleport is a one-frame jump no car can actually drive, so detect
            // it on the replicated root and snap instead of sweeping the visuals
            // across the map. Comparing against the delayed target would misfire
            // at high speed because the delay itself is a large constant offset.
            // A long frame can move the car several metres legitimately, so scale
            // the allowed jump with frame time before treating it as a reset.
            float allowedJump = m_SnapDistance + 60f * Time.unscaledDeltaTime;
            if (m_HasLastRootPose &&
                (Vector3.Distance(transform.position, m_LastRootPosition) > allowedJump ||
                 Quaternion.Angle(transform.rotation, m_LastRootRotation) > m_SnapAngleDegrees))
            {
                m_LastRootPosition = transform.position;
                m_LastRootRotation = transform.rotation;
                ResetBufferToCurrentPose();
                return;
            }

            m_LastRootPosition = transform.position;
            m_LastRootRotation = transform.rotation;
            m_HasLastRootPose = true;

            double now = Time.unscaledTimeAsDouble;
            m_Buffer.AddIfDue(
                now,
                transform.position,
                transform.rotation,
                m_MinimumSampleIntervalSeconds,
                m_BufferHistorySeconds);

            double renderTime = now - RenderDelaySeconds;
            if (!m_Buffer.TryEvaluate(
                    renderTime,
                    m_MaxExtrapolationSeconds,
                    m_MaxExtrapolationDistance,
                    out Vector3 position,
                    out Quaternion rotation))
            {
                return;
            }

            // The buffer supplies a delayed, interpolated pose; a short exponential
            // follow removes the small velocity changes left by network jitter and
            // by the server's 30 Hz state updates.
            Vector3 visualPosition = m_VisualRoot.position;
            Quaternion visualRotation = m_VisualRoot.rotation;

            if (m_FollowSharpness <= 0f)
            {
                m_VisualRoot.SetPositionAndRotation(position, rotation);
                return;
            }

            float blend = 1f - Mathf.Exp(-m_FollowSharpness * Time.unscaledDeltaTime);
            m_VisualRoot.SetPositionAndRotation(
                Vector3.Lerp(visualPosition, position, blend),
                Quaternion.Slerp(visualRotation, rotation, blend));
        }

        /// <summary>
        /// Adds artificial state latency for the 100 ms smoothing check. This is a
        /// test tool, not a replacement for Unity's Multiplayer Tools network simulator.
        /// </summary>
        public void SetSimulatedLatencyMilliseconds(int milliseconds)
        {
            int clamped = Mathf.Clamp(milliseconds, 0, 500);
            m_SimulatedLatencySeconds = clamped / 1000f;
            ResetBufferToCurrentPose();
        }

        /// <summary>Cycles the test latency through 0, 100 and 200 ms.</summary>
        public int CycleSimulatedLatencyMilliseconds()
        {
            int current = SimulatedLatencyMilliseconds;
            int next = current < 100 ? 100 : current < 200 ? 200 : 0;
            SetSimulatedLatencyMilliseconds(next);
            return next;
        }

        private void ResetBufferToCurrentPose()
        {
            if (!IsSpawned)
            {
                return;
            }

            m_Buffer.Clear();
            double now = Time.unscaledTimeAsDouble;
            Vector3 position = transform.position;
            Quaternion rotation = transform.rotation;
            m_Buffer.AddIfDue(now, position, rotation, 0f, m_BufferHistorySeconds);

            m_HasLastRootPose = true;
            m_LastRootPosition = position;
            m_LastRootRotation = rotation;

            if (m_CanSmooth)
            {
                m_VisualRoot.SetPositionAndRotation(position, rotation);
            }
        }
    }
}
