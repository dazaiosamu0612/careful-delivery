using _4DOF;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class MotionTelemetryHandler : MonoBehaviour
{
    [Header("Telemetry Settings")]
    [Tooltip("Чем больше значение, тем плавнее (и медленнее) двигается кресло")]
    [SerializeField] private float smoothing = 0.15f;

    [Header("Limits (чтобы кресло не трясло)")]
    [SerializeField] private float maxAngle = 10f;     // Максимальный наклон (градусы)
    [SerializeField] private float maxAccel = 4f;      // Максимальное ускорение
    [SerializeField] private float maxYawRate = 40f;   // Максимальная скорость поворота

    private Rigidbody body;
    private MotionTelemetrySender sender;
    private bool isSenderReady = false;

    private Vector3 lastVelocity;
    private Vector3 acceleration;
    private float yawRate;
    private float heave;

    private void OnEnable()
    {
        body = GetComponent<Rigidbody>();
        lastVelocity = body.linearVelocity;
        try
        {
            sender = new MotionTelemetrySender();
            sender.Start();
            isSenderReady = true;
        }
        catch { isSenderReady = false; }
    }

    private void OnDisable()
    {
        if (isSenderReady && sender != null) { try { sender.Stop(); } catch { } }
    }

    private void FixedUpdate()
    {
        if (!isSenderReady || body == null) return;

        float dt = Time.fixedDeltaTime;
        float k = 1f - Mathf.Exp(-dt / smoothing);

        // 1. Вычисляем ускорение и сглаживаем
        Vector3 velocity = body.linearVelocity;
        Vector3 rawAcceleration = transform.InverseTransformDirection((velocity - lastVelocity) / dt);
        lastVelocity = velocity;
        acceleration = Vector3.Lerp(acceleration, rawAcceleration, k);

        // 2. Ограничиваем ускорения
        float surge = Mathf.Clamp(acceleration.z, -maxAccel, maxAccel); // Вперед/назад
        float sway = Mathf.Clamp(acceleration.x, -maxAccel, maxAccel);  // Влево/вправо
        float vertical = Mathf.Clamp(rawAcceleration.y, -maxAccel, maxAccel);

        heave = Mathf.Lerp(heave, vertical, k);

        // 3. Скорость рыскания (Yaw)
        Vector3 angular = transform.InverseTransformDirection(body.angularVelocity);
        float rawYaw = angular.y * Mathf.Rad2Deg;
        yawRate = Mathf.Lerp(yawRate, rawYaw, k);
        yawRate = Mathf.Clamp(yawRate, -maxYawRate, maxYawRate);

        // 4. Углы наклона (Pitch, Roll)
        Vector3 euler = transform.eulerAngles;
        float pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, euler.x), -maxAngle, maxAngle);
        float roll = Mathf.Clamp(Mathf.DeltaAngle(0f, euler.z), -maxAngle, maxAngle);

        // Отправляем сглаженные данные в 4DOF
        try
        {
            sender.Data.Set(pitch, roll, yawRate, surge, sway, heave);
        }
        catch
        {
            isSenderReady = false;
        }
    }
}