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
    [SerializeField] private Transform carTransform;
    [SerializeField] private LineRenderer routeLine;

    [Header("Spots Near Road & House")]
    [SerializeField] private List<DeliverySpot> deliverySpots = new List<DeliverySpot>();
    [SerializeField] private int ordersCount = 3;
    [SerializeField] private float deliveryRadius = 4.0f;
    [SerializeField] private float maxDistanceFromHouse = 18f;
    [SerializeField] private LayerMask roadMask = ~0;
    [SerializeField] private float roadSnapMaxDistance = 8f;
    [SerializeField] private float routeUpdateInterval = 0.05f;
    [SerializeField] private float lineHeightOffset = 0.25f;

    public int CompletedOrders { get; private set; }
    public int TotalOrders => Mathf.Max(1, ordersCount);
    public bool AllOrdersCompleted => CompletedOrders >= TotalOrders;
    public Vector3 CurrentTargetPosition { get; private set; }
    public bool HasActiveTarget { get; private set; }

    public event Action<int, int> OnOrderCompleted;
    public event Action AllDeliveriesCompleted;

    private readonly HashSet<int> usedSpotIndices = new HashSet<int>();
    private float updateTimer;

    private void Start()
    {
        if (routeLine != null)
        {
            routeLine.positionCount = 2;
        }

        PickNextRandomOrder();
        UpdateRouteLine();
    }

    private void Update()
    {
        if (carTransform == null)
        {
            return;
        }

        if (!AllOrdersCompleted && HasActiveTarget)
        {
            float dist = Vector3.Distance(
                new Vector3(carTransform.position.x, 0f, carTransform.position.z),
                new Vector3(CurrentTargetPosition.x, 0f, CurrentTargetPosition.z)
            );

            if (dist <= deliveryRadius)
            {
                CompleteCurrentOrder();
            }
        }

        updateTimer += Time.deltaTime;
        if (updateTimer >= routeUpdateInterval)
        {
            updateTimer = 0f;
            UpdateRouteLine();
        }
    }

    private void PickNextRandomOrder()
    {
        HasActiveTarget = false;

        if (deliverySpots == null || deliverySpots.Count == 0 || AllOrdersCompleted)
        {
            return;
        }

        List<int> candidates = new List<int>();
        for (int i = 0; i < deliverySpots.Count; i++)
        {
            if (usedSpotIndices.Contains(i))
            {
                continue;
            }

            DeliverySpot spot = deliverySpots[i];
            if (spot == null || spot.roadDropPoint == null)
            {
                continue;
            }

            if (spot.houseTransform != null)
            {
                float houseDist = Vector3.Distance(
                    new Vector3(spot.roadDropPoint.position.x, 0f, spot.roadDropPoint.position.z),
                    new Vector3(spot.houseTransform.position.x, 0f, spot.houseTransform.position.z)
                );
                if (houseDist > maxDistanceFromHouse)
                {
                    continue;
                }
            }

            candidates.Add(i);
        }

        // Если подходящих точек меньше числа заказов, разрешаем повторно использовать уже пройденные
        if (candidates.Count == 0)
        {
            for (int i = 0; i < deliverySpots.Count; i++)
            {
                if (deliverySpots[i] != null && deliverySpots[i].roadDropPoint != null)
                {
                    candidates.Add(i);
                }
            }
        }

        if (candidates.Count == 0)
        {
            return;
        }

        int chosenIndex = candidates[UnityEngine.Random.Range(0, candidates.Count)];
        usedSpotIndices.Add(chosenIndex);

        DeliverySpot chosen = deliverySpots[chosenIndex];
        Vector3 pos = chosen.roadDropPoint.position;

        if (chosen.randomAlongRoadOffset > 0f)
        {
            Vector3 tangent = Vector3.ProjectOnPlane(chosen.roadDropPoint.forward, Vector3.up).normalized;
            if (tangent.sqrMagnitude > 0.001f)
            {
                pos += tangent * UnityEngine.Random.Range(-chosen.randomAlongRoadOffset, chosen.randomAlongRoadOffset);
            }
        }

        pos = SnapToRoadIfPossible(pos);
        CurrentTargetPosition = pos;
        HasActiveTarget = true;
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

    private void CompleteCurrentOrder()
    {
        CompletedOrders++;
        OnOrderCompleted?.Invoke(CompletedOrders, TotalOrders);

        if (AllOrdersCompleted)
        {
            HasActiveTarget = false;
            if (routeLine != null)
            {
                routeLine.enabled = false;
            }
            AllDeliveriesCompleted?.Invoke();
            return;
        }

        PickNextRandomOrder();
        UpdateRouteLine();
    }

    private void UpdateRouteLine()
    {
        if (routeLine == null)
        {
            return;
        }

        if (carTransform == null || AllOrdersCompleted || !HasActiveTarget)
        {
            routeLine.enabled = false;
            return;
        }

        routeLine.enabled = true;
        Vector3 startPos = carTransform.position + Vector3.up * lineHeightOffset;
        Vector3 endPos = CurrentTargetPosition + Vector3.up * lineHeightOffset;

        routeLine.SetPosition(0, startPos);
        routeLine.SetPosition(1, endPos);
    }

    private void OnDrawGizmos()
    {
        if (deliverySpots == null)
        {
            return;
        }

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

        if (HasActiveTarget)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawSphere(CurrentTargetPosition, 0.6f);
        }
    }
}