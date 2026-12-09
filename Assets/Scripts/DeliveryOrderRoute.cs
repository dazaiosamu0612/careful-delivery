using System;
using System.Collections.Generic;
using UnityEngine;

public class DeliveryOrderRoute : MonoBehaviour
{
    [Serializable]
    public class DeliverySpot
    {
        [Tooltip("Куда подъезжает машина (на дороге/обочине у дома)")]
        public Transform roadDropPoint;

        [Tooltip("Дом рядом с точкой (опционально — для проверки, что рядом есть дом)")]
        public Transform houseTransform;

        [Tooltip("Небольшой разброс вдоль дороги в метрах")]
        public float randomAlongRoadOffset = 1.5f;
    }

    [Header("References")]
    [Tooltip("Машина. Если пусто — берётся объект с CarController")]
    [SerializeField] private Transform carTransform;
    [Tooltip("Rigidbody машины для проверки остановки и блокировки движения")]
    [SerializeField] private Rigidbody carRigidbody;
    [Tooltip("Компонент управления машиной (отключается при завершении всех заказов)")]
    [SerializeField] private CarController carController;
    [Tooltip("Необязательная 3D-линия маршрута в мире (для карты не нужна)")]
    [SerializeField] private LineRenderer routeLine;

    [Header("Orders")]
    [Tooltip("Ручные точки заказов. Если пусто — точки подбираются автоматически")]
    [SerializeField] private List<DeliverySpot> deliverySpots = new List<DeliverySpot>();
    [SerializeField] private int ordersCount = 3;
    [Tooltip("Заказ можно сдать, когда машина ближе этого расстояния (м)")]
    [SerializeField] private float deliveryRadius = 6.0f;
    [Tooltip("Максимальная скорость (м/с), при которой машина считается остановившейся (~0.8 м/с ≈ 3 км/ч)")]
    [SerializeField] private float stopSpeedThreshold = 0.8f;
    [Tooltip("Задержка после остановки в секундах (0 — засчитывать сразу при остановке)")]
    [SerializeField] private float stopHoldDuration = 0f;
    [SerializeField] private float maxDistanceFromHouse = 18f;
    [SerializeField] private LayerMask roadMask = ~0;
    [SerializeField] private float roadSnapMaxDistance = 8f;
    [SerializeField] private float lineHeightOffset = 0.25f;

    [Header("Finish Lock")]
    [Tooltip("Блокировать движение машины после выполнения всех заказов")]
    [SerializeField] private bool lockMovementOnComplete = true;
    [Tooltip("Переводить Rigidbody в isKinematic при завершении")]
    [SerializeField] private bool freezeRigidbodyOnComplete = true;

    [Header("Auto Spots (если deliverySpots пуст)")]
    [Tooltip("Имена дорожных объектов начинаются с этого префикса")]
    [SerializeField] private string roadNamePrefix = "Road_";
    [Tooltip("Имена домов начинаются с этого префикса")]
    [SerializeField] private string buildingNamePrefix = "Building_";
    [SerializeField] private float minOrderSeparation = 60f;
    [SerializeField] private float minDistanceFromStart = 40f;
    [Tooltip("Насколько далеко от края дороги должна быть точка заказа (м)")]
    [SerializeField] private float curbClearance = 1.5f;

    [Header("Route")]
    [SerializeField] private float routeRecalcInterval = 0.4f;
    [Tooltip("Пересчитывать маршрут, только если машина сдвинулась хотя бы на столько (м)")]
    [SerializeField] private float routeRecalcMinMove = 3f;
    [SerializeField] private float routeSimplifyTolerance = 1.5f;

    public int CompletedOrders { get; private set; }
    public int TotalOrders => orders.Count > 0 ? orders.Count : Mathf.Max(1, ordersCount);
    public bool AllOrdersCompleted => orders.Count > 0 && CompletedOrders >= orders.Count;
    public bool IsMovementLocked { get; private set; }
    public Vector3 CurrentTargetPosition { get; private set; }
    public bool HasActiveTarget { get; private set; }

    public int OrderCount => orders.Count;
    public Vector3 GetOrderPosition(int index) => orders[index];
    public DeliveryRoadNetwork Roads { get; private set; }
    public IReadOnlyList<Vector3> RoutePoints => routePoints;
    public float RouteLength { get; private set; }
    public int RouteVersion { get; private set; }

    public event Action<int, int> OnOrderCompleted;
    public event Action AllDeliveriesCompleted;

    private readonly List<Vector3> orders = new List<Vector3>();
    private readonly List<Vector3> routePoints = new List<Vector3>();
    private readonly List<Vector3> routeScratch = new List<Vector3>();

    private float routeTimer;
    private float stopTimer;
    private Vector3 lastRouteCarPos;
    private Vector3 prevCarPos;
    private bool hasPrevCarPos;
    private bool routeDirty = true;
    private bool initialized;

    public void Initialize(Transform car)
    {
        if (carTransform == null)
        {
            carTransform = car;
        }
        ResolveCarComponents();
    }

    private void ResolveCarComponents()
    {
        if (carController == null)
        {
            if (carTransform != null)
            {
                carController = carTransform.GetComponentInParent<CarController>() ?? carTransform.GetComponentInChildren<CarController>();
            }
            if (carController == null)
            {
                carController = FindFirstObjectByType<CarController>();
            }
        }

        if (carTransform == null && carController != null)
        {
            carTransform = carController.transform;
        }

        if (carRigidbody == null && carTransform != null)
        {
            carRigidbody = carTransform.GetComponentInParent<Rigidbody>() ?? carTransform.GetComponentInChildren<Rigidbody>();
        }
    }

    private void Start()
    {
        ResolveCarComponents();

        if (carTransform != null)
        {
            prevCarPos = carTransform.position;
            hasPrevCarPos = true;
        }

        Roads = DeliveryRoadNetwork.BuildFromScene(roadNamePrefix, buildingNamePrefix);
        if (!Roads.IsValid)
        {
            Debug.LogWarning("[Delivery] Дороги не найдены (объекты с префиксом \"" + roadNamePrefix + "\" и BoxCollider). Маршрут будет по прямой.", this);
        }

        BuildOrders();
        initialized = true;

        if (routeLine != null)
        {
            routeLine.positionCount = 2;
        }

        SelectCurrentTarget();
        RecalculateRoute();
    }

    private void Update()
    {
        if (!initialized || carTransform == null)
        {
            return;
        }

        if (IsMovementLocked)
        {
            EnforceMovementLock();
            return;
        }

        float speed = GetCarHorizontalSpeed(Time.deltaTime);

        if (!AllOrdersCompleted && HasActiveTarget)
        {
            Vector3 car = carTransform.position;
            float dx = car.x - CurrentTargetPosition.x;
            float dz = car.z - CurrentTargetPosition.z;
            bool inZone = dx * dx + dz * dz <= deliveryRadius * deliveryRadius;

            if (inZone && speed <= stopSpeedThreshold)
            {
                stopTimer += Time.deltaTime;
                if (stopTimer >= stopHoldDuration)
                {
                    stopTimer = 0f;
                    CompleteCurrentOrder();
                }
            }
            else
            {
                stopTimer = 0f;
            }
        }
        else
        {
            stopTimer = 0f;
        }

        routeTimer += Time.deltaTime;
        if (routeTimer >= routeRecalcInterval)
        {
            routeTimer = 0f;

            Vector3 delta = carTransform.position - lastRouteCarPos;
            delta.y = 0f;
            if (routeDirty || delta.sqrMagnitude >= routeRecalcMinMove * routeRecalcMinMove)
            {
                RecalculateRoute();
            }
        }
    }

    private void FixedUpdate()
    {
        if (IsMovementLocked)
        {
            EnforceMovementLock();
        }
    }

    private void LockCarMovement()
    {
        if (!lockMovementOnComplete)
        {
            return;
        }

        IsMovementLocked = true;
        ResolveCarComponents();

        if (carController != null)
        {
            carController.enabled = false;
        }

        EnforceMovementLock();
    }

    private void EnforceMovementLock()
    {
        if (carRigidbody != null)
        {
            if (!carRigidbody.isKinematic)
            {
                carRigidbody.linearVelocity = Vector3.zero;
                carRigidbody.angularVelocity = Vector3.zero;
            }
            if (freezeRigidbodyOnComplete)
            {
                carRigidbody.isKinematic = true;
            }
        }
    }

    private float GetCarHorizontalSpeed(float dt)
    {
        Vector3 currentPos = carTransform.position;

        if (carRigidbody != null)
        {
            prevCarPos = currentPos;
            hasPrevCarPos = true;
            if (carRigidbody.isKinematic)
            {
                return 0f;
            }
            Vector3 vel = carRigidbody.linearVelocity;
            return Mathf.Sqrt(vel.x * vel.x + vel.z * vel.z);
        }

        if (!hasPrevCarPos || dt <= 0.0001f)
        {
            prevCarPos = currentPos;
            hasPrevCarPos = true;
            return 0f;
        }

        float dx = currentPos.x - prevCarPos.x;
        float dz = currentPos.z - prevCarPos.z;
        prevCarPos = currentPos;
        return Mathf.Sqrt(dx * dx + dz * dz) / dt;
    }

    private void BuildOrders()
    {
        orders.Clear();
        CompletedOrders = 0;
        IsMovementLocked = false;
        int wanted = Mathf.Max(1, ordersCount);

        if (HasManualSpots())
        {
            BuildOrdersFromManualSpots(wanted);
        }
        else
        {
            BuildOrdersFromHouses(wanted);
        }

        if (orders.Count == 0)
        {
            Debug.LogWarning("[Delivery] Не удалось создать ни одной точки доставки.", this);
        }
    }

    private bool HasManualSpots()
    {
        for (int i = 0; i < deliverySpots.Count; i++)
        {
            if (deliverySpots[i] != null && deliverySpots[i].roadDropPoint != null)
            {
                return true;
            }
        }
        return false;
    }

    private void BuildOrdersFromManualSpots(int wanted)
    {
        List<int> candidates = new List<int>();
        for (int i = 0; i < deliverySpots.Count; i++)
        {
            DeliverySpot spot = deliverySpots[i];
            if (spot == null || spot.roadDropPoint == null)
            {
                continue;
            }

            if (spot.houseTransform != null)
            {
                float houseDist = Vector3.Distance(
                    new Vector3(spot.roadDropPoint.position.x, 0f, spot.roadDropPoint.position.z),
                    new Vector3(spot.houseTransform.position.x, 0f, spot.houseTransform.position.z));
                if (houseDist > maxDistanceFromHouse)
                {
                    continue;
                }
            }

            candidates.Add(i);
        }

        while (orders.Count < wanted && candidates.Count > 0)
        {
            int pick = UnityEngine.Random.Range(0, candidates.Count);
            DeliverySpot chosen = deliverySpots[candidates[pick]];
            candidates.RemoveAt(pick);

            Vector3 pos = chosen.roadDropPoint.position;
            if (chosen.randomAlongRoadOffset > 0f)
            {
                Vector3 tangent = Vector3.ProjectOnPlane(chosen.roadDropPoint.forward, Vector3.up).normalized;
                if (tangent.sqrMagnitude > 0.001f)
                {
                    pos += tangent * UnityEngine.Random.Range(-chosen.randomAlongRoadOffset, chosen.randomAlongRoadOffset);
                }
            }

            orders.Add(SnapToRoadIfPossible(pos));
        }
    }

    private void BuildOrdersFromHouses(int wanted)
    {
        if (Roads == null || !Roads.IsValid || Roads.Buildings.Count == 0)
        {
            return;
        }

        List<Vector3> curbPoints = new List<Vector3>();
        for (int i = 0; i < Roads.Buildings.Count; i++)
        {
            if (Roads.TryGetCurbPoint(i, maxDistanceFromHouse, curbClearance, out Vector3 p))
            {
                curbPoints.Add(p);
            }
        }

        Vector3 start = carTransform != null ? carTransform.position : Vector3.zero;
        float baseY = carTransform != null ? carTransform.position.y : 0f;

        float separation = minOrderSeparation;
        float fromStart = minDistanceFromStart;
        List<Vector3> chosen = new List<Vector3>();

        for (int attempt = 0; attempt < 6 && chosen.Count < wanted; attempt++)
        {
            List<Vector3> pool = new List<Vector3>(curbPoints);
            while (chosen.Count < wanted && pool.Count > 0)
            {
                int idx = UnityEngine.Random.Range(0, pool.Count);
                Vector3 p = pool[idx];
                pool.RemoveAt(idx);

                if (FlatDistance(p, start) < fromStart)
                {
                    continue;
                }

                bool farEnough = true;
                for (int k = 0; k < chosen.Count; k++)
                {
                    if (FlatDistance(p, chosen[k]) < separation)
                    {
                        farEnough = false;
                        break;
                    }
                }

                if (farEnough)
                {
                    chosen.Add(p);
                }
            }

            separation *= 0.6f;
            fromStart *= 0.6f;
        }

        Vector3 current = start;
        while (chosen.Count > 0)
        {
            int best = 0;
            float bestDist = float.MaxValue;
            for (int i = 0; i < chosen.Count; i++)
            {
                float d = FlatDistance(chosen[i], current);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = i;
                }
            }

            Vector3 next = chosen[best];
            chosen.RemoveAt(best);
            next.y = baseY;
            orders.Add(next);
            current = next;
        }
    }

    private static float FlatDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    private Vector3 SnapToRoadIfPossible(Vector3 candidatePos)
    {
        Ray downRay = new Ray(candidatePos + Vector3.up * 3f, Vector3.down);
        if (Physics.Raycast(downRay, out RaycastHit hit, roadSnapMaxDistance + 3f, roadMask, QueryTriggerInteraction.Ignore))
        {
            return hit.point;
        }

        return candidatePos;
    }

    private void SelectCurrentTarget()
    {
        if (orders.Count == 0 || CompletedOrders >= orders.Count)
        {
            HasActiveTarget = false;
            return;
        }

        CurrentTargetPosition = orders[CompletedOrders];
        HasActiveTarget = true;
        routeDirty = true;
    }

    private void CompleteCurrentOrder()
    {
        CompletedOrders++;
        OnOrderCompleted?.Invoke(CompletedOrders, TotalOrders);

        if (AllOrdersCompleted)
        {
            HasActiveTarget = false;
            routePoints.Clear();
            RouteLength = 0f;
            RouteVersion++;

            if (routeLine != null)
            {
                routeLine.enabled = false;
            }

            LockCarMovement();
            AllDeliveriesCompleted?.Invoke();
            return;
        }

        SelectCurrentTarget();
        RecalculateRoute();
    }

    private void RecalculateRoute()
    {
        routeDirty = false;
        routePoints.Clear();

        if (carTransform == null || !HasActiveTarget)
        {
            RouteLength = 0f;
            RouteVersion++;
            UpdateRouteLine();
            return;
        }

        Vector3 from = carTransform.position;
        Vector3 to = CurrentTargetPosition;
        lastRouteCarPos = from;

        bool found = Roads != null && Roads.TryFindPath(from, to, routeScratch, routeSimplifyTolerance);
        if (!found)
        {
            routeScratch.Clear();
            routeScratch.Add(from);
            routeScratch.Add(to);
        }

        routePoints.AddRange(routeScratch);

        float length = 0f;
        for (int i = 1; i < routePoints.Count; i++)
        {
            length += FlatDistance(routePoints[i - 1], routePoints[i]);
        }
        RouteLength = length;
        RouteVersion++;

        UpdateRouteLine();
    }

    private void UpdateRouteLine()
    {
        if (routeLine == null)
        {
            return;
        }

        if (routePoints.Count < 2)
        {
            routeLine.enabled = false;
            return;
        }

        routeLine.enabled = true;
        routeLine.positionCount = routePoints.Count;
        for (int i = 0; i < routePoints.Count; i++)
        {
            routeLine.SetPosition(i, routePoints[i] + Vector3.up * lineHeightOffset);
        }
    }

    private void OnDrawGizmos()
    {
        if (deliverySpots != null)
        {
            for (int i = 0; i < deliverySpots.Count; i++)
            {
                DeliverySpot spot = deliverySpots[i];
                if (spot == null || spot.roadDropPoint == null)
                {
                    continue;
                }

                Gizmos.color = Color.yellow;
                Gizmos.DrawWireSphere(spot.roadDropPoint.position, deliveryRadius);

                if (spot.houseTransform != null)
                {
                    Gizmos.color = Color.cyan;
                    Gizmos.DrawLine(spot.roadDropPoint.position, spot.houseTransform.position);
                }
            }
        }

        for (int i = 0; i < orders.Count; i++)
        {
            Gizmos.color = i < CompletedOrders ? Color.gray : Color.yellow;
            Gizmos.DrawWireSphere(orders[i], deliveryRadius);
        }

        if (HasActiveTarget)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawSphere(CurrentTargetPosition, 0.6f);
        }
    }
}