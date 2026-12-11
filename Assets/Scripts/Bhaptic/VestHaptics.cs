using System;
using UnityEngine;
using Bhaptics.SDK2;

[RequireComponent(typeof(Rigidbody))]
public sealed class VestHaptics : MonoBehaviour
{
    [Header("General Settings")]
    [SerializeField] private bool enableHaptics = true;
    [SerializeField, Range(0f, 1f)] private float intensity = 0.5f;

    [Header("Твои события (из bHaptics Designer)")]
    [SerializeField] private string engineRpmEvent = "engine_rpm";
    [SerializeField] private string finishWinEvent = "finish_win";
    [SerializeField] private string orderDoneEvent = "order_done";
    [SerializeField] private string brakePulseEvent = "brake_pulse";
    [SerializeField] private string roadBumpEvent = "road_bump";
    [SerializeField] private string cornerRightEvent = "corner_right";
    [SerializeField] private string cornerLeftEvent = "corner_left";

    [Header("Настройки двигателя (Engine RPM)")]
    [SerializeField] private float minEngineSpeed = 5f; // Скорость, при которой включается гул
    [SerializeField] private float maxEngineSpeed = 70f; // Скорость для максимального гула
    [SerializeField] private float engineCooldown = 0.15f; // Частота обновления вибрации

    [Header("Настройки поворотов")]
    [SerializeField] private float minTurnSpeed = 10f;
    [SerializeField] private float turnThreshold = 0.5f; // Порог угловой скорости для срабатывания

    [Header("Настройки препятствий")]
    [SerializeField] private float minCollisionSpeed = 2f; // Минимальная скорость для удара

    [Header("Тестирование (Клавиатура)")]
    [SerializeField] private bool enableKeyboardTesting = false;
    [SerializeField] private bool debugLogs = true;

    private Rigidbody rb;
    private Vector3 previousVelocity;
    private Vector3 filteredAcceleration;

    private bool raceActive;
    private bool hasVelocitySample;
    private bool applicationPaused;

    private float nextAllowedTime;
    private float nextOutputRetry;
    private float nextEngineTime; // Таймер для гула двигателя

    private int currentRequest = -1;
    private int currentPriority;

    public bool RaceActive => raceActive;

    private bool CanRun =>
        enableHaptics &&
        isActiveAndEnabled &&
        Application.isFocused &&
        !applicationPaused &&
        Time.timeScale > 0f;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
    }

    private void Update()
    {
        if (!CanRun)
        {
            StopCurrent();
            hasVelocitySample = false;
            return;
        }

        if (enableKeyboardTesting)
            HandleKeyboardTesting();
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

        // 1. ГУЛ ДВИГАТЕЛЯ (Engine RPM)
        if (absoluteSpeed >= minEngineSpeed && Time.time >= nextEngineTime)
        {
            nextEngineTime = Time.time + engineCooldown;

            // Вычисляем интенсивность от 0.1 до 1.0
            float engineIntensity = Mathf.Lerp(0.1f, 0.8f, Mathf.InverseLerp(minEngineSpeed, maxEngineSpeed, absoluteSpeed));

            // Отправляем событие двигателя
            PlayEffect(engineRpmEvent, engineIntensity, 1f, 0f, engineCooldown * 0.9f, 0);
        }

        // 2. ТОРМОЖЕНИЕ (Brake Pulse)
        if (forwardSpeed > 1f && filteredAcceleration.z <= -3f)
        {
            PlayEffect(brakePulseEvent, 0.6f, 1f, 0f, 0.5f, 2);
        }

        // 3. ПОВОРОТЫ (Corner Left / Right)
        if (absoluteSpeed >= minTurnSpeed && Mathf.Abs(localAngularVelocity.y) >= turnThreshold)
        {
            if (localAngularVelocity.y > 0)
                PlayEffect(cornerRightEvent, 0.5f, 1f, 0f, 0.6f, 1);
            else
                PlayEffect(cornerLeftEvent, 0.5f, 1f, 0f, 0.6f, 1);
        }

        // 4. КОЧКИ / БЕЗДОРОЖЬЕ (Road Bump)
        if (absoluteSpeed >= 2f && Mathf.Abs(worldAcceleration.y) >= 10f)
        {
            PlayEffect(roadBumpEvent, 0.5f, 1f, 0f, 0.4f, 2);
        }
    }

    // 5. АВАРИЯ / СТОЛКНОВЕНИЕ (Используем road_bump как самый сильный)
    private void OnCollisionEnter(Collision collision)
    {
        if (!CanRun || !raceActive) return;

        float impactSpeed = collision.relativeVelocity.magnitude;

        if (impactSpeed >= minCollisionSpeed)
        {
            // При аварии бьем road_bump на полную мощность
            PlayEffect(roadBumpEvent, 1f, 1f, 0f, 1f, 4);

            if (debugLogs) Debug.Log($"bHaptics: Авария! Скорость удара: {impactSpeed:F1}");
        }
    }

    // 6. ДОСТАВКА ПОСЫЛКИ (Order Done)
    public void PlayOrderDone()
    {
        if (!CanRun || !raceActive) return;
        PlayEffect(orderDoneEvent, 0.8f, 1f, 0f, 1f, 3);
    }

    // 7. ФИНИШ (Finish Win)
    public void FinishRace()
    {
        if (!raceActive) return;
        raceActive = false;
        hasVelocitySample = false;

        StopCurrent();

        PlayEffect(finishWinEvent, 0.8f, 1f, 0f, 1.5f, 4);
    }

    public void BeginRace()
    {
        StopCurrent();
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
    }

    private void PlayEffect(string eventId, float strength, float duration, float angle, float cooldown, int priority)
    {
        if (!CanRun || intensity <= 0f || string.IsNullOrWhiteSpace(eventId)) return;

        float now = Time.unscaledTime;

        // Проверка кулдауна и приоритета
        if (now < nextAllowedTime && priority <= currentPriority) return;

        nextAllowedTime = now + cooldown;
        currentPriority = priority;

        float finalIntensity = Mathf.Clamp01(intensity * strength);

        if (debugLogs)
        {
            Debug.Log($"bHaptics: {eventId} | Интенсивность: {finalIntensity:F2}");
        }

        if (now < nextOutputRetry) return;

        try
        {
            if (!BhapticsSDK2.IsInitialized) return;
            if (!BhapticsLibrary.IsConnect(PositionType.Vest)) return;

            // Останавливаем только если приоритет высокий (чтобы гул двигателя не прерывался аварией)
            if (priority >= 3) StopCurrent();

            currentRequest = BhapticsLibrary.PlayParam(eventId, finalIntensity, duration, angle);
        }
        catch (Exception exception)
        {
            nextOutputRetry = now + 2f;
            Debug.LogWarning("bHaptics: " + exception.Message, this);
        }
    }

    private void StopCurrent()
    {
        if (currentRequest < 0) return;
        int request = currentRequest;
        currentRequest = -1;

        try
        {
            if (BhapticsSDK2.IsInitialized)
                BhapticsLibrary.StopInt(request);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("bHaptics: Stop failed: " + exception.Message, this);
        }
    }

    private void HandleKeyboardTesting()
    {
        if (Input.GetKeyDown(KeyCode.Alpha1)) PlayEffect(engineRpmEvent, 0.8f, 1f, 0f, 0.5f, 4);
        else if (Input.GetKeyDown(KeyCode.Alpha2)) PlayEffect(finishWinEvent, 0.8f, 1f, 0f, 0.5f, 4);
        else if (Input.GetKeyDown(KeyCode.Alpha3)) PlayEffect(orderDoneEvent, 0.8f, 1f, 0f, 0.5f, 4);
        else if (Input.GetKeyDown(KeyCode.Alpha4)) PlayEffect(brakePulseEvent, 0.8f, 1f, 0f, 0.5f, 4);
        else if (Input.GetKeyDown(KeyCode.Alpha5)) PlayEffect(roadBumpEvent, 0.8f, 1f, 0f, 0.5f, 4);
        else if (Input.GetKeyDown(KeyCode.Alpha6)) PlayEffect(cornerRightEvent, 0.8f, 1f, 0f, 0.5f, 4);
        else if (Input.GetKeyDown(KeyCode.Alpha7)) PlayEffect(cornerLeftEvent, 0.8f, 1f, 0f, 0.5f, 4);
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus) { hasVelocitySample = false; StopCurrent(); }
    }

    private void OnApplicationPause(bool paused)
    {
        applicationPaused = paused;
        if (paused) { hasVelocitySample = false; StopCurrent(); }
    }

    private void OnDisable()
    {
        CancelRace();
    }
}