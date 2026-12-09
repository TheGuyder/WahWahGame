using System.Collections.Generic;
using UnityEngine;

// Повесить на корень placedPrefab (2D). Отвечает за:
// 1) "Повороты" — не настоящее вращение, а переключение между вариантами:
//    у каждого варианта свой дочерний объект со своим SpriteRenderer и Collider2D,
//    включается только один.
// 2) Примагничивание — какие объекты могут вставать на этот объект или рядом с ним.
// 3) Отрисовку стака — объект, который стоит выше, всегда рисуется поверх нижнего.
//
// Как считается геометрия (это главное):
//   * по точкам коллайдеров текущего варианта считается ПРИЖАТЫЙ прямоугольник
//     (axis — вдоль бревна, perp — поперёк, всегда "вверх" по экрану);
//   * вдоль этих осей восстанавливаются ОПОРНЫЕ ЛИНИИ — крайние точки, реально
//     существующие в контуре бревна. Для наклонного бревна это даёт честный
//     "торец", а не угол пустого прямоугольника.
//   * благодаря этому сосед ставится вплотную, даже если спрайт наклонён.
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

    // Как ставить соседа, который лежит В ТОМ ЖЕ направлении (оба бревна вертикальные или оба горизонтальные)
    public enum SideMode
    {
        // Ряд получается ровным по высоте: сосед ставится на том же Y, сдвиг только по экрану X.
        // Брёвна при этом слегка перекрываются (см. Same Column Overlap) — так выглядит поленница.
        SameHeight = 0,
        // Сосед прижимается к бревну по перпендикуляру: касается краем, но из-за наклона спрайта
        // уходит чуть по диагонали.
        Flush = 1
    }

    [System.Serializable]
    public class Variant
    {
        [Tooltip("Дочерний объект с SpriteRenderer и Collider2D. Включается, когда выбран этот вариант")]
        public GameObject root;

        [Tooltip("Необязательно: точка, в которую встаёт НИЗ объекта, поставленного сверху ('верх' бревна). " +
                 "Пусто — считается от прижатого прямоугольника по коллайдеру")]
        public Transform topSnapPoint;

        [Tooltip("Необязательно: точка самого объекта, которая ложится на верх нижнего объекта ('низ' бревна). " +
                 "Пусто — считается от прижатого прямоугольника по коллайдеру")]
        public Transform bottomSnapPoint;
    }

    [Header("Магнит (общая ручка)")]
    [Range(0.2f, 3f)]
    [Tooltip("Насколько далеко бревно 'чувствует' соседей: расстояние примагничивания умножается на это число. " +
             "1 — как задано выше, 0.5 — магнитит только вплотную, 2 — цепляет за версту")]
    public float snapRangeScale = 1f;

    [Header("Повороты (переключение вариантов)")]
    [Tooltip("Один вариант на каждое положение (например 2: вертикальное и горизонтальное бревно). " +
             "Если пусто или 1 — поворачивать нечем")]
    public Variant[] variants;

    [Header("Когда этот объект в руках (призрак)")]
    [Tooltip("Магнитится ли он к другим объектам при установке")]
    public bool snapsToOtherObjects = false;

    [Header("Можно ставить другие объекты СВЕРХУ")]
    public bool acceptsTopSnap = false;
    [Tooltip("Если игрок ближе этого расстояния до следа объекта на земле — к его верху можно примагнититься. " +
             "Больше = проще зацепиться за верх, меньше = надо подойти вплотную")]
    public float topSnapDistance = 3f;
    [Tooltip("Зазор между верхним и нижним бревном по вертикали. 0 = впритык, " +
             "минус = верхнее чуть утоплено, плюс = верхнее висит чуть выше. " +
             "Главная ручка, если бревно 'цепляется по диагонали'")]
    public float topVerticalGap = 0f;
    [Tooltip("Сдвиг верхнего бревна вбок относительно нижнего. 0 = ровно по центру низа")]
    public Vector2 topSideOffset = Vector2.zero;
    [Range(0f, 0.95f)]
    [Tooltip("Насколько верхний объект \"утапливается\" в нижний. 0 — ровно впритык (края соприкасаются), " +
             "0.5 — верхний входит в нижний на пол-толщины (так брёвна лежат в поленнице)")]
    public float topOverlap = 0.5f;

    [Header("Можно ставить другие объекты РЯДОМ")]
    public bool acceptsSideSnap = false;
    [Tooltip("Если игрок ближе этого расстояния до следа объекта на земле — рядом с ним можно примагнититься")]
    public float sideSnapDistance = 2.5f;
    [Tooltip("С каких сторон можно ставить рядом. Up/Down — поперёк бревна (выше/ниже на экране) " +
             "и у торцов, Left/Right — с торцов бревна")]
    public SnapSides sideSnapSides = SnapSides.All;
    [Tooltip("Зазор между краями при установке сбоку (0 — вплотную)")]
    public float sideGap = 0.02f;

    [Header("Рядом: как совмещать соседа с этим объектом")]
    [Tooltip("Объекты считаются 'одинаковыми', если угол между их вариантами меньше этого (градусы). " +
             "Для одинаковых объектов сосед кладётся на ТОМ ЖЕ уровне поперёк: низ в низ, верх в верх, " +
             "поэтому вертикальное бревно к вертикальному встаёт ровно, без диагонали")]
    public float sameDirectionAngle = 25f;
    [Tooltip("Как ставить соседа того же направления: ровным рядом по высоте или впритык по перпендикуляру")]
    public SideMode sameColumnMode = SideMode.SameHeight;
    [Range(0f, 0.9f)]
    [Tooltip("Насколько соседи в ровном ряду перекрываются по экрану X. 0 — только касаются углами " +
             "(между ними будет клин из-за наклона спрайта), 0.15 — аккуратный ряд")]
    public float sameColumnOverlap = 0.15f;
    [Range(0f, 1f)]
    [Tooltip("Сдвиг вдоль бревна для соседа того же направления в режиме 'Впритык'")]
    public float sideShiftSame = 0f;
    [Range(0f, 1f)]
    [Tooltip("Сдвиг вдоль объекта для соседа, который лежит ПОПЕРЁК (вертикальное бревно к горизонтальному " +
             "и наоборот). 0.5 — сосед сдвинут на пол-длины")]
    public float sideShiftCross = 0.5f;
    [Range(0f, 1f)]
    [Tooltip("Насколько сосед может выйти за торцы объекта. 0 — не выходит вовсе")]
    public float sideOverhang = 0f;

    [Header("Отрисовка стака")]
    [Tooltip("На сколько поднимается sortingOrder за каждый уровень стака. " +
             "Автоматически не меньше 100 * толщина объекта, поэтому маленькое значение не ломает слои")]
    public int stackSortingStep = 100;

    // Все активные поставленные объекты — по этому списку призрак ищет, к чему примагнититься.
    // Призрак из этого списка выпадает сам: ItemHolder отключает на нём скрипты.
    public static readonly List<PlaceableObject> Active = new List<PlaceableObject>();

    // Все живые объекты (включая те, что не принимают примагничивание) — нужны, чтобы понять,
    // занято ли место сверху. Хранится отдельно от Active, чтобы не зависеть от настроек.
    private static readonly List<PlaceableObject> all = new List<PlaceableObject>();

    // Стоит ли на этом объекте что-то сверху. Если стоит — новый объект к его верху
    // больше не магнитится (иначе третье бревно пытается влезть на первое и ломает стак).
    public bool HasStackedAbove
    {
        get
        {
            for (int i = 0; i < all.Count; i++)
            {
                PlaceableObject p = all[i];
                if (p != null && p != this && p.StackBelow == this && p.isActiveAndEnabled)
                    return true;
            }
            return false;
        }
    }

    // Объект, на котором стоит этот (может быть null). Нужен и другим скриптам.
    public PlaceableObject Below => StackBelow;

    // Самый верхний объект колонны, в которой стоит этот (если сверху никого — это он сам).
    // Нужно, чтобы можно было целиться в любое бревно поленницы, а ставилось оно на самый верх.
    public PlaceableObject TopOfColumn
    {
        get
        {
            PlaceableObject cur = this;
            int guard = 0;
            while (guard++ < 64)
            {
                PlaceableObject next = cur.FirstStackedAbove();
                if (next == null) break;
                cur = next;
            }
            return cur;
        }
    }

    private PlaceableObject FirstStackedAbove()
    {
        for (int i = 0; i < all.Count; i++)
        {
            PlaceableObject p = all[i];
            if (p != null && p != this && p.StackBelow == this && p.isActiveAndEnabled)
                return p;
        }
        return null;
    }

    public int VariantIndex { get; private set; }
    public int VariantCount => variants != null ? variants.Length : 0;
    public int StackLevel { get; private set; }
    // Объект, на который этот поставлен (для сортировки: вся колонна выравнивается по нижнему)
    public PlaceableObject StackBelow { get; private set; }

    // Прижатый прямоугольник объекта в мировых координатах:
    // center — центр, axis — вдоль длинной стороны (вдоль бревна),
    // perp — поперёк, всегда направлена "вверх" по экрану (perp.y >= 0),
    // length/thickness — размеры вдоль этих осей.
    public struct Footprint
    {
        public bool valid;
        public Vector2 center;
        public Vector2 axis;
        public Vector2 perp;
        public float length;
        public float thickness;
    }

    // Форма коллайдера в его локальных координатах. Считаем границы сами, а не через
    // Collider2D.bounds: у выключенного коллайдера (призрак) bounds пустой, а у включённого
    // отстаёт от transform до синхронизации физики.
    private struct Shape
    {
        public Transform transform;
        public Vector2[] points;     // null — тип коллайдера не поддержан, см. fallback
        public Collider2D fallback;  // например CompositeCollider2D
    }

    private SpriteRenderer[] allRenderers;
    private int[] rendererOffsets;
    private Shape[] allShapes;
    private Shape[][] variantShapes;

    private float lastSortY = float.NaN;
    private int lastSortLevel = -1;

    private Footprint cachedFootprint;
    private int footprintCachedVariant = -1;
    private bool footprintCached;
    private Vector3 footprintCachedAt;

    private float variantAngle;
    private bool variantAngleCached;

    void Awake()
    {
        // Сортировкой этого объекта управляет PlaceableObject целиком (у него может быть
        // несколько спрайтов: несколько вариантов, тени и т.п.). YSortable на детях выключаем,
        // иначе он будет драться с нами за sortingOrder.
        foreach (YSortable ys in GetComponentsInChildren<YSortable>(true))
            ys.enabled = false;

        CacheRenderers();

        allShapes = BuildShapes(GetComponentsInChildren<Collider2D>(true));

        variantShapes = new Shape[VariantCount][];
        for (int i = 0; i < VariantCount; i++)
        {
            GameObject root = variants[i].root;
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

    // ------------------------------------------------------------------ проверка настроек

    // Показывает в консоли Unity, какие настройки магнита реально действуют.
    // Вызывается из инспектора (шестерёнка -> Show Snap Settings) и из ItemHolder.ShowCurrentSnapSettings().
    public void LogSnapSettings()
    {
        Footprint f = GetFootprint();

        Debug.Log($"[Магнит] {name}\n" +
                  $"  вариант: {VariantIndex}, угол рисунка {VariantAngle:0.#}°, направление {SpriteDirection}\n" +
                  $"  геометрия (активный вид): длина {f.length:0.###}, толщина {f.thickness:0.###}, " +
                  $"половина ширины по экрану {ScreenWidth(f) * 0.5f:0.###}\n" +
                  $"  ДАЛЬНОСТЬ: Top Snap Distance {topSnapDistance:0.##} x Snap Range Scale {snapRangeScale:0.##} " +
                  $"= {TopSnapRange:0.##};  Side Snap Distance {sideSnapDistance:0.##} x {snapRangeScale:0.##} = {SideSnapRange:0.##}\n" +
                  $"  ВЕРХ: Top Overlap {topOverlap:0.##} (подсадка {topOverlap * f.thickness:0.###}), " +
                  $"Top Vertical Gap {topVerticalGap:0.###}, Top Side Offset {topSideOffset}\n" +
                  $"  РЯДОМ: Side Gap {sideGap:0.###}, Same Column Overlap {sameColumnOverlap:0.##}, " +
                  $"Side Shift (Same) {sideShiftSame:0.##}, Side Shift (Cross) {sideShiftCross:0.##}\n" +
                  $"  выбор верх/рядом: Side Select Margin в ItemHolder (по умолчанию 0.15)");
    }

    private void CacheRenderers()
    {
        allRenderers = GetComponentsInChildren<SpriteRenderer>(true);
        rendererOffsets = new int[allRenderers.Length];

        int min = int.MaxValue;
        for (int i = 0; i < allRenderers.Length; i++)
            if (allRenderers[i] != null) min = Mathf.Min(min, allRenderers[i].sortingOrder);
        if (min == int.MaxValue) min = 0;

        // Сохраняем взаимный порядок нескольких спрайтов внутри префаба (например тень под стволом)
        for (int i = 0; i < allRenderers.Length; i++)
            rendererOffsets[i] = allRenderers[i] != null ? allRenderers[i].sortingOrder - min : 0;
    }

    void OnEnable()
    {
        if (!Active.Contains(this))
            Active.Add(this);
        if (!all.Contains(this))
            all.Add(this);
        RefreshSorting();
    }

    void OnDisable()
    {
        Active.Remove(this);
        all.Remove(this);
    }

    void OnDestroy()
    {
        Active.Remove(this);
        all.Remove(this);
    }

    private static Shape[] BuildShapes(Collider2D[] colliders)
    {
        List<Shape> shapes = new List<Shape>();

        for (int i = 0; i < colliders.Length; i++)
        {
            Collider2D col = colliders[i];
            if (col == null) continue;

            // ВАЖНО: у log4 в префабе два вида — вертикальный (var1) и горизонтальный (var2),
            // и они лежат друг на друге в одной точке. Если считать по коллайдерам ВЫКЛЮЧЕННОГО
            // вида, далеко идущее горизонтальное бревно 'приклеивает' к себе невидимую геометрию.
            // Поэтому в расчёт идут только включённые коллайдеры активного вида.
            if (!col.enabled || !col.gameObject.activeInHierarchy) continue;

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

            shapes.Add(shape);
        }

        return shapes.ToArray();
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
        footprintCached = false;
        footprintCachedVariant = -1;
        variantAngleCached = false;
    }

    // ------------------------------------------------------------------ геометрия

    private Shape[] GetActiveShapes()
    {
        if (variantShapes != null && VariantCount > 0) return variantShapes[VariantIndex];
        return allShapes;
    }

    private static void CollectWorldPoints(Shape[] shapes, List<Vector2> into)
    {
        if (shapes == null) return;

        foreach (Shape shape in shapes)
        {
            if (shape.points != null)
            {
                for (int i = 0; i < shape.points.Length; i++)
                {
                    Vector3 world = shape.transform.TransformPoint(shape.points[i]);
                    into.Add(new Vector2(world.x, world.y));
                }
            }
            else if (shape.fallback != null)
            {
                Bounds fb = shape.fallback.bounds;
                if (fb.size == Vector3.zero) continue;

                into.Add(new Vector2(fb.min.x, fb.min.y));
                into.Add(new Vector2(fb.max.x, fb.min.y));
                into.Add(new Vector2(fb.max.x, fb.max.y));
                into.Add(new Vector2(fb.min.x, fb.max.y));
            }
        }
    }

    // Прижатый (повёрнутый вдоль объекта) прямоугольник по точкам коллайдеров.
    // Это ключ к тому, чтобы бревно вставало вплотную: наклонный спрайт больше не
    // превращается в огромный прямоугольник по осям X/Y.
    public Footprint GetFootprint()
    {
        // Кеш сбрасывается, если объект сдвинулся: иначе у движущегося призрака
        // геометрия осталась бы от прошлого кадра и примагничивание "уезжало"
        // Кеш зависит ещё и от варианта: у префаба log4 два вида (вертикальный и горизонтальный),
        // и при повороте геометрия меняется на противоположную (длина <-> толщина)
        if (!footprintCached || footprintCachedAt != transform.position || footprintCachedVariant != VariantIndex)
        {
            cachedFootprint = ComputeFootprint(GetActiveShapes());
            footprintCachedVariant = VariantIndex;
            footprintCached = true;
            footprintCachedAt = transform.position;
        }
        return cachedFootprint;
    }

    private Footprint ComputeFootprint(Shape[] shapes)
    {
        Footprint fp = new Footprint();

        List<Vector2> pts = new List<Vector2>(128);
        CollectWorldPoints(shapes, pts);

        if (pts.Count < 3)
        {
            // Коллайдеров нет — работаем по спрайту (по осям, но хотя бы что-то)
            Bounds b = GetSpriteBounds();
            fp.valid = false;
            fp.center = b.center;
            fp.axis = Vector2.right;
            fp.perp = Vector2.up;
            fp.length = b.size.x;
            fp.thickness = b.size.y;
            return fp;
        }

        Vector2 mean = Vector2.zero;
        for (int i = 0; i < pts.Count; i++) mean += pts[i];
        mean /= pts.Count;

        // Главная ось облака точек (PCA): для бревна это его длина
        float sxx = 0f, syy = 0f, sxy = 0f;
        for (int i = 0; i < pts.Count; i++)
        {
            Vector2 d = pts[i] - mean;
            sxx += d.x * d.x;
            syy += d.y * d.y;
            sxy += d.x * d.y;
        }

        float theta = 0.5f * Mathf.Atan2(2f * sxy, sxx - syy);
        Vector2 axis = new Vector2(Mathf.Cos(theta), Mathf.Sin(theta));
        Vector2 perp = new Vector2(-axis.y, axis.x);

        float minA = float.MaxValue, maxA = float.MinValue;
        float minP = float.MaxValue, maxP = float.MinValue;

        for (int i = 0; i < pts.Count; i++)
        {
            Vector2 d = pts[i] - mean;
            float a = Vector2.Dot(d, axis);
            float p = Vector2.Dot(d, perp);
            if (a < minA) minA = a;
            if (a > maxA) maxA = a;
            if (p < minP) minP = p;
            if (p > maxP) maxP = p;
        }

        fp.valid = true;
        fp.center = mean + axis * ((minA + maxA) * 0.5f) + perp * ((minP + maxP) * 0.5f);
        fp.length = maxA - minA;
        fp.thickness = maxP - minP;

        // Нормаль всегда смотрит "вверх" по экрану: так верх/низ объекта однозначны
        if (perp.y < 0f)
        {
            perp = -perp;
            fp.center = mean + axis * ((minA + maxA) * 0.5f) - perp * ((minP + maxP) * 0.5f);
        }

        fp.axis = axis;
        fp.perp = perp;
        return fp;
    }

    // Границы по коллайдерам текущего варианта (нужны только для отладочной отрисовки)
    public Bounds GetBounds()
    {
        Shape[] shapes = GetActiveShapes();

        bool found = false;
        Bounds bounds = new Bounds(transform.position, Vector3.zero);

        if (shapes != null)
        {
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
        }

        return found ? bounds : GetSpriteBounds();
    }

    private Bounds GetSpriteBounds()
    {
        bool found = false;
        Bounds bounds = new Bounds(transform.position, Vector3.zero);

        if (allRenderers == null) return bounds;

        foreach (SpriteRenderer sr in allRenderers)
        {
            if (sr == null || !sr.enabled || !sr.gameObject.activeInHierarchy) continue;

            if (!found) { bounds = sr.bounds; found = true; }
            else bounds.Encapsulate(sr.bounds);
        }

        return bounds;
    }

    // Точка "верха": в неё встанет низ объекта, поставленного сверху
    public Vector3 GetTopPoint()
    {
        Variant v = CurrentVariant();
        if (v != null && v.topSnapPoint != null) return v.topSnapPoint.position;

        Footprint f = GetFootprint();
        Vector2 c = f.center + f.perp * (f.thickness * 0.5f);
        return new Vector3(c.x, c.y, transform.position.z);
    }

    // Точка "низа": именно она ляжет на верх нижнего объекта
    public Vector3 GetBottomPoint()
    {
        Variant v = CurrentVariant();
        if (v != null && v.bottomSnapPoint != null) return v.bottomSnapPoint.position;

        Footprint f = GetFootprint();
        Vector2 c = f.center - f.perp * (f.thickness * 0.5f);
        return new Vector3(c.x, c.y, transform.position.z);
    }

    public Variant CurrentVariant()
    {
        if (variants == null || variants.Length == 0) return null;
        int i = Mathf.Clamp(VariantIndex, 0, variants.Length - 1);
        return variants[i];
    }

    // ------------------------------------------------------------------ направление рисунка

    // Насколько бревно "нарисовано вдоль Y" (единичный вектор направления рисунка).
    // Нужно, чтобы понять: вертикальное бревно перед нами или горизонтальное.
    // Считается по ОСИ СПРАЙТА, поэтому работает даже если коллайдер сделан неточно.
    public Vector2 SpriteDirection
    {
        get
        {
            float a = VariantAngle * Mathf.Deg2Rad;
            return new Vector2(-Mathf.Sin(a), Mathf.Cos(a));
        }
    }

    // Угол поворота рисунка относительно вертикали: 0 — бревно нарисовано вертикально,
    // 90 — горизонтально. Берётся из спрайта, а если спрайта нет — из формы коллайдера.
    public float VariantAngle
    {
        get
        {
            if (!variantAngleCached)
            {
                variantAngle = ComputeVariantAngle();
                variantAngleCached = true;
            }
            return variantAngle;
        }
    }

    private float ComputeVariantAngle()
    {
        Variant v = CurrentVariant();
        Transform root = v != null && v.root != null ? v.root.transform : null;

        if (root != null)
        {
            SpriteRenderer sr = root.GetComponentInChildren<SpriteRenderer>(true);
            if (sr != null && sr.sprite != null)
            {
                Vector3 up = sr.transform.TransformDirection(Vector3.up);
                float a = Mathf.Atan2(-up.x, up.y);
                if (Mathf.Abs(a) > Mathf.PI * 0.5f) a -= Mathf.Sign(a) * Mathf.PI; // приводим к [-90, 90]
                return a * Mathf.Rad2Deg;
            }
        }

        Footprint f = GetFootprint();
        return -Mathf.Atan2(f.axis.x, f.axis.y) * Mathf.Rad2Deg;
    }

    // Лежит ли объект "в том же направлении", что и другой (с учётом допуска)
    // Итоговый sortingOrder, который получит объект на этом уровне стака
    public int SortingOrderForLevel(int level)
    {
        int step = stackSortingStep;
        int thicknessStep = Mathf.CeilToInt(GetFootprint().thickness * 100f);
        if (thicknessStep > step) step = thicknessStep;

        return YSortManager.OrderForY(GetColumnBaseY()) + level * step;
    }

    public bool SameDirectionAs(PlaceableObject other, float angleTolerance)
    {
        if (other == null) return false;
        return Mathf.Abs(Mathf.DeltaAngle(VariantAngle, other.VariantAngle)) <= angleTolerance;
    }

    // Ширина силуэта объекта по экрану X (нужна, чтобы ставить ровный ряд)
    public static float ScreenWidth(Footprint f)
    {
        Vector2 a = f.axis * (f.length * 0.5f);
        Vector2 n = f.perp * (f.thickness * 0.5f);

        float minX = float.MaxValue, maxX = float.MinValue;
        for (int i = 0; i < 4; i++)
        {
            Vector2 corner = f.center;
            if ((i & 1) == 0) corner += a; else corner -= a;
            if ((i & 2) == 0) corner += n; else corner -= n;

            if (corner.x < minX) minX = corner.x;
            if (corner.x > maxX) maxX = corner.x;
        }
        return maxX - minX;
    }

    // Габариты силуэта на экране (по осям X/Y), нужны чтобы понять, с какой стороны стоит игрок
    public static void ScreenBounds(Footprint f, out float minX, out float maxX, out float minY, out float maxY)
    {
        Vector2 a = f.axis * (f.length * 0.5f);
        Vector2 n = f.perp * (f.thickness * 0.5f);

        minX = float.MaxValue; maxX = float.MinValue;
        minY = float.MaxValue; maxY = float.MinValue;

        for (int i = 0; i < 4; i++)
        {
            Vector2 corner = f.center;
            corner += ((i & 1) == 0) ? a : -a;
            corner += ((i & 2) == 0) ? n : -n;

            if (corner.x < minX) minX = corner.x;
            if (corner.x > maxX) maxX = corner.x;
            if (corner.y < minY) minY = corner.y;
            if (corner.y > maxY) maxY = corner.y;
        }
    }

    // Расстояние от точки до "следа" объекта на земле (прижатый прямоугольник).
    // Считается БЕЗ учёта высоты стака: иначе до верхних брёвен поленницы было бы
    // не дотянуться, и выше двух-трёх брёвен строить бы не получилось.
    // --- дальность магнита (одна ручка Snap Range Scale умножает оба расстояния) ---
    public float TopSnapRange => Mathf.Max(0f, topSnapDistance * snapRangeScale);
    public float SideSnapRange => Mathf.Max(0f, sideSnapDistance * snapRangeScale);

    // "След" объекта на земле: центр прижатого прямоугольника.
    // По этой точке считается, дотягивается ли игрок до объекта — так до верха поленницы
    // можно дотянуться, стоя на земле.
    public Vector2 SnapPoint => GetFootprint().center;

    public float DistanceToFootprint(Vector2 point)
    {
        Footprint f = GetFootprint();
        Vector2 d = point - f.center;

        // Дальность считается ОТ ЦЕНТРА бревна, а не от края коллайдера:
        // так цифра в инспекторе ("Top/Side Snap Distance") означает понятное —
        // насколько близко надо подойти к самому бревну, и не зависит от формы коллайдера.
        float along = Mathf.Abs(Vector2.Dot(d, f.axis));
        float across = Mathf.Abs(Vector2.Dot(d, f.perp));

        // Половина длины по оси не учитывается: важно, насколько игрок отошёл ПОПЕРЁК бревна
        return Mathf.Sqrt(across * across + Mathf.Max(0f, along - f.length * 0.5f) * Mathf.Max(0f, along - f.length * 0.5f));
    }

    // Смещение центра прижатого прямоугольника от pivot объекта (мировые координаты)
    public Vector2 CenterOffset => GetFootprint().center - (Vector2)transform.position;

    // Смещение точки "низа" от pivot объекта (мировые координаты)
    public Vector2 BottomOffset => (Vector2)GetBottomPoint() - (Vector2)transform.position;

    // ------------------------------------------------------------------ стак и отрисовка

    public void SetStack(PlaceableObject below, int level)
    {
        StackBelow = below;
        StackLevel = level < 0 ? 0 : level;
        RefreshSorting();
    }

    public void ApplyStackLevel(int level)
    {
        StackLevel = level < 0 ? 0 : level;
        // У призрака компонент выключен — там сортировкой управляет ItemHolder
        if (isActiveAndEnabled) RefreshSorting();
    }

    // Объект считается частью той же колонны, если его НИЖНИЙ объект тот же самый.
    // Так стопка из нескольких брёвен, поставленных рядом, тоже считается одной конструкцией.
    private PlaceableObject ColumnBase
    {
        get
        {
            PlaceableObject b = StackBelow;
            return b != null ? b : this;
        }
    }

    // Сколько объектов в этой же колонне стоит на том же основании с уровнем не выше нашего.
    // Добавляется к сортировке, чтобы соседи в колонне не перекрывали друг друга случайно.
    private int SiblingRank()
    {
        PlaceableObject baseObj = ColumnBase;
        int rank = 0;

        for (int i = 0; i < all.Count; i++)
        {
            PlaceableObject p = all[i];
            if (p == null || p == this || !p.isActiveAndEnabled) continue;
            if (p.ColumnBase != baseObj) continue;
            if (p.StackLevel > StackLevel) continue;

            if (p.StackLevel < StackLevel || p.transform.position.x < transform.position.x)
                rank++;
        }

        return rank;
    }

    // Y самого нижнего объекта колонны: вся колонна сортируется по нему,
    // а уровень стака добавляет смещение сверху. Без этого верхнее бревно
    // уходило ЗА нижнее, потому что Y-сортировка считает "ниже по экрану = ближе к камере".
    private float GetColumnBaseY()
    {
        return ColumnBase.transform.position.y;
    }

    public void RefreshSorting()
    {
        if (allRenderers == null) return;

        // Шаг слоя не может быть меньше толщины объекта: Y-сортировка умножает Y на 100,
        // поэтому слишком маленький шаг (например 10) позволял верхнему бревну уйти под нижнее
        int step = stackSortingStep;
        int thicknessStep = Mathf.CeilToInt(GetFootprint().thickness * 100f);
        if (thicknessStep > step) step = thicknessStep;

        int order = YSortManager.OrderForY(GetColumnBaseY()) + StackLevel * step + SiblingRank();

        for (int i = 0; i < allRenderers.Length; i++)
        {
            if (allRenderers[i] == null) continue;
            allRenderers[i].sortingOrder = order + rendererOffsets[i];
        }

        lastSortY = transform.position.y;
        lastSortLevel = StackLevel;
    }

    void LateUpdate()
    {
        if (Mathf.Approximately(lastSortY, transform.position.y) && lastSortLevel == StackLevel) return;
        RefreshSorting();
    }

    // ------------------------------------------------------------------ gizmos

    void OnDrawGizmosSelected()
    {
        Shape[] shapes = allShapes;
        if (shapes == null)
        {
            // В режиме редактирования кэша ещё нет — считаем по коллайдерам включённого варианта
            List<Collider2D> cols = new List<Collider2D>();
            Variant v = CurrentVariant();
            if (v != null && v.root != null) cols.AddRange(v.root.GetComponentsInChildren<Collider2D>(true));
            else cols.AddRange(GetComponentsInChildren<Collider2D>(true));
            shapes = BuildShapes(cols.ToArray());
        }
        else
        {
            shapes = GetActiveShapes();
        }

        Footprint f = ComputeFootprint(shapes);
        if (!f.valid) return;

        Vector2 a = f.axis * (f.length * 0.5f);
        Vector2 n = f.perp * (f.thickness * 0.5f);

        // Голубая рамка — прижатый прямоугольник, который реально используется
        Gizmos.color = new Color(0.2f, 1f, 1f, 0.9f);
        Gizmos.DrawLine(f.center - a - n, f.center + a - n);
        Gizmos.DrawLine(f.center + a - n, f.center + a + n);
        Gizmos.DrawLine(f.center + a + n, f.center - a + n);
        Gizmos.DrawLine(f.center - a + n, f.center - a - n);

        // Сиреневая черта — нормаль ("верх" объекта)
        Gizmos.color = Color.magenta;
        Gizmos.DrawLine(f.center, f.center + f.perp * (f.thickness * 0.5f + 0.25f));

        // Зелёная точка — "верх", красная — "низ"
        Gizmos.color = Color.green;
        Gizmos.DrawSphere(f.center + f.perp * (f.thickness * 0.5f), 0.05f);
        Gizmos.color = Color.red;
        Gizmos.DrawSphere(f.center - f.perp * (f.thickness * 0.5f), 0.05f);

        // Ручные точки примагничивания из префаба (если заданы)
        if (variants != null)
        {
            for (int i = 0; i < variants.Length; i++)
            {
                Transform point = variants[i].topSnapPoint;
                if (point == null) continue;

                Gizmos.color = (Application.isPlaying && i == VariantIndex) ? Color.green : Color.yellow;
                Gizmos.DrawSphere(point.position, 0.06f);
            }
        }
    }
}
