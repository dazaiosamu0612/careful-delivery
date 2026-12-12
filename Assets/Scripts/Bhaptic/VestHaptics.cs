using System;
using UnityEngine;
using Bhaptics.SDK2;

/// <summary>
/// Тактильный жилет bHaptics: гул двигателя, торможение, повороты, кочки, удары,
/// доставка заказа и финиш. Вешается на машину (Rigidbody).
///
/// Что исправлено по сравнению с прежней версией:
///  - гонка стартует сама (раньше BeginRace() никто не вызывал, и жилет молчал всегда);
///  - заказ и финиш берутся из DeliveryOrderRoute (order_done / finish_win);
///  - имя события сверяется с задеплоенными в bHaptics ("engine_rpm" и "enginerpm" — одно и то же);
///  - в VR окно игры не в фокусе, поэтому фокус больше не блокирует вибрацию;
///  - доступность жилета перепроверяется, если bHaptics Player запустили позже игры;
///  - в консоль пишется причина, почему жилет не играет.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public sealed class VestHaptics : MonoBehaviour
{
    [Header("General Settings")]
    [SerializeField] private bool enableHaptics = true;
    [SerializeField, Range(0f, 1f)] private float intensity = 0.5f;
    [Tooltip("Запускать гонку автоматически при старте сцены")]
    [SerializeField] private bool autoStartRace = true;

    [Header("События (из bHaptics Designer)")]
    [SerializeField] private string engineRpmEvent = "enginerpm";
    [SerializeField] private string finishWinEvent = "finish_win";
    [SerializeField] private string orderDoneEvent = "order_done";
    [SerializeField] private string brakePulseEvent = "brake_pulse";
    [SerializeField] private string roadBumpEvent = "road_bump";
    [SerializeField] private string cornerRightEvent = "corner_right";
    [SerializeField] private string cornerLeftEvent = "corner_left";

    [Header("Настройки двигателя (Engine RPM)")]
    [SerializeField] private float minEngineSpeed = 5f;    // скорость (м/с), с которой включается гул
    [SerializeField] private float maxEngineSpeed = 70f;   // скорость (м/с) для максимального гула
    [SerializeField] private float engineCooldown = 0.15f; // как часто обновляется вибрация

    [Header("Настройки поворотов")]
    [SerializeField] private float minTurnSpeed = 10f;
    [SerializeField] private float turnThreshold = 0.5f;   // порог угловой скорости

    [Header("Настройки препятствий")]
    [SerializeField] private float minCollisionSpeed = 2f;

    [Header("Тестирование (клавиатура 1-7)")]
    [SerializeField] private bool enableKeyboardTesting = false;
    [SerializeField] private bool debugLogs = true;

    private Rigidbody rb;
    private DeliveryOrderRoute deliveryRoute;
    private bool routeSubscribed;

    private Vector3 previousVelocity;
    private Vector3 filteredAcceleration;

    private bool raceActive;
    private bool hasVelocitySample;
    private bool applicationPaused;

    private float nextAllowedTime;
    private float nextOutputRetry;
    private float nextEngineTime;
    private float nextRouteSearch;
    private float nextAvailabilityCheck;
    private float nextStatusLog;
    private float connectedCacheUntil;
    private bool connectedCache;

    private int currentRequest = -1;
    private int engineRequest = -1;
    private int currentPriority;

    public bool RaceActive => raceActive;

    // Окно в VR обычно не в фокусе — поэтому Application.isFocused здесь намеренно не проверяется.
    private bool CanRun =>
        enableHaptics &&
        isActiveAndEnabled &&
        !applicationPaused &&
        Time.timeScale > 0f;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        Application.runInBackground = true;
    }

    private void OnEnable()
    {
        if (autoStartRace)
        {
            BeginRace();
        }
    }

    private void Start()
    {
        TryBindRoute();
        LogStatus(true);
    }

    private void OnDestroy()
    {
        UnbindRoute();
    }

    private void Update()
    {
        if (!routeSubscribed && Time.unscaledTime >= nextRouteSearch)
        {
            nextRouteSearch = Time.unscaledTime + 1f;
            TryBindRoute();
        }

        if (!CanRun)
        {
            StopCurrent();
            hasVelocitySample = false;
            return;
        }

        LogStatus(false);

        if (enableKeyboardTesting)
        {
            HandleKeyboardTesting();
        }
    }

    private void FixedUpdate()
    {
        if (!CanRun || !raceActive)
        {
            hasVelocitySample = false;
            return;
        }

        Vector3 velocity = rb.linearVelocity;

        if (!hasVelocitySample)
        {
            previousVelocity = velocity;
            filteredAcceleration = Vector3.zero;
            hasVelocitySample = true;
            return;
        }

        Vector3 worldAcceleration = (velocity - previousVelocity) / Mathf.Max(Time.fixedDeltaTime, 0.001f);
        previousVelocity = velocity;

        Vector3 localAcceleration = transform.InverseTransformDirection(worldAcceleration);
        Vector3 localVelocity = transform.InverseTransformDirection(velocity);
        Vector3 localAngularVelocity = transform.InverseTransformDirection(rb.angularVelocity);

        filteredAcceleration = Vector3.Lerp(filteredAcceleration, localAcceleration, 1f - Mathf.Exp(-8f * Time.fixedDeltaTime));

        float forwardSpeed = localVelocity.z;
        float absoluteSpeed = Mathf.Abs(forwardSpeed);

        // 1. Гул двигателя
        if (absoluteSpeed >= minEngineSpeed && Time.time >= nextEngineTime)
        {
            nextEngineTime = Time.time + engineCooldown;
            float engineIntensity = Mathf.Lerp(0.1f, 0.8f, Mathf.InverseLerp(minEngineSpeed, maxEngineSpeed, absoluteSpeed));
            PlayEngine(engineIntensity);
        }

        // 2. Торможение
        if (forwardSpeed > 1f && filteredAcceleration.z <= -3f)
        {
            PlayEffect(brakePulseEvent, 0.6f, 1f, 0f, 0.5f, 2);
        }

        // 3. Повороты
        if (absoluteSpeed >= minTurnSpeed && Mathf.Abs(localAngularVelocity.y) >= turnThreshold)
        {
            if (localAngularVelocity.y > 0f)
                PlayEffect(cornerRightEvent, 0.5f, 1f, 0f, 0.6f, 1);
            else
                PlayEffect(cornerLeftEvent, 0.5f, 1f, 0f, 0.6f, 1);
        }

        // 4. Кочки
        if (absoluteSpeed >= 2f && Mathf.Abs(worldAcceleration.y) >= 10f)
        {
            PlayEffect(roadBumpEvent, 0.5f, 1f, 0f, 0.4f, 2);
        }
    }

    // 5. Авария (road_bump на полную силу)
    private void OnCollisionEnter(Collision collision)
    {
        if (!CanRun || !raceActive) return;

        float impactSpeed = collision.relativeVelocity.magnitude;
        if (impactSpeed >= minCollisionSpeed)
        {
            PlayEffect(roadBumpEvent, 1f, 1f, 0f, 1f, 4);
            if (debugLogs) Debug.Log("bHaptics: авария, скорость удара " + impactSpeed.ToString("F1"));
        }
    }

    // 6. Заказ доставлен
    public void PlayOrderDone()
    {
        if (!CanRun || !raceActive) return;
        PlayEffect(orderDoneEvent, 0.8f, 1f, 0f, 1f, 3);
    }

    // 7. Все заказы доставлены
    public void FinishRace()
    {
        if (!raceActive) return;
        raceActive = false;
        hasVelocitySample = false;

        StopCurrent();
        StopEngine();

        // Гонка уже помечена завершённой, поэтому играем финал напрямую.
        PlayEffectForced(finishWinEvent, 0.8f, 1f);
    }

    public void BeginRace()
    {
        StopCurrent();
        StopEngine();
        raceActive = true;
        hasVelocitySample = false;
        filteredAcceleration = Vector3.zero;
        nextAllowedTime = 0f;
        nextEngineTime = 0f;
        currentPriority = 0;
    }

    public void CancelRace()
    {
        raceActive = false;
        hasVelocitySample = false;
        StopCurrent();
        StopEngine();
    }

    // ---------- Связь с доставкой ----------

    private void TryBindRoute()
    {
        if (routeSubscribed) return;

        deliveryRoute = FindFirstObjectByType<DeliveryOrderRoute>();
        if (deliveryRoute == null) return;

        deliveryRoute.OnOrderCompleted += HandleOrderCompleted;
        deliveryRoute.AllDeliveriesCompleted += HandleAllDelivered;
        routeSubscribed = true;
    }

    private void UnbindRoute()
    {
        if (!routeSubscribed) return;

        if (deliveryRoute != null)
        {
            deliveryRoute.OnOrderCompleted -= HandleOrderCompleted;
            deliveryRoute.AllDeliveriesCompleted -= HandleAllDelivered;
        }
        routeSubscribed = false;
    }

    private void HandleOrderCompleted(int done, int total)
    {
        // На последнем заказе играет финальная вибрация (FinishRace), а не обычная.
        if (done < total)
        {
            PlayOrderDone();
        }
    }

    private void HandleAllDelivered()
    {
        FinishRace();
    }

    // ---------- Воспроизведение ----------

    private void PlayEngine(float strength)
    {
        if (!CanRun || intensity <= 0f) return;

        // Не даём гулу накапливаться: новый импульс заменяет предыдущий.
        StopEngine();

        int id = Submit(engineRpmEvent, Mathf.Clamp01(intensity * strength), 1f);
        if (id >= 0) engineRequest = id;
    }

    private void PlayEffect(string eventId, float strength, float duration, float angle, float cooldown, int priority)
    {
        if (!CanRun || intensity <= 0f || string.IsNullOrWhiteSpace(eventId)) return;

        float now = Time.unscaledTime;

        // Кулдаун и приоритет: более важный эффект может перебить менее важный.
        if (now < nextAllowedTime && priority <= currentPriority) return;

        nextAllowedTime = now + cooldown;
        currentPriority = priority;

        if (priority >= 3) StopCurrent();

        int id = Submit(eventId, Mathf.Clamp01(intensity * strength), duration, angle);
        if (id >= 0) currentRequest = id;
    }

    private void PlayEffectForced(string eventId, float strength, float duration)
    {
        if (!enableHaptics || intensity <= 0f || string.IsNullOrWhiteSpace(eventId)) return;

        int id = Submit(eventId, Mathf.Clamp01(intensity * strength), duration);
        if (id >= 0) currentRequest = id;
    }

    /// <summary>Отправляет событие в жилет. Возвращает id запроса или -1.</summary>
    private int Submit(string eventId, float finalIntensity, float duration, float angle = 0f)
    {
        float now = Time.unscaledTime;
        if (now < nextOutputRetry) return -1;

        string key = ResolveEventKey(eventId);

        if (debugLogs)
        {
            Debug.Log("bHaptics: " + key + " | интенсивность " + finalIntensity.ToString("F2"));
        }

        try
        {
            if (!IsVestReady()) return -1;
            return BhapticsLibrary.PlayParam(key, finalIntensity, duration, angle);
        }
        catch (Exception exception)
        {
            nextOutputRetry = now + 2f;
            Debug.LogWarning("bHaptics: " + exception.Message, this);
            return -1;
        }
    }

    /// <summary>Жилет подключён и SDK готов. Если Player запустили позже игры — доступность перепроверяется.</summary>
    private bool IsVestReady()
    {
        float now = Time.unscaledTime;
        if (now < connectedCacheUntil)
        {
            return connectedCache;
        }

        connectedCacheUntil = now + 0.5f;
        connectedCache = BhapticsLibrary.IsConnect(PositionType.Vest);

        if (!connectedCache && now >= nextAvailabilityCheck)
        {
            nextAvailabilityCheck = now + 3f;
            BhapticsLibrary.IsBhapticsAvailableForce(false);
            connectedCache = BhapticsLibrary.IsConnect(PositionType.Vest);
        }

        return connectedCache;
    }

    // ---------- Имена событий ----------

    private static string Normalize(string s)
    {
        return s.Replace("_", "").Replace("-", "").Replace(" ", "").ToLowerInvariant();
    }

    /// <summary>
    /// Подбирает имя события из тех, что реально задеплоены в bHaptics:
    /// "engine_rpm", "Engine RPM" и "enginerpm" считаются одним событием.
    /// </summary>
    private string ResolveEventKey(string wanted)
    {
        try
        {
            BhapticsSettings settings = BhapticsSettings.Instance;
            MappingMetaData[] events = settings != null ? settings.EventData : null;
            if (events == null || events.Length == 0) return wanted;

            for (int i = 0; i < events.Length; i++)
            {
                if (events[i] != null && events[i].key == wanted) return wanted;
            }

            string normalizedWanted = Normalize(wanted);
            for (int i = 0; i < events.Length; i++)
            {
                if (events[i] != null && !string.IsNullOrEmpty(events[i].key) && Normalize(events[i].key) == normalizedWanted)
                {
                    return events[i].key;
                }
            }

            if (debugLogs)
            {
                Debug.LogWarning("bHaptics: события \"" + wanted + "\" нет среди задеплоенных. Проверь имена в окне bHaptics Settings.", this);
            }
        }
        catch (Exception)
        {
            // Настройки недоступны — используем имя как есть.
        }

        return wanted;
    }

    // ---------- Остановка ----------

    private void StopCurrent()
    {
        if (currentRequest < 0) return;
        int request = currentRequest;
        currentRequest = -1;
        StopRequest(request);
    }

    private void StopEngine()
    {
        if (engineRequest < 0) return;
        int request = engineRequest;
        engineRequest = -1;
        StopRequest(request);
    }

    private void StopRequest(int request)
    {
        try
        {
            BhapticsLibrary.StopInt(request);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("bHaptics: не удалось остановить эффект: " + exception.Message, this);
        }
    }

    // ---------- Диагностика ----------

    private void LogStatus(bool force)
    {
        if (!debugLogs) return;

        float now = Time.unscaledTime;
        if (!force && now < nextStatusLog) return;

        // Подробный отчёт — при старте, затем раз в 10 секунд, пока жилет не готов.
        bool ready = false;
        try { ready = IsVestReady(); } catch (Exception) { }

        if (ready && !force)
        {
            nextStatusLog = now + 60f;
            return;
        }

        nextStatusLog = now + 10f;

        // Перепроверяем наличие bHaptics Player прямо сейчас (результат SDK при старте мог устареть).
        bool playerFound = false;
        try { playerFound = BhapticsLibrary.IsBhapticsAvailableForce(false); } catch (Exception) { }

        string reason;
        if (!playerFound)
            reason = "bHaptics Player не найден на этом ПК (SDK не видит установленный Player). Установи bHaptics Player, запусти его, подключи жилет и перезапусти Unity.";
        else if (!ready)
            reason = "bHaptics Player найден, но жилет не подключён. Открой Player, убедись, что жилет в списке устройств и подключён (Bluetooth).";
        else
            reason = "жилет подключён.";

        Debug.Log("bHaptics: " + reason + " | гонка " + (raceActive ? "идёт" : "не идёт"));
    }

    private void HandleKeyboardTesting()
    {
        if (Input.GetKeyDown(KeyCode.Alpha1)) PlayEngine(0.8f);
        else if (Input.GetKeyDown(KeyCode.Alpha2)) PlayEffectForced(finishWinEvent, 0.8f, 1f);
        else if (Input.GetKeyDown(KeyCode.Alpha3)) PlayEffect(orderDoneEvent, 0.8f, 1f, 0f, 0.5f, 4);
        else if (Input.GetKeyDown(KeyCode.Alpha4)) PlayEffect(brakePulseEvent, 0.8f, 1f, 0f, 0.5f, 4);
        else if (Input.GetKeyDown(KeyCode.Alpha5)) PlayEffect(roadBumpEvent, 0.8f, 1f, 0f, 0.5f, 4);
        else if (Input.GetKeyDown(KeyCode.Alpha6)) PlayEffect(cornerRightEvent, 0.8f, 1f, 0f, 0.5f, 4);
        else if (Input.GetKeyDown(KeyCode.Alpha7)) PlayEffect(cornerLeftEvent, 0.8f, 1f, 0f, 0.5f, 4);
    }

    private void OnApplicationPause(bool paused)
    {
        applicationPaused = paused;
        if (paused)
        {
            hasVelocitySample = false;
            StopCurrent();
            StopEngine();
        }
    }

    private void OnDisable()
    {
        CancelRace();
    }
}
