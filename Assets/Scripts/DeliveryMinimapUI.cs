using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

public class DeliveryMinimapUI : MonoBehaviour
{
    private struct Marker { public RectTransform root; public Image fill; }

    [Header("References")]
    [SerializeField] private DeliveryOrderRoute deliveryRoute;
    [SerializeField] private Transform carTransform;
    [SerializeField] private Transform mapAnchorPoint;
    [SerializeField] private string anchorPointName = "mapAnchorPoint";
    [SerializeField] private Canvas targetCanvas;
    [SerializeField] private string canvasName = "Karta";

    [Header("World Space")]
    [SerializeField] private float worldCanvasScale = 0.002f;

    [Header("Layout & Map")]
    [SerializeField] private Vector2 mapSize = new Vector2(120f, 95f);
    [SerializeField] private float pixelsPerMeter = 3f;
    [SerializeField] private float mapZoom = 1.6f;

    [Header("Colors")]
    [SerializeField] private Color panelColor = new Color(0.07f, 0.09f, 0.11f, 0.94f);
    [SerializeField] private Color routeColor = new Color(0.17f, 0.48f, 1f, 1f);
    [SerializeField] private Color routeCasingColor = Color.white;
    [SerializeField] private Color currentOrderColor = new Color(0.92f, 0.25f, 0.20f, 1f);
    [SerializeField] private Color carColor = new Color(0.10f, 0.40f, 0.95f, 1f);

    private static readonly Color32 GroundCol = new Color32(226, 229, 222, 255);
    private static readonly Color32 RoadEdgeCol = new Color32(184, 190, 197, 255);
    private static readonly Color32 RoadCol = new Color32(252, 252, 250, 255);
    private static readonly Color32 BldgEdgeCol = new Color32(146, 154, 163, 255);
    private static readonly Color32 BldgCol = new Color32(194, 201, 209, 255);

    private DeliveryRoadNetwork net;
    private Canvas worldCanvas;
    private bool built;
    private RectTransform panel, headerRect, mapView, mapContent, cityRect, footerRect, carRoot;
    private Text headerText, footerText;
    private UIPolyline routeCasing, routeLine;
    private readonly List<Marker> markers = new List<Marker>();
    private readonly List<Vector2> mapPoints = new List<Vector2>();

    private Texture2D cityTex;
    private Sprite circleSpr, arrowSpr;
    private int lastRouteVer = -1;
    private Vector3 lastCarPos;
    private string toast;
    private float toastUntil;

    public void Initialize(DeliveryOrderRoute route, Transform car)
    {
        deliveryRoute = route;
        carTransform = car;
    }

    private void OnDestroy()
    {
        if (deliveryRoute != null) deliveryRoute.OnOrderCompleted -= OnOrderDone;
        if (worldCanvas != null) Destroy(worldCanvas.gameObject);
        if (cityTex != null) Destroy(cityTex);
        DestroySpr(circleSpr);
        DestroySpr(arrowSpr);
    }

    private static void DestroySpr(Sprite s)
    {
        if (s == null) return;
        if (s.texture != null) Destroy(s.texture);
        Destroy(s);
    }

    private void Update()
    {
        if (!Ready()) return;
        if (!built) Build();

        UpdateWorldCanvasPose();
        UpdateMapTransform();
        UpdateMarkers();
        UpdateTexts();
    }

    private bool Ready()
    {
        if (deliveryRoute == null) deliveryRoute = FindFirstObjectByType<DeliveryOrderRoute>();
        if (carTransform == null)
        {
            CarController c = FindFirstObjectByType<CarController>();
            if (c != null) carTransform = c.transform;
        }
        if (mapAnchorPoint == null && !string.IsNullOrEmpty(anchorPointName))
        {
            GameObject foundAnchor = GameObject.Find(anchorPointName);
            if (foundAnchor != null) mapAnchorPoint = foundAnchor.transform;
        }
        if (deliveryRoute == null || carTransform == null) return false;
        net = deliveryRoute.Roads;
        return net != null && net.IsValid;
    }

    private void Build()
    {
        built = true;
        worldCanvas = GetOrCreateWorldCanvas();
        PositionCanvasAtAnchor(worldCanvas);

        circleSpr = MakeCircleSprite(48);
        arrowSpr = MakeArrowSprite(48);

        panel = MakeRect("DeliveryMap", worldCanvas.transform);
        Image bg = panel.gameObject.AddComponent<Image>();
        bg.color = panelColor;
        bg.raycastTarget = false;

        headerText = MakeText("Header", panel, 10, TextAnchor.MiddleLeft, FontStyle.Bold, Color.white, out headerRect);
        mapView = MakeRect("MapView", panel);
        mapView.gameObject.AddComponent<RectMask2D>();

        mapContent = MakeRect("MapContent", mapView);
        mapContent.anchorMin = mapContent.anchorMax = mapContent.pivot = new Vector2(0.5f, 0.5f);
        mapContent.anchoredPosition = Vector2.zero;

        cityTex = BakeCity();
        cityRect = MakeRect("City", mapContent);
        cityRect.anchorMin = cityRect.anchorMax = cityRect.pivot = new Vector2(0.5f, 0.5f);
        RawImage raw = cityRect.gameObject.AddComponent<RawImage>();
        raw.texture = cityTex;
        raw.raycastTarget = false;

        routeCasing = MakeLine("RouteCasing", routeCasingColor, 4f);
        routeLine = MakeLine("Route", routeColor, 2.2f);

        for (int i = 0; i < deliveryRoute.OrderCount; i++) markers.Add(MakeOrderMarker(i + 1));

        carRoot = MakeRect("Car", mapView);
        carRoot.anchorMin = carRoot.anchorMax = carRoot.pivot = new Vector2(0.5f, 0.5f);
        carRoot.anchoredPosition = Vector2.zero;
        carRoot.sizeDelta = new Vector2(14f, 14f);
        carRoot.localEulerAngles = Vector3.zero;
        Stretch(MakeImg("Arrow", carRoot, arrowSpr, carColor).rectTransform);

        footerText = MakeText("Footer", panel, 8, TextAnchor.MiddleLeft, FontStyle.Normal, new Color(1f, 1f, 1f, 0.9f), out footerRect);
        deliveryRoute.OnOrderCompleted += OnOrderDone;

        ApplyLayout();
        UpdateWorldCanvasPose();
    }

    private Canvas GetOrCreateWorldCanvas()
    {
        Canvas c = targetCanvas;
        if (c == null)
        {
            foreach (Canvas found in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (found != null && found.name == canvasName)
                {
                    c = found;
                    break;
                }
            }
        }

        if (c == null)
        {
            GameObject go = new GameObject(string.IsNullOrEmpty(canvasName) ? "DeliveryWorldCanvas" : canvasName);
            c = go.AddComponent<Canvas>();
        }

        c.renderMode = RenderMode.WorldSpace;
        c.worldCamera = Camera.main;
        return c;
    }

    private void PositionCanvasAtAnchor(Canvas c)
    {
        if (c == null) return;
        Transform anchor = mapAnchorPoint != null ? mapAnchorPoint : carTransform;
        Transform ct = c.transform;

        if (anchor != null)
        {
            ct.SetPositionAndRotation(anchor.position, anchor.rotation);
            if (ct.parent != anchor)
            {
                ct.SetParent(anchor, true);
            }
        }

        ct.localPosition = Vector3.zero;
        ct.localRotation = Quaternion.identity;
        ct.localScale = Vector3.one * Mathf.Max(0.0001f, worldCanvasScale);
    }

    private void UpdateWorldCanvasPose()
    {
        if (worldCanvas == null) return;
        if (worldCanvas.worldCamera == null)
        {
            worldCanvas.worldCamera = Camera.main;
        }
        PositionCanvasAtAnchor(worldCanvas);
    }

    private void ApplyLayout()
    {
        const float pad = 3f, headH = 11f, footH = 10f;
        float aspect = (net.MaxX - net.MinX) / Mathf.Max(0.01f, net.MaxZ - net.MinZ);
        float w = Mathf.Min(mapSize.x, mapSize.y * aspect);
        float h = w / aspect;

        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
        panel.anchoredPosition = Vector2.zero;
        panel.sizeDelta = new Vector2(w + pad * 2f, h + headH + footH + pad * 2f);

        Place(headerRect, pad, -pad, w, headH);
        Place(mapView, pad, -(pad + headH), w, h);
        Place(footerRect, pad, -(pad + headH + h), w, footH);

        mapContent.sizeDelta = new Vector2(w, h);
        cityRect.sizeDelta = new Vector2(w, h);
        Stretch(routeCasing.rectTransform);
        Stretch(routeLine.rectTransform);
    }

    private static void Place(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(w, h);
    }

    private void UpdateMapTransform()
    {
        float yaw = Mathf.Atan2(carTransform.forward.x, carTransform.forward.z) * Mathf.Rad2Deg;
        mapContent.localEulerAngles = new Vector3(0f, 0f, yaw);
        mapContent.localScale = Vector3.one * Mathf.Max(0.1f, mapZoom);

        Vector2 carPos = WorldToBaseMap(carTransform.position);
        cityRect.anchoredPosition = -carPos;
    }

    private void UpdateMarkers()
    {
        Vector3 carWorldPos = carTransform.position;
        Vector2 carBasePos = WorldToBaseMap(carWorldPos);

        int activeIndex = deliveryRoute.HasActiveTarget && !deliveryRoute.AllOrdersCompleted
            ? deliveryRoute.CompletedOrders
            : -1;

        for (int i = 0; i < markers.Count && i < deliveryRoute.OrderCount; i++)
        {
            Marker m = markers[i];
            bool show = i == activeIndex;
            m.root.gameObject.SetActive(show);
            if (show)
            {
                m.root.anchoredPosition = WorldToBaseMap(deliveryRoute.GetOrderPosition(i)) - carBasePos;
            }
        }

        if (deliveryRoute.RouteVersion != lastRouteVer || (carWorldPos - lastCarPos).sqrMagnitude > 0.09f)
        {
            lastRouteVer = deliveryRoute.RouteVersion;
            lastCarPos = carWorldPos;
            RedrawRoute(carWorldPos, carBasePos);
        }
    }

    private void RedrawRoute(Vector3 carWorldPos, Vector2 carBasePos)
    {
        mapPoints.Clear();
        if (deliveryRoute.HasActiveTarget && !deliveryRoute.AllOrdersCompleted && deliveryRoute.RoutePoints.Count >= 2)
        {
            mapPoints.Add(WorldToBaseMap(carWorldPos) - carBasePos);
            for (int i = 1; i < deliveryRoute.RoutePoints.Count; i++)
                mapPoints.Add(WorldToBaseMap(deliveryRoute.RoutePoints[i]) - carBasePos);
        }
        routeCasing.SetPoints(mapPoints);
        routeLine.SetPoints(mapPoints);
    }

    private void UpdateTexts()
    {
        if (deliveryRoute.OrderCount == 0)
        {
            headerText.text = "Нет заказов";
            footerText.text = "Не найдены дома для доставки";
            return;
        }

        headerText.text = deliveryRoute.AllOrdersCompleted
            ? "Все заказы доставлены!"
            : $"Заказ {Mathf.Min(deliveryRoute.CompletedOrders + 1, deliveryRoute.TotalOrders)} из {deliveryRoute.TotalOrders}";

        if (Time.unscaledTime < toastUntil) footerText.text = toast;
        else if (deliveryRoute.AllOrdersCompleted) footerText.text = "Отличная работа!";
        else footerText.text = "До цели: " + FormatDist(deliveryRoute.RouteLength);
    }

    private void OnOrderDone(int done, int total)
    {
        toast = done >= total ? "Последний заказ доставлен!" : $"Заказ {done} доставлен! Следующий…";
        toastUntil = Time.unscaledTime + 3.5f;
    }

    private static string FormatDist(float m) =>
        m < 1000f
            ? Mathf.Max(10, Mathf.RoundToInt(m / 10f) * 10) + " м"
            : (m / 1000f).ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',') + " км";

    private Vector2 WorldToBaseMap(Vector3 w)
    {
        float u = Mathf.Clamp01((w.x - net.MinX) / (net.MaxX - net.MinX));
        float v = Mathf.Clamp01((w.z - net.MinZ) / (net.MaxZ - net.MinZ));
        Vector2 s = mapView.rect.size;
        return new Vector2((u - 0.5f) * s.x, (v - 0.5f) * s.y);
    }

    private Texture2D BakeCity()
    {
        int w = Mathf.Clamp(Mathf.CeilToInt((net.MaxX - net.MinX) * pixelsPerMeter), 64, 2048);
        int h = Mathf.Clamp(Mathf.CeilToInt((net.MaxZ - net.MinZ) * pixelsPerMeter), 64, 2048);
        Color32[] px = new Color32[w * h];
        for (int i = 0; i < px.Length; i++) px[i] = GroundCol;

        DrawList(px, w, h, net.Roads, 0.7f, RoadEdgeCol);
        DrawList(px, w, h, net.Roads, 0f, RoadCol);
        DrawList(px, w, h, net.Buildings, 0.45f, BldgEdgeCol);
        DrawList(px, w, h, net.Buildings, 0f, BldgCol);

        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }

    private void DrawList(Color32[] px, int w, int h, List<DeliveryRoadNetwork.Footprint> list, float inf, Color32 col)
    {
        float sx = w / (net.MaxX - net.MinX), sz = h / (net.MaxZ - net.MinZ);
        for (int i = 0; i < list.Count; i++)
        {
            DeliveryRoadNetwork.Footprint f = list[i];
            f.GetExtents(out float ex, out float ez);
            int x0 = Mathf.Max(0, Mathf.FloorToInt((f.cx - ex - inf - net.MinX) * sx));
            int x1 = Mathf.Min(w - 1, Mathf.CeilToInt((f.cx + ex + inf - net.MinX) * sx));
            int y0 = Mathf.Max(0, Mathf.FloorToInt((f.cz - ez - inf - net.MinZ) * sz));
            int y1 = Mathf.Min(h - 1, Mathf.CeilToInt((f.cz + ez + inf - net.MinZ) * sz));
            for (int y = y0; y <= y1; y++)
            {
                float wz = net.MinZ + (y + 0.5f) / sz;
                for (int x = x0; x <= x1; x++)
                    if (f.Contains(net.MinX + (x + 0.5f) / sx, wz, inf)) px[y * w + x] = col;
            }
        }
    }

    private static Sprite MakeCircleSprite(int size)
    {
        Color32[] px = new Color32[size * size];
        float r2 = 0.25f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size - 0.5f, dy = (y + 0.5f) / size - 0.5f;
                px[y * size + x] = new Color32(255, 255, 255, (byte)(dx * dx + dy * dy <= r2 ? 255 : 0));
            }
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    private static Sprite MakeArrowSprite(int size)
    {
        Vector2[] poly = { new Vector2(0.5f, 0.96f), new Vector2(0.9f, 0.06f), new Vector2(0.5f, 0.28f), new Vector2(0.1f, 0.06f) };
        Color32[] px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                bool inside = false;
                for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                    if ((poly[i].y > v) != (poly[j].y > v) && u < (poly[j].x - poly[i].x) * (v - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                        inside = !inside;
                px[y * size + x] = new Color32(255, 255, 255, (byte)(inside ? 255 : 0));
            }
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    private Marker MakeOrderMarker(int num)
    {
        RectTransform root = MakeRect("Order" + num, mapContent);
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0.5f);
        root.sizeDelta = new Vector2(10f, 10f);
        Stretch(MakeImg("Ring", root, circleSpr, Color.white).rectTransform);
        Image fill = MakeImg("Fill", root, circleSpr, currentOrderColor);
        Stretch(fill.rectTransform);
        fill.rectTransform.offsetMin = new Vector2(1.5f, 1.5f);
        fill.rectTransform.offsetMax = new Vector2(-1.5f, -1.5f);
        root.gameObject.SetActive(false);
        return new Marker { root = root, fill = fill };
    }

    private RectTransform MakeRect(string name, Transform p)
    {
        RectTransform rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.gameObject.layer = p.gameObject.layer;
        rt.SetParent(p, false);
        return rt;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f); rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    private Image MakeImg(string name, Transform p, Sprite spr, Color col)
    {
        Image img = MakeRect(name, p).gameObject.AddComponent<Image>();
        img.sprite = spr; img.color = col; img.raycastTarget = false;
        return img;
    }

    private Text MakeText(string name, Transform p, int size, TextAnchor align, FontStyle style, Color col, out RectTransform rt)
    {
        rt = MakeRect(name, p);
        Text t = rt.gameObject.AddComponent<Text>();
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Font.CreateDynamicFontFromOSFont("Arial", 16);
        t.fontSize = size; t.alignment = align; t.fontStyle = style; t.color = col;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    private UIPolyline MakeLine(string name, Color col, float w)
    {
        UIPolyline l = MakeRect(name, mapContent).gameObject.AddComponent<UIPolyline>();
        Stretch(l.rectTransform);
        l.color = col; l.LineWidth = w;
        return l;
    }
}