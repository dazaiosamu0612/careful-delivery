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
    [Tooltip("Ускорение (м/с²). 10 = как обычная машина. 20 = спорткар.")]
    [SerializeField] private float motorForce = 10f;
    [Tooltip("Максимальная скорость. 30 = ~108 км/ч")]
    [SerializeField] private float maxSpeed = 30f;
    [SerializeField] private float steeringSpeed = 60f;
    [SerializeField] private float throttleSmoothness = 4f;

    private float _currentThrottle = 0f;
    private float _currentBrake = 0f;

    [HideInInspector] public float debugThrottle = 0f;
    [HideInInspector] public float debugBrake = 0f;
    [HideInInspector] public float debugSteer = 0f;
    [HideInInspector] public float debugSpeedKmh = 0f;

    void Start()
    {
        if (carRigidbody == null) carRigidbody = GetComponent<Rigidbody>();
        if (carRigidbody != null)
        {
            carRigidbody.centerOfMass = new Vector3(0, -0.6f, 0);
            carRigidbody.linearDamping = 0.2f;
        }
    }

    void FixedUpdate()
    {
        if (carRigidbody == null) return;

        float steer = Input.GetAxis(steerAxisName);
        float rawThrottle = Input.GetAxis(throttleAxisName);
        float rawBrake = Input.GetAxis(brakeAxisName);

        float targetThrottle = Mathf.Clamp01((rawThrottle + 1f) / 2f);
        float targetBrake = Mathf.Clamp01((rawBrake + 1f) / 2f);

        if (invertThrottle) targetThrottle = 1f - targetThrottle;
        if (invertBrake) targetBrake = 1f - targetBrake;

        _currentThrottle = Mathf.Lerp(_currentThrottle, targetThrottle, Time.fixedDeltaTime * throttleSmoothness);
        _currentBrake = Mathf.Lerp(_currentBrake, targetBrake, Time.fixedDeltaTime * throttleSmoothness);

        float moveInput = _currentThrottle - _currentBrake;

        Vector3 flatVel = new Vector3(carRigidbody.linearVelocity.x, 0, carRigidbody.linearVelocity.z);

        if (Mathf.Abs(moveInput) > 0.001f && flatVel.magnitude < maxSpeed)
        {
            carRigidbody.AddForce(transform.forward * moveInput * motorForce, ForceMode.Acceleration);
        }

        if (Mathf.Abs(steer) > 0.01f)
        {
            Quaternion turnRotation = Quaternion.Euler(0f, steer * steeringSpeed * Time.fixedDeltaTime, 0f);
            carRigidbody.MoveRotation(carRigidbody.rotation * turnRotation);
        }

        if (flatVel.magnitude > maxSpeed)
        {
            Vector3 limitedVel = flatVel.normalized * maxSpeed;
            carRigidbody.linearVelocity = new Vector3(limitedVel.x, carRigidbody.linearVelocity.y, limitedVel.z);
        }

        debugThrottle = _currentThrottle;
        debugBrake = _currentBrake;
        debugSteer = steer;
        debugSpeedKmh = carRigidbody.linearVelocity.magnitude * 3.6f;
    }
}