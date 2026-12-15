using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Автозапуск доставки: в любой сцене, где есть CarController, сам создаёт систему заказов и карту.
/// Ничего добавлять в сцену вручную не нужно. Если DeliveryOrderRoute / DeliveryMinimapUI уже
/// стоят в сцене, они используются как есть.
/// </summary>
public static class DeliveryBootstrap
{
    private static bool hooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetState()
    {
        hooked = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        if (!hooked)
        {
            hooked = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        // Для сцены, с которой запущена игра, sceneLoaded уже прошёл.
        Setup();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single)
        {
            Setup();
        }
    }

    private static void Setup()
    {
        CarController car = Object.FindFirstObjectByType<CarController>();
        if (car == null)
        {
            return;   // меню, настройки и т.п.
        }

        DeliveryOrderRoute route = Object.FindFirstObjectByType<DeliveryOrderRoute>();
        GameObject host = route != null ? route.gameObject : null;

        if (route == null)
        {
            host = new GameObject("DeliverySystem");
            route = host.AddComponent<DeliveryOrderRoute>();
        }
        route.Initialize(car.transform);

        DeliveryAudio audio = car.GetComponent<DeliveryAudio>();
        if (audio == null)
        {
            audio = car.gameObject.AddComponent<DeliveryAudio>();
        }
        audio.Initialize(car, route);

        DeliveryMinimapUI map = Object.FindFirstObjectByType<DeliveryMinimapUI>();
        if (map == null)
        {
            map = host.AddComponent<DeliveryMinimapUI>();
        }
        map.Initialize(route, car.transform);
    }
}
