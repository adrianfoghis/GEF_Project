using System;
using System.Reflection;
using DriverTimes2.Vehicles;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DriverTimes2.EditorValidation
{
    public static class B07Validation
    {
        private const string CarPrefabPath = "Assets/Prefabs/B03_NetworkedCar.prefab";
        private const string SessionPrefabPath = "Assets/Prefabs/B06_SessionState.prefab";
        private const string ScenePath = "Assets/Scenes/B03_SharedVehicle.unity";
        private const string PrefabListPath = "Assets/DefaultNetworkPrefabs.asset";

        public static void Run()
        {
            try
            {
                ValidateCarPrefab();
                ValidateAssignmentTemplate();
                ValidateSceneSpawner();
                ValidatePrefabRegistration();
                Debug.Log("[B07] PASS: two team cars, spawn points and role ownership wiring are configured.");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogError("[B07] FAIL: " + exception);
                EditorApplication.Exit(1);
            }
        }

        private static void ValidateCarPrefab()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CarPrefabPath);
            Require(prefab != null, "B03 car prefab did not load.");
            Require(prefab.GetComponent<NetworkObject>() != null, "Car prefab has no NetworkObject.");
            Require(prefab.GetComponent<SharedCarNetworkController>() != null, "Car prefab has no SharedCarNetworkController.");

            // The spawner configures the team before Spawn; verify two instances
            // stay independent instead of sharing prefab state.
            GameObject team1 = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            GameObject team2 = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            try
            {
                var controller1 = team1.GetComponent<SharedCarNetworkController>();
                var controller2 = team2.GetComponent<SharedCarNetworkController>();
                controller1.ConfigureTeam(CarTeam.Team1);
                controller2.ConfigureTeam(CarTeam.Team2);

                Require(controller1.Team == CarTeam.Team1, "Team 1 car did not keep its configured team.");
                Require(controller2.Team == CarTeam.Team2, "Team 2 car did not keep its configured team.");
                Require(controller1 != controller2, "The two team cars share one controller instance.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(team1);
                UnityEngine.Object.DestroyImmediate(team2);
            }

            Debug.Log("[B07] Car prefab and per-team configuration OK.");
        }

        private static void ValidateAssignmentTemplate()
        {
            GameObject sessionPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SessionPrefabPath);
            Require(sessionPrefab != null, "B06 session state prefab did not load.");
            Require(sessionPrefab.GetComponent<SessionRoleAssignment>() != null, "Session state prefab has no SessionRoleAssignment.");

            FieldInfo templateField = typeof(SessionRoleAssignment).GetField(
                "SlotTemplate",
                BindingFlags.NonPublic | BindingFlags.Static);
            Require(templateField != null, "SessionRoleAssignment.SlotTemplate was not found.");

            var template = templateField.GetValue(null) as PlayerAssignmentEntry[];
            Require(template != null && template.Length == 4, "Role assignment must define four fixed slots.");

            bool team1Steering = false;
            bool team1Pedals = false;
            bool team2Steering = false;
            bool team2Pedals = false;

            foreach (PlayerAssignmentEntry slot in template)
            {
                if (slot.Team == CarTeam.Team1 && slot.Role == SharedCarRole.Steering) team1Steering = true;
                if (slot.Team == CarTeam.Team1 && slot.Role == SharedCarRole.Pedals) team1Pedals = true;
                if (slot.Team == CarTeam.Team2 && slot.Role == SharedCarRole.Steering) team2Steering = true;
                if (slot.Team == CarTeam.Team2 && slot.Role == SharedCarRole.Pedals) team2Pedals = true;
            }

            Require(team1Steering && team1Pedals, "Team 1 is missing a steering or pedals slot.");
            Require(team2Steering && team2Pedals, "Team 2 is missing a steering or pedals slot.");

            Debug.Log("[B07] Assignment template covers both teams and both roles.");
        }

        private static void ValidateSceneSpawner()
        {
            UnityEngine.SceneManagement.Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Require(scene.IsValid(), "B03 scene did not open.");

            var spawner = UnityEngine.Object.FindFirstObjectByType<SharedCarSpawner>();
            Require(spawner != null, "B03 scene has no SharedCarSpawner.");

            var serialized = new SerializedObject(spawner);
            Require(
                serialized.FindProperty("m_SessionStatePrefab").objectReferenceValue != null,
                "Spawner has no session state prefab.");
            Require(
                serialized.FindProperty("m_NetworkPrefab").objectReferenceValue != null,
                "Spawner has no car prefab.");

            SerializedProperty spawns = serialized.FindProperty("m_TeamSpawns");
            Require(spawns != null && spawns.isArray, "Spawner has no team spawn point array.");
            Require(spawns.arraySize >= 2, "Spawner must define at least one car per team.");

            bool hasTeam1 = false;
            bool hasTeam2 = false;
            Vector3 team1Position = Vector3.zero;
            Vector3 team2Position = Vector3.zero;

            for (int i = 0; i < spawns.arraySize; i++)
            {
                SerializedProperty spawn = spawns.GetArrayElementAtIndex(i);
                var team = (CarTeam)spawn.FindPropertyRelative("Team").enumValueIndex;
                Vector3 position = spawn.FindPropertyRelative("Position").vector3Value;

                if (team == CarTeam.Team1)
                {
                    hasTeam1 = true;
                    team1Position = position;
                }
                else if (team == CarTeam.Team2)
                {
                    hasTeam2 = true;
                    team2Position = position;
                }

                Require(position.y > 0.1f && position.y < 1.5f, $"{team} spawn point is not near the ground.");
            }

            Require(hasTeam1 && hasTeam2, "Spawner must contain a Team 1 and a Team 2 spawn point.");
            Require(
                Vector3.Distance(team1Position, team2Position) > 5f,
                "Team spawn points are too close together; the cars would overlap.");

            Debug.Log($"[B07] Spawn points OK: Team 1 {team1Position}, Team 2 {team2Position}.");
        }

        private static void ValidatePrefabRegistration()
        {
            UnityEngine.Object listAsset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(PrefabListPath);
            Require(listAsset != null, "Default network prefab list did not load.");

            var serialized = new SerializedObject(listAsset);
            SerializedProperty list = serialized.FindProperty("List");
            Require(list != null && list.isArray, "Default network prefab list has no List property.");

            bool carRegistered = false;
            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty prefabProperty = list.GetArrayElementAtIndex(i).FindPropertyRelative("Prefab");
                var prefab = prefabProperty.objectReferenceValue as GameObject;
                if (prefab != null && AssetDatabase.GetAssetPath(prefab) == CarPrefabPath)
                {
                    carRegistered = true;
                    break;
                }
            }

            Require(carRegistered, "B03 car prefab is not in the default network prefab list.");
            Debug.Log("[B07] Car prefab is registered for network spawning.");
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
