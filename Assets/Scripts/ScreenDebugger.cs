using UnityEngine;

public class ScreenDebugger : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private CarInputManager inputManager;
    [SerializeField] private CarController carController;
    [SerializeField] private MotionTelemetryHandler telemetryHandler;

    [Header("GUI Settings")]
    [SerializeField] private bool showDebug = true;
    [SerializeField] private int fontSize = 20;
    [SerializeField] private Color textColor = Color.green;

    private GUIStyle _style;

    private void Start()
    {
        if (inputManager == null) inputManager = FindAnyObjectByType<CarInputManager>();
        if (carController == null) carController = FindAnyObjectByType<CarController>();
        if (telemetryHandler == null) telemetryHandler = FindAnyObjectByType<MotionTelemetryHandler>();
    }

    private void OnGUI()
    {
        if (!showDebug) return;

        if (_style == null)
        {
            _style = new GUIStyle(GUI.skin.label)
            {
                fontSize = fontSize,
                richText = true
            };
            _style.normal.textColor = textColor;
        }

        string speedText = carController != null ? $"{carController.GetComponent<Rigidbody>().linearVelocity.magnitude * 3.6f:F0} км/ч" : "N/A";
        string inputText = inputManager != null ? inputManager.GetDebugText() : "Нет данных ввода";

        string telemetryText = "Телеметрия не найдена";
        if (telemetryHandler != null)
        {
            string sending = telemetryHandler.IsSending ? "<color=green>Да</color>" : "<color=red>Нет</color>";
            telemetryText = $"Отправка 4DOF: {sending}\nДанные: {telemetryHandler.TelemetryData}";
        }

        string debugString =
            $"<b>СПИДОМЕТР: {speedText}</b>\n\n" +
            $"<b>УПРАВЛЕНИЕ:</b>\n" +
            $"{inputText}\n\n" +
            $"<b>ТЕЛЕМЕТРИЯ:</b>\n" +
            $"{telemetryText}";

        // Отрисовываем справа сверху, чтобы не перекрывать калибровщик WheelInput
        GUI.Box(new Rect(Screen.width - 450, 20, 430, 350), GUIContent.none);
        GUI.Label(new Rect(Screen.width - 440, 30, 410, 330), debugString, _style);
    }
}