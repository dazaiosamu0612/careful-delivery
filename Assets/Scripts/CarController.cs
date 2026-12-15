using UnityEngine;
using System;
using System.Collections;

[RequireComponent(typeof(Rigidbody), typeof(CarInputManager))]
public class CarController : MonoBehaviour
{
    [Header("Wheel Colliders")]
    [SerializeField] private WheelCollider frontLeftWheel;
    [SerializeField] private WheelCollider frontRightWheel;
    [SerializeField] private WheelCollider rearLeftWheel;
    [SerializeField] private WheelCollider rearRightWheel;

    [Header("Wheel Models")]
    [SerializeField] private Transform frontLeftModel;
    [SerializeField] private Transform frontRightModel;
    [SerializeField] private Transform rearLeftModel;
    [SerializeField] private Transform rearRightModel;

    [Header("Movement")]
    [SerializeField] private float maxForwardSpeed = 15f;
    [SerializeField] private float maxReverseSpeed = 4f;
    [SerializeField] private float motorTorque = 400f;
    [SerializeField] private float reverseTorque = 250f;
    [SerializeField] private float brakeTorque = 2500f;

    [Header("Acceleration")]
    [SerializeField] private float throttleIncreaseRate = 3f;
    [SerializeField] private float throttleReleaseRate = 5f;
    [SerializeField] private float engineBrakingTorque = 120f;
    [SerializeField] private float rollingResistanceTorque = 25f;

    [Header("Steering")]
    [SerializeField] private float maxSteeringAngle = 40f;
    [SerializeField] private float steeringSpeed = 8f;
    [SerializeField] private float steeringExponent = 1.5f;
    [SerializeField] private float highSpeedSteeringReduction = 0.5f;
    [SerializeField] private bool invertSteering = false;

    [Header("Anti Roll")]
    [SerializeField] private float frontAntiroll = 0f;
    [SerializeField] private float rearAntiroll = 0f;

    [Header("Rigidbody")]
    [SerializeField] private float carMass = 1200f;
    [SerializeField]
    private Vector3 centerOfMass =
        new Vector3(0f, -0.3f, 0f);

    [Header("Direction Switching")]
    [SerializeField] private float directionChangeSpeedThreshold = 0.5f;

    [Header("Finish Braking")]
    [SerializeField] private float finishBrakeTorque = 3500f;
    [SerializeField] private float finishBrakeDuration = 2f;

    [Header("Keyboard Test")]
    [Tooltip("Разрешить управление машиной с клавиатуры для проверки (WASD / стрелки, Space — тормоз)")]
    [SerializeField] private bool enableKeyboardTest = true;

    private Rigidbody rb;
    private CarInputManager inputManager;

    private float steering;
    private float throttle;
    private float brake;

    private float currentSteeringAngle;
    private float currentThrottle;
    private float currentReverse;

    private bool finishBraking;
    private bool raceFinished;

    private Coroutine finishBrakeCoroutine;

    public event Action FinishBrakingComplete;

    public float EngineLoad => Mathf.Max(currentThrottle, currentReverse);

    public float EngineSpeedRatio
    {
        get
        {
            float speed = CurrentSpeedKmh;
            float limit = speed < 0f ? maxReverseSpeed : maxForwardSpeed;
            return Mathf.InverseLerp(0f, limit * 3.6f, Mathf.Abs(speed));
        }
    }

    public float LeftWheelAngle =>
        frontLeftWheel.steerAngle;

    public float RightWheelAngle =>
        frontRightWheel.steerAngle;

    public float CurrentSpeedKmh
    {
        get
        {
            return Vector3.Dot(
                rb.linearVelocity,
                transform.forward
            ) * 3.6f;
        }
    }

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        inputManager = GetComponent<CarInputManager>();

        rb.mass = carMass;
        rb.centerOfMass = centerOfMass;

        rb.interpolation =
            RigidbodyInterpolation.Interpolate;

        rb.collisionDetectionMode =
            CollisionDetectionMode.ContinuousDynamic;

        rb.constraints = RigidbodyConstraints.None;
    }

    private void FixedUpdate()
    {
        ReadInput();

        float forwardSpeed = CurrentSpeedKmh;
        float absoluteSpeed = Mathf.Abs(forwardSpeed);

        UpdateSteering(absoluteSpeed);
        UpdateMotor(forwardSpeed);

        ApplyAntiRoll(
            frontLeftWheel,
            frontRightWheel,
            frontAntiroll
        );

        ApplyAntiRoll(
            rearLeftWheel,
            rearRightWheel,
            rearAntiroll
        );

        UpdateWheelVisuals();
    }

    private void ReadInput()
    {
        if (finishBraking || raceFinished)
        {
            steering = 0f;
            throttle = 0f;
            brake = 0f;
            return;
        }

        bool wheelReady = inputManager != null &&
                          inputManager.MozaConnected &&
                          inputManager.IsCalibrated;

        if (wheelReady)
        {
            steering = Mathf.Clamp(
                inputManager.Steering,
                -1f,
                1f
            );

            throttle = Mathf.Clamp01(
                inputManager.Throttle
            );

            brake = Mathf.Clamp01(
                inputManager.Brake
            );

            if (brake > 0f)
                throttle = 0f;
            return;
        }

        if (enableKeyboardTest)
        {
            float steerInput = 0f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) steerInput -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) steerInput += 1f;

            float gasInput = 0f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) gasInput = 1f;

            float brakeInput = 0f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) brakeInput = 1f;
            if (Input.GetKey(KeyCode.Space)) brakeInput = 1f;

            steering = Mathf.Clamp(steerInput, -1f, 1f);
            throttle = Mathf.Clamp01(gasInput);
            brake = Mathf.Clamp01(brakeInput);

            if (brake > 0f)
                throttle = 0f;
            return;
        }

        steering = 0f;
        throttle = 0f;
        brake = 0f;
    }

    private void UpdateSteering(float speed)
    {
        float speedFactor = Mathf.Clamp01(
            speed / 100f
        );

        float steeringFactor = Mathf.Lerp(
            1f,
            highSpeedSteeringReduction,
            speedFactor
        );

        float direction =
            invertSteering ? -1f : 1f;

        float curvedSteering =
            Mathf.Sign(steering) *
            Mathf.Pow(
                Mathf.Abs(steering),
                Mathf.Max(0.1f, steeringExponent)
            );

        float targetAngle =
            curvedSteering *
            direction *
            maxSteeringAngle *
            steeringFactor;

        currentSteeringAngle = Mathf.MoveTowards(
            currentSteeringAngle,
            targetAngle,
            steeringSpeed *
            maxSteeringAngle *
            Time.fixedDeltaTime
        );

        frontLeftWheel.steerAngle =
            currentSteeringAngle;

        frontRightWheel.steerAngle =
            currentSteeringAngle;

        rearLeftWheel.steerAngle = 0f;
        rearRightWheel.steerAngle = 0f;
    }

    private void UpdateMotor(float speed)
    {
        ResetWheelTorques();

        if (finishBraking || raceFinished)
        {
            currentThrottle = 0f;
            currentReverse = 0f;

            ApplyBrake(finishBrakeTorque);
            return;
        }

        bool wheelReady = inputManager != null &&
                          inputManager.MozaConnected &&
                          inputManager.IsCalibrated;

        if (!wheelReady && !enableKeyboardTest)
        {
            currentThrottle = 0f;
            currentReverse = 0f;

            ApplyBrake(brakeTorque);
            return;
        }

        bool movingForward =
            speed > directionChangeSpeedThreshold;

        bool movingBackward =
            speed < -directionChangeSpeedThreshold;

        if (brake > 0f)
        {
            currentThrottle = 0f;

            if (movingForward)
            {
                currentReverse = 0f;

                ApplyBrake(
                    brake * brakeTorque
                );

                return;
            }

            SetBrakeTorque(0f);

            currentReverse = Mathf.MoveTowards(
                currentReverse,
                brake,
                throttleIncreaseRate *
                Time.fixedDeltaTime
            );

            if (speed > -maxReverseSpeed * 3.6f)
            {
                ApplyMotor(
                    -currentReverse * reverseTorque
                );
            }
            else
            {
                ApplyEngineBraking();
            }

            return;
        }

        currentReverse = 0f;

        if (throttle > 0f)
        {
            if (movingBackward)
            {
                currentThrottle = 0f;

                ApplyBrake(
                    throttle * brakeTorque
                );

                return;
            }

            SetBrakeTorque(0f);

            currentThrottle = Mathf.MoveTowards(
                currentThrottle,
                throttle,
                throttleIncreaseRate *
                Time.fixedDeltaTime
            );

            if (speed < maxForwardSpeed * 3.6f)
            {
                ApplyMotor(
                    currentThrottle * motorTorque
                );
            }
            else
            {
                ApplyEngineBraking();
            }

            return;
        }

        currentThrottle = Mathf.MoveTowards(
            currentThrottle,
            0f,
            throttleReleaseRate *
            Time.fixedDeltaTime
        );

        ApplyEngineBraking();
    }

    private void ResetWheelTorques()
    {
        frontLeftWheel.motorTorque = 0f;
        frontRightWheel.motorTorque = 0f;
        rearLeftWheel.motorTorque = 0f;
        rearRightWheel.motorTorque = 0f;

        SetBrakeTorque(0f);
    }

    private void ApplyMotor(float torque)
    {
        frontLeftWheel.motorTorque = torque;
        frontRightWheel.motorTorque = torque;
        rearLeftWheel.motorTorque = torque;
        rearRightWheel.motorTorque = torque;
    }

    private void ApplyBrake(float torque)
    {
        ApplyMotor(0f);
        SetBrakeTorque(torque);
    }

    private void ApplyEngineBraking()
    {
        SetBrakeTorque(
            engineBrakingTorque +
            rollingResistanceTorque
        );
    }

    private void SetBrakeTorque(float torque)
    {
        frontLeftWheel.brakeTorque = torque;
        frontRightWheel.brakeTorque = torque;
        rearLeftWheel.brakeTorque = torque;
        rearRightWheel.brakeTorque = torque;
    }

    private void ApplyAntiRoll(
        WheelCollider leftWheel,
        WheelCollider rightWheel,
        float antiRoll
    )
    {
        if (antiRoll <= 0f)
            return;

        WheelHit hit;

        float travelLeft = 1f;
        float travelRight = 1f;

        bool groundedLeft =
            leftWheel.GetGroundHit(out hit);

        if (groundedLeft)
        {
            travelLeft =
                (
                    -leftWheel.transform
                        .InverseTransformPoint(hit.point).y
                    - leftWheel.radius
                ) / Mathf.Max(
                    0.001f,
                    leftWheel.suspensionDistance
                );
        }

        bool groundedRight =
            rightWheel.GetGroundHit(out hit);

        if (groundedRight)
        {
            travelRight =
                (
                    -rightWheel.transform
                        .InverseTransformPoint(hit.point).y
                    - rightWheel.radius
                ) / Mathf.Max(
                    0.001f,
                    rightWheel.suspensionDistance
                );
        }

        float antiRollForce =
            (travelLeft - travelRight) * antiRoll;

        if (groundedLeft)
        {
            rb.AddForceAtPosition(
                leftWheel.transform.up *
                -antiRollForce,
                leftWheel.transform.position
            );
        }

        if (groundedRight)
        {
            rb.AddForceAtPosition(
                rightWheel.transform.up *
                -antiRollForce,
                rightWheel.transform.position
            );
        }
    }

    private void UpdateWheelVisuals()
    {
        UpdateWheel(
            frontLeftWheel,
            frontLeftModel
        );

        UpdateWheel(
            frontRightWheel,
            frontRightModel
        );

        UpdateWheel(
            rearLeftWheel,
            rearLeftModel
        );

        UpdateWheel(
            rearRightWheel,
            rearRightModel
        );
    }

    private void UpdateWheel(
        WheelCollider collider,
        Transform model
    )
    {
        if (collider == null || model == null)
            return;

        collider.GetWorldPose(
            out Vector3 position,
            out Quaternion rotation
        );

        model.position = position;
        model.rotation = rotation;
    }

    public void StartFinishBraking(float duration = -1f)
    {
        if (finishBrakeCoroutine != null)
        {
            StopCoroutine(finishBrakeCoroutine);
        }

        if (duration <= 0f)
            duration = finishBrakeDuration;

        finishBrakeCoroutine = StartCoroutine(
            FinishBrakeRoutine(duration)
        );
    }

    private IEnumerator FinishBrakeRoutine(float duration)
    {
        finishBraking = true;

        currentThrottle = 0f;
        currentReverse = 0f;

        float timer = 0f;

        while (timer < duration)
        {
            ApplyBrake(finishBrakeTorque);

            timer += Time.fixedDeltaTime;

            yield return new WaitForFixedUpdate();
        }

        ApplyBrake(finishBrakeTorque);
        ApplyMotor(0f);

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        raceFinished = true;
        finishBraking = false;

        finishBrakeCoroutine = null;

        FinishBrakingComplete?.Invoke();
    }
}