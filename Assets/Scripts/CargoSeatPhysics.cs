using System;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class CargoSeatPhysics : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Rigidbody carRigidbody;
    [SerializeField] private MeshCollider seatMeshCollider;
    [SerializeField] private BoxCollider backrestCollider;
    [SerializeField] private BoxCollider frontStopCollider;

    [Header("Backrest Plane Stop")]
    [Tooltip("Куда смотрит передняя грань спинки (в сторону сидушки), в локальных координатах backrestCollider")]
    [SerializeField] private Vector3 backrestLocalNormal = Vector3.forward;
    [Tooltip("Дополнительный отступ от плоскости спинки в метрах")]
    [SerializeField] private float backrestExtraOffset = 0.02f;

    [Header("Seat Local Offset Bounds (from Start)")]
    [SerializeField] private Vector3 minLocalOffset = new Vector3(-0.15f, -0.03f, -0.15f);
    [SerializeField] private Vector3 maxLocalOffset = new Vector3(0.15f, 0.05f, 0.15f);
    [SerializeField] private float surfaceClearance = 0.01f;
    [SerializeField] private float alignToNormalSpeed = 12f;

    [Header("Realistic Sliding Physics")]
    [SerializeField] private float slideAccelScale = 0.16f;
    [SerializeField] private float slideDrag = 7.5f;
    [SerializeField] private float boundaryBounce = 0.0f;
    [SerializeField] private float tiltFromAccel = 6f;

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
    private Quaternion initialLocalRot;

    private Vector3 localOffset;
    private Vector3 localSlideVelocity;
    private Vector3 prevCarVelocity;
    private bool hasPrevVelocity;

    // Поза машины на прошлом физическом шаге: нужна, чтобы предсказать,
    // где машина окажется к моменту применения MovePosition коробки.
    private Vector3 prevCarPos;
    private Quaternion prevCarRot;

    private void Awake()
    {
        cargoRb = GetComponent<Rigidbody>();
        cargoRb.isKinematic = true;
        cargoRb.interpolation = RigidbodyInterpolation.Interpolate;

        cargoBox = GetComponent<BoxCollider>();
        if (cargoBox != null)
        {
            cargoBox.isTrigger = true;
        }

        if (backrestCollider != null)
        {
            backrestCollider.isTrigger = true;
        }

        if (frontStopCollider != null)
        {
            frontStopCollider.isTrigger = true;
        }

        referenceFrame = carRigidbody != null ? carRigidbody.transform : transform.parent;

        if (referenceFrame != null)
        {
            initialLocalPos = referenceFrame.InverseTransformPoint(transform.position);
            initialLocalRot = Quaternion.Inverse(referenceFrame.rotation) * transform.rotation;
        }
        else
        {
            initialLocalPos = transform.position;
            initialLocalRot = transform.rotation;
        }

        if (seatMeshCollider != null && !seatMeshCollider.enabled)
        {
            Debug.LogWarning("[CargoSeatPhysics] seatMeshCollider выключен (Enabled = off): Raycast по нему не попадает, и коробка не опирается на сиденье. Включи компонент Mesh Collider на сиденье.", this);
        }

        AutoFixBackrestNormal();

        if (transform.parent != null)
        {
            transform.SetParent(null, true);
        }
    }

    // Если нормаль спинки в инспекторе смотрит «в спинку», а не «в сидушку»,
    // коробка проходит сквозь неё. Определяем сторону по начальному положению коробки.
    private void AutoFixBackrestNormal()
    {
        if (backrestCollider == null)
        {
            return;
        }

        Vector3 backCenter = backrestCollider.transform.TransformPoint(backrestCollider.center);
        Vector3 planeNormal = backrestCollider.transform.TransformDirection(backrestLocalNormal).normalized;
        Vector3 toBox = transform.position - backCenter;
        float dot = Vector3.Dot(planeNormal, toBox);

        if (dot < 0f)
        {
            backrestLocalNormal = -backrestLocalNormal;
            Debug.LogWarning("[CargoSeatPhysics] Нормаль спинки смотрела в спинку, а не в сторону коробки. Развернул автоматически.", this);
        }
        else if (toBox.sqrMagnitude > 0.0001f && Mathf.Abs(dot) / toBox.magnitude < 0.5f)
        {
            Debug.LogWarning("[CargoSeatPhysics] Нормаль спинки почти перпендикулярна направлению на коробку. Проверь backrestLocalNormal.", this);
        }
    }

    private void FixedUpdate()
    {
        if (carRigidbody == null || referenceFrame == null)
        {
            return;
        }

        float dt = Time.fixedDeltaTime;
        Vector3 carVel = carRigidbody.linearVelocity;

        if (!hasPrevVelocity)
        {
            prevCarVelocity = carVel;
            prevCarPos = carRigidbody.position;
            prevCarRot = carRigidbody.rotation;
            hasPrevVelocity = true;
            return;
        }

        Vector3 carAccelWorld = (carVel - prevCarVelocity) / Mathf.Max(dt, 0.0001f);
        prevCarVelocity = carVel;

        Vector3 localAccel = referenceFrame.InverseTransformDirection(carAccelWorld);

        Vector3 drivingForceLocal = new Vector3(
            -localAccel.x * slideAccelScale,
            0f,
            -localAccel.z * slideAccelScale
        );

        localSlideVelocity += drivingForceLocal * dt;
        localSlideVelocity = Vector3.Lerp(localSlideVelocity, Vector3.zero, Mathf.Clamp01(slideDrag * dt));

        localOffset += localSlideVelocity * dt;
        localOffset = ClampOffsetToBounds(localOffset);

        Quaternion inertiaTilt = Quaternion.Euler(
            Mathf.Clamp(localAccel.z * tiltFromAccel, -10f, 10f),
            0f,
            Mathf.Clamp(-localAccel.x * tiltFromAccel, -10f, 10f)
        );
        Quaternion baseRot = referenceFrame.rotation * initialLocalRot * inertiaTilt;

        Vector3 desiredWorldPos = referenceFrame.TransformPoint(initialLocalPos + localOffset);
        Vector3 surfaceNormal;
        Vector3 finalWorldPos = ResolveCollisions(desiredWorldPos, baseRot, out surfaceNormal);

        // Обновляем localOffset по факту после упоров, но не даём уйти за заднюю границу
        localOffset = referenceFrame.InverseTransformPoint(finalWorldPos) - initialLocalPos;
        localOffset = ClampOffsetToBounds(localOffset);

        // Кинематическое тело применяет MovePosition на СЛЕДУЮЩЕМ физическом шаге, а машина к тому
        // времени уже уедет вперёд. Без компенсации коробка отстаёт на speed * dt (на 10 м/с это 20 см)
        // и «вдавливается» в спинку. Поэтому сдвигаем результат на то движение, которое машина
        // сделает за этот шаг (экстраполяция по её последнему шагу позиции и поворота).
        Vector3 carPos = carRigidbody.position;
        Quaternion carRot = carRigidbody.rotation;
        Vector3 carStep = carPos - prevCarPos;
        Quaternion carRotStep = carRot * Quaternion.Inverse(prevCarRot);
        prevCarPos = carPos;
        prevCarRot = carRot;

        Vector3 predictedWorldPos = carPos + carStep + carRotStep * (finalWorldPos - carPos);

        cargoRb.MovePosition(predictedWorldPos);

        Quaternion slopeDelta = Quaternion.FromToRotation(referenceFrame.up, surfaceNormal);
        Quaternion targetRot = carRotStep * slopeDelta * baseRot;
        cargoRb.MoveRotation(Quaternion.Slerp(cargoRb.rotation, targetRot, Mathf.Clamp01(alignToNormalSpeed * dt)));

        UpdateIntegrity(carAccelWorld.magnitude, dt);
    }

    private Vector3 ClampOffsetToBounds(Vector3 offset)
    {
        offset.x = Mathf.Clamp(offset.x, minLocalOffset.x, maxLocalOffset.x);
        offset.y = Mathf.Clamp(offset.y, minLocalOffset.y, maxLocalOffset.y);
        offset.z = Mathf.Clamp(offset.z, minLocalOffset.z, maxLocalOffset.z);
        return offset;
    }

    private Vector3 ResolveCollisions(Vector3 worldPos, Quaternion boxRot, out Vector3 normal)
    {
        normal = referenceFrame.up;
        Vector3 pos = worldPos;

        // 1. Жёсткий упор в плоскость спинки по backrestCollider
        if (backrestCollider != null)
        {
            Vector3 backCenter = backrestCollider.transform.TransformPoint(backrestCollider.center);
            Vector3 planeNormal = backrestCollider.transform.TransformDirection(backrestLocalNormal).normalized;
            if (planeNormal.sqrMagnitude < 0.0001f)
            {
                planeNormal = backrestCollider.transform.forward;
            }

            // Половина толщины спинки вдоль нормали + радиус коробки вдоль этой же нормали + зазор
            float backHalfThickness = GetColliderHalfExtentAlongAxis(backrestCollider, planeNormal);
            float boxRadiusAlongNormal = GetBoxHalfExtentAlongAxis(boxRot, planeNormal);
            float minAllowedDist = backHalfThickness + boxRadiusAlongNormal + surfaceClearance + backrestExtraOffset;

            // Считаем от реального центра коллайдера коробки (он смещён от pivot), а не от pivot:
            // полуразмеры выше посчитаны именно вокруг центра коллайдера.
            Vector3 boxCenterWorld = cargoBox != null
                ? pos + boxRot * Vector3.Scale(cargoBox.center, transform.lossyScale)
                : pos;
            float signedDist = Vector3.Dot(boxCenterWorld - backCenter, planeNormal);
            if (signedDist < minAllowedDist)
            {
                pos += planeNormal * (minAllowedDist - signedDist);

                // Гасим скорость движения коробки в сторону спинки
                Vector3 localNormal = referenceFrame.InverseTransformDirection(planeNormal).normalized;
                float intoBackrest = Vector3.Dot(localSlideVelocity, -localNormal);
                if (intoBackrest > 0f)
                {
                    localSlideVelocity += localNormal * intoBackrest;
                }
            }
        }

        // 2. Передний упор
        if (cargoBox != null && frontStopCollider != null)
        {
            Vector3 boxCenterOffset = boxRot * Vector3.Scale(cargoBox.center, transform.lossyScale);
            Vector3 frontCenter = frontStopCollider.transform.TransformPoint(frontStopCollider.center);

            if (Physics.ComputePenetration(
                cargoBox, pos + boxCenterOffset, boxRot,
                frontStopCollider, frontCenter, frontStopCollider.transform.rotation,
                out Vector3 frontDir, out float frontDepth))
            {
                pos += frontDir * (frontDepth + surfaceClearance);
                Vector3 localNormal = referenceFrame.InverseTransformDirection(frontDir).normalized;
                float intoFront = Vector3.Dot(localSlideVelocity, -localNormal);
                if (intoFront > 0f)
                {
                    localSlideVelocity += localNormal * intoFront;
                }
            }
        }

        // 3. Поверхность сидушки снизу
        if (seatMeshCollider != null)
        {
            float halfHeight = GetBoxHalfExtentAlongAxis(boxRot, referenceFrame.up);
            Ray downRay = new Ray(pos + referenceFrame.up * 0.35f, -referenceFrame.up);
            if (seatMeshCollider.Raycast(downRay, out RaycastHit dHit, 0.7f))
            {
                normal = dHit.normal;
                float targetY = dHit.point.y + halfHeight + surfaceClearance;
                if (pos.y < targetY)
                {
                    pos.y = targetY;
                }
            }
        }

        return pos;
    }

    private float GetBoxHalfExtentAlongAxis(Quaternion boxRot, Vector3 worldAxis)
    {
        Vector3 half = cargoBox != null
            ? Vector3.Scale(cargoBox.size, transform.lossyScale) * 0.5f
            : new Vector3(0.08f, 0.05f, 0.08f);

        Vector3 r = boxRot * Vector3.right;
        Vector3 u = boxRot * Vector3.up;
        Vector3 f = boxRot * Vector3.forward;

        return Mathf.Abs(Vector3.Dot(r, worldAxis)) * Mathf.Abs(half.x)
             + Mathf.Abs(Vector3.Dot(u, worldAxis)) * Mathf.Abs(half.y)
             + Mathf.Abs(Vector3.Dot(f, worldAxis)) * Mathf.Abs(half.z);
    }

    private float GetColliderHalfExtentAlongAxis(BoxCollider col, Vector3 worldAxis)
    {
        Vector3 half = Vector3.Scale(col.size, col.transform.lossyScale) * 0.5f;
        Vector3 r = col.transform.right;
        Vector3 u = col.transform.up;
        Vector3 f = col.transform.forward;

        return Mathf.Abs(Vector3.Dot(r, worldAxis)) * Mathf.Abs(half.x)
             + Mathf.Abs(Vector3.Dot(u, worldAxis)) * Mathf.Abs(half.y)
             + Mathf.Abs(Vector3.Dot(f, worldAxis)) * Mathf.Abs(half.z);
    }

    private void UpdateIntegrity(float accelMag, float dt)
    {
        if (accelMag <= minAccelForDamage || integrity <= 0f)
        {
            return;
        }

        float excess = accelMag - minAccelForDamage;
        float nextIntegrity = Mathf.Max(0f, integrity - excess * damagePerUnitAccel * dt);
        if (!Mathf.Approximately(nextIntegrity, integrity))
        {
            integrity = nextIntegrity;
            OnIntegrityChanged?.Invoke(integrity);
        }
    }
}