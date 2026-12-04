using TMPro;
using UnityEngine;

public class ConnectionIndicatorsUI : MonoBehaviour
{
    [Header("Текст статуса")]
    [SerializeField] private TMP_Text fourDofText;
    [SerializeField] private TMP_Text mozaText;

    [Header("Фильтр по названию (опционально)")]
    [Tooltip("Если оставить пустым — засчитает любой подключённый контроллер")]
    [SerializeField] private string mozaNameFilter = "";

    [SerializeField] private float checkInterval = 1f;

    float timer;

    void OnEnable()
    {
        CheckConnections();
    }

    void Update()
    {
        timer += Time.deltaTime;
        if (timer >= checkInterval)
        {
            timer = 0f;
            CheckConnections();
        }
    }

    public void CheckConnections()
    {
        bool fourDofConnected = IsFourDofConnected();
        bool mozaConnected = IsMozaConnected();

        if (fourDofText != null)
            fourDofText.text = fourDofConnected ? "+" : "-";

        if (mozaText != null)
            mozaText.text = mozaConnected ? "+" : "-";
    }

    public void SetFourDofConnected(bool isConnected)
    {
        if (fourDofText != null)
            fourDofText.text = isConnected ? "+" : "-";
    }

    public void SetMozaConnected(bool isConnected)
    {
        if (mozaText != null)
            mozaText.text = isConnected ? "+" : "-";
    }

    bool IsMozaConnected()
    {
        string[] names = Input.GetJoystickNames();
        if (names == null || names.Length == 0)
            return false;

        foreach (string rawName in names)
        {
            if (string.IsNullOrWhiteSpace(rawName))
                continue;

            if (string.IsNullOrWhiteSpace(mozaNameFilter))
                return true;

            if (rawName.ToLowerInvariant().Contains(mozaNameFilter.ToLowerInvariant()))
                return true;
        }

        return false;
    }

    bool IsFourDofConnected()
    {
        // Временная проверка без System.IO.Ports: например, есть ли активный MotionTelemetryHandler на сцене
        return FindAnyObjectByType<MotionTelemetryHandler>() != null;
    }
}