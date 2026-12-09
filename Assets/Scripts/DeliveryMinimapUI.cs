using UnityEngine;
using UnityEngine.UI;

public class DeliveryMinimapUI : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private DeliveryOrderRoute deliveryRoute;
    [SerializeField] private Transform carTransform;
    [SerializeField] private RectTransform mapArea;
    [SerializeField] private RectTransform carMarker;
    [SerializeField] private RectTransform targetMarker;
    [SerializeField] private RectTransform routeBar;
    [SerializeField] private Text statusText;

    [Header("World Bounds for Map (XZ)")]
    [SerializeField] private Vector2 worldMinXZ = new Vector2(-250f, -250f);
    [SerializeField] private Vector2 worldMaxXZ = new Vector2(250f, 250f);

    [Header("Clamp Inside Map")]
    [SerializeField] private bool clampMarkersToMap = true;
    [SerializeField] private float edgePadding = 8f;

    private void Update()
    {
        if (deliveryRoute == null || carTransform == null || mapArea == null)
        {
            return;
        }

        Vector2 carMapPos = WorldToMap(carTransform.position);
        if (clampMarkersToMap)
        {
            carMapPos = ClampToMapRect(carMapPos);
        }

        if (carMarker != null)
        {
            carMarker.anchoredPosition = carMapPos;
            float yaw = -carTransform.eulerAngles.y;
            carMarker.localEulerAngles = new Vector3(0f, 0f, yaw);
        }

        if (deliveryRoute.AllOrdersCompleted || !deliveryRoute.HasActiveTarget)
        {
            if (targetMarker != null)
            {
                targetMarker.gameObject.SetActive(false);
            }
            if (routeBar != null)
            {
                routeBar.gameObject.SetActive(false);
            }
            if (statusText != null)
            {
                statusText.text = $"Заказов доставлено: {deliveryRoute.TotalOrders}/{deliveryRoute.TotalOrders} — Готово!";
            }
            return;
        }

        Vector2 targetMapPos = WorldToMap(deliveryRoute.CurrentTargetPosition);
        if (clampMarkersToMap)
        {
            targetMapPos = ClampToMapRect(targetMapPos);
        }

        if (targetMarker != null)
        {
            targetMarker.gameObject.SetActive(true);
            targetMarker.anchoredPosition = targetMapPos;
        }

        if (routeBar != null)
        {
            routeBar.gameObject.SetActive(true);
            Vector2 delta = targetMapPos - carMapPos;
            float length = delta.magnitude;
            float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;

            routeBar.anchoredPosition = carMapPos;
            routeBar.sizeDelta = new Vector2(length, routeBar.sizeDelta.y);
            routeBar.localEulerAngles = new Vector3(0f, 0f, angle);
        }

        if (statusText != null)
        {
            int currentNum = Mathf.Min(deliveryRoute.CompletedOrders + 1, deliveryRoute.TotalOrders);
            statusText.text = $"Заказ {currentNum} из {deliveryRoute.TotalOrders}";
        }
    }

    private Vector2 WorldToMap(Vector3 worldPos)
    {
        float u = Mathf.InverseLerp(worldMinXZ.x, worldMaxXZ.x, worldPos.x);
        float v = Mathf.InverseLerp(worldMinXZ.y, worldMaxXZ.y, worldPos.y);

        Vector2 size = mapArea.rect.size;
        return new Vector2(
            (u - 0.5f) * size.x,
            (v - 0.5f) * size.y
        );
    }

    private Vector2 ClampToMapRect(Vector2 pos)
    {
        Vector2 halfSize = mapArea.rect.size * 0.5f;
        float maxX = Mathf.Max(0f, halfSize.x - edgePadding);
        float maxY = Mathf.Max(0f, halfSize.y - edgePadding);

        pos.x = Mathf.Clamp(pos.x, -maxX, maxX);
        pos.y = Mathf.Clamp(pos.y, -maxY, maxY);
        return pos;
    }
}