using UnityEngine;

namespace DriverTimes2.Vehicles
{
    /// <summary>
    /// B02 offline test overlay. Shows which keys belong to which role and the
    /// live value from each input source so a tester can prove role isolation.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SplitRoleHud : MonoBehaviour
    {
        [SerializeField] private SteeringInput m_SteeringInput;
        [SerializeField] private PedalsInput m_PedalsInput;
        [SerializeField] private PlaceholderCarController m_Car;

        private GUIStyle m_TitleStyle;
        private GUIStyle m_RoleStyle;
        private GUIStyle m_ValueStyle;

        private void Awake()
        {
            if (m_SteeringInput == null)
            {
                m_SteeringInput = FindFirstObjectByType<SteeringInput>();
            }

            if (m_PedalsInput == null)
            {
                m_PedalsInput = FindFirstObjectByType<PedalsInput>();
            }

            if (m_Car == null)
            {
                m_Car = FindFirstObjectByType<PlaceholderCarController>();
            }
        }

        private void OnGUI()
        {
            EnsureStyles();

            var panelRect = new Rect(16f, 16f, 440f, 244f);
            GUI.Box(panelRect, GUIContent.none, GUI.skin.box);

            GUILayout.BeginArea(new Rect(panelRect.x + 16f, panelRect.y + 12f, panelRect.width - 32f, panelRect.height - 24f));
            GUILayout.Label("Shared car - split input roles", m_TitleStyle);
            GUILayout.Label("Two players, one car. Each keyboard role owns its own values.", m_ValueStyle);

            GUILayout.Space(8f);
            GUILayout.Label("PLAYER 1 - STEERING", m_RoleStyle);
            float steering = m_SteeringInput != null ? m_SteeringInput.Steering : 0f;
            GUILayout.Label($"Steer (A / D or Left / Right): {steering,5:+0.00;-0.00;0.00}", m_ValueStyle);

            GUILayout.Space(10f);
            GUILayout.Label("PLAYER 2 - PEDALS", m_RoleStyle);
            float throttle = m_PedalsInput != null ? m_PedalsInput.Throttle : 0f;
            bool handbrake = m_PedalsInput != null && m_PedalsInput.Handbrake;
            GUILayout.Label($"Throttle (W / S or Up / Down): {throttle,5:+0.00;-0.00;0.00}", m_ValueStyle);
            GUILayout.Label($"Handbrake (Space): {(handbrake ? "ON" : "off")}", m_ValueStyle);

            GUILayout.Space(10f);
            float speed = m_Car != null ? m_Car.SpeedKph : 0f;
            GUILayout.Label($"Speed: {speed,5:0.0} km/h", m_RoleStyle);
            GUILayout.EndArea();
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
            };
        }
    }
}
