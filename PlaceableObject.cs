using System.Collections.Generic;
using UnityEngine;

// Повесить на корень placedPrefab (2D). Отвечает за:
// 1) "Повороты" — не настоящее вращение, а переключение между вариантами:
//    у каждого варианта свой дочерний объект со своим SpriteRenderer и Collider2D,
//    включается только один.
// 2) Примагничивание — какие объекты могут вставать на этот объект или рядом с ним.
// 3) Отрисовку стака — объект, который стоит выше, всегда рисуется поверх нижнего.
//
// ВАЖНО (что было не так раньше):
//   * Размеры больше не берутся как "прямоугольник по осям X/Y". У бревна спрайт наклонён,
//     поэтому такой прямоугольник сильно больше самого бревна, и примагничивание
//     "улетало" на пол-бревна в сторону. Теперь считается ПРИЖАТЫЙ прямоугольник
//     (повёрнутый вдоль бревна) — по точкам коллайдеров.
//   * Стак теперь строится по цепочке "верх нижнего -> низ верхнего", и объект,
//     который уже занял место сверху, исключается из вариантов примагничивания.
//     Поэтому третье бревно встаёт на второе, а не пытается влезть на первое.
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

        [Tooltip("Необязательно: точка, в которую встаёт НИЗ объекта, поставленного сверху ('верх' бревна). " +
                 "Пусто — считается от прижатого прямоугольника по коллайдеру: центр + нормаль * половина толщины")]
        public Transform topSnapPoint;

        [Tooltip("Необязательно: точка самого объекта, которая ложится на верх нижнего объекта ('низ' бревна). " +
                 "Пусто — считается от прижатого прямоугольника: центр - нормаль * половина толщины")]
        public Transform bottomSnapPoint;
    }

    [Header("Повороты (переключение вариантов)")]
    [Tooltip("Один вариант на каждое положение (например, 2: вертикальное и горизонтальное бревно). " +
             "Если пусто или 1 — поворачивать нечем")]
    public Variant[] variants;

    [Header("Когда этот объект в руках (призрак)")]
    [Tooltip("Магнитится ли он к другим объектам при установке")]
    public bool snapsToOtherObjects = false;

    [Header("Можно ставить другие объекты СВЕРХУ")]
    public bool acceptsTopSnap = false;
    [Tooltip("Если игрок ближе этого расстояния до коллайдера объекта — к его верху можно примагнититься")]
    public float topSnapDistance = 1.2f;
    [Range(0f, 0.95f)]
    [Tooltip("Насколько верхний объект \"утапливается\" в нижний. 0 — ровно впритык (края соприкасаются), " +
             "0.5 — верхний входит в нижний на пол-толщины (так брёвна лежат в поленнице)")]
    public float topOverlap = 0.5f;

    [Header("Можно ставить другие объекты РЯДОМ")]
    public bool acceptsSideSnap = false;
    [Tooltip("Если игрок ближе этого расстояния до коллайдера объекта — рядом с ним можно примагнититься")]
    public float sideSnapDistance = 2.5f;
    [Tooltip("С каких сторон можно ставить рядом. Сторона определяется по нормали бревна: " +
             "Up/Down — поперёк 'выше/ниже' на экране, Left/Right — с торцов")]
    public SnapSides sideSnapSides = SnapSides.All;
    [Tooltip("Зазор между краями при установке сбоку (0 — вплотную)")]
    public float sideGap = 0.02f;
    [Range(0f, 1f)]
    [Tooltip("Насколько соседние брёвна сдвигаются вдоль своей длины (кладка 'в перевязку'). " +
             "0 — начинаются ровно друг над другом, 0.5 — со сдвигом на пол-длины")]
    public float sideShift = 0.5f;

    [Header("Отрисовка стака")]
    [Tooltip("На сколько поднимается sortingOrder за каждый уровень стака. " +
             "Должно быть больше 100 * толщина объекта: Y-сортировка умножает Y на 100, " +
             "поэтому маленький шаг (например 10) не спасает от того, что верхний уходит за нижний")]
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
    private bool footprintCached;
    private Vector3 footprintCachedAt;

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
        footprintCached = false;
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
        if (!footprintCached || footprintCachedAt != transform.position)
        {
            cachedFootprint = ComputeFootprint(GetActiveShapes());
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

    // Границы по коллайдерам текущего варианта (нужны только для дистанции "игрок -> объект")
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

    // Расстояние от точки до "следа" объекта на земле (прижатый прямоугольник).
    // Считается БЕЗ учёта высоты стака: иначе до верхних брёвен поленницы было бы
    // не дотянуться, и выше двух-трёх брёвен строить бы не получилось.
    public float DistanceToFootprint(Vector2 point)
    {
        Footprint f = GetFootprint();
        Vector2 d = point - f.center;

        float along = Mathf.Abs(Vector2.Dot(d, f.axis)) - f.length * 0.5f;
        float across = Mathf.Abs(Vector2.Dot(d, f.perp)) - f.thickness * 0.5f;

        if (along < 0f) along = 0f;
        if (across < 0f) across = 0f;

        return Mathf.Sqrt(along * along + across * across);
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

    // Y самого нижнего объекта колонны: вся колонна сортируется по нему,
    // а уровень стака добавляет смещение сверху. Без этого верхнее бревно
    // уходило ЗА нижнее, потому что Y-сортировка считает "ниже по экрану = ближе к камере".
    private float GetColumnBaseY()
    {
        PlaceableObject p = this;
        int guard = 0;
        while (p.StackBelow != null && guard++ < 64)
            p = p.StackBelow;
        return p.transform.position.y;
    }

    public void RefreshSorting()
    {
        if (allRenderers == null) return;

        // Шаг слоя не может быть меньше толщины объекта: Y-сортировка умножает Y на 100,
        // поэтому слишком маленький шаг (например 10) позволял верхнему бревну уйти под нижнее
        int step = stackSortingStep;
        int thicknessStep = Mathf.CeilToInt(GetFootprint().thickness * 100f);
        if (thicknessStep > step) step = thicknessStep;
        int order = YSortManager.OrderForY(GetColumnBaseY()) + StackLevel * step;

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

        // Прижатый прямоугольник: видно, что реально считается "размером" объекта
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

        Gizmos.color = new Color(0.2f, 1f, 1f, 0.9f);
        Gizmos.DrawLine(f.center - a - n, f.center + a - n);
        Gizmos.DrawLine(f.center + a - n, f.center + a + n);
        Gizmos.DrawLine(f.center + a + n, f.center - a + n);
        Gizmos.DrawLine(f.center - a + n, f.center - a - n);

        Gizmos.color = Color.magenta;
        Gizmos.DrawLine(f.center, f.center + f.perp * (f.thickness * 0.5f + 0.25f));

        Gizmos.color = Color.green;
        Gizmos.DrawSphere(f.center + f.perp * (f.thickness * 0.5f), 0.05f);
        Gizmos.color = Color.red;
        Gizmos.DrawSphere(f.center - f.perp * (f.thickness * 0.5f), 0.05f);
    }
}
