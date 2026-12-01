using _4DOF;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class MotionTelemetryHandler : MonoBehaviour
{
    [Header("Telemetry Settings")]
    [SerializeField] private float smoothing = 0.05f;
    [SerializeField] private float impactHold = 0.12f;

    private Rigidbody body;
    private readonly MotionTelemetrySender sender =
        new MotionTelemetrySender();

    private Vector3 lastVelocity;
    private Vector3 acceleration;
    private float yawRate;
    private float heave;
    private float holdTimer;

    public bool IsSending
    {
        get { return sender.IsSending; }
    }

    public string TelemetryData
    {
        get { return sender.Data.ToString(); }
    }

    private void OnEnable()
    {
        body = GetComponent<Rigidbody>();
        lastVelocity = body.linearVelocity;

        sender.Start();

        Debug.Log("Телеметрия X-DOF запущена.");
    }

    private void OnDisable()
    {
        sender.Stop();

        Debug.Log("Телеметрия X-DOF остановлена.");
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;

        if (dt <= 0f || body == null)
            return;

        float k = 1f - Mathf.Exp(-dt / Mathf.Max(0.001f, smoothing));

        Vector3 velocity = body.linearVelocity;

        Vector3 rawAcceleration = transform.InverseTransformDirection(
            (velocity - lastVelocity) / dt
        );

        lastVelocity = velocity;

        acceleration = Vector3.Lerp(
            acceleration,
            rawAcceleration,
            k
        );

        float vertical = Mathf.Clamp(rawAcceleration.y, -20f, 20f);

        if (Mathf.Abs(vertical) >= Mathf.Abs(heave))
        {
            heave = vertical;
            holdTimer = impactHold;
        }
        else if (holdTimer > 0f)
        {
            holdTimer -= dt;
        }
        else
        {
            heave = Mathf.Lerp(heave, vertical, k);
        }

        Vector3 angular = transform.InverseTransformDirection(
            body.angularVelocity
        );

        yawRate = Mathf.Lerp(
            yawRate,
            angular.y * Mathf.Rad2Deg,
            k
        );

        Vector3 euler = transform.eulerAngles;

        float pitch = Mathf.DeltaAngle(0f, euler.x);
        float roll = Mathf.DeltaAngle(0f, euler.z);

        sender.Data.Set(
            pitch,
            roll,
            yawRate,
            acceleration.z,
            acceleration.x,
            heave
        );
    }
}