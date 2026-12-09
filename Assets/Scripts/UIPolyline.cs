using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Ломаная линия для UI (маршрут на карте). Точки задаются в локальных координатах RectTransform.
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
public class UIPolyline : MaskableGraphic
{
    [SerializeField] private float lineWidth = 4f;
    [SerializeField] private int joinSegments = 8;

    private readonly List<Vector2> points = new List<Vector2>();

    public float LineWidth
    {
        get => lineWidth;
        set
        {
            if (!Mathf.Approximately(lineWidth, value))
            {
                lineWidth = value;
                SetVerticesDirty();
            }
        }
    }

    public void SetPoints(List<Vector2> newPoints)
    {
        points.Clear();
        if (newPoints != null)
        {
            points.AddRange(newPoints);
        }
        SetVerticesDirty();
    }

    protected override void Awake()
    {
        base.Awake();
        raycastTarget = false;
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (points.Count < 2)
        {
            return;
        }

        float half = lineWidth * 0.5f;
        Color32 col = color;

        for (int i = 0; i < points.Count - 1; i++)
        {
            Vector2 a = points[i];
            Vector2 b = points[i + 1];
            Vector2 dir = b - a;
            if (dir.sqrMagnitude < 1e-6f)
            {
                continue;
            }

            dir.Normalize();
            Vector2 n = new Vector2(-dir.y, dir.x) * half;

            int v = vh.currentVertCount;
            vh.AddVert(a - n, col, Vector2.zero);
            vh.AddVert(a + n, col, Vector2.zero);
            vh.AddVert(b + n, col, Vector2.zero);
            vh.AddVert(b - n, col, Vector2.zero);
            vh.AddTriangle(v, v + 1, v + 2);
            vh.AddTriangle(v, v + 2, v + 3);
        }

        // Круглые стыки и концы — без щелей на поворотах.
        int segs = Mathf.Max(4, joinSegments);
        for (int i = 0; i < points.Count; i++)
        {
            int center = vh.currentVertCount;
            vh.AddVert(points[i], col, Vector2.zero);
            for (int s = 0; s < segs; s++)
            {
                float ang = s * Mathf.PI * 2f / segs;
                vh.AddVert(points[i] + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * half, col, Vector2.zero);
            }
            for (int s = 0; s < segs; s++)
            {
                vh.AddTriangle(center, center + 1 + s, center + 1 + (s + 1) % segs);
            }
        }
    }
}
