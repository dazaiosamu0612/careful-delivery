using System;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(BoxCollider))]
public class CargoSeatPhysics : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Rigidbody carRigidbody;
    [SerializeField] private MeshCollider seatMeshCollider;
    [SerializeField] private BoxCollider backrestCollider;
    [SerializeField] private BoxCollider frontStopCollider;

    [Header("Seat Local Offset Bounds (from Start)")]
    [SerializeField] private Vector3 minLocalOffset = new Vector3(-0.15f, -0.03f, -0.15f);
    [SerializeField] private Vector3 maxLocalOffset = new Vector3(0.15f, 0.05f, 0.15f);

    [Header("Realistic Sliding Physics")]
    [Tooltip("Насколько сильно коробка реагирует на ускорение и торможение машины.")]
    [SerializeField, Min(0f)] private float slideAccelScale = 1f;
    [Tooltip("Сопротивление скольжению относительно салона. Чем меньше значение, тем дольше коробка скользит.")]
    [SerializeField, Min(0f)] private float slideDrag = 1.8f;
    [Tooltip("Жёсткость мягких границ сиденья. Не заменяет реальные коллайдеры.")]
    [SerializeField, Min(0f)] private float boundarySpring = 35f;
    [SerializeField, Min(0f)] private float boundaryDamping = 5f;
    [SerializeField, Min(0f)] private float tiltFromAccel = 0.35f;

    [Header("Integrity")]
    [SerializeField, Range(0f, 100f)] private float integrity = 100f;
    [SerializeField] private float damagePerUnitAccel = 0.35f;
    [SerializeField] private float minAccelForDamage = 6f;

    public event Action<float> OnIntegrityChanged;
    public float Integrity => integrity;

    private Rigidbody cargoRb;
    private BoxCollider cargoBox;
    private Transform referenceFrame;
    private Vector3 initialLocalPos;

    private Vector3 previousCarPointVelocity;
    private bool hasPreviousCarVelocity;

    private void Awake()
    {
        cargoRb = GetComponent<Rigidbody>();
        cargoBox = GetComponent<BoxCollider>();

        // Коробка должна быть динамическим физическим телом.
        // В старой версии она становилась kinematic, а все её коллайдеры —
        // trigger. Поэтому Unity вообще не могла физически остановить её у спинки.
        cargoRb.isKinematic = false;
        cargoRb.useGravity = true;
        cargoRb.interpolation = RigidbodyInterpolation.Interpolate;
        cargoRb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        cargoRb.maxAngularVelocity = 12f;

        cargoBox.isTrigger = false;

        if (backrestCollider != null)
            backrestCollider.isTrigger = false;

        if (frontStopCollider != null)
            frontStopCollider.isTrigger = false;

        referenceFrame = carRigidbody != null ? carRigidbody.transform : transform.parent;

        if (referenceFrame != null)
            initialLocalPos = referenceFrame.InverseTransformPoint(transform.position);
        else
            initialLocalPos = transform.position;

        // Коробка не должна наследовать движение машины через Transform:
        // её скорость и положение дальше рассчитывает физика Rigidbody.
        if (transform.parent != null)
            transform.SetParent(null, true);
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        if (carRigidbody == null || referenceFrame == null)
        {
            UpdateIntegrity(Vector3.zero, dt);
            return;
        }

        // Скорость точки кузова непосредственно под коробкой учитывает
        // как поступательное движение, так и вращение автомобиля.
        Vector3 carPointVelocity = carRigidbody.GetPointVelocity(cargoRb.worldCenterOfMass);

        if (!hasPreviousCarVelocity)
        {
            previousCarPointVelocity = carPointVelocity;
            hasPreviousCarVelocity = true;

            // При первом физическом шаге коробка уже движется вместе с машиной,
            // а не остаётся в мировом пространстве.
            cargoRb.linearVelocity = carPointVelocity;
            return;
        }

        Vector3 carPointAcceleration = (carPointVelocity - previousCarPointVelocity) / Mathf.Max(dt, 0.0001f);
        previousCarPointVelocity = carPointVelocity;

        // Инерция: при разгоне коробка стремится назад, при торможении — вперёд,
        // в повороте — в сторону. Сила прикладывается к динамическому Rigidbody.
        cargoRb.AddForce(-carPointAcceleration * slideAccelScale, ForceMode.Acceleration);

        // Гасим только скорость коробки относительно салона, не скорость самой машины.
        Vector3 relativeVelocity = cargoRb.linearVelocity - carPointVelocity;
        cargoRb.AddForce(-relativeVelocity * slideDrag, ForceMode.Acceleration);

        ApplySeatBounds(carPointVelocity);

        // Небольшой наклон визуально подчёркивает инерцию, но не задаёт позицию коробки.
        Vector3 localAccel = referenceFrame.InverseTransformDirection(carPointAcceleration);
        Vector3 tiltTorqueLocal = new Vector3(
            Mathf.Clamp(-localAccel.z * tiltFromAccel, -2f, 2f),
            0f,
            Mathf.Clamp(localAccel.x * tiltFromAccel, -2f, 2f)
        );
        cargoRb.AddRelativeTorque(tiltTorqueLocal, ForceMode.Acceleration);

        UpdateIntegrity(carPointAcceleration, dt);
    }

    private void ApplySeatBounds(Vector3 carPointVelocity)
    {
        Vector3 localPosition = referenceFrame.InverseTransformPoint(cargoRb.position);
        Vector3 offset = localPosition - initialLocalPos;
        Vector3 correction = Vector3.zero;

        if (offset.x < minLocalOffset.x)
            correction.x = minLocalOffset.x - offset.x;
        else if (offset.x > maxLocalOffset.x)
            correction.x = maxLocalOffset.x - offset.x;

        if (offset.z < minLocalOffset.z)
            correction.z = minLocalOffset.z - offset.z;
        else if (offset.z > maxLocalOffset.z)
            correction.z = maxLocalOffset.z - offset.z;

        if (correction.sqrMagnitude < 0.000001f)
            return;

        Vector3 relativeVelocity = cargoRb.linearVelocity - carPointVelocity;
        Vector3 localRelativeVelocity = referenceFrame.InverseTransformDirection(relativeVelocity);
        Vector3 localAcceleration = correction * boundarySpring - new Vector3(
            localRelativeVelocity.x, 0f, localRelativeVelocity.z) * boundaryDamping;

        cargoRb.AddForce(referenceFrame.TransformDirection(localAcceleration), ForceMode.Acceleration);
    }

    private void UpdateIntegrity(Vector3 acceleration, float dt)
    {
        float accelMagnitude = acceleration.magnitude;
        if (accelMagnitude <= minAccelForDamage || integrity <= 0f)
            return;

        float excess = accelMagnitude - minAccelForDamage;
        float nextIntegrity = Mathf.Max(0f, integrity - excess * damagePerUnitAccel * dt);

        if (!Mathf.Approximately(nextIntegrity, integrity))
        {
            integrity = nextIntegrity;
            OnIntegrityChanged?.Invoke(integrity);
        }
    }
}