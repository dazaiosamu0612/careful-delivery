using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Дорожная сеть города. Берёт плоские BoxCollider'ы дорог ("Road_*"), растеризует их в сетку
/// и умеет искать по ней маршрут (A*). Также хранит контуры зданий для отрисовки карты
/// и подбора точек доставки у домов.
/// Работает только в плоскости XZ, высота не учитывается.
/// </summary>
public class DeliveryRoadNetwork
{
    /// <summary>Ориентированный прямоугольник на плоскости XZ.</summary>
    public struct Footprint
    {
        public float cx, cz;   // центр
        public float ax, az;   // единичная ось локального X (в XZ)
        public float hx, hz;   // полуразмеры вдоль локального X и локального Z

        public bool Contains(float x, float z, float inflate)
        {
            float dx = x - cx;
            float dz = z - cz;
            float u = dx * ax + dz * az;
            float v = -dx * az + dz * ax;
            return Mathf.Abs(u) <= hx + inflate && Mathf.Abs(v) <= hz + inflate;
        }

        /// <summary>Расстояние от точки до прямоугольника (0 внутри).</summary>
        public float DistanceTo(float x, float z)
        {
            float dx = x - cx;
            float dz = z - cz;
            float u = Mathf.Abs(dx * ax + dz * az) - hx;
            float v = Mathf.Abs(-dx * az + dz * ax) - hz;
            float ou = Mathf.Max(u, 0f);
            float ov = Mathf.Max(v, 0f);
            return Mathf.Sqrt(ou * ou + ov * ov);
        }

        public void GetExtents(out float ex, out float ez)
        {
            ex = Mathf.Abs(ax) * hx + Mathf.Abs(az) * hz;
            ez = Mathf.Abs(az) * hx + Mathf.Abs(ax) * hz;
        }

        public static Footprint FromBox(BoxCollider box)
        {
            Transform t = box.transform;
            Vector3 c = t.TransformPoint(box.center);
            Vector3 r = t.right;
            r.y = 0f;
            r = r.sqrMagnitude < 1e-6f ? Vector3.right : r.normalized;
            Vector3 s = t.lossyScale;

            Footprint f;
            f.cx = c.x;
            f.cz = c.z;
            f.ax = r.x;
            f.az = r.z;
            f.hx = Mathf.Abs(box.size.x * s.x) * 0.5f;
            f.hz = Mathf.Abs(box.size.z * s.z) * 0.5f;
            return f;
        }
    }

    // ---------- Публичные данные ----------
    public readonly List<Footprint> Roads = new List<Footprint>();
    public readonly List<Footprint> Buildings = new List<Footprint>();

    /// <summary>Границы города в мировых координатах (с полем по краям) — для карты.</summary>
    public float MinX { get; private set; }
    public float MinZ { get; private set; }
    public float MaxX { get; private set; }
    public float MaxZ { get; private set; }
    public float CellSize { get; private set; }
    public bool IsValid { get; private set; }

    // ---------- Сетка ----------
    private int width;
    private int height;
    private bool[] road;
    private float[] clearance;   // расстояние до края дороги, метры

    // Буферы A* (переиспользуются, чтобы не создавать мусор каждый пересчёт)
    private float[] gCost;
    private int[] parent;
    private int[] visited;
    private int visitStamp;
    private int[] heapNode = new int[1024];
    private float[] heapKey = new float[1024];
    private int heapCount;

    private static readonly int[] DirX = { 1, -1, 0, 0, 1, 1, -1, -1 };
    private static readonly int[] DirY = { 0, 0, 1, -1, 1, -1, 1, -1 };

    /// <summary>Штраф за езду у края дороги: маршрут держится ближе к середине.</summary>
    public float EdgePenalty = 4f;

    // ---------- Создание ----------

    /// <summary>Собирает сеть из коллайдеров, найденных в текущих сценах.</summary>
    public static DeliveryRoadNetwork BuildFromScene(string roadPrefix, string buildingPrefix, float cellSize = 1f, float margin = 12f)
    {
        List<Footprint> roads = new List<Footprint>();
        List<Footprint> buildings = new List<Footprint>();

        BoxCollider[] all = Object.FindObjectsByType<BoxCollider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            BoxCollider box = all[i];
            if (box == null || box.isTrigger)
            {
                continue;
            }

            if (!string.IsNullOrEmpty(roadPrefix) && HasNamePrefix(box.transform, roadPrefix))
            {
                Footprint f = Footprint.FromBox(box);
                float thickness = Mathf.Abs(box.size.y * box.transform.lossyScale.y);
                // Дорожное полотно — плоское и широкое. Отбрасывает ограждения, люки и т.п.
                if (thickness <= 0.6f && Mathf.Min(f.hx, f.hz) >= 2.5f)
                {
                    roads.Add(f);
                }
            }
            else if (!string.IsNullOrEmpty(buildingPrefix) && HasNamePrefix(box.transform, buildingPrefix))
            {
                buildings.Add(Footprint.FromBox(box));
            }
        }

        DeliveryRoadNetwork net = new DeliveryRoadNetwork();
        net.Build(roads, buildings, cellSize, margin);
        return net;
    }

    private static bool HasNamePrefix(Transform t, string prefix)
    {
        for (int depth = 0; t != null && depth < 4; depth++, t = t.parent)
        {
            if (t.name.StartsWith(prefix))
            {
                return true;
            }
        }
        return false;
    }

    public void Build(List<Footprint> roads, List<Footprint> buildings, float cellSize, float margin)
    {
        Roads.Clear();
        Buildings.Clear();
        Roads.AddRange(roads);
        Buildings.AddRange(buildings);
        CellSize = Mathf.Max(0.25f, cellSize);
        IsValid = false;

        if (Roads.Count == 0)
        {
            return;
        }

        float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
        Accumulate(Roads, ref minX, ref minZ, ref maxX, ref maxZ);
        Accumulate(Buildings, ref minX, ref minZ, ref maxX, ref maxZ);

        MinX = minX - margin;
        MinZ = minZ - margin;
        MaxX = maxX + margin;
        MaxZ = maxZ + margin;

        width = Mathf.CeilToInt((MaxX - MinX) / CellSize) + 1;
        height = Mathf.CeilToInt((MaxZ - MinZ) / CellSize) + 1;
        int n = width * height;

        road = new bool[n];
        clearance = new float[n];
        gCost = new float[n];
        parent = new int[n];
        visited = new int[n];
        visitStamp = 0;

        for (int r = 0; r < Roads.Count; r++)
        {
            Footprint f = Roads[r];
            f.GetExtents(out float ex, out float ez);
            int x0 = Mathf.Max(0, Mathf.FloorToInt((f.cx - ex - MinX) / CellSize));
            int x1 = Mathf.Min(width - 1, Mathf.CeilToInt((f.cx + ex - MinX) / CellSize));
            int y0 = Mathf.Max(0, Mathf.FloorToInt((f.cz - ez - MinZ) / CellSize));
            int y1 = Mathf.Min(height - 1, Mathf.CeilToInt((f.cz + ez - MinZ) / CellSize));

            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    if (f.Contains(MinX + x * CellSize, MinZ + y * CellSize, 0f))
                    {
                        road[y * width + x] = true;
                    }
                }
            }
        }

        ComputeClearance();
        IsValid = true;
    }

    private static void Accumulate(List<Footprint> list, ref float minX, ref float minZ, ref float maxX, ref float maxZ)
    {
        for (int i = 0; i < list.Count; i++)
        {
            list[i].GetExtents(out float ex, out float ez);
            minX = Mathf.Min(minX, list[i].cx - ex);
            maxX = Mathf.Max(maxX, list[i].cx + ex);
            minZ = Mathf.Min(minZ, list[i].cz - ez);
            maxZ = Mathf.Max(maxZ, list[i].cz + ez);
        }
    }

    private void ComputeClearance()
    {
        const float Diag = 1.4142135f;
        const float Inf = 1e9f;
        int n = width * height;

        for (int i = 0; i < n; i++)
        {
            clearance[i] = road[i] ? Inf : 0f;
        }

        // Два прохода (chamfer) — приближённое расстояние до ближайшей клетки без дороги.
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                if (clearance[i] <= 0f) continue;

                float d = clearance[i];
                if (x > 0) d = Mathf.Min(d, clearance[i - 1] + 1f);
                if (y > 0)
                {
                    d = Mathf.Min(d, clearance[i - width] + 1f);
                    if (x > 0) d = Mathf.Min(d, clearance[i - width - 1] + Diag);
                    if (x < width - 1) d = Mathf.Min(d, clearance[i - width + 1] + Diag);
                }
                clearance[i] = d;
            }
        }

        for (int y = height - 1; y >= 0; y--)
        {
            for (int x = width - 1; x >= 0; x--)
            {
                int i = y * width + x;
                if (clearance[i] <= 0f) continue;

                float d = clearance[i];
                if (x < width - 1) d = Mathf.Min(d, clearance[i + 1] + 1f);
                if (y < height - 1)
                {
                    d = Mathf.Min(d, clearance[i + width] + 1f);
                    if (x < width - 1) d = Mathf.Min(d, clearance[i + width + 1] + Diag);
                    if (x > 0) d = Mathf.Min(d, clearance[i + width - 1] + Diag);
                }
                clearance[i] = d;
            }
        }

        for (int i = 0; i < n; i++)
        {
            clearance[i] = road[i] ? Mathf.Min(clearance[i], 1000f) * CellSize : 0f;
        }
    }

    // ---------- Запросы ----------

    public bool IsOnRoad(float x, float z)
    {
        if (!IsValid) return false;
        int cx = Mathf.RoundToInt((x - MinX) / CellSize);
        int cy = Mathf.RoundToInt((z - MinZ) / CellSize);
        return cx >= 0 && cy >= 0 && cx < width && cy < height && road[cy * width + cx];
    }

    private Vector3 CellToWorld(int index, float y)
    {
        int cy = index / width;
        int cx = index - cy * width;
        return new Vector3(MinX + cx * CellSize, y, MinZ + cy * CellSize);
    }

    /// <summary>Ближайшая клетка дороги с запасом от края не меньше minClearance (метры).</summary>
    public bool TryFindNearestRoadCell(float x, float z, float maxRadius, float minClearance, out int cell)
    {
        cell = -1;
        if (!IsValid) return false;

        int cx = Mathf.RoundToInt((x - MinX) / CellSize);
        int cy = Mathf.RoundToInt((z - MinZ) / CellSize);
        int maxR = Mathf.CeilToInt(maxRadius / CellSize);
        float best = float.MaxValue;

        // Сначала сама клетка — самый частый случай (машина на дороге).
        for (int r = 0; r <= maxR; r++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != r) continue;

                    int px = cx + dx;
                    int py = cy + dy;
                    if (px < 0 || py < 0 || px >= width || py >= height) continue;

                    int i = py * width + px;
                    if (!road[i] || clearance[i] < minClearance) continue;

                    float wx = MinX + px * CellSize - x;
                    float wz = MinZ + py * CellSize - z;
                    float d = wx * wx + wz * wz;
                    if (d < best)
                    {
                        best = d;
                        cell = i;
                    }
                }
            }

            // Кольцо r+1 не может дать клетку ближе, чем найденная в кольце r.
            if (cell >= 0 && best <= (r * CellSize) * (r * CellSize))
            {
                return true;
            }
        }

        return cell >= 0;
    }

    /// <summary>Точка на дороге у здания (у «бордюра»), куда можно подъехать с заказом.</summary>
    public bool TryGetCurbPoint(int buildingIndex, float maxDistance, float minClearance, out Vector3 point)
    {
        point = Vector3.zero;
        if (!IsValid || buildingIndex < 0 || buildingIndex >= Buildings.Count) return false;

        Footprint b = Buildings[buildingIndex];
        b.GetExtents(out float ex, out float ez);
        int x0 = Mathf.Max(0, Mathf.FloorToInt((b.cx - ex - maxDistance - MinX) / CellSize));
        int x1 = Mathf.Min(width - 1, Mathf.CeilToInt((b.cx + ex + maxDistance - MinX) / CellSize));
        int y0 = Mathf.Max(0, Mathf.FloorToInt((b.cz - ez - maxDistance - MinZ) / CellSize));
        int y1 = Mathf.Min(height - 1, Mathf.CeilToInt((b.cz + ez + maxDistance - MinZ) / CellSize));

        float best = maxDistance;
        int bestCell = -1;
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                int i = y * width + x;
                if (!road[i] || clearance[i] < minClearance) continue;

                float d = b.DistanceTo(MinX + x * CellSize, MinZ + y * CellSize);
                if (d < best)
                {
                    best = d;
                    bestCell = i;
                }
            }
        }

        if (bestCell < 0) return false;
        point = CellToWorld(bestCell, 0f);
        return true;
    }

    // ---------- Поиск маршрута ----------

    /// <summary>
    /// Строит маршрут по дорогам от from до to. Результат — ломаная в мировых координатах
    /// (высота берётся из from). Возвращает false, если пути нет.
    /// </summary>
    public bool TryFindPath(Vector3 from, Vector3 to, List<Vector3> result, float simplifyTolerance)
    {
        result.Clear();
        if (!IsValid) return false;

        if (!TryFindNearestRoadCell(from.x, from.z, 80f, 0f, out int start)) return false;
        if (!TryFindNearestRoadCell(to.x, to.z, 80f, 0f, out int goal)) return false;

        if (!RunAStar(start, goal)) return false;

        // Восстанавливаем путь от цели к старту.
        List<Vector2> cells = new List<Vector2>();
        for (int i = goal; i != -1; i = parent[i])
        {
            Vector3 w = CellToWorld(i, 0f);
            cells.Add(new Vector2(w.x, w.z));
        }
        cells.Reverse();

        List<Vector2> simple = Simplify(cells, Mathf.Max(0.05f, simplifyTolerance));

        result.Add(from);
        for (int i = 0; i < simple.Count; i++)
        {
            Vector2 p = simple[i];
            // Пропускаем точки, совпадающие с положением машины.
            if (i == 0 && (p.x - from.x) * (p.x - from.x) + (p.y - from.z) * (p.y - from.z) < 1f) continue;
            result.Add(new Vector3(p.x, from.y, p.y));
        }

        Vector2 last = simple[simple.Count - 1];
        float tail = (last.x - to.x) * (last.x - to.x) + (last.y - to.z) * (last.y - to.z);
        if (tail > 0.04f)
        {
            result.Add(new Vector3(to.x, from.y, to.z));
        }

        return true;
    }

    private bool RunAStar(int start, int goal)
    {
        const float Diag = 1.4142135f;
        visitStamp++;
        heapCount = 0;

        int goalY = goal / width;
        int goalX = goal - goalY * width;

        gCost[start] = 0f;
        parent[start] = -1;
        visited[start] = visitStamp;
        HeapPush(start, 0f);

        // closed-флаг кодируем отрицательным штампом
        while (heapCount > 0)
        {
            int cur = HeapPop(out float key);
            if (visited[cur] == -visitStamp) continue;   // уже обработана
            visited[cur] = -visitStamp;

            if (cur == goal) return true;

            int cy = cur / width;
            int cx = cur - cy * width;
            float curCost = gCost[cur];

            for (int d = 0; d < 8; d++)
            {
                int nx = cx + DirX[d];
                int ny = cy + DirY[d];
                if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;

                int ni = ny * width + nx;
                if (!road[ni] || visited[ni] == -visitStamp) continue;

                bool diagonal = d >= 4;
                if (diagonal && (!road[cy * width + nx] || !road[ny * width + cx])) continue;   // не режем углы

                float step = (diagonal ? Diag : 1f) * CellSize;
                float cost = curCost + step * (1f + EdgePenalty / (1f + clearance[ni]));

                if (visited[ni] != visitStamp || cost < gCost[ni])
                {
                    gCost[ni] = cost;
                    parent[ni] = cur;
                    visited[ni] = visitStamp;

                    int hx = Mathf.Abs(nx - goalX);
                    int hy = Mathf.Abs(ny - goalY);
                    float h = (Mathf.Max(hx, hy) + (Diag - 1f) * Mathf.Min(hx, hy)) * CellSize;
                    HeapPush(ni, cost + h * 1.2f);
                }
            }
        }

        return false;
    }

    private void HeapPush(int node, float key)
    {
        if (heapCount == heapNode.Length)
        {
            System.Array.Resize(ref heapNode, heapCount * 2);
            System.Array.Resize(ref heapKey, heapCount * 2);
        }

        int i = heapCount++;
        while (i > 0)
        {
            int p = (i - 1) >> 1;
            if (heapKey[p] <= key) break;
            heapNode[i] = heapNode[p];
            heapKey[i] = heapKey[p];
            i = p;
        }
        heapNode[i] = node;
        heapKey[i] = key;
    }

    private int HeapPop(out float key)
    {
        int top = heapNode[0];
        key = heapKey[0];
        heapCount--;

        if (heapCount > 0)
        {
            int node = heapNode[heapCount];
            float k = heapKey[heapCount];
            int i = 0;
            while (true)
            {
                int c = i * 2 + 1;
                if (c >= heapCount) break;
                if (c + 1 < heapCount && heapKey[c + 1] < heapKey[c]) c++;
                if (heapKey[c] >= k) break;
                heapNode[i] = heapNode[c];
                heapKey[i] = heapKey[c];
                i = c;
            }
            heapNode[i] = node;
            heapKey[i] = k;
        }

        return top;
    }

    // ---------- Упрощение ломаной (Рамер–Дуглас–Пекер) ----------

    private static List<Vector2> Simplify(List<Vector2> pts, float tolerance)
    {
        if (pts.Count <= 2) return new List<Vector2>(pts);

        bool[] keep = new bool[pts.Count];
        keep[0] = true;
        keep[pts.Count - 1] = true;

        Stack<int> stack = new Stack<int>();
        stack.Push(0);
        stack.Push(pts.Count - 1);

        while (stack.Count > 0)
        {
            int b = stack.Pop();
            int a = stack.Pop();

            float maxDist = 0f;
            int idx = -1;
            for (int i = a + 1; i < b; i++)
            {
                float d = DistanceToSegment(pts[i], pts[a], pts[b]);
                if (d > maxDist)
                {
                    maxDist = d;
                    idx = i;
                }
            }

            if (idx >= 0 && maxDist > tolerance)
            {
                keep[idx] = true;
                stack.Push(a);
                stack.Push(idx);
                stack.Push(idx);
                stack.Push(b);
            }
        }

        List<Vector2> result = new List<Vector2>();
        for (int i = 0; i < pts.Count; i++)
        {
            if (keep[i]) result.Add(pts[i]);
        }
        return result;
    }

    private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float len2 = ab.sqrMagnitude;
        if (len2 < 1e-8f) return (p - a).magnitude;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
        return (p - (a + ab * t)).magnitude;
    }
}
