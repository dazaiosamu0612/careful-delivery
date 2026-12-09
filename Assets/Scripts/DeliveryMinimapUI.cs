using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Карта города на UI: схема дорог и домов, маршрут до текущего заказа, метки заказов и машина.
/// Всё строится кодом под существующим Canvas ("Karta"), ничего настраивать в инспекторе не нужно.
/// Клавиша M — увеличить/уменьшить карту.
/// </summary>
public class DeliveryMinimapUI : MonoBehaviour
{
    private class OrderMarker
    {
        public RectTransform root;
        public Image ring;
        public Image fill;
        public Text label;
    }

    [Header("References (необязательно — ищутся автоматически)")]
    [SerializeField] private DeliveryOrderRoute deliveryRoute;
    [SerializeField] private Transform carTransform;
    [SerializeField] private Canvas targetCanvas;
    [Tooltip("Если targetCanvas не задан, ищется Canvas с таким именем")]
    [SerializeField] private string canvasName = "Karta";

    [Header("Layout")]
    [Tooltip("Максимальный размер карты в углу (единицы Canvas)")]
    [SerializeField] private Vector2 smallMapSize = new Vector2(280f, 220f);
    [Tooltip("Максимальный размер увеличенной карты по центру экрана")]
    [SerializeField] private Vector2 largeMapSize = new Vector2(640f, 470f);
    [SerializeField] private float screenMargin = 12f;
    [SerializeField] private bool startLarge = false;

    [Header("Map")]
    [Tooltip("Разрешение текстуры города, пикселей на метр")]
    [SerializeField] private float pixelsPerMeter = 3f;

    [Header("Colors")]
    [SerializeField] private Color panelColor = new Color(0.07f, 0.09f, 0.11f, 0.94f);
    [SerializeField] private Color routeColor = new Color(0.17f, 0.48f, 1f, 1f);
    [SerializeField] private Color routeCasingColor = Color.white;
    [SerializeField] private Color currentOrderColor = new Color(0.92f, 0.25f, 0.20f, 1f);
    [SerializeField] private Color pendingOrderColor = new Color(0.43f, 0.49f, 0.55f, 1f);
    [SerializeField] private Color doneOrderColor = new Color(0.18f, 0.72f, 0.45f, 1f);
    [SerializeField] private Color carColor = new Color(0.10f, 0.40f, 0.95f, 1f);

    private static readonly Color32 GroundColor = new Color32(226, 229, 222, 255);
    private static readonly Color32 RoadEdgeColor = new Color32(184, 190, 197, 255);
    private static readonly Color32 RoadColor = new Color32(252, 252, 250, 255);
    private static readonly Color32 BuildingEdgeColor = new Color32(146, 154, 163, 255);
    private static readonly Color32 BuildingColor = new Color32(194, 201, 209, 255);

    private DeliveryRoadNetwork net;
    private Canvas canvas;
    private bool built;
    private bool large;

    private RectTransform panel;
    private RectTransform headerRect;
    private RectTransform hintRect;
    private RectTransform mapView;
    private RectTransform footerRect;
    private Text headerText;
    private Text hintText;
    private Text footerText;
    private UIPolyline routeCasing;
    private UIPolyline routeLine;
    private RectTransform carRoot;
    private readonly List<OrderMarker> markers = new List<OrderMarker>();

    private Texture2D cityTexture;
    private Sprite circleSprite;
    private Sprite arrowFillSprite;
    private Sprite arrowOutlineSprite;

    private readonly List<Vector2> mapPoints = new List<Vector2>();
    private int lastRouteVersion = -1;
    private Vector3 lastDrawnCarPos;
    private bool layoutDirty = true;

    private string toastText;
    private float toastUntil;

    // ---------- Жизненный цикл ----------

    private void OnDestroy()
    {
        if (deliveryRoute != null)
        {
            deliveryRoute.OnOrderCompleted -= HandleOrderCompleted;
        }

        if (panel != null)
        {
            Destroy(panel.gameObject);
        }
        if (cityTexture != null) Destroy(cityTexture);
        if (circleSprite != null) DestroySprite(circleSprite);
        if (arrowFillSprite != null) DestroySprite(arrowFillSprite);
        if (arrowOutlineSprite != null) DestroySprite(arrowOutlineSprite);
    }

    private static void DestroySprite(Sprite s)
    {
        if (s.texture != null) Destroy(s.texture);
        Destroy(s);
    }

    private void Update()
    {
        if (!EnsureReferences())
        {
            return;
        }

        if (!built)
        {
            BuildUI();
        }

        if (TogglePressed())
        {
            large = !large;
            layoutDirty = true;
        }

        if (layoutDirty)
        {
            ApplyLayout();
        }

        UpdateMarkers();
        UpdateTexts();
    }

    private bool EnsureReferences()
    {
        if (deliveryRoute == null)
        {
            deliveryRoute = FindFirstObjectByType<DeliveryOrderRoute>();
        }

        if (carTransform == null)
        {
            CarController car = FindFirstObjectByType<CarController>();
            if (car != null)
            {
                carTransform = car.transform;
            }
        }

        if (deliveryRoute == null || carTransform == null)
        {
            return false;
        }

        net = deliveryRoute.Roads;
        return net != null && net.IsValid;
    }

    /// <summary>Задаёт ссылки до первого кадра (используется автозапуском).</summary>
    public void Initialize(DeliveryOrderRoute route, Transform car)
    {
        deliveryRoute = route;
        carTransform = car;
    }

    private static bool TogglePressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.M);
#else
        return false;
#endif
    }

    // ---------- Построение UI ----------

    private void BuildUI()
    {
        built = true;
        large = startLarge;
        canvas = FindOrCreateCanvas();

        circleSprite = MakePolygonSprite(null, 64);
        Vector2[] arrow =
        {
            new Vector2(0.50f, 0.96f),
            new Vector2(0.90f, 0.06f),
            new Vector2(0.50f, 0.28f),
            new Vector2(0.10f, 0.06f)
        };
        arrowFillSprite = MakePolygonSprite(arrow, 64);
        arrowOutlineSprite = MakePolygonSprite(ScalePolygon(arrow, new Vector2(0.5f, 0.42f), 1.28f), 64);

        panel = NewRect("DeliveryMap", canvas.transform);
        Image bg = panel.gameObject.AddComponent<Image>();
        bg.color = panelColor;
        bg.raycastTarget = false;

        headerText = NewText("Header", panel, 15, TextAnchor.MiddleLeft, FontStyle.Bold, Color.white, out headerRect);
        hintText = NewText("Hint", panel, 11, TextAnchor.MiddleRight, FontStyle.Normal, new Color(1f, 1f, 1f, 0.55f), out hintRect);

        mapView = NewRect("MapView", panel);
        mapView.gameObject.AddComponent<RectMask2D>();

        cityTexture = BakeCityTexture(net, pixelsPerMeter);
        RectTransform city = NewRect("City", mapView);
        Stretch(city);
        RawImage cityImage = city.gameObject.AddComponent<RawImage>();
        cityImage.texture = cityTexture;
        cityImage.raycastTarget = false;

        routeCasing = NewPolyline("RouteCasing", mapView, routeCasingColor, 8f);
        routeLine = NewPolyline("Route", mapView, routeColor, 4.5f);

        int count = deliveryRoute.OrderCount;
        for (int i = 0; i < count; i++)
        {
            markers.Add(NewOrderMarker(i + 1));
        }

        carRoot = NewRect("Car", mapView);
        carRoot.anchorMin = carRoot.anchorMax = carRoot.pivot = new Vector2(0.5f, 0.5f);
        carRoot.sizeDelta = new Vector2(30f, 30f);
        Image outline = NewImage("Outline", carRoot, arrowOutlineSprite, Color.white);
        Stretch(outline.rectTransform);
        Image fill = NewImage("Fill", carRoot, arrowFillSprite, carColor);
        Stretch(fill.rectTransform);

        footerText = NewText("Footer", panel, 13, TextAnchor.MiddleLeft, FontStyle.Normal, new Color(1f, 1f, 1f, 0.9f), out footerRect);

        deliveryRoute.OnOrderCompleted += HandleOrderCompleted;
        layoutDirty = true;
    }

    private Canvas FindOrCreateCanvas()
    {
        if (targetCanvas != null)
        {
            return targetCanvas;
        }

        Canvas best = null;
        Canvas[] all = FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            Canvas c = all[i];
            if (c == null || !c.isRootCanvas)
            {
                continue;
            }

            if (c.name == canvasName)
            {
                return c;
            }

            if (best == null && c.renderMode != RenderMode.WorldSpace)
            {
                best = c;
            }
        }

        if (best != null)
        {
            return best;
        }

        GameObject go = new GameObject("DeliveryCanvas");
        Canvas created = go.AddComponent<Canvas>();
        created.renderMode = RenderMode.ScreenSpaceOverlay;
        created.sortingOrder = 50;

        CanvasScaler scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(800f, 600f);
        scaler.matchWidthOrHeight = 0f;
        return created;
    }

    private void ApplyLayout()
    {
        layoutDirty = false;

        const float pad = 6f;
        const float headerH = 24f;
        const float footerH = 22f;

        Vector2 maxMap = large ? largeMapSize : smallMapSize;
        float aspect = (net.MaxX - net.MinX) / Mathf.Max(0.01f, net.MaxZ - net.MinZ);
        float w = Mathf.Min(maxMap.x, maxMap.y * aspect);
        float h = w / aspect;

        panel.sizeDelta = new Vector2(w + pad * 2f, h + headerH + footerH + pad * 2f);
        if (large)
        {
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
            panel.anchoredPosition = Vector2.zero;
        }
        else
        {
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(1f, 1f);
            panel.anchoredPosition = new Vector2(-screenMargin, -screenMargin);
        }

        PlaceTopLeft(headerRect, pad, -pad, w, headerH);
        PlaceTopLeft(hintRect, pad, -pad, w, headerH);
        PlaceTopLeft(mapView, pad, -(pad + headerH), w, h);
        PlaceTopLeft(footerRect, pad, -(pad + headerH + h), w, footerH);

        float scale = large ? 1.3f : 1f;
        for (int i = 0; i < markers.Count; i++)
        {
            markers[i].root.localScale = new Vector3(scale, scale, 1f);
        }
        carRoot.localScale = new Vector3(scale, scale, 1f);
        routeCasing.LineWidth = 8f * scale;
        routeLine.LineWidth = 4.5f * scale;

        if (hintText != null)
        {
            hintText.text = large ? "M — свернуть" : "M — увеличить";
        }

        lastRouteVersion = -1;   // перерисовать маршрут под новый размер
    }

    private static void PlaceTopLeft(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(w, h);
    }

    // ---------- Обновление ----------

    private void UpdateMarkers()
    {
        Vector3 carPos = carTransform.position;

        carRoot.anchoredPosition = WorldToMap(carPos);
        Vector3 fwd = carTransform.forward;
        float yaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
        carRoot.localEulerAngles = new Vector3(0f, 0f, -yaw);

        // Метки заказов: доставлен / текущий / ожидает.
        int completed = deliveryRoute.CompletedOrders;
        for (int i = 0; i < markers.Count && i < deliveryRoute.OrderCount; i++)
        {
            OrderMarker m = markers[i];
            m.root.anchoredPosition = WorldToMap(deliveryRoute.GetOrderPosition(i));

            bool done = i < completed;
            bool current = i == completed && deliveryRoute.HasActiveTarget;
            m.fill.color = done ? doneOrderColor : current ? currentOrderColor : pendingOrderColor;
            float size = current ? 30f : 24f;
            m.root.sizeDelta = new Vector2(size, size);
        }

        // Маршрут: перерисовываем при пересчёте или заметном сдвиге машины.
        float moved = (carPos - lastDrawnCarPos).sqrMagnitude;
        if (deliveryRoute.RouteVersion != lastRouteVersion || moved > 0.09f)
        {
            lastRouteVersion = deliveryRoute.RouteVersion;
            lastDrawnCarPos = carPos;
            RedrawRoute(carPos);
        }
    }

    private void RedrawRoute(Vector3 carPos)
    {
        mapPoints.Clear();

        if (deliveryRoute.HasActiveTarget && !deliveryRoute.AllOrdersCompleted)
        {
            IReadOnlyList<Vector3> route = deliveryRoute.RoutePoints;
            if (route.Count >= 2)
            {
                mapPoints.Add(WorldToMap(carPos));   // линия всегда начинается у машины
                for (int i = 1; i < route.Count; i++)
                {
                    mapPoints.Add(WorldToMap(route[i]));
                }
            }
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

        if (deliveryRoute.AllOrdersCompleted)
        {
            headerText.text = "Все заказы доставлены!";
        }
        else
        {
            int current = Mathf.Min(deliveryRoute.CompletedOrders + 1, deliveryRoute.TotalOrders);
            headerText.text = "Заказ " + current + " из " + deliveryRoute.TotalOrders;
        }

        if (Time.unscaledTime < toastUntil)
        {
            footerText.text = toastText;
        }
        else if (deliveryRoute.AllOrdersCompleted)
        {
            footerText.text = "Отличная работа!";
        }
        else
        {
            footerText.text = "До цели: " + FormatDistance(deliveryRoute.RouteLength);
        }
    }

    private void HandleOrderCompleted(int done, int total)
    {
        toastText = done >= total ? "Последний заказ доставлен!" : "Заказ " + done + " доставлен! Следующий…";
        toastUntil = Time.unscaledTime + 3.5f;
    }

    private static string FormatDistance(float meters)
    {
        if (meters < 1000f)
        {
            return Mathf.Max(10, Mathf.RoundToInt(meters / 10f) * 10) + " м";
        }
        return (meters / 1000f).ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',') + " км";
    }

    private Vector2 WorldToMap(Vector3 world)
    {
        Vector2 size = mapView.rect.size;
        float u = (world.x - net.MinX) / (net.MaxX - net.MinX);
        float v = (world.z - net.MinZ) / (net.MaxZ - net.MinZ);
        u = Mathf.Clamp01(u);
        v = Mathf.Clamp01(v);
        return new Vector2((u - 0.5f) * size.x, (v - 0.5f) * size.y);
    }

    // ---------- Текстура города ----------

    private Texture2D BakeCityTexture(DeliveryRoadNetwork network, float ppm)
    {
        float worldW = network.MaxX - network.MinX;
        float worldH = network.MaxZ - network.MinZ;
        int w = Mathf.Clamp(Mathf.CeilToInt(worldW * ppm), 64, 2048);
        int h = Mathf.Clamp(Mathf.CeilToInt(worldH * ppm), 64, 2048);

        Color32[] px = new Color32[w * h];
        for (int i = 0; i < px.Length; i++)
        {
            px[i] = GroundColor;
        }

        // Сначала обводки всех дорог, потом заливки — иначе обводка одной дороги закрасит соседнюю на стыках.
        for (int i = 0; i < network.Roads.Count; i++)
        {
            FillFootprint(px, w, h, network, network.Roads[i], 0.7f, RoadEdgeColor);
        }
        for (int i = 0; i < network.Roads.Count; i++)
        {
            FillFootprint(px, w, h, network, network.Roads[i], 0f, RoadColor);
        }
        for (int i = 0; i < network.Buildings.Count; i++)
        {
            FillFootprint(px, w, h, network, network.Buildings[i], 0.45f, BuildingEdgeColor);
        }
        for (int i = 0; i < network.Buildings.Count; i++)
        {
            FillFootprint(px, w, h, network, network.Buildings[i], 0f, BuildingColor);
        }

        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, true, false);
        tex.name = "DeliveryCityMap";
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Trilinear;
        tex.SetPixels32(px);
        tex.Apply(true);
        return tex;
    }

    private static void FillFootprint(Color32[] px, int w, int h, DeliveryRoadNetwork network,
        DeliveryRoadNetwork.Footprint f, float inflate, Color32 color)
    {
        float sx = w / (network.MaxX - network.MinX);
        float sz = h / (network.MaxZ - network.MinZ);

        f.GetExtents(out float ex, out float ez);
        ex += inflate;
        ez += inflate;

        int x0 = Mathf.Max(0, Mathf.FloorToInt((f.cx - ex - network.MinX) * sx));
        int x1 = Mathf.Min(w - 1, Mathf.CeilToInt((f.cx + ex - network.MinX) * sx));
        int y0 = Mathf.Max(0, Mathf.FloorToInt((f.cz - ez - network.MinZ) * sz));
        int y1 = Mathf.Min(h - 1, Mathf.CeilToInt((f.cz + ez - network.MinZ) * sz));

        for (int y = y0; y <= y1; y++)
        {
            float wz = network.MinZ + (y + 0.5f) / sz;
            for (int x = x0; x <= x1; x++)
            {
                float wx = network.MinX + (x + 0.5f) / sx;
                if (f.Contains(wx, wz, inflate))
                {
                    px[y * w + x] = color;
                }
            }
        }
    }

    // ---------- Спрайты ----------

    /// <summary>Белый спрайт с плавными краями. poly == null — круг. Точки полигона в диапазоне 0..1.</summary>
    private static Sprite MakePolygonSprite(Vector2[] poly, int size)
    {
        Color32[] px = new Color32[size * size];
        const int ss = 3;   // суперсэмплинг для гладких краёв

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int hits = 0;
                for (int sy = 0; sy < ss; sy++)
                {
                    for (int sx = 0; sx < ss; sx++)
                    {
                        float u = (x + (sx + 0.5f) / ss) / size;
                        float v = (y + (sy + 0.5f) / ss) / size;

                        bool inside;
                        if (poly == null)
                        {
                            float dx = u - 0.5f;
                            float dy = v - 0.5f;
                            inside = dx * dx + dy * dy <= 0.25f;
                        }
                        else
                        {
                            inside = PointInPolygon(poly, u, v);
                        }

                        if (inside) hits++;
                    }
                }

                byte a = (byte)(255 * hits / (ss * ss));
                px[y * size + x] = new Color32(255, 255, 255, a);
            }
        }

        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        tex.SetPixels32(px);
        tex.Apply(false);
        return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    private static bool PointInPolygon(Vector2[] poly, float x, float y)
    {
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
        {
            if ((poly[i].y > y) != (poly[j].y > y) &&
                x < (poly[j].x - poly[i].x) * (y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
            {
                inside = !inside;
            }
        }
        return inside;
    }

    private static Vector2[] ScalePolygon(Vector2[] poly, Vector2 center, float scale)
    {
        Vector2[] result = new Vector2[poly.Length];
        for (int i = 0; i < poly.Length; i++)
        {
            result[i] = center + (poly[i] - center) * scale;
        }
        return result;
    }

    // ---------- Помощники UI ----------

    private RectTransform NewRect(string objName, Transform parent)
    {
        GameObject go = new GameObject(objName, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    private Image NewImage(string objName, Transform parent, Sprite sprite, Color color)
    {
        RectTransform rt = NewRect(objName, parent);
        Image img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private Text NewText(string objName, Transform parent, int fontSize, TextAnchor anchor, FontStyle style, Color color, out RectTransform rect)
    {
        rect = NewRect(objName, parent);
        Text t = rect.gameObject.AddComponent<Text>();
        t.font = GetFont();
        t.fontSize = fontSize;
        t.alignment = anchor;
        t.fontStyle = style;
        t.color = color;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    private UIPolyline NewPolyline(string objName, Transform parent, Color color, float width)
    {
        RectTransform rt = NewRect(objName, parent);
        Stretch(rt);
        UIPolyline line = rt.gameObject.AddComponent<UIPolyline>();
        line.color = color;
        line.LineWidth = width;
        return line;
    }

    private OrderMarker NewOrderMarker(int number)
    {
        OrderMarker m = new OrderMarker();
        m.root = NewRect("Order" + number, mapView);
        m.root.anchorMin = m.root.anchorMax = m.root.pivot = new Vector2(0.5f, 0.5f);
        m.root.sizeDelta = new Vector2(24f, 24f);

        m.ring = NewImage("Ring", m.root, circleSprite, Color.white);
        Stretch(m.ring.rectTransform);

        m.fill = NewImage("Fill", m.root, circleSprite, pendingOrderColor);
        Stretch(m.fill.rectTransform);
        m.fill.rectTransform.offsetMin = new Vector2(2.5f, 2.5f);
        m.fill.rectTransform.offsetMax = new Vector2(-2.5f, -2.5f);

        m.label = NewText("Label", m.root, 13, TextAnchor.MiddleCenter, FontStyle.Bold, Color.white, out RectTransform labelRect);
        Stretch(labelRect);
        m.label.text = number.ToString();
        return m;
    }

    private static Font GetFont()
    {
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null)
        {
            font = Font.CreateDynamicFontFromOSFont("Arial", 16);
        }
        return font;
    }
}
