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

    private const float SMOOTHING = 0.05f;
    private const float IMPACT_HOLD = 0.12f;

    void Start()
    {
        _sender = new _4DOF.MotionTelemetrySender();
        try
        {
            _sender.Start();
        }
        catch (System.Exception)
        {
            Debug.LogWarning("X-DOF не запущен, но игра продолжается");
        }
    }

    void OnDisable()
    {
        try { _sender.Stop(); } catch (System.Exception) { }
    }

    void FixedUpdate()
    {
        if (carRigidbody == null || _sender == null) return;

        float dt = Time.fixedDeltaTime;
        float k = 1f - Mathf.Exp(-dt / SMOOTHING);

        // 1. Ускорение в осях машины
        Vector3 velocity = carRigidbody.linearVelocity;
        Vector3 accel = carRigidbody.transform.InverseTransformDirection((velocity - _lastVelocity) / dt);
        _lastVelocity = velocity;
        _accel = Vector3.Lerp(_accel, accel, k);

        // 2. Вертикаль (Heave) с удержанием пика удара
        float vertical = Mathf.Clamp(accel.y, -20f, 20f);
        if (Mathf.Abs(vertical) >= Mathf.Abs(_heave))
        {
            _heave = vertical;
            _holdTimer = IMPACT_HOLD;
        }
        else if (_holdTimer > 0f)
        {
            _holdTimer -= dt;
        }
        else
        {
            _heave = Mathf.Lerp(_heave, vertical, k);
        }

        // 3. Скорость рыскания (Yaw)
        Vector3 angular = carRigidbody.transform.InverseTransformDirection(carRigidbody.angularVelocity);
        _yawRate = Mathf.Lerp(_yawRate, angular.y * Mathf.Rad2Deg, k);

        // 4. Углы (Pitch, Roll)
        Vector3 euler = vehicleTransform.eulerAngles;
        float pitch = Mathf.DeltaAngle(0f, euler.x);
        float roll = Mathf.DeltaAngle(0f, euler.z);

        // Отправка данных с защитой от вылетов (если X-DOF закрыт)
        try
        {
            _sender.Data.Set(pitch, roll, _yawRate, _accel.z, _accel.x, _heave);
        }
        catch (System.Exception) { }
    }
}