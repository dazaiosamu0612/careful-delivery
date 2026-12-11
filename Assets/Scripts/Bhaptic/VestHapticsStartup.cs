using Bhaptics.SDK2;
using UnityEngine;

public sealed class VestHapticsStartup : MonoBehaviour
{
    [Tooltip("Перетащи сюда префаб BhapticsSDK2 из папки bHaptics SDK")]
    [SerializeField] private GameObject sdkPrefab;

    private void Awake()
    {
        // Проверяем, не загружен ли уже SDK (чтобы не создать два)
        if (FindFirstObjectByType<BhapticsSDK2>() != null)
            return;

        if (sdkPrefab == null)
        {
            Debug.LogWarning("bHaptics: Префаб SDK не назначен в инспекторе!");
            return;
        }

        // Проверяем настройки (App ID и API Key)
        var settings = BhapticsSettings.Instance;

        if (settings == null ||
            string.IsNullOrWhiteSpace(settings.AppId) ||
            string.IsNullOrWhiteSpace(settings.ApiKey))
        {
            Debug.LogWarning("bHaptics: Приложение не привязано. Проверь App ID и API Key в настройках bHaptics.");
            return;
        }

        // Создаем SDK в сцене
        Instantiate(sdkPrefab);

        Debug.Log("bHaptics: SDK успешно инициализирован.");
    }
}