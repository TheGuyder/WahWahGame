using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public enum LogAxis
{
    /// <summary>Бревно нарисовано вертикально (длина вдоль локальной оси Y).</summary>
    Vertical,
    /// <summary>Бревно нарисовано горизонтально (длина вдоль локальной оси X).</summary>
    Horizontal
}

/// <summary>
/// Настройки разруба. Хранятся в ChoppableTree и передаются всем кускам, которые из него получились.
///
/// Как рубится бревно:
///  1. Игрок бьёт в какую-то точку бревна. Отрубается кусок со стороны БЛИЖАЙШЕГО к удару конца бревна:
///     размер куска = расстояние от удара до этого конца.
///  2. Небольшой магнит: если размер куска очень близок к размеру одного из префабов (в пределах snapRadius),
///     он "прилипает" к нему. Радиус магнита не больше 25% длины самого маленького префаба.
///  3. Отрубленный кусок — бревно из префаба, ближайшего по размеру. Остаток (весь оставшийся ствол или бревно)
///     тоже заменяется бревном из префаба, подобранным по размеру остатка, и растягивается по длине (stretchToFit).
///     Отрубили маленький кусок — остаётся длинная доска; рубили по центру — получаются две одинаковые.
///  4. Размеры считаются в "истинной" длине и не зависят от того, в какую сторону упало дерево.
///     Брёвна всегда ставятся в ориентации префаба (не поворачиваются и не переворачиваются).
///  6. Раскол на дрова: если у префаба бревна назначен Firewood Prefab, то при подходе к бревну с нужной стороны
///     (см. splitFromEnds) удар раскалывает его на дрова вместо поперечной рубки. Дрова зависят от того, какое бревно раскололи.
///  5. Бревно не длиннее самого маленького префаба (с запасом firewoodRatio) — дровеняка, больше не рубится.
///     Любое более длинное бревно рубится, куски могут быть и короче самого маленького префаба (minCutRatio).
/// </summary>
[System.Serializable]
public class LogSettings
{
    [Tooltip("Префабы брёвен разной длины. На каждом должен висеть компонент LogPiece. Порядок не важен. " +
             "Самый короткий префаб — финальная дровеняка.")]
    public List<LogPiece> prefabs = new List<LogPiece>();

    [Tooltip("Сколько ударов нужно, чтобы отрубить один кусок")]
    [Min(1)] public int hitsToCut = 2;

    [Tooltip("Магнит к размерам префабов: если размер куска ближе этого расстояния (юнитов) к размеру префаба — " +
             "он станет ровно таким. 0 = размер строго по месту удара. Фактический радиус не больше 25% длины самого маленького префаба.")]
    [Min(0f)] public float snapRadius = 0.15f;

    [Tooltip("Самый короткий кусок (отрубаемый и остаток) = длина самого маленького префаба * это число. " +
             "Чем меньше число, тем ближе к концу бревна можно ударить.")]
    [Range(0.05f, 1f)] public float minCutRatio = 0.25f;

    [Tooltip("Бревно не длиннее (самый маленький префаб * это число) — финальная дровеняка, больше не рубится.")]
    [Range(1f, 2f)] public float firewoodRatio = 1.15f;

    [Tooltip("Растягивать префаб по длине до нужного размера куска")]
    public bool stretchToFit = true;

    [Tooltip("На сколько (юнитов) отрубленный кусок отъезжает от места разруба")]
    public float separation = 0.15f;
    public float slideTime = 0.15f;

    [Tooltip("С какой стороны подойти к бревну, чтобы расколоть его на дрова: ВКЛ — с торца (вдоль оси бревна, " +
             "например слева или справа от лежащего горизонтально), ВЫКЛ — с длинной стороны. " +
             "С другой стороны бревно рубится поперёк, как раньше.")]
    public bool splitFromEnds = true;

    [Tooltip("Показывать при расколе линию вдоль бревна (вместо поперечной отметки)")]
    public bool showSplitMarker = true;

    [Tooltip("Насколько дрова разлетаются после раскола (юнитов)")]
    public float firewoodScatter = 0.2f;

    public struct CutPlan
    {
        public bool valid;
        public bool fromStart;     // кусок отрубается со стороны начала (пня)?
        public float size;         // размер отрубаемого куска
        public float remainder;    // размер остатка
    }

    struct Entry
    {
        public LogPiece prefab;
        public float length;
    }

    List<Entry> entries;   // кэш: префабы, отсортированные от длинного к короткому

    void Prepare()
    {
        if (entries != null) return;
        entries = new List<Entry>();
        foreach (var p in prefabs)
            if (p != null) entries.Add(new Entry { prefab = p, length = p.NaturalLength() });
        entries.Sort((a, b) => b.length.CompareTo(a.length));
    }

    /// <summary>Есть ли хотя бы один валидный префаб.</summary>
    public bool Enabled
    {
        get { Prepare(); return entries.Count > 0; }
    }

    float Smallest
    {
        get { return entries.Count > 0 ? entries[entries.Count - 1].length : 0f; }
    }

    float MinPiece
    {
        get { return Smallest * minCutRatio; }
    }

    /// <summary>Рубится ли бревно такой длины (иначе это финальная дровеняка).</summary>
    public bool HasAnyCut(float length)
    {
        Prepare();
        if (entries.Count == 0) return false;
        return length > Smallest * firewoodRatio && length >= MinPiece * 2f;
    }

    /// <summary>
    /// План разруба по месту удара. hitDist — расстояние от начала бревна (от пня) до удара,
    /// length — длина бревна. Оба значения в одних и тех же единицах.
    /// </summary>
    public CutPlan Plan(float length, float hitDist)
    {
        Prepare();
        var plan = new CutPlan();
        if (!HasAnyCut(length)) return plan;

        float minPiece = MinPiece;
        float lo = minPiece;
        float hi = length - minPiece;

        bool fromStart = hitDist <= length * 0.5f;      // рубим со стороны ближайшего конца
        float d = fromStart ? hitDist : length - hitDist;
        float size = Mathf.Clamp(d, lo, hi);

        // Небольшой магнит к размерам префабов (не больше 25% самого маленького префаба,
        // чтобы он не "съедал" весь диапазон возле конца бревна)
        float target = size;
        float bestDist = Mathf.Min(snapRadius, Smallest * 0.25f);
        for (int i = 0; i < entries.Count; i++)
        {
            float s = entries[i].length;
            if (s < lo || s > hi) continue;
            float dd = Mathf.Abs(s - target);
            if (dd <= bestDist)
            {
                bestDist = dd;
                size = s;
            }
        }

        plan.valid = true;
        plan.fromStart = fromStart;
        plan.size = size;
        plan.remainder = length - size;
        return plan;
    }

    /// <summary>
    /// Создаёт бревно размера size с центром в точке center.
    /// Префаб — ближайший по размеру. Ориентация — как в префабе (не зависит от падения дерева).
    /// </summary>
    public LogPiece Spawn(Vector2 center, float size, Transform parent, float z)
    {
        Prepare();
        if (size < 0.0001f || entries.Count == 0) return null;

        // Ближайший по размеру префаб (в логарифмической шкале: в 2 раза больше и в 2 раза меньше — одинаково далеко)
        int bestIndex = 0;
        float bestDiff = float.MaxValue;
        for (int i = 0; i < entries.Count; i++)
        {
            float diff = Mathf.Abs(Mathf.Log(size / entries[i].length));
            if (diff < bestDiff) { bestDiff = diff; bestIndex = i; }
        }
        Entry e = entries[bestIndex];

        GameObject go = UnityEngine.Object.Instantiate(
            e.prefab.gameObject, new Vector3(center.x, center.y, z), e.prefab.transform.rotation, parent);

        float visualLength = e.length;
        if (stretchToFit)
        {
            float k = size / e.length;
            Vector3 sc = go.transform.localScale;
            if (e.prefab.Axis == LogAxis.Vertical) sc.y *= k; else sc.x *= k;
            go.transform.localScale = sc;
            visualLength = size;
        }

        LogPiece piece = go.GetComponent<LogPiece>();

        // Центр спрайта ставим в нужную точку — pivot у префаба может быть любым
        Vector2 c = piece.VisualCenter();
        go.transform.position += (Vector3)(center - c);

        // Логический отрезок бревна — вдоль его собственной оси, через центр
        Vector3 axis3 = go.transform.rotation * (e.prefab.Axis == LogAxis.Vertical ? Vector3.up : Vector3.right);
        Vector2 axis = ((Vector2)axis3).normalized;
        piece.Init(this, center - axis * (visualLength * 0.5f), center + axis * (visualLength * 0.5f),
                   visualLength, parent, z, null);
        return piece;
    }
}

/// <summary>
/// Кусок ствола, который можно разрубить. Висит:
///  - на каждом префабе бревна (добавьте вручную),
///  - на упавшем стволе (добавляется автоматически из ChoppableTree).
/// </summary>
public class LogPiece : MonoBehaviour, IChoppable, ICutPreviewable
{
    [Header("Настройки префаба бревна")]
    [Tooltip("Вдоль какой оси нарисована длина бревна в спрайте")]
    [SerializeField] LogAxis lengthAxis = LogAxis.Vertical;
    [Tooltip("0 = измерить длину автоматически по спрайту (с учётом масштаба префаба)")]
    [SerializeField] float lengthOverride = 0f;
    [SerializeField] float wobbleAmount = 0.05f;

    [Header("Дрова (раскол вдоль)")]
    [Tooltip("Префаб дров, которые получатся, если расколоть ЭТО бревно (у каждого вида бревна — свои дрова). " +
             "Пусто = это бревно на дрова не раскалывается.")]
    [SerializeField] GameObject firewoodPrefab;
    [Tooltip("Сколько кусков дров получится")]
    [Min(1)] [SerializeField] int firewoodCount = 2;

    public LogAxis Axis { get { return lengthAxis; } }

    LogSettings settings;
    Vector2 start, end;          // отрезок бревна на экране (мировые координаты)
    float trueLength;            // "истинная" длина бревна — в ней считаются размеры кусков
    float thicknessOverride;
    Transform spawnParent;
    float spawnZ;
    System.Action onConsumed;

    int hp;
    bool consumed, canCut, sliding;
    SpriteRenderer sr;
    Coroutine wobbleRoutine;
    Vector3 wobbleBase;

    bool CanSplit { get { return settings != null && firewoodPrefab != null; } }

    public bool CanBeChopped { get { return !consumed && (canCut || CanSplit); } }

    // ---------------------------------------------------------------- размеры

    /// <summary>Длина префаба вдоль оси в мировых единицах (при масштабе 1 родителя).</summary>
    public float NaturalLength()
    {
        if (lengthOverride > 0f) return lengthOverride;

        SpriteRenderer r = GetRenderer();
        if (r == null || r.sprite == null) return 1f;

        Vector3 ls = r.transform.lossyScale;
        Vector2 size = r.sprite.bounds.size;
        float len = lengthAxis == LogAxis.Vertical ? size.y * Mathf.Abs(ls.y) : size.x * Mathf.Abs(ls.x);
        return Mathf.Max(0.01f, len);
    }

    public Vector2 VisualCenter()
    {
        SpriteRenderer r = GetRenderer();
        if (r == null || r.sprite == null) return transform.position;
        return r.transform.TransformPoint(r.sprite.bounds.center);
    }

    SpriteRenderer GetRenderer()
    {
        if (sr == null) sr = GetComponentInChildren<SpriteRenderer>(true);
        return sr;
    }

    float GetThickness(Vector2 dir)
    {
        if (thicknessOverride > 0f) return thicknessOverride;
        SpriteRenderer r = GetRenderer();
        if (r == null) return 0.5f;
        Bounds b = r.bounds;
        return Mathf.Abs(dir.y) >= Mathf.Abs(dir.x) ? b.size.x : b.size.y;
    }

    /// <summary>Толщина бревна (для длины пунктирной линии). Для ствола задаётся из ChoppableTree.</summary>
    public void SetThickness(float value)
    {
        thicknessOverride = value;
    }

    // ---------------------------------------------------------------- инициализация

    public void Init(LogSettings s, Vector2 a, Vector2 b, float trueLen, Transform parent, float z,
                     System.Action consumedCallback)
    {
        settings = s;
        start = a;
        end = b;
        trueLength = trueLen;
        spawnParent = parent;
        spawnZ = z;
        onConsumed = consumedCallback;
        hp = s.hitsToCut;
        canCut = s.HasAnyCut(trueLength);
        EnsureCollider();
    }

    void EnsureCollider()
    {
        if (GetComponentInChildren<Collider2D>() != null) return;
        SpriteRenderer r = GetRenderer();
        if (r == null || r.sprite == null) return;

        var box = r.gameObject.AddComponent<BoxCollider2D>();
        box.size = r.sprite.bounds.size;
        box.offset = r.sprite.bounds.center;
    }

    // ---------------------------------------------------------------- предпросмотр разруба

    /// <summary>Игрок стоит у торца бревна (его проекция на ось выходит за пределы бревна)?</summary>
    bool IsSplitApproach(Vector2 attackerPosition)
    {
        if (!CanSplit) return false;

        Vector2 seg = end - start;
        float len = seg.magnitude;
        if (len < 0.0001f) return false;

        float u = Vector2.Dot(attackerPosition - start, seg / len);
        bool atEnds = u < 0f || u > len;
        return settings.splitFromEnds ? atEnds : !atEnds;
    }

    public bool TryGetCutPreview(Vector2 attackerPosition, Vector2 hitPoint, out CutPreview pv)
    {
        pv = default(CutPreview);
        if (!CanBeChopped) return false;

        Vector2 seg = end - start;
        float screenLen = seg.magnitude;
        if (screenLen < 0.0001f || trueLength < 0.0001f) return false;
        Vector2 dir = seg / screenLen;

        // Раскол на дрова: линия вдоль бревна
        if (IsSplitApproach(attackerPosition))
        {
            if (!settings.showSplitMarker) return false;
            pv.markCenter = (start + end) * 0.5f;
            pv.axisDir = new Vector2(-dir.y, dir.x);       // линия рисуется поперёк axisDir, т.е. вдоль бревна
            pv.thickness = screenLen;
            return true;
        }

        // Рубка поперёк
        if (!canCut) return false;

        float f = Mathf.Clamp01(Vector2.Dot(hitPoint - start, dir) / screenLen);
        LogSettings.CutPlan plan = settings.Plan(trueLength, f * trueLength);
        if (!plan.valid) return false;

        float cutFrac = plan.fromStart ? plan.size / trueLength : 1f - plan.size / trueLength;

        pv.markCenter = start + seg * cutFrac;
        pv.axisDir = dir;
        pv.thickness = GetThickness(dir);
        return true;
    }

    // ---------------------------------------------------------------- рубка

    public void Hit(Vector2 attackerPosition, Vector2 hitPoint)
    {
        if (!CanBeChopped) return;

        bool split = IsSplitApproach(attackerPosition);
        if (!split && !canCut) return;          // поперёк это бревно уже не рубится, а раскалывать с этой стороны нельзя

        hp--;
        if (hp > 0)
        {
            Wobble();
            return;
        }

        if (split) Split();
        else Cut(hitPoint);
    }

    void Cut(Vector2 hitPoint)
    {
        Vector2 seg = end - start;
        float screenLen = seg.magnitude;
        if (screenLen < 0.0001f || trueLength < 0.0001f) return;
        Vector2 dir = seg / screenLen;

        // Где по длине бревна ударил игрок
        float f = Mathf.Clamp01(Vector2.Dot(hitPoint - start, dir) / screenLen);
        LogSettings.CutPlan plan = settings.Plan(trueLength, f * trueLength);
        if (!plan.valid)
        {
            canCut = false;
            return;
        }

        float cutFrac = plan.fromStart ? plan.size / trueLength : 1f - plan.size / trueLength;
        Vector2 mark = start + seg * cutFrac;

        // Отрубаемый кусок и остаток (на экране)
        Vector2 cutA = plan.fromStart ? start : mark;
        Vector2 cutB = plan.fromStart ? mark : end;
        Vector2 remA = plan.fromStart ? mark : start;
        Vector2 remB = plan.fromStart ? end : mark;

        float half = settings.separation * 0.5f;
        Vector2 away = plan.fromStart ? -dir : dir;     // в какую сторону уезжает отрубленный кусок

        LogPiece cutPiece = settings.Spawn((cutA + cutB) * 0.5f, plan.size, spawnParent, spawnZ);
        if (cutPiece != null) cutPiece.SlideBy(away * half, settings.slideTime);

        // Остаток (оставшаяся часть ствола или бревна) заменяется бревном, подобранным по его размеру
        LogPiece rest = settings.Spawn((remA + remB) * 0.5f, plan.remainder, spawnParent, spawnZ);
        if (rest != null) rest.SlideBy(-away * half, settings.slideTime);

        consumed = true;
        if (onConsumed != null) onConsumed();
        else Destroy(gameObject);
    }

    // ---------------------------------------------------------------- раскол на дрова

    void Split()
    {
        consumed = true;

        Vector2 seg = end - start;
        float len = seg.magnitude;
        Vector2 dir = len > 0.0001f ? seg / len : Vector2.right;
        Vector2 perp = new Vector2(-dir.y, dir.x);
        Vector2 center = (start + end) * 0.5f;

        int n = Mathf.Max(1, firewoodCount);
        var pieces = new List<Transform>();
        var deltas = new List<Vector2>();

        for (int i = 0; i < n; i++)
        {
            // Куски раскладываются вдоль бревна, центр спрайта каждого — в своей точке
            float t = (i + 0.5f) / n - 0.5f;                   // от -0.5 до 0.5
            Vector2 pos = center + dir * (t * len);

            GameObject go = Instantiate(firewoodPrefab, new Vector3(pos.x, pos.y, spawnZ),
                                        firewoodPrefab.transform.rotation, spawnParent);
            CenterVisual(go, pos);

            // Разлёт: куски расходятся в стороны поперёк бревна
            float side = n == 1 ? 0f : (i % 2 == 0 ? 1f : -1f);
            pieces.Add(go.transform);
            deltas.Add(perp * (side * settings.firewoodScatter) + dir * (t * settings.firewoodScatter));
        }

        // Само бревно исчезает, но пока играет разлёт, остаётся "бегуном" для корутины
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) r.enabled = false;
        foreach (Collider2D c in GetComponentsInChildren<Collider2D>(true)) c.enabled = false;

        StartCoroutine(SplitRoutine(pieces, deltas, settings.slideTime));
    }

    IEnumerator SplitRoutine(List<Transform> pieces, List<Vector2> deltas, float time)
    {
        var from = new List<Vector3>();
        foreach (Transform p in pieces) from.Add(p != null ? p.position : Vector3.zero);

        float t = 0f;
        while (t < time)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / time);
            k = 1f - (1f - k) * (1f - k);                      // ease-out
            for (int i = 0; i < pieces.Count; i++)
                if (pieces[i] != null) pieces[i].position = from[i] + (Vector3)(deltas[i] * k);
            yield return null;
        }
        for (int i = 0; i < pieces.Count; i++)
            if (pieces[i] != null) pieces[i].position = from[i] + (Vector3)deltas[i];

        Destroy(gameObject);
    }

    /// <summary>Сдвигает объект так, чтобы центр его первого спрайта оказался в точке center.</summary>
    static void CenterVisual(GameObject go, Vector2 center)
    {
        var r = go.GetComponentInChildren<SpriteRenderer>(true);
        if (r == null || r.sprite == null) return;
        Vector2 c = r.transform.TransformPoint(r.sprite.bounds.center);
        go.transform.position += (Vector3)(center - c);
    }

    // ---------------------------------------------------------------- анимации

    void Wobble()
    {
        if (sliding) return;
        if (wobbleRoutine != null)
        {
            StopCoroutine(wobbleRoutine);
            transform.position = wobbleBase;
        }
        wobbleBase = transform.position;
        wobbleRoutine = StartCoroutine(WobbleRoutine());
    }

    IEnumerator WobbleRoutine()
    {
        Vector2 dir = (end - start).normalized;
        Vector2 perp = new Vector2(-dir.y, dir.x);
        const float duration = 0.2f;
        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            float k = 1f - t / duration;
            transform.position = wobbleBase + (Vector3)(perp * Mathf.Sin(t * 70f) * wobbleAmount * k);
            yield return null;
        }
        transform.position = wobbleBase;
        wobbleRoutine = null;
    }

    /// <summary>Плавно сдвигает кусок (логический отрезок сдвигается сразу).</summary>
    public void SlideBy(Vector2 delta, float time)
    {
        start += delta;
        end += delta;

        if (time <= 0f)
        {
            transform.position += (Vector3)delta;
            return;
        }
        StartCoroutine(SlideRoutine(delta, time));
    }

    IEnumerator SlideRoutine(Vector2 delta, float time)
    {
        sliding = true;
        Vector3 from = transform.position;
        Vector3 to = from + (Vector3)delta;
        float t = 0f;
        while (t < time)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / time);
            k = 1f - (1f - k) * (1f - k);          // ease-out
            transform.position = Vector3.Lerp(from, to, k);
            yield return null;
        }
        transform.position = to;
        sliding = false;
    }
}
