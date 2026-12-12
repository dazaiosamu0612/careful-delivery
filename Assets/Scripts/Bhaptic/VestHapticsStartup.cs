using Bhaptics.SDK2;
using UnityEngine;

/// <summary>
/// Гарантирует, что в сцене есть работающий SDK bHaptics. Если SDK уже стоит в сцене — ничего не делает.
/// </summary>
public sealed class VestHapticsStartup : MonoBehaviour
{
    [Tooltip("Префаб [bhaptics] из папки SDK (нужен, только если SDK нет в сцене)")]
    [SerializeField] private GameObject sdkPrefab;

    private void Awake()
    {
        // В VR окно игры не в фокусе — без этого игра (и вибрация) встаёт на паузу.
        Application.runInBackground = true;

        if (FindFirstObjectByType<BhapticsSDK2>() != null)
        {
            return;   // SDK уже в сцене
        }

        if (sdkPrefab == null)
        {
            Debug.LogWarning("bHaptics: префаб SDK не назначен и в сцене его нет — вибрации не будет.");
            return;
        }

        BhapticsSettings settings = BhapticsSettings.Instance;
        if (settings == null ||
            string.IsNullOrWhiteSpace(settings.AppId) ||
            string.IsNullOrWhiteSpace(settings.ApiKey))
        {
            Debug.LogWarning("bHaptics: не заданы App ID / API Key в настройках bHaptics.");
            return;
        }

        Instantiate(sdkPrefab);
        Debug.Log("bHaptics: SDK создан автоматически.");
    }
}
