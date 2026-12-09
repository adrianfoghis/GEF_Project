using System;
using System.Collections.Generic;
using DriverTimes2.Vehicles;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEngine;

namespace DriverTimes2.EditorValidation
{
    public static class B05Validation
    {
        public static void Run()
        {
            try
            {
                ValidatePrefab();
                ValidatePoseBuffer();
                Debug.Log("[B05] PASS: prefab smoothing hierarchy and buffered interpolation checks passed.");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogError("[B05] FAIL: " + exception);
                EditorApplication.Exit(1);
            }
        }

        private static void ValidatePrefab()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/B03_NetworkedCar.prefab");
            Require(prefab != null, "B03 prefab did not load.");

            var smoother = prefab.GetComponent<RemoteVehicleSmoother>();
            Require(smoother != null, "B03 prefab has no RemoteVehicleSmoother.");

            var networkTransform = prefab.GetComponent<NetworkTransform>();
            Require(networkTransform != null, "B03 prefab has no NetworkTransform.");
            Require(networkTransform.Interpolate, "NetworkTransform interpolation must be enabled.");

            Transform visualRoot = prefab.transform.Find("VisualRoot");
            Require(visualRoot != null, "B03 prefab has no VisualRoot child.");
            Require(visualRoot.parent == prefab.transform, "VisualRoot must be a direct child of the car root.");
            Require(visualRoot.localPosition == Vector3.zero, "VisualRoot must start at the car origin.");

            var visualChildren = new List<string>();
            foreach (Transform child in visualRoot)
            {
                visualChildren.Add(child.name);
            }

            Require(visualChildren.Contains("LowerCar"), "VisualRoot is missing LowerCar.");
            Require(visualChildren.Contains("UpperCar"), "VisualRoot is missing UpperCar.");
            Require(visualChildren.Contains("WheelVisual_FL"), "VisualRoot is missing WheelVisual_FL.");
            Require(visualChildren.Contains("WheelVisual_FR"), "VisualRoot is missing WheelVisual_FR.");
            Require(visualChildren.Contains("WheelVisual_RL"), "VisualRoot is missing WheelVisual_RL.");
            Require(visualChildren.Contains("WheelVisual_RR"), "VisualRoot is missing WheelVisual_RR.");

            Transform[] wheelColliders =
            {
                prefab.transform.Find("WheelCollider_FL"),
                prefab.transform.Find("WheelCollider_FR"),
                prefab.transform.Find("WheelCollider_RL"),
                prefab.transform.Find("WheelCollider_RR"),
            };

            foreach (Transform wheelCollider in wheelColliders)
            {
                Require(wheelCollider != null, "A wheel collider was not found on the car root.");
                Require(wheelCollider.parent == prefab.transform, "Wheel colliders must stay on the physics root.");
            }

            // The visual root moves independently of the Rigidbody, so no collider
            // may live under it. The four body colliders are mirrored by proxy
            // objects that stay on the physics root.
            var visualColliders = visualRoot.GetComponentsInChildren<Collider>(true);
            Require(
                visualColliders.Length == 0,
                "VisualRoot contains a collider; colliders must stay on the physics root.");

            var bodyColliders = prefab.GetComponentsInChildren<BoxCollider>(true);
            Require(bodyColliders.Length == 4, "The car must have exactly four body BoxColliders.");

            string[] bodyColliderNames =
            {
                "Collider_LowerBody",
                "Collider_LowerCabin",
                "Collider_UpperBody",
                "Collider_UpperCabin",
            };

            foreach (string colliderName in bodyColliderNames)
            {
                Transform proxy = prefab.transform.Find(colliderName);
                Require(proxy != null, $"Missing body collider proxy {colliderName}.");
                Require(proxy.parent == prefab.transform, $"{colliderName} must stay on the physics root.");
                Require(proxy.GetComponent<BoxCollider>() != null, $"{colliderName} has no BoxCollider.");
            }

            Debug.Log("[B05] Prefab structure OK: physics root, VisualRoot, colliders and smoother are wired.");
        }

        private static void ValidatePoseBuffer()
        {
            const float speed = 15f;
            const float latencySeconds = 0.1f;
            const double frameDelta = 1.0 / 60.0;
            const double sourceTick = 1.0 / 30.0;
            const float renderDelay = 0.05f;
            const float sampleInterval = 0.03f;

            // Simulate what the smoother sees: the authoritative pose arrives in
            // 30 Hz steps and is sampled by the delay buffer at roughly the same
            // cadence, then rendered every frame 50 ms in the past.
            var buffer = new VehiclePoseBuffer();
            var rendered = new List<Vector3>();

            for (double time = 0.0; time < 12.0; time += frameDelta)
            {
                double authorityTime = Math.Floor(
                    Math.Max(0.0, time - latencySeconds) / sourceTick) * sourceTick;
                float sourceX = speed * (float)authorityTime;

                buffer.AddIfDue(
                    time,
                    new Vector3(sourceX, 0f, 0f),
                    Quaternion.identity,
                    sampleInterval,
                    1f);

                bool evaluated = buffer.TryEvaluate(
                    time - renderDelay,
                    0.1f,
                    2.5f,
                    out Vector3 position,
                    out Quaternion rotation);

                Require(evaluated, "Pose buffer failed to evaluate a sample.");
                Require(rotation == Quaternion.identity, "Pose buffer changed an identity rotation.");
                rendered.Add(position);
            }

            Require(rendered.Count > 600, "Pose buffer did not render enough frames.");

            float expectedStep = speed * (float)frameDelta;
            float maxStep = 0f;
            float maxError = 0f;
            float stepSum = 0f;
            float stepSquaredSum = 0f;

            for (int i = 1; i < rendered.Count; i++)
            {
                float step = Mathf.Abs(rendered[i].x - rendered[i - 1].x);
                maxStep = Mathf.Max(maxStep, step);
                stepSum += step;
                stepSquaredSum += step * step;

                double renderTime = i * frameDelta;
                float ideal = speed * (float)Math.Max(0.0, renderTime - renderDelay - latencySeconds);
                maxError = Mathf.Max(maxError, Mathf.Abs(rendered[i].x - ideal));
            }

            float meanStep = stepSum / (rendered.Count - 1);
            float variance = stepSquaredSum / (rendered.Count - 1) - meanStep * meanStep;
            float standardDeviation = Mathf.Sqrt(Mathf.Max(0f, variance));

            Debug.Log(
                $"[B05] Pose buffer: maxStep={maxStep:0.0000} m (expected {expectedStep:0.0000}), " +
                $"stepStdDev={standardDeviation:0.0000} m, maxError={maxError:0.0000} m.");

            Require(maxStep <= expectedStep * 1.4f, "Buffered output stepped too far in one frame.");
            Require(standardDeviation <= expectedStep * 0.35f, "Buffered output is still jittery.");
            // The source itself arrives in 30 Hz steps, so the rendered pose can
            // trail the continuous ideal by roughly one source tick plus half a
            // tick of interpolation. Anything near a whole metre would be drift.
            Require(maxError <= 0.8f, "Buffered output drifts too far from the intended delayed pose.");

            // A long stall must not extrapolate the car across the map.
            var stallBuffer = new VehiclePoseBuffer();
            stallBuffer.AddIfDue(0.0, Vector3.zero, Quaternion.identity, 0f, 1f);
            stallBuffer.AddIfDue(1.0 / 30.0, Vector3.forward * speed / 30f, Quaternion.identity, 0f, 1f);
            stallBuffer.TryEvaluate(1.0, 0.1f, 2.5f, out Vector3 stalledPosition, out _);
            Require(
                stalledPosition.magnitude <= 2.5f + 0.001f,
                "Extrapolation exceeded its distance cap during a network stall.");

            Debug.Log("[B05] Buffered interpolation smoothness and extrapolation caps OK.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }
    }
}
