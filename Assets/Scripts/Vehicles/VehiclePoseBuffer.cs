using System;
using System.Collections.Generic;
using UnityEngine;

namespace DriverTimes2.Vehicles
{
    /// <summary>
    /// B05: a small timestamped pose buffer used by remote clients. Samples are
    /// recorded in local real time and the renderer asks for the pose that was
    /// current a fixed delay ago, which removes short network stutters instead of
    /// showing every replicated tick as a step.
    /// </summary>
    public sealed class VehiclePoseBuffer
    {
        public struct PoseSample
        {
            public double Time;
            public Vector3 Position;
            public Quaternion Rotation;
        }

        private readonly List<PoseSample> m_Samples = new List<PoseSample>(128);

        public int Count => m_Samples.Count;

        public void Clear()
        {
            m_Samples.Clear();
        }

        /// <summary>
        /// Adds a sample when at least <paramref name="minimumInterval"/> seconds
        /// have passed since the previous one. Returns true when a sample was added.
        /// </summary>
        public bool AddIfDue(
            double time,
            Vector3 position,
            Quaternion rotation,
            float minimumInterval,
            float maxHistorySeconds)
        {
            if (m_Samples.Count > 0)
            {
                PoseSample last = m_Samples[m_Samples.Count - 1];
                if (time <= last.Time || time - last.Time < minimumInterval)
                {
                    return false;
                }
            }

            m_Samples.Add(new PoseSample
            {
                Time = time,
                Position = position,
                Rotation = rotation,
            });

            PruneOlderThan(time - maxHistorySeconds);
            return true;
        }

        /// <summary>
        /// Finds the pose at <paramref name="time"/> by interpolating between the
        /// two samples around it. If the requested time is just past the newest
        /// sample the motion is extrapolated for a short, capped period so a
        /// dropped packet does not freeze the car.
        /// </summary>
        public bool TryEvaluate(
            double time,
            float maxExtrapolationSeconds,
            float maxExtrapolationDistance,
            out Vector3 position,
            out Quaternion rotation)
        {
            if (m_Samples.Count == 0)
            {
                position = Vector3.zero;
                rotation = Quaternion.identity;
                return false;
            }

            if (m_Samples.Count == 1)
            {
                position = m_Samples[0].Position;
                rotation = m_Samples[0].Rotation;
                return true;
            }

            PoseSample newest = m_Samples[m_Samples.Count - 1];
            if (time >= newest.Time)
            {
                PoseSample previous = m_Samples[m_Samples.Count - 2];
                Extrapolate(previous, newest, time, maxExtrapolationSeconds, maxExtrapolationDistance, out position, out rotation);
                return true;
            }

            PoseSample oldest = m_Samples[0];
            if (time <= oldest.Time)
            {
                position = oldest.Position;
                rotation = oldest.Rotation;
                return true;
            }

            for (int i = m_Samples.Count - 1; i > 0; i--)
            {
                PoseSample next = m_Samples[i];
                if (time > next.Time)
                {
                    continue;
                }

                PoseSample previous = m_Samples[i - 1];
                double span = next.Time - previous.Time;
                float blend = span > 0.0 ? (float)((time - previous.Time) / span) : 1f;
                position = Vector3.LerpUnclamped(previous.Position, next.Position, blend);
                rotation = Quaternion.SlerpUnclamped(previous.Rotation, next.Rotation, blend);
                return true;
            }

            position = newest.Position;
            rotation = newest.Rotation;
            return true;
        }

        private void PruneOlderThan(double oldestTime)
        {
            int removeCount = 0;
            while (removeCount < m_Samples.Count - 1 && m_Samples[removeCount].Time < oldestTime)
            {
                removeCount++;
            }

            if (removeCount > 0)
            {
                m_Samples.RemoveRange(0, removeCount);
            }
        }

        private static void Extrapolate(
            PoseSample previous,
            PoseSample newest,
            double time,
            float maxExtrapolationSeconds,
            float maxExtrapolationDistance,
            out Vector3 position,
            out Quaternion rotation)
        {
            double span = newest.Time - previous.Time;
            if (span <= 0.0)
            {
                position = newest.Position;
                rotation = newest.Rotation;
                return;
            }

            double ahead = Math.Min(time - newest.Time, Math.Max(0.0, maxExtrapolationSeconds));
            float multiplier = (float)(ahead / span);

            Vector3 delta = newest.Position - previous.Position;
            Vector3 extrapolated = newest.Position + delta * multiplier;
            float maxDistance = Mathf.Max(0f, maxExtrapolationDistance);
            if (maxDistance > 0f)
            {
                Vector3 offset = extrapolated - newest.Position;
                if (offset.sqrMagnitude > maxDistance * maxDistance)
                {
                    extrapolated = newest.Position + offset.normalized * maxDistance;
                }
            }

            Quaternion worldDelta = newest.Rotation * Quaternion.Inverse(previous.Rotation);
            Quaternion projectedRotation = worldDelta * newest.Rotation;
            rotation = Quaternion.SlerpUnclamped(newest.Rotation, projectedRotation, multiplier);
            position = extrapolated;
        }
    }
}
