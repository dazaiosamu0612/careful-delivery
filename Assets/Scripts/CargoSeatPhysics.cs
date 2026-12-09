using System;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class CargoSeatPhysics : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Rigidbody carRigidbody;
    [SerializeField] private MeshCollider seatMeshCollider;
    [SerializeField] private BoxCollider backrestCollider;
    [SerializeField] private BoxCollider leftBolsterCollider;
    [SerializeField] private BoxCollider rightBolsterCollider;

    [Header("Backrest & Bolster Planes")]
    [Tooltip("Куда смотрит упорная грань спинки (в сторону сидушки), в локальных координатах backrestCollider")]
    [SerializeField] private Vector3 backrestLocalNormal = Vector3.forward;
    [SerializeField] private float backrestExtraOffset = 0.02f;

    [Tooltip("Направление нормали левого бокового выступа (в сторону коробки), в локальных координатах leftBolsterCollider")]
    [SerializeField] private Vector3 leftBolsterLocalNormal = Vector3.right;
    [SerializeField] private float leftBolsterExtraOffset = 0.01f;

    [Tooltip("Направление нормали правого бокового выступа (в сторону коробки), в локальных координатах rightBolsterCollider")]
    [SerializeField] private Vector3 rightBolsterLocalNormal = Vector3.left;
    [SerializeField] private float rightBolsterExtraOffset = 0.01f;

    [Tooltip("Куда смотрит упорная грань переднего ограничителя (в сторону сидушки), в локальных координатах frontStopCollider")]
    [SerializeField] private Vector3 frontLocalNormal = -Vector3.forward;
    [SerializeField] private float frontExtraOffset = 0.01f;

    [Header("Seat Local Offset Bounds (from Start)")]
    [SerializeField] private Vector3 minLocalOffset = new Vector3(-0.14f, -0.02f, -0.14f);
    [SerializeField] private Vector3 maxLocalOffset = new Vector3(0.14f, 0.0f, 0.12f);
    [SerializeField] private float surfaceClearance = 0.01f;
    [SerializeField] private float alignToNormalSpeed = 16f;

    [Header("Speed-Based Activity")]
    [Tooltip("Скорость (м/с), при которой действует минимальная активность (~5.5 м/с = 20 км/ч)")]
    [SerializeField] private float minActivitySpeed = 5.5f;
    [Tooltip("Скорость (м/с), при которой активность достигает максимума (~28 м/с = 100 км/ч)")]
    [SerializeField] private float maxActivitySpeed = 28f;
    [Tooltip("Множитель активности на низкой скорости")]
    [SerializeField, Range(0.05f, 1f)] private float minSpeedFactor = 0.2f;
    [Tooltip("Множитель активности на высокой скорости")]
    [SerializeField, Range(0.1f, 2f)] private float maxSpeedFactor = 1.0f;

    [Header("Realistic Sliding Physics")]
    [SerializeField] private float slideAccelScale = 0.16f;
    [SerializeField] private float lateralTurnSlideScale = 0.12f;
    [SerializeField] private float maxLateralAccelForSlide = 3.0f;
    [SerializeField] private float slideDrag = 10.0f;
    [SerializeField] private float lateralSmoothSpeed = 7f;

    [Tooltip("Макс. наклон по X при поворотах (градусы)")]
    [SerializeField] private float maxTurnRollX = 7.5f;
    [SerializeField] private float turnRollScale = 8f;
    [SerializeField] private float minYawRateForRoll = 0.08f;
    [SerializeField] private float rollSmoothSpeed = 10f;

    [Tooltip("Макс. наклон по Z при разгоне/торможении (градусы)")]
    [SerializeField] private float maxStraightTiltZ = 2f;
    [SerializeField] private float tiltFromAccel = 0.6f;
    [SerializeField] private float minLongitudinalAccelForTilt = 1.5f;
    [SerializeField] private float pitchSmoothSpeed = 10f;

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
    private float smoothedLateralForceX;
    private float currentRollX;
    private float currentTiltZ;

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

        ConfigureTrigger(backrestCollider);
        ConfigureTrigger(leftBolsterCollider);
        ConfigureTrigger(rightBolsterCollider);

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

        AutoFixPlaneNormal(backrestCollider, ref backrestLocalNormal);
        AutoFixPlaneNormal(leftBolsterCollider, ref leftBolsterLocalNormal);
        AutoFixPlaneNormal(rightBolsterCollider, ref rightBolsterLocalNormal);

        if (transform.parent != null)
        {
            transform.SetParent(null, true);
        }
    }

    private void ConfigureTrigger(BoxCollider col)
    {
        if (col != null)
        {
            col.isTrigger = true;
        }
    }

    private void AutoFixPlaneNormal(BoxCollider col, ref Vector3 localNormal)
    {
        if (col == null)
        {
            return;
        }

        Vector3 center = col.transform.TransformPoint(col.center);
        Vector3 normal = col.transform.TransformDirection(localNormal).normalized;
        Vector3 toBox = transform.position - center;
        float dot = Vector3.Dot(normal, toBox);

        if (dot < 0f)
        {
            localNormal = -localNormal;
        }
    }

    private float GetSpeedActivityFactor(float speedMs)
    {
        float denom = Mathf.Max(maxActivitySpeed - minActivitySpeed, 0.01f);
        float t = Mathf.Clamp01((speedMs - minActivitySpeed) / denom);
        return Mathf.Lerp(minSpeedFactor, maxSpeedFactor, t);
    }

    private void FixedUpdate()
    {
        if (carRigidbody == null || referenceFrame == null)
        {
            return;
        }

        float dt = Time.fixedDeltaTime;
        Vector3 carVel = carRigidbody.linearVelocity;
        float speedMs = carVel.magnitude;

        if (!hasPrevVelocity)
        {
            prevCarVelocity = carVel;
            hasPrevVelocity = true;
            return;
        }

        Vector3 carAccelWorld = (carVel - prevCarVelocity) / Mathf.Max(dt, 0.0001f);
        prevCarVelocity = carVel;

        float speedFactor = GetSpeedActivityFactor(speedMs);
        Vector3 localAccel = referenceFrame.InverseTransformDirection(carAccelWorld);
        Vector3 localAngularVel = referenceFrame.InverseTransformDirection(carRigidbody.angularVelocity);
        float yawRate = localAngularVel.y;

        // Плавная боковая сила от поворота и демпфированного бокового ускорения без рывков на 10 км/ч
        float clampedLatAccel = Mathf.Clamp(localAccel.x, -maxLateralAccelForSlide, maxLateralAccelForSlide);
        float rawLateralForceX = (-clampedLatAccel * slideAccelScale * 0.35f - yawRate * speedMs * lateralTurnSlideScale) * speedFactor;

        smoothedLateralForceX = Mathf.Lerp(
            smoothedLateralForceX,
            rawLateralForceX,
            Mathf.Clamp01(lateralSmoothSpeed * dt)
        );

        Vector3 drivingForceLocal = new Vector3(
            smoothedLateralForceX,
            0f,
            -localAccel.z * slideAccelScale * speedFactor
        );

        localSlideVelocity += drivingForceLocal * dt;
        localSlideVelocity = Vector3.Lerp(localSlideVelocity, Vector3.zero, Mathf.Clamp01(slideDrag * dt));

        localOffset += localSlideVelocity * dt;
        localOffset.y = 0f;
        localOffset = ClampOffsetToBounds(localOffset);

        float targetRollX = Mathf.Abs(yawRate) > minYawRateForRoll
            ? Mathf.Clamp(-yawRate * turnRollScale * speedFactor, -maxTurnRollX, maxTurnRollX)
            : 0f;
        currentRollX = Mathf.Lerp(currentRollX, targetRollX, Mathf.Clamp01(rollSmoothSpeed * dt));

        float targetTiltZ = Mathf.Abs(localAccel.z) > minLongitudinalAccelForTilt
            ? Mathf.Clamp(localAccel.z * tiltFromAccel * speedFactor, -maxStraightTiltZ, maxStraightTiltZ)
            : 0f;
        currentTiltZ = Mathf.Lerp(currentTiltZ, targetTiltZ, Mathf.Clamp01(pitchSmoothSpeed * dt));

        Quaternion inertiaTilt = Quaternion.Euler(currentRollX, 0f, currentTiltZ);
        Quaternion baseRot = referenceFrame.rotation * initialLocalRot * inertiaTilt;
        Quaternion stablePlaneRot = referenceFrame.rotation * initialLocalRot;

        Vector3 desiredWorldPos = referenceFrame.TransformPoint(initialLocalPos + localOffset);
        Vector3 surfaceNormal;
        Vector3 resolvedPos = ResolveCollisions(desiredWorldPos, baseRot, stablePlaneRot, out surfaceNormal);

        localOffset = ClampOffsetToBounds(referenceFrame.InverseTransformPoint(resolvedPos) - initialLocalPos);
        localOffset.y = 0f;

        Vector3 finalBasePos = referenceFrame.TransformPoint(initialLocalPos + localOffset);
        finalBasePos.y = resolvedPos.y;

        Vector3 horizontalCarStep = Vector3.ProjectOnPlane(carVel * dt, referenceFrame.up);
        Vector3 finalWorldPos = finalBasePos + horizontalCarStep;

        Quaternion slopeDelta = Quaternion.FromToRotation(referenceFrame.up, surfaceNormal);
        Quaternion targetRot = slopeDelta * baseRot;

        cargoRb.MovePosition(finalWorldPos);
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

    private Vector3 PushOutByColliderPlane(
        Vector3 pos,
        Quaternion boxRot,
        BoxCollider col,
        Vector3 localNormalDir,
        float extraOffset)
    {
        if (col == null)
        {
            return pos;
        }

        Vector3 colCenter = col.transform.TransformPoint(col.center);
        Vector3 planeNormal = col.transform.TransformDirection(localNormalDir).normalized;
        if (planeNormal.sqrMagnitude < 0.0001f)
        {
            planeNormal = col.transform.forward;
        }

        Vector3 pushAxis = Vector3.ProjectOnPlane(planeNormal, referenceFrame.up);
        if (pushAxis.sqrMagnitude < 0.0001f)
        {
            return pos;
        }
        pushAxis.Normalize();

        float colHalfThickness = GetColliderHalfExtentAlongAxis(col, pushAxis);
        float boxRadiusAlongNormal = GetBoxHalfExtentAlongAxis(boxRot, pushAxis);
        float minAllowedDist = colHalfThickness + boxRadiusAlongNormal + surfaceClearance + extraOffset;

        Vector3 boxCenterWorld = cargoBox != null
            ? pos + boxRot * Vector3.Scale(cargoBox.center, transform.lossyScale)
            : pos;

        float signedDist = Vector3.Dot(boxCenterWorld - colCenter, pushAxis);
        if (signedDist < minAllowedDist)
        {
            pos += pushAxis * (minAllowedDist - signedDist);

            Vector3 localNormal = referenceFrame.InverseTransformDirection(pushAxis).normalized;
            float intoObstacle = Vector3.Dot(localSlideVelocity, -localNormal);
            if (intoObstacle > 0f)
            {
                localSlideVelocity += localNormal * intoObstacle;
                if (Mathf.Abs(localNormal.x) > 0.5f)
                {
                    smoothedLateralForceX = 0f;
                }
            }
        }

        return pos;
    }

    private Vector3 ResolveCollisions(Vector3 worldPos, Quaternion boxRot, Quaternion stablePlaneRot, out Vector3 normal)
    {
        normal = referenceFrame.up;
        Vector3 pos = worldPos;

        pos = PushOutByColliderPlane(pos, boxRot, backrestCollider, backrestLocalNormal, backrestExtraOffset);
        pos = PushOutByColliderPlane(pos, stablePlaneRot, leftBolsterCollider, leftBolsterLocalNormal, leftBolsterExtraOffset);
        pos = PushOutByColliderPlane(pos, stablePlaneRot, rightBolsterCollider, rightBolsterLocalNormal, rightBolsterExtraOffset);

        if (seatMeshCollider != null && seatMeshCollider.enabled)
        {
            float halfHeight = GetBoxHalfExtentAlongAxis(boxRot, referenceFrame.up);
            Ray downRay = new Ray(pos + referenceFrame.up * 0.45f, -referenceFrame.up);
            if (seatMeshCollider.Raycast(downRay, out RaycastHit dHit, 0.9f))
            {
                normal = dHit.normal;
                float floorY = dHit.point.y + halfHeight + surfaceClearance;
                if (pos.y < floorY)
                {
                    pos.y = floorY;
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