using System.Collections.Generic;
using UnityEngine;

// Повесить на корень placedPrefab (2D). Отвечает за две вещи:
// 1) "Повороты" — не настоящее вращение, а переключение между вариантами:
//    у каждого варианта свой дочерний объект со своим SpriteRenderer и Collider2D,
//    включается только один.
// 2) Примагничивание — какие объекты могут вставать на этот объект или рядом с ним
//    (и когда держишь его в руках, прилипает ли он к другим). Всё настраивается по объектам.
//    Размеры для примагничивания берутся из КОЛЛАЙДЕРОВ включённого варианта.
public class PlaceableObject : MonoBehaviour
{
    [System.Flags]
    public enum SnapSides
    {
        None = 0,
        Left = 1,
        Right = 2,
        Up = 4,
        Down = 8,
        All = 15
    }

    [System.Serializable]
    public class Variant
    {
        [Tooltip("Дочерний объект с SpriteRenderer и Collider2D. Включается, когда выбран этот вариант")]
        public GameObject root;
        [Tooltip("Необязательно: точка, куда встанет pivot объекта, поставленного СВЕРХУ. Если пусто — центр коллайдера")]
        public Transform topSnapPoint;
    }

    [Header("Повороты (переключение вариантов)")]
    [Tooltip("Один вариант на каждое положение (например, 4: вверх/вправо/вниз/влево). Если пусто или 1 — поворачивать нечем")]
    public Variant[] variants;

    [Header("Когда этот объект в руках (призрак)")]
    [Tooltip("Магнитится ли он к другим объектам при установке")]
    public bool snapsToOtherObjects = false;

    [Header("Когда к этому объекту магнитятся другие")]
    [Tooltip("Можно ставить другие объекты СВЕРХУ")]
    public bool acceptsTopSnap = false;
    [Tooltip("Если игрок ближе этого расстояния до коллайдера объекта, призрак примагничивается к его ВЕРХУ")]
    public float topSnapDistance = 0.8f;
    [Tooltip("Можно ставить другие объекты РЯДОМ, по бокам")]
    public bool acceptsSideSnap = false;
    [Tooltip("Если игрок дальше topSnapDistance, но ближе этого расстояния, призрак примагничивается к БОКУ")]
    public float sideSnapDistance = 2f;
    [Tooltip("С каких сторон можно ставить рядом")]
    public SnapSides sideSnapSides = SnapSides.All;
    [Tooltip("Зазор между коллайдерами при установке сбоку")]
    public float sideGap = 0f;

    [Header("Отрисовка при стаке")]
    [Tooltip("На сколько поднимается Order in Layer за каждый уровень стака, чтобы верхний объект рисовался поверх нижнего")]
    public int stackSortingStep = 10;

    // Все активные поставленные объекты — по этому списку призрак ищет, к чему примагнититься.
    // Призрак из этого списка выпадает сам: ItemHolder отключает на нём скрипты.
    public static readonly List<PlaceableObject> Active = new List<PlaceableObject>();

    public int VariantIndex { get; private set; }
    public int VariantCount => variants != null ? variants.Length : 0;
    public int StackLevel { get; private set; }

    // Форма коллайдера в его локальных координатах. Считаем границы сами, а не через
    // Collider2D.bounds: у выключенного коллайдера (призрак) bounds пустой, а у включённого
    // отстаёт от transform до синхронизации физики.
    private struct Shape
    {
        public Transform transform;
        public Vector2[] points;     // null — тип коллайдера не поддержан, см. fallback
        public Collider2D fallback;  // например CompositeCollider2D
    }

    private bool warnedMissingTopPoint;
    private SpriteRenderer[] allRenderers;
    private int[] baseSortingOrders;
    private SpriteRenderer[][] variantRenderers;
    private Shape[] allShapes;
    private Shape[][] variantShapes;

    void Awake()
    {
        allRenderers = GetComponentsInChildren<SpriteRenderer>(true);
        baseSortingOrders = new int[allRenderers.Length];
        for (int i = 0; i < allRenderers.Length; i++)
            baseSortingOrders[i] = allRenderers[i].sortingOrder;

        allShapes = BuildShapes(GetComponentsInChildren<Collider2D>(true));

        variantRenderers = new SpriteRenderer[VariantCount][];
        variantShapes = new Shape[VariantCount][];

        for (int i = 0; i < VariantCount; i++)
        {
            GameObject root = variants[i].root;

            variantRenderers[i] = root != null
                ? root.GetComponentsInChildren<SpriteRenderer>(true)
                : new SpriteRenderer[0];

            variantShapes[i] = root != null
                ? BuildShapes(root.GetComponentsInChildren<Collider2D>(true))
                : new Shape[0];
        }

        for (int i = 0; i < VariantCount; i++)
        {
            Transform point = variants[i].topSnapPoint;
            if (point != null && !point.IsChildOf(transform))
            {
                Debug.LogWarning($"[PlaceableObject] У {name} Top Snap Point варианта {i} не лежит внутри этого объекта " +
                                 "— в созданной копии он может указывать не туда. Сделай точку дочерней объекта внутри префаба.", this);
            }
        }

        SetVariant(0);
    }

    void OnEnable()
    {
        if (!Active.Contains(this))
            Active.Add(this);
    }

    void OnDisable()
    {
        Active.Remove(this);
    }

    private static Shape[] BuildShapes(Collider2D[] colliders)
    {
        Shape[] shapes = new Shape[colliders.Length];

        for (int i = 0; i < colliders.Length; i++)
        {
            Collider2D col = colliders[i];
            Vector2 o = col.offset;
            Shape shape = new Shape { transform = col.transform };

            if (col is BoxCollider2D box)
            {
                shape.points = RectPoints(o, box.size * 0.5f);
            }
            else if (col is CapsuleCollider2D capsule)
            {
                shape.points = RectPoints(o, capsule.size * 0.5f);
            }
            else if (col is CircleCollider2D circle)
            {
                float r = circle.radius;
                shape.points = new[]
                {
                    o + new Vector2(r, 0f), o + new Vector2(-r, 0f),
                    o + new Vector2(0f, r), o + new Vector2(0f, -r)
                };
            }
            else if (col is PolygonCollider2D polygon)
            {
                List<Vector2> list = new List<Vector2>();
                for (int p = 0; p < polygon.pathCount; p++)
                {
                    foreach (Vector2 point in polygon.GetPath(p))
                        list.Add(point + o);
                }
                shape.points = list.ToArray();
            }
            else if (col is EdgeCollider2D edge)
            {
                Vector2[] pts = edge.points;
                shape.points = new Vector2[pts.Length];
                for (int p = 0; p < pts.Length; p++)
                    shape.points[p] = pts[p] + o;
            }
            else
            {
                shape.fallback = col;
            }

            shapes[i] = shape;
        }

        return shapes;
    }

    private static Vector2[] RectPoints(Vector2 offset, Vector2 half)
    {
        return new[]
        {
            offset + new Vector2(-half.x, -half.y),
            offset + new Vector2(half.x, -half.y),
            offset + new Vector2(half.x, half.y),
            offset + new Vector2(-half.x, half.y)
        };
    }

    // Включает один вариант (спрайт + коллайдер), остальные выключает.
    // Индекс зациклен: -1 даст последний вариант, VariantCount даст первый.
    public void SetVariant(int index)
    {
        int count = VariantCount;
        if (count == 0) return;

        index = ((index % count) + count) % count;

        for (int i = 0; i < count; i++)
        {
            if (variants[i].root != null)
                variants[i].root.SetActive(i == index);
        }

        VariantIndex = index;
    }

    // Границы текущего (включённого) варианта по его КОЛЛАЙДЕРАМ.
    // Если коллайдеров нет совсем, берём спрайты, чтобы ничего не ломалось.
    public Bounds GetBounds()
    {
        Shape[] shapes = (VariantCount > 0) ? variantShapes[VariantIndex] : allShapes;

        bool found = false;
        Bounds bounds = new Bounds(transform.position, Vector3.zero);

        foreach (Shape shape in shapes)
        {
            if (shape.points != null)
            {
                foreach (Vector2 point in shape.points)
                {
                    Vector3 world = shape.transform.TransformPoint(point);

                    if (!found) { bounds = new Bounds(world, Vector3.zero); found = true; }
                    else bounds.Encapsulate(world);
                }
            }
            else if (shape.fallback != null && shape.fallback.enabled)
            {
                Bounds fb = shape.fallback.bounds;
                if (fb.size == Vector3.zero) continue;

                if (!found) { bounds = fb; found = true; }
                else bounds.Encapsulate(fb);
            }
        }

        return found ? bounds : GetSpriteBounds();
    }

    private Bounds GetSpriteBounds()
    {
        SpriteRenderer[] renderers = (VariantCount > 0) ? variantRenderers[VariantIndex] : allRenderers;

        bool found = false;
        Bounds bounds = new Bounds(transform.position, Vector3.zero);

        foreach (SpriteRenderer sr in renderers)
        {
            if (sr == null || !sr.enabled || !sr.gameObject.activeInHierarchy) continue;

            if (!found) { bounds = sr.bounds; found = true; }
            else bounds.Encapsulate(sr.bounds);
        }

        return bounds;
    }

    // Куда встанет pivot объекта, поставленного сверху
    public Vector3 GetTopSnapPosition()
    {
        if (VariantCount > 0 && variants[VariantIndex].topSnapPoint != null)
            return variants[VariantIndex].topSnapPoint.position;

        if (!warnedMissingTopPoint)
        {
            warnedMissingTopPoint = true;
            Debug.LogWarning($"[PlaceableObject] У {name} (вариант {VariantIndex}, всего вариантов: {VariantCount}) " +
                             "не задан Top Snap Point — верхний объект встаёт в центр коллайдера.", this);
        }

        return GetBounds().center;
    }

    // Поднимает Order in Layer всех спрайтов на level * stackSortingStep,
    // чтобы объект, стоящий сверху, рисовался поверх нижнего
    public void ApplyStackLevel(int level)
    {
        StackLevel = level;

        for (int i = 0; i < allRenderers.Length; i++)
            allRenderers[i].sortingOrder = baseSortingOrders[i] + level * stackSortingStep;
    }

    // Выдели объект в Hierarchy (в том числе во время игры): точки верха рисуются шариками
    // (зелёный — у включённого сейчас варианта), голубая рамка — границы по коллайдерам
    void OnDrawGizmosSelected()
    {
        if (variants == null) return;

        for (int i = 0; i < variants.Length; i++)
        {
            Transform point = variants[i].topSnapPoint;
            if (point == null) continue;

            Gizmos.color = (Application.isPlaying && i == VariantIndex) ? Color.green : Color.yellow;
            Gizmos.DrawSphere(point.position, 0.08f);
        }

        if (Application.isPlaying && allShapes != null)
        {
            Bounds bounds = GetBounds();
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(bounds.center, bounds.size);
        }
    }
}
