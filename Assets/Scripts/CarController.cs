using UnityEngine;

[RequireComponent(typeof(Rigidbody), typeof(BoxCollider), typeof(CarInputManager))]
public class CarController : MonoBehaviour
{
    [Header("Настройки скорости")]
    private const float TopSpeed = 70f / 3.6f; // Максимальная скорость (~70 км/ч)
    private const float ReverseSpeed = 15f / 3.6f; // Скорость заднего хода
    private const float AccelerationTime = 4f; // Время разгона до 100 км/ч
    private const float ReverseAccelerationTime = 1.75f;

    [Header("Поверхности дороги")]
    [Tooltip("Выбери слой (Layer), на котором лежит земля/дорога")]
    [SerializeField] private LayerMask groundLayer;

    private Rigidbody body;
    private BoxCollider chassis;
    private CarInputManager input;

    private Vector3 smoothedNormal;
    private Vector3[] probeOffsets;
    private Vector3[] groundPoints = new Vector3[4];

    private void Awake()
    {
        input = GetComponent<CarInputManager>();
        body = GetComponent<Rigidbody>();
        chassis = GetComponent<BoxCollider>();

        // Блокируем физическое вращение (машина будет поворачиваться скриптом)
        body.constraints = RigidbodyConstraints.FreezeRotation;
        smoothedNormal = body.rotation * Vector3.up;

        // Настраиваем 4 точки (луча) для проверки пола под колесами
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
        // Получаем данные из нашего CarInputManager (WheelInput или Клавиатура)
        float steering = input.Steering;
        float gas = input.Throttle;
        float brake = input.Brake;

        Drive(gas, brake, steering, Time.fixedDeltaTime);
    }

    private void Drive(float pedal, float brake, float steering, float step)
    {
        // Проверяем, есть ли под машиной земля
        if (!ReadGround(out Vector3 normal, out Vector3 surfacePoint))
        {
            return; // Если улетели с карты - ничего не делаем
        }

        smoothedNormal = Vector3.Lerp(smoothedNormal, normal, step * 8f).normalized;

        // Векторы направления машины
        Vector3 forward = Vector3.ProjectOnPlane(body.rotation * Vector3.forward, normal).normalized;
        Vector3 right = Vector3.Cross(normal, forward);
        Vector3 velocity = body.linearVelocity;

        float speed = Vector3.Dot(velocity, forward);
        float sideSpeed = Vector3.Dot(velocity, right);

        float targetSpeed = 0f;
        float acceleration = 2f;

        // --- ЛОГИКА ДВИЖЕНИЯ И ЗАДНЕГО ХОДА ---
        if (brake > 0.05f)
        {
            // Если нажимаем тормоз на месте (или едем очень медленно) — включается задний ход
            if (speed <= 0.05f && pedal == 0f)
            {
                targetSpeed = -Mathf.Min(ReverseSpeed, TopSpeed);
                acceleration = brake * ReverseSpeed / ReverseAccelerationTime;
            }
            else
            {
                // Иначе просто тормозим
                acceleration = 12f * brake;
            }
        }
        else if (pedal > 0.05f)
        {
            targetSpeed = TopSpeed;
            acceleration = pedal * TopSpeed / AccelerationTime;
        }

        // Защита от резкого реверса, если машина катится вперед, а мы жмем назад
        if (targetSpeed != 0f && speed * Mathf.Sign(targetSpeed) < -0.15f)
        {
            targetSpeed = 0f;
            acceleration = 10f;
        }

        // --- СЦЕПЛЕНИЕ И ПОВОРОТЫ ---
        // Чем выше скорость, тем хуже сцепление (машину чуть-чуть сносит)
        float drift = Mathf.InverseLerp(40f / 3.6f, TopSpeed, speed) * Mathf.Abs(steering);
        float grip = Mathf.Lerp(14f, 9f, drift);

        // Высчитываем новую скорость
        float nextSpeed = Mathf.MoveTowards(speed, targetSpeed, acceleration * step);
        float nextSideSpeed = Mathf.MoveTowards(sideSpeed, 0f, grip * step);

        Vector3 roadVelocity = Vector3.ClampMagnitude(forward * nextSpeed + right * nextSideSpeed, TopSpeed);

        // Прижимаем машину к дороге (чтобы не скакала на кочках)
        float heightSpeed = FollowRoadHeight(normal, surfacePoint, step);

        // Применяем скорость к Rigidbody
        body.linearVelocity = roadVelocity + normal * heightSpeed;

        // Поворот руля
        float turnRate = Mathf.Lerp(105f, 55f, Mathf.Abs(speed) / TopSpeed);
        float steeringStrength = Mathf.InverseLerp(0.15f, 1.5f, Mathf.Abs(speed));
        float direction = Mathf.Sign(speed);

        if (targetSpeed != 0f)
        {
            steeringStrength = Mathf.Max(steeringStrength, 0.6f);
            direction = Mathf.Sign(targetSpeed);
        }

        // Применяем поворот к Rigidbody (MoveRotation)
        forward = Quaternion.AngleAxis(steering * turnRate * steeringStrength * direction * step, normal) * forward;
        body.MoveRotation(Quaternion.LookRotation(
            Vector3.ProjectOnPlane(forward, smoothedNormal), smoothedNormal));
    }

    private float FollowRoadHeight(Vector3 normal, Vector3 surfacePoint, float step)
    {
        // Удерживает центр машины на нужной высоте от земли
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

        for (int i = 0; i < probeOffsets.Length; i++)
        {
            Vector3 origin = body.position + body.rotation * (chassis.center + probeOffsets[i]) + Vector3.up * 0.4f;

            // Пускаем луч вниз
            if (!Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 1.8f, groundLayer))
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
            // Идеальный расчет уклона по 4 точкам
            Vector3 along = groundPoints[2] + groundPoints[3] - groundPoints[0] - groundPoints[1];
            Vector3 across = groundPoints[1] + groundPoints[3] - groundPoints[0] - groundPoints[2];
            normal = Vector3.Cross(along, across);
        }
        normal.Normalize();
        return true;
    }
}