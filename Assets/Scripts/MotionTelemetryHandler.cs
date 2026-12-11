
using _4DOF;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class MotionTelemetryHandler : MonoBehaviour
{
    public enum MotionMode
    {
        DirectTilt,
        ControllerAcceleration
    }

    [Header("Telemetry Settings")]
    [SerializeField]
    private MotionMode motionMode =
        MotionMode.ControllerAcceleration;

    [SerializeField] private float smoothing = 0.25f;

    [Header("Pitch Settings")]
    [SerializeField] private float pitchSensitivity = 0.8f;
    [SerializeField] private float maxPitch = 2f;
    [SerializeField] private bool invertPitch = false;

    [Header("Roll Settings")]
    [SerializeField] private float rollSensitivity = 0.8f;
    [SerializeField] private float maxRoll = 2f;
    [SerializeField] private bool invertRoll = false;

    [Header("Movement Smoothing")]
    [SerializeField] private float tiltSmoothTime = 0.5f;
    [SerializeField] private float maxTiltSpeed = 4f;
    [SerializeField] private float accelerationDeadZone = 0.05f;

    [Header("Acceleration Limits")]
    [SerializeField] private float maxLongitudinalAcceleration = 4f;
    [SerializeField] private float maxLateralAcceleration = 3f;
    [SerializeField] private float maxAccelerationChangeRate = 8f;

    [Header("Emergency Braking")]
    [SerializeField] private bool enableBrakeEffect = true;
    [SerializeField] private float brakePedalThreshold = 0.65f;
    [SerializeField] private float emergencyBrakeThreshold = 3f;
    [SerializeField] private float minBrakeSpeed = 1.5f;

    [Header("Collision Effects")]
    [SerializeField] private bool enableCollisionEffect = true;
    [SerializeField] private float minImpactSpeed = 1.8f;
    [SerializeField] private float maxImpactSpeed = 10f;
    [SerializeField] private float impactCooldown = 0.9f;

    [Header("Effect Timing")]
    [SerializeField] private float effectAttack = 0.25f;
    [SerializeField] private float effectHold = 0.2f;
    [SerializeField] private float effectRelease = 0.45f;

    [Header("Heave Settings")]
    [SerializeField] private float heaveSensitivity = 0.3f;
    [SerializeField] private float maxHeave = 1.5f;

    [Header("Yaw Settings")]
    [SerializeField] private float yawSensitivity = 0.5f;
    [SerializeField] private float maxYawRate = 15f;

    [Header("Debug")]
    [SerializeField] private bool debugLogs = true;

    private Rigidbody body;
    private CarInputManager inputManager;

    private readonly MotionTelemetrySender sender =
        new MotionTelemetrySender();

    private Vector3 lastVelocity;
    private Vector3 acceleration;

    private float pitch;
    private float roll;
    private float yawRate;
    private float heave;

    private Vector2 effectTarget;
    private Vector2 outputAcceleration;

    private float effectStartTime;
    private float nextImpactTime;

    private int effectPriority;
    private bool brakeLatched;

    public bool IsSending => sender.IsSending;

    public string TelemetryData =>
        sender.Data.ToString();

    private float EffectDuration =>
        effectAttack + effectHold + effectRelease;

    private void OnEnable()
    {
        body = GetComponent<Rigidbody>();
        inputManager = GetComponent<CarInputManager>();

        lastVelocity = body.linearVelocity;
        acceleration = Vector3.zero;

        pitch = 0f;
        roll = 0f;
        yawRate = 0f;
        heave = 0f;

        effectTarget = Vector2.zero;
        outputAcceleration = Vector2.zero;

        effectPriority = 0;
        brakeLatched = false;
        nextImpactTime = 0f;

        sender.Data.Set(
            0f, 0f, 0f,
            0f, 0f, 0f
        );

        sender.Start();

        Debug.Log("X-DOF telemetry started.");
    }

    private void OnDisable()
    {
        sender.Data.Set(
            0f, 0f, 0f,
            0f, 0f, 0f
        );

        sender.Stop();

        Debug.Log("X-DOF telemetry stopped.");
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;

        if (dt <= 0f || body == null)
            return;

        UpdateAcceleration(dt);
        UpdateTilt(dt);
        UpdateYaw(dt);
        UpdateHeave(dt);

        SendTelemetry(dt);
    }

    private void UpdateAcceleration(float dt)
    {
        Vector3 velocity = body.linearVelocity;

        Vector3 rawAcceleration =
            transform.InverseTransformDirection(
                (velocity - lastVelocity) / dt
            );

        float previousForwardSpeed =
            Vector3.Dot(lastVelocity, transform.forward);

        lastVelocity = velocity;

        CheckEmergencyBraking(
            rawAcceleration.z,
            previousForwardSpeed
        );

        rawAcceleration.x = Mathf.Clamp(
            rawAcceleration.x,
            -maxLateralAcceleration,
            maxLateralAcceleration
        );

        rawAcceleration.z = Mathf.Clamp(
            rawAcceleration.z,
            -maxLongitudinalAcceleration,
            maxLongitudinalAcceleration
        );

        rawAcceleration.y = Mathf.Clamp(
            rawAcceleration.y,
            -5f,
            5f
        );

        float k = GetSmoothingFactor(smoothing, dt);

        acceleration = Vector3.Lerp(
            acceleration,
            rawAcceleration,
            k
        );
    }

    private void CheckEmergencyBraking(
        float longitudinalAcceleration,
        float forwardSpeed
    )
    {
        if (!enableBrakeEffect ||
            inputManager == null ||
            motionMode != MotionMode.ControllerAcceleration)
        {
            return;
        }

        float brake = inputManager.Brake;

        if (brake < 0.4f)
            brakeLatched = false;

        if (brakeLatched)
            return;

        if (brake < brakePedalThreshold)
            return;

        if (forwardSpeed < minBrakeSpeed)
            return;

        if (longitudinalAcceleration >
            -emergencyBrakeThreshold)
        {
            return;
        }

        brakeLatched = true;

        StartMotionEffect(
            new Vector2(
                0f,
                -maxLongitudinalAcceleration
            ),
            1
        );

        if (debugLogs)
            Debug.Log("Motion: Emergency braking.");
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!enableCollisionEffect ||
            motionMode != MotionMode.ControllerAcceleration)
        {
            return;
        }

        if (Time.fixedTime < nextImpactTime)
            return;

        float impactSpeed = 0f;
        Vector3 impactNormal = Vector3.zero;

        for (int i = 0; i < collision.contactCount; i++)
        {
            ContactPoint contact = collision.GetContact(i);

            Vector3 localNormal =
                transform.InverseTransformDirection(
                    contact.normal
                );

            if (Mathf.Abs(localNormal.y) > 0.7f)
                continue;

            float normalSpeed = Mathf.Abs(
                Vector3.Dot(
                    collision.relativeVelocity,
                    contact.normal
                )
            );

            if (normalSpeed > impactSpeed)
            {
                impactSpeed = normalSpeed;
                impactNormal = localNormal;
            }
        }

        if (impactSpeed < minImpactSpeed)
            return;

        Vector2 direction = new Vector2(
            impactNormal.x,
            impactNormal.z
        ).normalized;

        float strength = Mathf.Lerp(
            0.5f,
            1f,
            Mathf.InverseLerp(
                minImpactSpeed,
                maxImpactSpeed,
                impactSpeed
            )
        );

        Vector2 target = new Vector2(
            direction.x * maxLateralAcceleration,
            direction.y * maxLongitudinalAcceleration
        ) * strength;

        nextImpactTime =
            Time.fixedTime + impactCooldown;

        StartMotionEffect(target, 2);

        if (debugLogs)
        {
            Debug.Log(
                "Motion: Collision | Speed: " +
                impactSpeed.ToString("F2") +
                " | Direction: " + direction
            );
        }
    }

    private void StartMotionEffect(
        Vector2 target,
        int priority
    )
    {
        if (effectPriority > priority &&
            Time.fixedTime - effectStartTime < EffectDuration)
        {
            return;
        }

        effectTarget = target;
        effectStartTime = Time.fixedTime;
        effectPriority = priority;
    }

    private float GetEffectWeight()
    {
        if (effectPriority == 0)
            return 0f;

        float elapsed =
            Time.fixedTime - effectStartTime;

        float attack = Mathf.Max(0.01f, effectAttack);
        float hold = Mathf.Max(0f, effectHold);
        float release = Mathf.Max(0.01f, effectRelease);

        if (elapsed < attack)
        {
            return Mathf.SmoothStep(
                0f,
                1f,
                elapsed / attack
            );
        }

        if (elapsed < attack + hold)
            return 1f;

        if (elapsed < attack + hold + release)
        {
            float t =
                (elapsed - attack - hold) / release;

            return Mathf.SmoothStep(1f, 0f, t);
        }

        effectPriority = 0;
        effectTarget = Vector2.zero;

        return 0f;
    }

    private void UpdateTilt(float dt)
    {
        float targetPitch = 0f;
        float targetRoll = 0f;

        if (motionMode == MotionMode.DirectTilt)
        {
            targetPitch =
                -ApplyDeadZone(acceleration.z) *
                pitchSensitivity;

            targetRoll =
                ApplyDeadZone(acceleration.x) *
                rollSensitivity;

            if (invertPitch)
                targetPitch = -targetPitch;

            if (invertRoll)
                targetRoll = -targetRoll;

            targetPitch = Mathf.Clamp(
                targetPitch,
                -maxPitch,
                maxPitch
            );

            targetRoll = Mathf.Clamp(
                targetRoll,
                -maxRoll,
                maxRoll
            );
        }

        float k = GetSmoothingFactor(
            tiltSmoothTime,
            dt
        );

        pitch = Mathf.MoveTowards(
            pitch,
            Mathf.Lerp(pitch, targetPitch, k),
            maxTiltSpeed * dt
        );

        roll = Mathf.MoveTowards(
            roll,
            Mathf.Lerp(roll, targetRoll, k),
            maxTiltSpeed * dt
        );

        if (targetPitch == 0f &&
            Mathf.Abs(pitch) < 0.01f)
        {
            pitch = 0f;
        }

        if (targetRoll == 0f &&
            Mathf.Abs(roll) < 0.01f)
        {
            roll = 0f;
        }
    }

    private void UpdateYaw(float dt)
    {
        Vector3 angular =
            transform.InverseTransformDirection(
                body.angularVelocity
            );

        float targetYaw = Mathf.Clamp(
            angular.y *
            Mathf.Rad2Deg *
            yawSensitivity,
            -maxYawRate,
            maxYawRate
        );

        yawRate = Mathf.Lerp(
            yawRate,
            targetYaw,
            GetSmoothingFactor(smoothing, dt)
        );
    }

    private void UpdateHeave(float dt)
    {
        float targetHeave = Mathf.Clamp(
            acceleration.y * heaveSensitivity,
            -maxHeave,
            maxHeave
        );

        heave = Mathf.Lerp(
            heave,
            targetHeave,
            GetSmoothingFactor(smoothing, dt)
        );

        if (Mathf.Abs(heave) < 0.01f)
            heave = 0f;
    }

    private float GetSmoothingFactor(
        float smoothTime,
        float dt
    )
    {
        return 1f - Mathf.Exp(
            -dt / Mathf.Max(0.001f, smoothTime)
        );
    }

    private float ApplyDeadZone(float value)
    {
        return Mathf.Abs(value) < accelerationDeadZone
            ? 0f
            : value;
    }

    private void SendTelemetry(float dt)
    {
        Vector2 target = Vector2.zero;

        if (motionMode == MotionMode.ControllerAcceleration)
        {
            Vector2 normalAcceleration = new Vector2(
                ApplyDeadZone(acceleration.x),
                ApplyDeadZone(acceleration.z)
            );

            target = Vector2.Lerp(
                normalAcceleration,
                effectTarget,
                GetEffectWeight()
            );
        }

        target.x = Mathf.Clamp(
            target.x,
            -maxLateralAcceleration,
            maxLateralAcceleration
        );

        target.y = Mathf.Clamp(
            target.y,
            -maxLongitudinalAcceleration,
            maxLongitudinalAcceleration
        );

        outputAcceleration = Vector2.MoveTowards(
            outputAcceleration,
            target,
            Mathf.Max(0f, maxAccelerationChangeRate) * dt
        );

        sender.Data.Set(
            pitch,
            roll,
            yawRate,
            outputAcceleration.y,
            outputAcceleration.x,
            heave
        );
    }
}
