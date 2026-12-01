using _4DOF;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class MotionTelemetryHandler : MonoBehaviour
{
    [Header("Telemetry Settings")]
    [Tooltip("Чем больше значение, тем плавнее и мягче отклик платформы")]
    [SerializeField] private float smoothing = 0.25f;

    [Tooltip("Отсекает мелкий шум ускорений от колёс и физики")]
    [SerializeField] private float accelDeadzone = 0.35f;

    [Header("Axes Enable (для быстрой проверки на 4DOF)")]
    [SerializeField] private bool enableSurge = true;
    [SerializeField] private bool enableSway = true;
    [SerializeField] private bool enableHeave = false;
    [SerializeField] private bool enableYawRate = false;
    [SerializeField] private bool enablePitchRoll = true;

    [Header("Limits (ограничения для безопасности и плавности)")]
    [SerializeField] private float maxAngle = 8f;
    [SerializeField] private float maxAccel = 3f;
    [SerializeField] private float maxYawRate = 25f;

    private Rigidbody body;
    private MotionTelemetrySender sender;
    private bool isSenderReady = false;

    private Vector3 lastVelocity;
    private Vector3 smoothAccel;
    private float smoothYawRate;
    private float smoothHeave;

    private void OnEnable()
    {
        body = GetComponent<Rigidbody>();
        lastVelocity = body.linearVelocity;
        smoothAccel = Vector3.zero;
        smoothYawRate = 0f;
        smoothHeave = 0f;

        try
        {
            sender = new MotionTelemetrySender();
            sender.Start();
            isSenderReady = true;
        }
        catch
        {
            isSenderReady = false;
        }
    }

    private void OnDisable()
    {
        if (isSenderReady && sender != null)
        {
            try { sender.Stop(); } catch { }
        }
    }

    private void FixedUpdate()
    {
        if (!isSenderReady || body == null) return;

        float dt = Time.fixedDeltaTime;
        if (dt <= 0.0001f) return;

        float k = 1f - Mathf.Exp(-dt / Mathf.Max(0.01f, smoothing));

        // 1. Считаем локальное ускорение и сразу сглаживаем, чтобы не усиливать джиттер dt
        Vector3 velocity = body.linearVelocity;
        Vector3 worldAccel = (velocity - lastVelocity) / dt;
        lastVelocity = velocity;

        Vector3 localAccel = transform.InverseTransformDirection(worldAccel);
        smoothAccel = Vector3.Lerp(smoothAccel, localAccel, k);

        float surge = 0f;
        float sway = 0f;
        if (enableSurge)
        {
            float cleanSurge = ApplyDeadzone(smoothAccel.z, accelDeadzone);
            surge = Mathf.Clamp(cleanSurge, -maxAccel, maxAccel);
        }

        if (enableSway)
        {
            float cleanSway = ApplyDeadzone(smoothAccel.x, accelDeadzone);
            sway = Mathf.Clamp(cleanSway, -maxAccel, maxAccel);
        }

        // 2. Вертикаль (heave) по умолчанию выключена, чтобы не ловить шум подвески и гравитации
        float heave = 0f;
        if (enableHeave)
        {
            float cleanVertical = ApplyDeadzone(smoothAccel.y, accelDeadzone * 1.5f);
            smoothHeave = Mathf.Lerp(smoothHeave, cleanVertical, k);
            heave = Mathf.Clamp(smoothHeave, -maxAccel, maxAccel);
        }

        // 3. Скорость рыскания (yawRate)
        float yawRate = 0f;
        if (enableYawRate)
        {
            Vector3 angular = transform.InverseTransformDirection(body.angularVelocity);
            float rawYawDeg = angular.y * Mathf.Rad2Deg;
            float cleanYaw = Mathf.Abs(rawYawDeg) < 1.5f ? 0f : rawYawDeg;
            smoothYawRate = Mathf.Lerp(smoothYawRate, cleanYaw, k);
            yawRate = Mathf.Clamp(smoothYawRate, -maxYawRate, maxYawRate);
        }

        // 4. Углы наклона кузова
        float pitch = 0f;
        float roll = 0f;
        if (enablePitchRoll)
        {
            Vector3 euler = transform.eulerAngles;
            pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, euler.x), -maxAngle, maxAngle);
            roll = Mathf.Clamp(Mathf.DeltaAngle(0f, euler.z), -maxAngle, maxAngle);
        }

        try
        {
            sender.Data.Set(pitch, roll, yawRate, surge, sway, heave);
        }
        catch
        {
            isSenderReady = false;
        }
    }

    private float ApplyDeadzone(float value, float deadzone)
    {
        if (Mathf.Abs(value) <= deadzone) return 0f;
        return value - Mathf.Sign(value) * deadzone;
    }
}