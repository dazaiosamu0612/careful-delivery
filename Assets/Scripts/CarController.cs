using UnityEngine;

[RequireComponent(typeof(Rigidbody), typeof(CarInputManager))]
public class CarController : MonoBehaviour
{
    [Header("Wheel Colliders (Пустые объекты с коллайдерами)")]
    [SerializeField] private WheelCollider frontLeftWheel;
    [SerializeField] private WheelCollider frontRightWheel;
    [SerializeField] private WheelCollider rearLeftWheel;
    [SerializeField] private WheelCollider rearRightWheel;

    [Header("Wheel Models (Оставь пустым, раз нет моделей колес)")]
    [SerializeField] private Transform frontLeftModel;
    [SerializeField] private Transform frontRightModel;
    [SerializeField] private Transform rearLeftModel;
    [SerializeField] private Transform rearRightModel;

    [Header("Drive Settings - 4WD")]
    [SerializeField] private float maxForwardSpeed = 15f;
    [SerializeField] private float maxReverseSpeed = 4f;
    [SerializeField] private float motorTorque = 400f;
    [SerializeField] private float brakeTorque = 2500f;
    [SerializeField] private float reverseTorque = 250f;

    [Header("Throttle Response")]
    [SerializeField] private float throttleIncreaseRate = 3f;
    [SerializeField] private float throttleReleaseRate = 5f;

    [Header("Coasting and Engine Braking")]
    [SerializeField] private float engineBrakingTorque = 120f;
    [SerializeField] private float rollingResistanceTorque = 25f;

    [Header("Steering")]
    [SerializeField] private float maxSteeringAngle = 20f;
    [SerializeField] private float steeringSpeed = 5f;
    [SerializeField] private float highSpeedSteeringReduction = 0.5f;

    [Header("Anti-Roll Bar")]
    [SerializeField] private float frontAntiRoll = 2500f;
    [SerializeField] private float rearAntiRoll = 2500f;

    private CarInputManager inputManager;

    [Header("Rigidbody")]
    [SerializeField] private Vector3 centerOfMass = new Vector3(0f, -0.5f, 0f);

    [Header("Braking")]
    [SerializeField] private float directionChangeSpeedThreshold = 0.5f;

    private Rigidbody rb;
    private float throttle, currentThrottle, brake, reverse, steering;
    private float currentSteeringAngle;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        inputManager = GetComponent<CarInputManager>();
        rb.mass = 1200f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.centerOfMass = centerOfMass;
    }

    private void FixedUpdate()
    {
        if (frontLeftWheel == null || frontRightWheel == null || rearLeftWheel == null || rearRightWheel == null)
        {
            Debug.LogError("Не все WheelCollider назначены в CarController!");
            return;
        }

        ReadInput();
        UpdateThrottle();

        float speed = Vector3.Dot(rb.linearVelocity, transform.forward);
        float absoluteSpeed = Mathf.Abs(speed);

        UpdateSteering(absoluteSpeed);
        UpdateDrive(speed);

        ApplyAntiRollBar();
        UpdateWheelModels();
    }

    private void ReadInput()
    {
        steering = Mathf.Clamp(inputManager.Steering, -1f, 1f);
        throttle = Mathf.Clamp01(inputManager.Throttle);
        brake = Mathf.Clamp01(inputManager.Brake);
        reverse = Mathf.Clamp01(inputManager.Reverse);
    }

    private void UpdateThrottle()
    {
        float targetThrottle = (brake > 0.01f || reverse > 0.01f) ? 0f : throttle;
        float changeRate = targetThrottle > currentThrottle ? throttleIncreaseRate : throttleReleaseRate;
        currentThrottle = Mathf.MoveTowards(currentThrottle, targetThrottle, changeRate * Time.fixedDeltaTime);
    }

    private void UpdateSteering(float speed)
    {
        float speedFactor = Mathf.InverseLerp(0f, maxForwardSpeed, speed);
        float steeringFactor = Mathf.Lerp(1f, highSpeedSteeringReduction, speedFactor);
        float targetAngle = steering * maxSteeringAngle * steeringFactor;

        currentSteeringAngle = Mathf.MoveTowards(currentSteeringAngle, targetAngle, steeringSpeed * maxSteeringAngle * Time.fixedDeltaTime);

        frontLeftWheel.steerAngle = currentSteeringAngle;
        frontRightWheel.steerAngle = currentSteeringAngle;
    }

    private void UpdateDrive(float speed)
    {
        float torque = 0f;
        float currentBrakeTorque = 0f;
        float absoluteSpeed = Mathf.Abs(speed);

        float backwardInput = Mathf.Max(brake, reverse);

        if (backwardInput > 0.01f)
        {
            if (speed > directionChangeSpeedThreshold)
            {
                currentBrakeTorque = brakeTorque * backwardInput;
            }
            else if (speed > -maxReverseSpeed)
            {
                torque = -reverseTorque * backwardInput;
            }
        }
        else if (currentThrottle > 0.01f)
        {
            if (speed < -directionChangeSpeedThreshold)
            {
                currentBrakeTorque = brakeTorque * currentThrottle;
            }
            else if (speed < maxForwardSpeed)
            {
                torque = motorTorque * currentThrottle;
            }
        }
        else if (absoluteSpeed > 0.15f)
        {
            float speedFactor = Mathf.Clamp01(absoluteSpeed / maxForwardSpeed);
            float resistanceTorque = (engineBrakingTorque + rollingResistanceTorque) * speedFactor;
            torque = (speed > 0f) ? -resistanceTorque : resistanceTorque;
        }

        ApplyTorque(torque);
        ApplyBrake(currentBrakeTorque);
    }

    private void ApplyTorque(float torque)
    {
        frontLeftWheel.motorTorque = torque; frontRightWheel.motorTorque = torque;
        rearLeftWheel.motorTorque = torque; rearRightWheel.motorTorque = torque;
    }

    private void ApplyBrake(float torque)
    {
        frontLeftWheel.brakeTorque = torque; frontRightWheel.brakeTorque = torque;
        rearLeftWheel.brakeTorque = torque; rearRightWheel.brakeTorque = torque;
    }

    private void ApplyAntiRollBar()
    {
        ApplyAntiRoll(frontLeftWheel, frontRightWheel, frontAntiRoll);
        ApplyAntiRoll(rearLeftWheel, rearRightWheel, rearAntiRoll);
    }

    private void ApplyAntiRoll(WheelCollider left, WheelCollider right, float force)
    {
        WheelHit hit;
        float leftTravel = 1f; float rightTravel = 1f;
        bool leftGrounded = left.GetGroundHit(out hit); if (leftGrounded) leftTravel = GetSuspensionTravel(left, hit);
        bool rightGrounded = right.GetGroundHit(out hit); if (rightGrounded) rightTravel = GetSuspensionTravel(right, hit);

        float antiRoll = (leftTravel - rightTravel) * force;
        if (leftGrounded) rb.AddForceAtPosition(left.transform.up * -antiRoll, left.transform.position);
        if (rightGrounded) rb.AddForceAtPosition(right.transform.up * antiRoll, right.transform.position);
    }

    private float GetSuspensionTravel(WheelCollider wheel, WheelHit hit)
    {
        Vector3 localHit = wheel.transform.InverseTransformPoint(hit.point);
        float dist = wheel.suspensionDistance;
        if (dist <= 0.001f) return 0f;
        return Mathf.Clamp01((-localHit.y - wheel.radius) / dist);
    }

    private void UpdateWheelModels()
    {
        if (frontLeftModel != null) UpdateWheelModel(frontLeftWheel, frontLeftModel);
        if (frontRightModel != null) UpdateWheelModel(frontRightWheel, frontRightModel);
        if (rearLeftModel != null) UpdateWheelModel(rearLeftWheel, rearLeftModel);
        if (rearRightModel != null) UpdateWheelModel(rearRightWheel, rearRightModel);
    }

    private void UpdateWheelModel(WheelCollider col, Transform model)
    {
        col.GetWorldPose(out Vector3 pos, out Quaternion rot);
        model.position = pos;
        model.rotation = rot;
    }
}