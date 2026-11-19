using UnityEngine;

public class CarTelemetryHandler4DOF : MonoBehaviour
{
    [Header("Ссылки")]
    public Transform vehicleTransform;
    public Rigidbody carRigidbody;

    private _4DOF.MotionTelemetrySender _sender;

    private Vector3 _lastVelocity;
    private Vector3 _accel;
    private float _yawRate;
    private float _heave;
    private float _holdTimer;

    // Увеличили сглаживание с 0.05 до 0.2, чтобы движения были плавными
    private const float SMOOTHING = 0.2f;
    private const float IMPACT_HOLD = 0.12f;

    void Start()
    {
        _sender = new _4DOF.MotionTelemetrySender();
        try { _sender.Start(); } catch { }
    }

    void OnDisable()
    {
        try { _sender.Stop(); } catch { }
    }

    void FixedUpdate()
    {
        if (carRigidbody == null || _sender == null) return;

        float dt = Time.fixedDeltaTime;
        float k = 1f - Mathf.Exp(-dt / SMOOTHING);

        // 1. Ускорение
        Vector3 velocity = carRigidbody.linearVelocity;
        Vector3 rawAccel = carRigidbody.transform.InverseTransformDirection((velocity - _lastVelocity) / dt);
        _lastVelocity = velocity;
        _accel = Vector3.Lerp(_accel, rawAccel, k);

        // Ограничиваем ускорение, чтобы кресло не билось об ограничители
        _accel.x = Mathf.Clamp(_accel.x, -5f, 5f); // Sway
        _accel.z = Mathf.Clamp(_accel.z, -5f, 5f); // Surge

        // 2. Вертикаль (Heave) с удержанием
        float vertical = Mathf.Clamp(rawAccel.y, -10f, 10f);
        if (Mathf.Abs(vertical) >= Mathf.Abs(_heave))
        {
            _heave = vertical;
            _holdTimer = IMPACT_HOLD;
        }
        else if (_holdTimer > 0f) _holdTimer -= dt;
        else _heave = Mathf.Lerp(_heave, vertical, k);

        // 3. Скорость рыскания (Yaw) - сглаживаем и ограничиваем
        Vector3 angular = carRigidbody.transform.InverseTransformDirection(carRigidbody.angularVelocity);
        float rawYaw = angular.y * Mathf.Rad2Deg;
        _yawRate = Mathf.Lerp(_yawRate, rawYaw, k);
        _yawRate = Mathf.Clamp(_yawRate, -60f, 60f); // Не даем креслу резко крутиться

        // 4. Углы (Pitch, Roll)
        Vector3 euler = vehicleTransform.eulerAngles;
        float pitch = Mathf.DeltaAngle(0f, euler.x);
        float roll = Mathf.DeltaAngle(0f, euler.z);

        try
        {
            _sender.Data.Set(pitch, roll, _yawRate, _accel.z, _accel.x, _heave);
        }
        catch { }
    }
}