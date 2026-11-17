using UnityEngine;

public class CarDriveController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Rigidbody carRigidbody;

    [Header("Input Names")]
    [SerializeField] private string steerAxisName = "Horizontal";
    [SerializeField] private string throttleAxisName = "Throttle4DOF";
    [SerializeField] private string brakeAxisName = "Brake4DOF";

    [Header("Invert Pedals")]
    [SerializeField] private bool invertThrottle = true;
    [SerializeField] private bool invertBrake = true;

    [Header("Car Physics Settings")]
    [SerializeField] private float motorForce = 100f; // Сила тяги
    [SerializeField] private float maxSpeed = 15f;
    [SerializeField] private float steeringSpeed = 80f;
    [SerializeField] private float throttleSmoothness = 10f;

    private float _currentThrottle = 0f;
    private float _currentBrake = 0f;

    // Данные для экрана
    [HideInInspector] public float debugThrottle = 0f;
    [HideInInspector] public float debugBrake = 0f;
    [HideInInspector] public float debugSteer = 0f;
    [HideInInspector] public float debugRawThrottle = 0f;
    [HideInInspector] public float debugRawBrake = 0f;

    void Start()
    {
        if (carRigidbody == null) carRigidbody = GetComponent<Rigidbody>();
        if (carRigidbody != null)
        {
            carRigidbody.centerOfMass = new Vector3(0, -0.6f, 0);
            carRigidbody.linearDamping = 0.5f;
        }
    }

    void FixedUpdate()
    {
        if (carRigidbody == null) return;

        // Используем GetAxis (он сглаживает рывки), а не GetAxisRaw
        float steer = Input.GetAxis(steerAxisName);
        float rawThrottle = Input.GetAxis(throttleAxisName);
        float rawBrake = Input.GetAxis(brakeAxisName);

        debugRawThrottle = rawThrottle;
        debugRawBrake = rawBrake;

        // Переводим из [-1..1] в [0..1]
        float targetThrottle = Mathf.Clamp01((rawThrottle + 1f) / 2f);
        float targetBrake = Mathf.Clamp01((rawBrake + 1f) / 2f);

        if (invertThrottle) targetThrottle = 1f - targetThrottle;
        if (invertBrake) targetBrake = 1f - targetBrake;

        // Сглаживание нажатия
        _currentThrottle = Mathf.Lerp(_currentThrottle, targetThrottle, Time.fixedDeltaTime * throttleSmoothness);
        _currentBrake = Mathf.Lerp(_currentBrake, targetBrake, Time.fixedDeltaTime * throttleSmoothness);

        debugThrottle = _currentThrottle;
        debugBrake = _currentBrake;
        debugSteer = steer;

        float moveInput = _currentThrottle - _currentBrake;

        // Текущая скорость (без учета вертикального падения)
        Vector3 flatVel = new Vector3(carRigidbody.linearVelocity.x, 0, carRigidbody.linearVelocity.z);

        // --- ДВИЖЕНИЕ ---
        // Снизили порог до 0.001, чтобы машина реагировала на малейший сигнал
        if (Mathf.Abs(moveInput) > 0.001f && flatVel.magnitude < maxSpeed)
        {
            // VelocityChange обеспечивает моментальный отклик без учета массы
            carRigidbody.AddForce(transform.forward * moveInput * motorForce, ForceMode.VelocityChange);
        }

        // --- ПОВОРОТ ---
        if (Mathf.Abs(steer) > 0.01f)
        {
            Quaternion turnRotation = Quaternion.Euler(0f, steer * steeringSpeed * Time.fixedDeltaTime, 0f);
            carRigidbody.MoveRotation(carRigidbody.rotation * turnRotation);
        }

        // --- ОГРАНИЧЕНИЕ СКОРОСТИ ---
        if (flatVel.magnitude > maxSpeed)
        {
            Vector3 limitedVel = flatVel.normalized * maxSpeed;
            carRigidbody.linearVelocity = new Vector3(limitedVel.x, carRigidbody.linearVelocity.y, limitedVel.z);
        }
    }
}