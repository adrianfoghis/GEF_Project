using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DriverTimes2.Networking
{
    /// <summary>
    /// Runtime-built uGUI screen for the A03 host/join spike. Kept in code so the
    /// task can be tested without scene or prefab authoring.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HostJoinPanel : MonoBehaviour
    {
        private static readonly Color s_PanelColor = new Color(0.07f, 0.09f, 0.13f, 0.94f);
        private static readonly Color s_FieldColor = new Color(0.13f, 0.16f, 0.22f, 1f);
        private static readonly Color s_TextColor = new Color(0.92f, 0.94f, 0.98f, 1f);
        private static readonly Color s_MutedColor = new Color(0.62f, 0.68f, 0.78f, 1f);
        private static readonly Color s_AccentColor = new Color(0.20f, 0.52f, 0.92f, 1f);

        private NetworkBootstrap m_Bootstrap;
        private Font m_Font;
        private InputField m_AddressField;
        private InputField m_PortField;
        private Button m_HostButton;
        private Button m_JoinButton;
        private Button m_LeaveButton;
        private Text m_StatusText;
        private Text m_PlayerCountText;
        private Text m_ClientListText;
        private readonly StringBuilder m_ClientListBuilder = new StringBuilder();

        public void Bind(NetworkBootstrap bootstrap)
        {
            m_Bootstrap = bootstrap;
            m_Bootstrap.StatusChanged += RefreshStatus;
            BuildUi();
            RefreshStatus();
        }

        private void Update()
        {
            if (m_Bootstrap == null || m_PlayerCountText == null)
            {
                return;
            }

            bool running = m_Bootstrap.IsRunning;
            m_HostButton.interactable = !running;
            m_JoinButton.interactable = !running;
            m_LeaveButton.interactable = running;
            m_AddressField.interactable = !running;
            m_PortField.interactable = !running;

            m_PlayerCountText.text = $"Players: {m_Bootstrap.PlayerCount}";

            m_ClientListBuilder.Clear();
            var clientIds = m_Bootstrap.ConnectedClientIds;
            if (clientIds.Count == 0)
            {
                m_ClientListBuilder.Append("Clients: -");
            }
            else
            {
                m_ClientListBuilder.Append("Client IDs: ");
                for (int i = 0; i < clientIds.Count; i++)
                {
                    if (i > 0)
                    {
                        m_ClientListBuilder.Append(", ");
                    }

                    m_ClientListBuilder.Append(clientIds[i]);
                }
            }

            m_ClientListText.text = m_ClientListBuilder.ToString();
        }

        public void SetAddress(string address)
        {
            if (m_AddressField != null && !string.IsNullOrWhiteSpace(address))
            {
                m_AddressField.text = address.Trim();
            }
        }

        public void SetPort(ushort port)
        {
            if (m_PortField != null && port != 0)
            {
                m_PortField.text = port.ToString();
            }
        }

        private void RefreshStatus()
        {
            if (m_StatusText == null || m_Bootstrap == null)
            {
                return;
            }

            m_StatusText.text = m_Bootstrap.Status;
        }

        private void BuildUi()
        {
            m_Font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            EnsureEventSystem();
            EnsureCamera();

            var canvasObject = new GameObject("HostJoinCanvas", typeof(RectTransform));
            canvasObject.transform.SetParent(transform, false);

            var canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;

            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasObject.AddComponent<GraphicRaycaster>();

            var panel = CreatePanel(canvasObject.transform);
            var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(24, 24, 20, 20);
            layout.spacing = 10f;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;

            CreateLabel(panel.transform, "Driver Times 2 - Host / Join", 28, FontStyle.Bold, s_TextColor, 40f);
            CreateLabel(
                panel.transform,
                "Milestone 0 spike: one player hosts, others join, and every instance shares the session.",
                15,
                FontStyle.Normal,
                s_MutedColor,
                42f);

            CreateLabel(panel.transform, "Host address (clients use this)", 14, FontStyle.Normal, s_MutedColor, 22f);
            m_AddressField = CreateInputField(panel.transform, NetworkBootstrap.DefaultAddress);

            CreateLabel(panel.transform, "UDP port", 14, FontStyle.Normal, s_MutedColor, 22f);
            m_PortField = CreateInputField(panel.transform, NetworkBootstrap.DefaultPort.ToString());
            m_PortField.contentType = InputField.ContentType.IntegerNumber;

            var buttonRow = new GameObject("ButtonRow", typeof(RectTransform));
            buttonRow.transform.SetParent(panel.transform, false);
            var buttonLayout = buttonRow.AddComponent<HorizontalLayoutGroup>();
            buttonLayout.spacing = 10f;
            buttonLayout.childControlHeight = true;
            buttonLayout.childControlWidth = true;
            buttonLayout.childForceExpandHeight = true;
            buttonLayout.childForceExpandWidth = true;
            var buttonRowElement = buttonRow.AddComponent<LayoutElement>();
            buttonRowElement.minHeight = 46f;
            buttonRowElement.preferredHeight = 46f;

            m_HostButton = CreateButton(buttonRow.transform, "Host", s_AccentColor, HandleHostClicked);
            m_JoinButton = CreateButton(buttonRow.transform, "Join", new Color(0.20f, 0.62f, 0.42f, 1f), HandleJoinClicked);
            m_LeaveButton = CreateButton(buttonRow.transform, "Leave", new Color(0.58f, 0.25f, 0.27f, 1f), HandleLeaveClicked);

            CreateLabel(panel.transform, "Status", 16, FontStyle.Bold, s_TextColor, 24f);
            m_StatusText = CreateLabel(panel.transform, string.Empty, 15, FontStyle.Normal, s_TextColor, 48f);
            m_StatusText.horizontalOverflow = HorizontalWrapMode.Wrap;
            m_StatusText.verticalOverflow = VerticalWrapMode.Truncate;

            CreateLabel(panel.transform, "Live session", 16, FontStyle.Bold, s_TextColor, 24f);
            m_PlayerCountText = CreateLabel(panel.transform, "Players: 0", 30, FontStyle.Bold, s_AccentColor, 42f);
            m_ClientListText = CreateLabel(panel.transform, "Clients: -", 14, FontStyle.Normal, s_MutedColor, 48f);

            CreateLabel(
                panel.transform,
                "Local test: host in the editor, then run 3 builds and Join 127.0.0.1. " +
                "Across machines, host on one PC and join with the host's LAN IP; allow UDP 7777 in the firewall.",
                13,
                FontStyle.Italic,
                s_MutedColor,
                76f);
        }

        private RectTransform CreatePanel(Transform parent)
        {
            var panelObject = new GameObject("Panel", typeof(RectTransform));
            panelObject.transform.SetParent(parent, false);

            var image = panelObject.AddComponent<Image>();
            image.color = s_PanelColor;

            var rect = panelObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 0.5f);
            rect.anchorMax = new Vector2(0f, 0.5f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = new Vector2(24f, 0f);
            rect.sizeDelta = new Vector2(640f, 700f);

            return rect;
        }

        private Text CreateLabel(
            Transform parent,
            string text,
            int fontSize,
            FontStyle style,
            Color color,
            float height)
        {
            var labelObject = new GameObject("Label", typeof(RectTransform));
            labelObject.transform.SetParent(parent, false);

            var label = labelObject.AddComponent<Text>();
            label.font = m_Font;
            label.text = text;
            label.fontSize = fontSize;
            label.fontStyle = style;
            label.color = color;
            label.alignment = TextAnchor.MiddleLeft;
            label.raycastTarget = false;

            var layoutElement = labelObject.AddComponent<LayoutElement>();
            layoutElement.minHeight = height;
            layoutElement.preferredHeight = height;

            return label;
        }

        private InputField CreateInputField(Transform parent, string initialValue)
        {
            var fieldObject = new GameObject("InputField", typeof(RectTransform));
            fieldObject.transform.SetParent(parent, false);

            var background = fieldObject.AddComponent<Image>();
            background.color = s_FieldColor;

            var field = fieldObject.AddComponent<InputField>();
            field.targetGraphic = background;

            var textObject = new GameObject("Text", typeof(RectTransform));
            textObject.transform.SetParent(fieldObject.transform, false);
            var text = textObject.AddComponent<Text>();
            text.font = m_Font;
            text.fontSize = 17;
            text.color = s_TextColor;
            text.alignment = TextAnchor.MiddleLeft;
            text.supportRichText = false;
            Stretch(textObject.GetComponent<RectTransform>(), 12f, 8f);

            field.textComponent = text;
            field.text = initialValue;

            var layoutElement = fieldObject.AddComponent<LayoutElement>();
            layoutElement.minHeight = 38f;
            layoutElement.preferredHeight = 38f;

            return field;
        }

        private Button CreateButton(Transform parent, string label, Color color, UnityEngine.Events.UnityAction onClick)
        {
            var buttonObject = new GameObject(label + "Button", typeof(RectTransform));
            buttonObject.transform.SetParent(parent, false);

            var background = buttonObject.AddComponent<Image>();
            background.color = color;

            var button = buttonObject.AddComponent<Button>();
            button.targetGraphic = background;
            button.onClick.AddListener(onClick);

            var textObject = new GameObject("Text", typeof(RectTransform));
            textObject.transform.SetParent(buttonObject.transform, false);
            var text = textObject.AddComponent<Text>();
            text.font = m_Font;
            text.text = label;
            text.fontSize = 18;
            text.fontStyle = FontStyle.Bold;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            Stretch(textObject.GetComponent<RectTransform>(), 0f, 0f);

            return button;
        }

        private static void Stretch(RectTransform rect, float horizontalPadding, float verticalPadding)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(horizontalPadding, verticalPadding);
            rect.offsetMax = new Vector2(-horizontalPadding, -verticalPadding);
        }

        private static void EnsureEventSystem()
        {
            if (EventSystem.current != null)
            {
                return;
            }

            var eventSystemObject = new GameObject("EventSystem");
            eventSystemObject.AddComponent<EventSystem>();
            eventSystemObject.AddComponent<StandaloneInputModule>();
        }

        private static void EnsureCamera()
        {
            if (Camera.main != null)
            {
                return;
            }

            var cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            cameraObject.transform.position = new Vector3(0f, 1f, -10f);

            var sceneCamera = cameraObject.AddComponent<Camera>();
            sceneCamera.clearFlags = CameraClearFlags.SolidColor;
            sceneCamera.backgroundColor = new Color(0.04f, 0.05f, 0.08f, 1f);

            cameraObject.AddComponent<AudioListener>();
        }

        private ushort ReadPort()
        {
            if (ushort.TryParse(m_PortField.text, out ushort port) && port != 0)
            {
                return port;
            }

            m_Bootstrap.SetStatus("Enter a UDP port between 1 and 65535.");
            return 0;
        }

        private void HandleHostClicked()
        {
            ushort port = ReadPort();
            if (port != 0)
            {
                m_Bootstrap.StartHost(port);
            }
        }

        private void HandleJoinClicked()
        {
            ushort port = ReadPort();
            if (port != 0)
            {
                m_Bootstrap.StartClient(m_AddressField.text, port);
            }
        }

        private void HandleLeaveClicked()
        {
            m_Bootstrap.Leave();
        }

        private void OnDestroy()
        {
            if (m_Bootstrap != null)
            {
                m_Bootstrap.StatusChanged -= RefreshStatus;
            }
        }
    }
}
