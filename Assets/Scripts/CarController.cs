using UnityEngine;

[RequireComponent(typeof(Rigidbody), typeof(BoxCollider), typeof(CarInputManager))]
public class CarController : MonoBehaviour
{
    [Header("Настройки скорости")]
    [SerializeField] private float topSpeedKmh = 70f;
    [SerializeField] private float reverseSpeedKmh = 15f;
    [SerializeField] private float accelerationTime = 4f;
    [SerializeField] private float reverseAccelerationTime = 1.75f;

    [Header("Поверхности дороги")]
    [Tooltip("Если оставить пустым (Nothing), луч будет проверять любые коллайдеры")]
    [SerializeField] private LayerMask groundLayer = ~0;

    private Rigidbody body;
    private BoxCollider chassis;
    private CarInputManager input;

    private Vector3 smoothedNormal;
    private Vector3[] probeOffsets;
    private readonly Vector3[] groundPoints = new Vector3[4];
    private bool loggedNoGround;

    private void Awake()
    {
        input = GetComponent<CarInputManager>();
        body = GetComponent<Rigidbody>();
        chassis = GetComponent<BoxCollider>();

        body.constraints = RigidbodyConstraints.FreezeRotation;
        smoothedNormal = body.rotation * Vector3.up;

        float side = chassis.size.x * 0.35f;
        float end = chassis.size.z * 0.35f;
        probeOffsets = new Vector3[]
        {
            new Vector3(-side, 0f, -end),
            new Vector3(side, 0f, -end),
            new Vector3(-side, 0f, end),
            new Vector3(side, 0f, end)
        };
    }

    private void FixedUpdate()
    {
        if (input == null || body == null) return;

        float steering = input.Steering;
        float gas = input.Throttle;
        float brake = input.Brake;

        Drive(gas, brake, steering, Time.fixedDeltaTime);
    }

    private void Drive(float pedal, float brake, float steering, float step)
    {
        if (!ReadGround(out Vector3 normal, out Vector3 surfacePoint))
        {
            if (!loggedNoGround)
            {
                loggedNoGround = true;
                Debug.LogWarning("[CarController] Земля под машиной не найдена (ReadGround == false). Проверь groundLayer и коллайдер дороги.");
            }
            return;
        }
        loggedNoGround = false;

        float topSpeed = topSpeedKmh / 3.6f;
        float reverseSpeed = reverseSpeedKmh / 3.6f;

        smoothedNormal = Vector3.Lerp(smoothedNormal, normal, step * 8f).normalized;

        Vector3 forward = Vector3.ProjectOnPlane(body.rotation * Vector3.forward, normal).normalized;
        Vector3 right = Vector3.Cross(normal, forward);
        Vector3 velocity = body.linearVelocity;

        float speed = Vector3.Dot(velocity, forward);
        float sideSpeed = Vector3.Dot(velocity, right);

        float targetSpeed = 0f;
        float acceleration = 2f;

        if (brake > 0.05f)
        {
            if (speed <= 0.05f && pedal <= 0.05f)
            {
                targetSpeed = -Mathf.Min(reverseSpeed, topSpeed);
                acceleration = brake * reverseSpeed / Mathf.Max(0.1f, reverseAccelerationTime);
            }
            else
            {
                acceleration = 12f * brake;
            }
        }
        else if (pedal > 0.05f)
        {
            targetSpeed = topSpeed;
            acceleration = pedal * topSpeed / Mathf.Max(0.1f, accelerationTime);
        }

        if (targetSpeed != 0f && speed * Mathf.Sign(targetSpeed) < -0.15f)
        {
            targetSpeed = 0f;
            acceleration = 10f;
        }

        float drift = Mathf.InverseLerp(40f / 3.6f, topSpeed, speed) * Mathf.Abs(steering);
        float grip = Mathf.Lerp(14f, 9f, drift);

        float nextSpeed = Mathf.MoveTowards(speed, targetSpeed, acceleration * step);
        float nextSideSpeed = Mathf.MoveTowards(sideSpeed, 0f, grip * step);

        Vector3 roadVelocity = Vector3.ClampMagnitude(forward * nextSpeed + right * nextSideSpeed, topSpeed);
        float heightSpeed = FollowRoadHeight(normal, surfacePoint, step);

        body.linearVelocity = roadVelocity + normal * heightSpeed;

        float turnRate = Mathf.Lerp(105f, 55f, Mathf.Abs(speed) / Mathf.Max(0.1f, topSpeed));
        float steeringStrength = Mathf.InverseLerp(0.15f, 1.5f, Mathf.Abs(speed));
        float direction = Mathf.Sign(speed);

        if (targetSpeed != 0f)
        {
            steeringStrength = Mathf.Max(steeringStrength, 0.6f);
            direction = Mathf.Sign(targetSpeed);
        }

        forward = Quaternion.AngleAxis(steering * turnRate * steeringStrength * direction * step, normal) * forward;
        body.MoveRotation(Quaternion.LookRotation(
            Vector3.ProjectOnPlane(forward, smoothedNormal), smoothedNormal));
    }

    private float FollowRoadHeight(Vector3 normal, Vector3 surfacePoint, float step)
    {
        Vector3 center = body.position + body.rotation * chassis.center;
        float height = Vector3.Dot(center - surfacePoint, normal);
        float targetHeight = chassis.size.y / 2f + 0.035f;
        float heightSpeed = Vector3.Dot(body.linearVelocity, normal);
        float nextHeight = Mathf.SmoothDamp(height, targetHeight, ref heightSpeed, 0.2f, 4f, step);

        return (nextHeight - height) / step - Vector3.Dot(Physics.gravity, normal) * step;
    }

    private bool ReadGround(out Vector3 normal, out Vector3 surfacePoint)
    {
        normal = Vector3.zero;
        surfacePoint = Vector3.zero;
        int contacts = 0;
        int mask = groundLayer.value == 0 ? ~0 : groundLayer.value;

        for (int i = 0; i < probeOffsets.Length; i++)
        {
            Vector3 origin = body.position + body.rotation * (chassis.center + probeOffsets[i]) + Vector3.up * 0.5f;

            if (!Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 2.5f, mask))
                continue;

            groundPoints[i] = hit.point;
            normal += hit.normal;
            surfacePoint += hit.point;
            contacts++;
        }

        if (contacts == 0) return false;

        surfacePoint /= contacts;
        if (contacts == 4)
        {
            Vector3 along = groundPoints[2] + groundPoints[3] - groundPoints[0] - groundPoints[1];
            Vector3 across = groundPoints[1] + groundPoints[3] - groundPoints[0] - groundPoints[2];
            normal = Vector3.Cross(along, across);
        }
        normal.Normalize();
        return true;
    }
}