using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

/// <summary>Куда дерево падает на экране.</summary>
public enum FallDirection
{
    Right, Left, Up, Down
}

/// <summary>Анимации падения для каждой из 4 сторон. Любой слот можно оставить пустым — тогда падение будет процедурным.</summary>
[System.Serializable]
public class FallAnimations
{
    [Tooltip("Дерево падает вправо")] public AnimationClip right;
    [Tooltip("Дерево падает влево")] public AnimationClip left;
    [Tooltip("Дерево падает вверх по экрану (от камеры)")] public AnimationClip up;
    [Tooltip("Дерево падает вниз по экрану (на камеру)")] public AnimationClip down;

    public AnimationClip Get(FallDirection d)
    {
        switch (d)
        {
            case FallDirection.Right: return right;
            case FallDirection.Left: return left;
            case FallDirection.Up: return up;
            case FallDirection.Down: return down;
        }
        return null;
    }

    public bool AnyAssigned
    {
        get { return right != null || left != null || up != null || down != null; }
    }
}

/// <summary>Чем измерять "тело" ствола (для длины ствола, ширины отметки разруба и авто-коллайдера).</summary>
public enum TrunkMeasureMode
{
    /// <summary>Весь спрайт целиком (если на нём листва — размер будет завышен).</summary>
    SpriteBounds,
    /// <summary>Внутренняя область спрайта внутри Border из Sprite Editor (поля Left/Bottom/Right/Top).</summary>
    SpriteBorder,
    /// <summary>Границы вашего коллайдера в поле Custom Trunk Collider (нарисованного поверх стоячего ствола).</summary>
    CustomCollider,
    /// <summary>Прямоугольник, заданный вручную (Manual Trunk Body).</summary>
    Manual
}

/// <summary>
/// Рубимое дерево для 2D top-down игры (камера под наклоном, дерево нарисовано стоящим).
///
///  1. Игрок бьёт по дереву. После последнего удара дерево падает ОТ игрока строго по оси:
///     вправо, влево, вперёд (на камеру) или назад (от камеры).
///  2. Падение — либо ваша анимация (по одной на каждую из 4 сторон), либо процедурное
///     (физика стержня с отскоками).
///  3. После падения остаётся пень и лежащий ствол. Если назначены префабы брёвен (Logs → Prefabs),
///     ствол рубится ТАМ, КУДА УДАРИЛ ИГРОК, а куски можно рубить дальше до самой маленькой дровеняки.
/// </summary>
[DisallowMultipleComponent]
public class ChoppableTree : MonoBehaviour, IChoppable
{
    enum State { Standing, Falling, Fallen }

    [Header("Стоящее дерево")]
    [Tooltip("Спрайт целого дерева. Если пусто — берётся SpriteRenderer на этом объекте или в детях.")]
    [SerializeField] SpriteRenderer standingTree;

    [Header("Спрайты после рубки")]
    [Tooltip("Пень. Если пусто — коричневый круг-заглушка.")]
    [SerializeField] Sprite stumpSprite;
    [Tooltip("Ствол. Если пусто — падает спрайт стоячего дерева целиком. Pivot может быть любой.")]
    [SerializeField] Sprite trunkSprite;
    [Tooltip("ВКЛ: Trunk Sprite ставится своей точкой Pivot (из Sprite Editor) в точку основания, " +
             "и вокруг неё же падает. ВЫКЛ: спрайт ставится низом-центром. Работает только если назначен Trunk Sprite.")]
    [SerializeField] bool trunkUsesSpritePivot = true;
    [SerializeField] float stumpScale = 1f;
    [SerializeField] float trunkScale = 1f;
    [SerializeField] bool stumpHasCollider = true;
    [SerializeField] float stumpRadius = 0.3f;

    [Header("Крона (по желанию, только для процедурного падения)")]
    [SerializeField] bool useCrown = false;
    [SerializeField] Sprite crownSprite;
    [SerializeField] float crownScale = 1f;
    [Tooltip("Размер кроны, когда лежит на земле (стоя = 1)")]
    [SerializeField] float fallenCrownScale = 0.8f;

    [Header("Положение ствола после падения")]
    [Tooltip("ВКЛ: ствол появляется на верхушке пня (поднимается на высоту спрайта пня), а не на земле. " +
             "Работает, если назначен Stump Sprite.")]
    [SerializeField] bool trunkOnStumpTop = true;
    [Tooltip("Дополнительный сдвиг ствола (локальные координаты). Y > 0 — выше, Y < 0 — ниже.")]
    [SerializeField] Vector2 trunkOffset;

    [Header("Размер ствола (длина, ширина отметки разруба, авто-коллайдер)")]
    [Tooltip("Если в спрайте ствола есть листва, весь спрайт мерить нельзя — выберите другой способ. " +
             "Прямоугольник ствола виден жёлтой рамкой в Scene (выделите дерево).")]
    [SerializeField] TrunkMeasureMode trunkMeasure = TrunkMeasureMode.SpriteBounds;
    [Tooltip("Для режима Manual. X, Y — левый нижний угол относительно pivot спрайта, Width — ширина, Height — длина ствола. " +
             "В юнитах спрайта (до умножения на Trunk Scale).")]
    [SerializeField] Rect manualTrunkBody = new Rect(-0.2f, 0f, 0.4f, 3f);

    [Header("Свои коллайдеры (необязательно)")]
    [Tooltip("Любой Collider2D (Box/Polygon/Capsule...) на ДОЧЕРНЕМ объекте префаба — станет коллайдером пня. " +
             "Включается, когда дерево срублено. Если пусто — создаётся круг (см. Stump Has Collider).")]
    [SerializeField] Collider2D customStumpCollider;
    [Tooltip("Collider2D на ОТДЕЛЬНОМ пустом дочернем объекте (без спрайтов). Нарисуйте его поверх СТОЯЧЕГО ствола — " +
             "от основания вверх. При падении он поворачивается и сжимается вместе со стволом и включается, когда ствол упал. " +
             "Лучше Box/Polygon/Capsule (у Circle при неравномерном сжатии форма искажается). " +
             "Если пусто — создаётся прямоугольник по размеру спрайта ствола.")]
    [SerializeField] Collider2D customTrunkCollider;

    [Header("Точка основания (здесь появится пень)")]
    [Tooltip("Брать низ-центр спрайта стоячего дерева")]
    [SerializeField] bool baseFromTreeSprite = true;
    [SerializeField] Vector2 baseOffset;

    [Header("Рубка")]
    [SerializeField] int hitsToFell = 5;
    [SerializeField] float hitShakeDuration = 0.25f;
    [SerializeField] float hitShakeAmount = 0.06f;

    [Header("Перспектива")]
    [Tooltip("Глубина вида: во сколько раз укорачивается земля по вертикали экрана (0.5 = камера под ~30°)")]
    [Range(0.1f, 1f)]
    [SerializeField] float depthScale = 0.5f;

    [Header("Анимации падения (необязательно)")]
    [Tooltip("Animator, который проигрывает клипы. Если пусто — берётся первый Animator на этом объекте или в детях. " +
             "Клипы должны быть записаны для объекта, на котором висит этот Animator (обычно — со спрайтом дерева).")]
    [SerializeField] Animator fallAnimator;
    [SerializeField] FallAnimations fallAnimations = new FallAnimations();
    [SerializeField] float animationSpeed = 1f;
    [Tooltip("В какой момент анимации (0..1) появляется пень")]
    [Range(0f, 1f)]
    [SerializeField] float stumpAppearsAt = 0.3f;
    [Tooltip("В какой момент анимации (0..1) дерево бьётся о землю (тряска камеры)")]
    [Range(0f, 1f)]
    [SerializeField] float impactAt = 0.85f;
    [Tooltip("ВКЛ: последний кадр анимации уже показывает лежащий ствол — он остаётся на экране до разруба. " +
             "ВЫКЛ: после анимации появляется ствол из Trunk Sprite в лежачем положении, а анимированный спрайт скрывается.")]
    [SerializeField] bool animationEndsInLyingTrunk = false;

    [Header("Процедурное падение (если для направления нет анимации)")]
    [Tooltip("Чем больше — тем быстрее падает")]
    [SerializeField] float fallSpeed = 1.5f;
    [Tooltip("Начальный наклон (рад)")]
    [SerializeField] float initialTilt = 0.05f;
    [Tooltip("Начальный толчок от удара топора (рад/с)")]
    [SerializeField] float initialKick = 0.5f;
    [Range(0f, 0.8f)]
    [SerializeField] float bounceDamping = 0.3f;
    [SerializeField] int maxBounces = 3;
    [SerializeField] float impactShake = 0.15f;

    [Header("Лежащий ствол")]
    [SerializeField] bool logBlocksMovement = true;
    [Tooltip("Через сколько секунд нетронутый ствол исчезнет (0 = лежит вечно)")]
    [SerializeField] float logLifetime = 0f;

    [Header("Разруб ствола на брёвна")]
    [SerializeField] LogSettings logs = new LogSettings();

    [Header("Заглушки (если нет спрайтов)")]
    [SerializeField] float placeholderHeight = 3f;
    [SerializeField] float placeholderWidth = 0.4f;
    [SerializeField] float placeholderCrownSize = 2.2f;

    State state = State.Standing;
    int hp;
    Vector2 fallDir;                 // направление падения (одна из 4 осей)
    FallDirection fallDirEnum;
    Coroutine shakeRoutine;

    Collider2D[] treeColliders;
    SpriteRenderer[] animRenderers;
    PlayableGraph fallGraph;

    Vector2 basePoint;               // локальные координаты основания
    Vector3 standingBaseLocalPos;
    int sortingLayerId, sortingOrder;

    Transform stumpRoot, trunkPivot, crownPivot;
    SpriteRenderer trunkSR, crownSR;
    float trunkLength;               // длина ствола ВЫШЕ pivot (для физики падения и положения кроны)
    float trunkBottom, trunkTop;     // края спрайта ствола вдоль его оси относительно pivot (в локальных единицах)
    float trunkAxisX;                // сдвиг средней линии ствола по X относительно pivot
    Vector2 trunkOffsetApplied;      // на сколько ствол поднят относительно основания
    float trunkWidth;                // ширина тела ствола (в локальных единицах) — длина отметки разруба
    Rect trunkBodyLocal;             // тело ствола в координатах спрайта (для авто-коллайдера)
    Bounds customBodyWorld;          // границы своего коллайдера ствола (режим CustomCollider), считаются до его отключения
    bool hasCustomBody;
    float crownBaseScale = 1f;

    public bool CanBeChopped { get { return state == State.Standing; } }

    // ---------------------------------------------------------------- setup

    void Awake()
    {
        hp = hitsToFell;

        if (standingTree == null)
        {
            standingTree = GetComponent<SpriteRenderer>();
            if (standingTree == null) standingTree = GetComponentInChildren<SpriteRenderer>();
        }
        if (standingTree != null)
        {
            standingBaseLocalPos = standingTree.transform.localPosition;
            sortingLayerId = standingTree.sortingLayerID;
            sortingOrder = standingTree.sortingOrder;
        }

        // Аниматор и все спрайты под ним — собираем ДО создания своих детей
        if (fallAnimator == null) fallAnimator = GetComponentInChildren<Animator>();
        if (fallAnimator != null)
            animRenderers = fallAnimator.GetComponentsInChildren<SpriteRenderer>(true);
        else if (fallAnimations.AnyAssigned)
            Debug.LogWarning("[ChoppableTree] Назначены анимации падения, но Animator не найден — будет процедурное падение.", this);

        ValidateCustomColliders();
        CaptureCustomTrunkBody();      // до того как свои коллайдеры будут отключены

        // Коллайдеры целого дерева (свои коллайдеры пня и ствола сюда не входят)
        var treeList = new List<Collider2D>();
        foreach (var c in GetComponentsInChildren<Collider2D>())
            if (c != customStumpCollider && c != customTrunkCollider) treeList.Add(c);
        treeColliders = treeList.ToArray();

        // Свои коллайдеры спят, пока дерево стоит
        if (customStumpCollider != null) customStumpCollider.enabled = false;
        if (customTrunkCollider != null) customTrunkCollider.enabled = false;

        // Основание = низ-центр спрайта стоячего дерева
        basePoint = ComputeBasePoint(standingTree);

        // Нет своего коллайдера — делаем круг у основания, чтобы по дереву можно было бить
        if (treeColliders.Length == 0)
        {
            var c = gameObject.AddComponent<CircleCollider2D>();
            c.radius = stumpRadius;
            c.offset = basePoint + Vector2.up * stumpRadius;
            treeColliders = new Collider2D[] { c };
        }

        BuildStump();
        BuildTrunk();
        if (useCrown) BuildCrown();
    }

    void OnDestroy()
    {
        if (fallGraph.IsValid()) fallGraph.Destroy();
    }

    void ValidateCustomColliders()
    {
        if (customTrunkCollider == null) return;

        Transform t = customTrunkCollider.transform;
        // Объект с коллайдером ствола переезжает под ствол — на нём не должно быть спрайтов, и это не корень
        if (t == transform || t.GetComponentInChildren<Renderer>(true) != null)
        {
            Debug.LogWarning("[ChoppableTree] Custom Trunk Collider должен быть на отдельном пустом дочернем объекте " +
                             "(не на корне и не на объекте со спрайтом). Поле проигнорировано.", this);
            customTrunkCollider = null;
        }
    }

    void ShowStump()
    {
        stumpRoot.gameObject.SetActive(true);
        if (customStumpCollider != null)
        {
            customStumpCollider.gameObject.SetActive(true);
            customStumpCollider.enabled = true;
        }
    }

    void BuildStump()
    {
        Sprite spr = stumpSprite != null ? stumpSprite : PlaceholderSprites.Circle(new Color(0.45f, 0.28f, 0.12f));
        Vector3 scale = stumpSprite != null ? Vector3.one * stumpScale : Vector3.one * (stumpRadius * 2f);

        stumpRoot = new GameObject("Stump").transform;
        stumpRoot.SetParent(transform, false);
        stumpRoot.localPosition = basePoint;
        MakeBottomAligned(stumpRoot, "Sprite", spr, scale, sortingOrder);

        if (stumpHasCollider && customStumpCollider == null)
        {
            var cc = stumpRoot.gameObject.AddComponent<CircleCollider2D>();
            cc.radius = stumpRadius;
            cc.offset = new Vector2(0f, stumpRadius);
        }
        stumpRoot.gameObject.SetActive(false);
    }

    // ---------------------------------------------------------------- размеры ствола

    SpriteRenderer FindStandingTreeRenderer()
    {
        if (standingTree != null) return standingTree;
        var r = GetComponent<SpriteRenderer>();
        if (r == null) r = GetComponentInChildren<SpriteRenderer>();
        return r;
    }

    Vector2 ComputeBasePoint(SpriteRenderer tree)
    {
        Vector2 bp = Vector2.zero;
        if (baseFromTreeSprite && tree != null && tree.sprite != null)
        {
            Bounds b = tree.bounds;
            bp = transform.InverseTransformPoint(new Vector3(b.center.x, b.min.y, transform.position.z));
        }
        return bp + baseOffset;
    }

    /// <summary>Смещение ствола относительно основания: высота пня (если включено) + ручной сдвиг.</summary>
    Vector2 ComputeTrunkOffset()
    {
        Vector2 off = trunkOffset;
        if (trunkOnStumpTop && stumpSprite != null)
            off.y += stumpSprite.bounds.size.y * stumpScale;     // пень выровнен низом по основанию
        return off;
    }

    /// <summary>Какой спрайт и в каком масштабе падает как ствол.</summary>
    void ResolveTrunkSprite(SpriteRenderer tree, bool allowPlaceholder,
                            out Sprite spr, out Vector3 scale, out bool pivotMode)
    {
        if (trunkSprite != null)
        {
            spr = trunkSprite;
            scale = Vector3.one * trunkScale;
            pivotMode = trunkUsesSpritePivot;       // pivot из Sprite Editor — только для своего спрайта ствола
        }
        else if (tree != null && tree.sprite != null)
        {
            spr = tree.sprite;
            Vector3 s = tree.transform == transform ? Vector3.one : tree.transform.localScale;
            scale = s * trunkScale;
            pivotMode = false;
        }
        else
        {
            spr = allowPlaceholder ? PlaceholderSprites.Bar(new Color(0.40f, 0.25f, 0.10f)) : null;
            scale = new Vector3(placeholderWidth, placeholderHeight, 1f);
            pivotMode = false;
        }
    }

    struct TrunkBody
    {
        public float bottom, top;     // края тела ствола вдоль оси относительно pivot ствола (в локальных единицах)
        public float axisX;           // сдвиг средней линии ствола по X
        public float width;           // ширина тела ствола
        public Rect spriteLocal;      // тело ствола в координатах спрайта (для авто-коллайдера)
    }

    /// <summary>Тело ствола в координатах спрайта согласно выбранному режиму измерения.</summary>
    Rect SpriteBodyRect(Sprite spr, bool warn)
    {
        Bounds sb = spr.bounds;
        Rect full = Rect.MinMaxRect(sb.min.x, sb.min.y, sb.max.x, sb.max.y);

        switch (trunkMeasure)
        {
            case TrunkMeasureMode.SpriteBorder:
            {
                // Border из Sprite Editor: left, bottom, right, top — в пикселях от краёв прямоугольника спрайта
                Vector4 bd = spr.border;
                Rect r = spr.rect;
                Vector2 pv = spr.pivot;
                float ppu = spr.pixelsPerUnit;

                float xMin = (bd.x - pv.x) / ppu;
                float xMax = (r.width - bd.z - pv.x) / ppu;
                float yMin = (bd.y - pv.y) / ppu;
                float yMax = (r.height - bd.w - pv.y) / ppu;

                if (bd == Vector4.zero || xMax <= xMin || yMax <= yMin)
                {
                    if (warn)
                        Debug.LogWarning("[ChoppableTree] У спрайта ствола не задан Border в Sprite Editor " +
                                         "(или он перекрывает весь спрайт) — измеряется весь спрайт.", this);
                    return full;
                }
                return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
            }

            case TrunkMeasureMode.Manual:
                if (manualTrunkBody.width > 0.0001f && manualTrunkBody.height > 0.0001f) return manualTrunkBody;
                if (warn) Debug.LogWarning("[ChoppableTree] Manual Trunk Body имеет нулевой размер — измеряется весь спрайт.", this);
                return full;

            default:
                return full;
        }
    }

    TrunkBody ComputeTrunkBody(Sprite spr, Vector3 scale, bool pivotMode, bool warn)
    {
        Bounds tb = spr.bounds;

        // Где лежит объект спрайта относительно pivot ствола (должно совпадать с MakeAtSpritePivot / MakeBottomAligned)
        Vector2 off = pivotMode ? Vector2.zero : new Vector2(-tb.center.x * scale.x, -tb.min.y * scale.y);

        Rect body = SpriteBodyRect(spr, warn);

        TrunkBody r;
        r.spriteLocal = body;
        r.bottom = off.y + body.yMin * scale.y;
        r.top = off.y + body.yMax * scale.y;
        r.axisX = off.x + body.center.x * scale.x;
        r.width = body.width * scale.x;
        return r;
    }

    /// <summary>Режим CustomCollider: запоминаем границы своего коллайдера, пока он ещё включён.</summary>
    void CaptureCustomTrunkBody()
    {
        if (trunkMeasure != TrunkMeasureMode.CustomCollider) return;

        if (customTrunkCollider == null)
        {
            Debug.LogWarning("[ChoppableTree] Режим CustomCollider выбран, но Custom Trunk Collider не назначен — " +
                             "измеряется весь спрайт.", this);
            return;
        }

        Physics2D.SyncTransforms();
        Bounds b = customTrunkCollider.bounds;
        if (b.size.sqrMagnitude < 0.000001f)
        {
            Debug.LogWarning("[ChoppableTree] У Custom Trunk Collider нулевые границы (он должен быть включён, " +
                             "а его объект активен в префабе) — измеряется весь спрайт.", this);
            return;
        }

        customBodyWorld = b;
        hasCustomBody = true;
    }

    void BuildTrunk()
    {
        Sprite spr;
        Vector3 scale;
        bool pivotMode;
        ResolveTrunkSprite(standingTree, true, out spr, out scale, out pivotMode);

        // TrunkPivot стоит в основании — вокруг него ствол поворачивается/сжимается
        trunkPivot = new GameObject("TrunkPivot").transform;
        trunkPivot.SetParent(transform, false);
        trunkOffsetApplied = ComputeTrunkOffset();
        trunkPivot.localPosition = basePoint + trunkOffsetApplied;

        if (pivotMode)
            trunkSR = MakeAtSpritePivot(trunkPivot, "Trunk", spr, scale, sortingOrder + 1);   // pivot из Sprite Editor — в точку основания
        else
            trunkSR = MakeBottomAligned(trunkPivot, "Trunk", spr, scale, sortingOrder + 1);

        TrunkBody body = ComputeTrunkBody(spr, scale, pivotMode, true);
        trunkBottom = body.bottom;
        trunkTop = body.top;
        trunkAxisX = body.axisX;
        trunkWidth = body.width;
        trunkBodyLocal = body.spriteLocal;

        // Режим CustomCollider: размеры берём из границ своего коллайдера (переводим в систему pivot ствола)
        if (hasCustomBody)
        {
            // Коллайдер нарисован поверх стоячего ствола у основания — считаем относительно основания
            Vector2 mn = (Vector2)transform.InverseTransformPoint(customBodyWorld.min) - basePoint;
            Vector2 mx = (Vector2)transform.InverseTransformPoint(customBodyWorld.max) - basePoint;
            trunkBottom = Mathf.Min(mn.y, mx.y);
            trunkTop = Mathf.Max(mn.y, mx.y);
            trunkAxisX = (mn.x + mx.x) * 0.5f;
            trunkWidth = Mathf.Abs(mx.x - mn.x);
        }
        trunkLength = Mathf.Max(0.01f, trunkTop);

        // Свой коллайдер ствола едет вместе со стволом: делаем его ребёнком pivot (мировое положение сохраняется)
        if (customTrunkCollider != null)
        {
            customTrunkCollider.transform.SetParent(trunkPivot, true);
            // Ствол поднят — свой коллайдер поднимается на столько же, чтобы совпадать со спрайтом
            customTrunkCollider.transform.localPosition += (Vector3)trunkOffsetApplied;
        }
        trunkPivot.gameObject.SetActive(false);
    }

    /// <summary>В редакторе: жёлтая рамка показывает, как измеряется тело ствола (в стоячем положении).</summary>
    void OnDrawGizmosSelected()
    {
        if (Application.isPlaying && state != State.Standing) return;
        if (trunkMeasure == TrunkMeasureMode.CustomCollider) return;   // там видна рамка самого коллайдера

        SpriteRenderer tree = FindStandingTreeRenderer();
        Sprite spr;
        Vector3 scale;
        bool pivotMode;
        ResolveTrunkSprite(tree, false, out spr, out scale, out pivotMode);
        if (spr == null) return;

        Vector2 bp = ComputeBasePoint(tree);
        TrunkBody body = ComputeTrunkBody(spr, scale, pivotMode, false);

        Vector2 lift = ComputeTrunkOffset();
        Vector3 center = new Vector3(bp.x + lift.x + body.axisX, bp.y + lift.y + (body.bottom + body.top) * 0.5f, 0f);
        Vector3 size = new Vector3(body.width, body.top - body.bottom, 0.01f);

        Gizmos.color = new Color(1f, 0.9f, 0.1f, 1f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(center, size);
    }

    void BuildCrown()
    {
        Sprite spr = crownSprite != null ? crownSprite
                   : PlaceholderSprites.Circle(new Color(0.18f, 0.60f, 0.25f, 0.95f));
        crownBaseScale = crownSprite != null ? crownScale : placeholderCrownSize;

        crownPivot = new GameObject("CrownPivot").transform;
        crownPivot.SetParent(transform, false);

        var go = new GameObject("Crown");
        go.transform.SetParent(crownPivot, false);
        go.transform.localScale = Vector3.one * crownBaseScale;
        crownSR = go.AddComponent<SpriteRenderer>();
        crownSR.sprite = spr;
        crownSR.sortingLayerID = sortingLayerId;
        crownSR.sortingOrder = sortingOrder + 2;
        crownPivot.gameObject.SetActive(false);
    }

    /// <summary>Спрайт ставится своей точкой Pivot (из Sprite Editor) в точку (0,0) родителя.</summary>
    SpriteRenderer MakeAtSpritePivot(Transform parent, string objName, Sprite sprite, Vector3 scale, int order)
    {
        var go = new GameObject(objName);
        go.transform.SetParent(parent, false);
        go.transform.localScale = scale;
        go.transform.localPosition = Vector3.zero;

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingLayerID = sortingLayerId;
        sr.sortingOrder = order;
        return sr;
    }

    /// <summary>Спрайт ставится так, чтобы его низ-центр лежал в точке (0,0) родителя — pivot спрайта не важен.</summary>
    SpriteRenderer MakeBottomAligned(Transform parent, string objName, Sprite sprite, Vector3 scale, int order)
    {
        var go = new GameObject(objName);
        go.transform.SetParent(parent, false);
        go.transform.localScale = scale;
        Bounds b = sprite.bounds;
        go.transform.localPosition = new Vector3(-b.center.x * scale.x, -b.min.y * scale.y, 0f);

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingLayerID = sortingLayerId;
        sr.sortingOrder = order;
        return sr;
    }

    // ---------------------------------------------------------------- chopping

    /// <summary>Совместимость со старым кодом.</summary>
    public void Hit(Vector2 attackerPosition)
    {
        Hit(attackerPosition, attackerPosition);
    }

    /// <summary>Удар по дереву. attackerPosition — позиция игрока в момент удара.</summary>
    public void Hit(Vector2 attackerPosition, Vector2 hitPoint)
    {
        if (state != State.Standing) return;

        hp--;
        if (shakeRoutine != null) StopCoroutine(shakeRoutine);

        if (hp <= 0)
        {
            ResetStandingPosition();
            Vector2 basePos = transform.TransformPoint(basePoint);
            Vector2 awayAxis = SnapToAxis(basePos - attackerPosition);   // ось "от игрока"
            fallDir = awayAxis;
            fallDirEnum = ToFallDirection(awayAxis);
            StartCoroutine(FallRoutine());
        }
        else if (standingTree != null)
        {
            shakeRoutine = StartCoroutine(HitShakeRoutine());
        }
    }

    static Vector2 SnapToAxis(Vector2 v)
    {
        if (v.sqrMagnitude < 0.0001f) return Vector2.up;
        if (Mathf.Abs(v.x) > Mathf.Abs(v.y)) return new Vector2(Mathf.Sign(v.x), 0f);
        return new Vector2(0f, Mathf.Sign(v.y));
    }

    static FallDirection ToFallDirection(Vector2 axis)
    {
        if (Mathf.Abs(axis.x) > 0.5f) return axis.x > 0f ? FallDirection.Right : FallDirection.Left;
        return axis.y > 0f ? FallDirection.Up : FallDirection.Down;
    }

    void ResetStandingPosition()
    {
        if (standingTree != null) standingTree.transform.localPosition = standingBaseLocalPos;
    }

    IEnumerator HitShakeRoutine()
    {
        float t = 0f;
        while (t < hitShakeDuration)
        {
            t += Time.deltaTime;
            float k = 1f - t / hitShakeDuration;
            Vector3 off = new Vector3(Mathf.Sin(t * 60f) * hitShakeAmount * k, 0f, 0f);
            standingTree.transform.localPosition = standingBaseLocalPos + off;
            yield return null;
        }
        ResetStandingPosition();
        shakeRoutine = null;
    }

    // ---------------------------------------------------------------- falling

    IEnumerator FallRoutine()
    {
        state = State.Falling;

        foreach (var c in treeColliders) if (c != null) c.enabled = false;
        trunkPivot.gameObject.SetActive(true);

        AnimationClip clip = fallAnimator != null ? fallAnimations.Get(fallDirEnum) : null;
        if (clip != null) yield return StartCoroutine(AnimatedFall(clip));
        else yield return StartCoroutine(ProceduralFall());

        state = State.Fallen;
        OnFallen();

        if (logLifetime > 0f)
        {
            yield return new WaitForSeconds(logLifetime);
            if (trunkPivot != null) yield return StartCoroutine(FadeOutLog(1f));
        }
    }

    // ---- падение по анимации ----

    IEnumerator AnimatedFall(AnimationClip clip)
    {
        // Геометрия лежащего ствола (для коллайдера и разруба) считается всегда процедурно
        trunkSR.enabled = false;
        ApplyPose(Mathf.PI * 0.5f);

        // Анимируемый спрайт должен рисоваться над пнём
        if (standingTree != null) standingTree.sortingOrder = sortingOrder + 1;

        AnimationPlayableUtilities.PlayClip(fallAnimator, clip, out fallGraph);
        float speed = Mathf.Max(0.01f, animationSpeed);
        fallGraph.GetRootPlayable(0).SetSpeed(speed);

        float duration = clip.length / speed;
        float t = 0f;
        bool stumpShown = false, impactDone = false;

        while (t < duration)
        {
            t += Time.deltaTime;
            float n = duration > 0f ? t / duration : 1f;

            if (!stumpShown && n >= stumpAppearsAt)
            {
                ShowStump();
                stumpShown = true;
            }
            if (!impactDone && n >= impactAt)
            {
                CameraShake.Shake(impactShake, 0.3f);
                impactDone = true;
            }
            yield return null;
        }

        if (!stumpShown) ShowStump();
        if (!impactDone) CameraShake.Shake(impactShake, 0.3f);
        if (fallGraph.IsValid()) fallGraph.Destroy();

        if (!animationEndsInLyingTrunk)
        {
            HideAnimatedVisuals();
            trunkSR.enabled = true;     // показываем лежащий ствол вместо анимированного спрайта
        }
        // иначе остаётся последний кадр клипа (он считается лежащим стволом)
    }

    // ---- процедурное падение ----

    IEnumerator ProceduralFall()
    {
        if (standingTree != null) standingTree.enabled = false;
        ShowStump();
        trunkSR.enabled = true;
        if (crownPivot != null) crownPivot.gameObject.SetActive(true);

        // Стержень вращается вокруг основания: theta'' = (3g / 2L) * sin(theta)
        float worldLen = Mathf.Max(0.1f, trunkLength * Mathf.Abs(transform.lossyScale.y));
        float k = 1.5f * 9.81f * fallSpeed / worldLen;
        float theta = initialTilt;
        float omega = initialKick;
        int bounces = 0;
        bool settled = false;
        const float halfPi = Mathf.PI * 0.5f;

        ApplyPose(theta);

        while (!settled)
        {
            float dt = Time.deltaTime;
            int steps = Mathf.Max(1, Mathf.CeilToInt(dt / 0.004f));
            float h = dt / steps;

            for (int i = 0; i < steps; i++)
            {
                omega += k * Mathf.Sin(theta) * h;
                theta += omega * h;

                if (theta >= halfPi)
                {
                    theta = halfPi;
                    if (omega > 0.6f && bounces < maxBounces)
                    {
                        if (bounces == 0) CameraShake.Shake(impactShake, 0.3f);
                        omega = -omega * bounceDamping;    // отскок от земли
                        bounces++;
                    }
                    else
                    {
                        omega = 0f;
                        settled = true;
                        break;
                    }
                }
            }

            ApplyPose(theta);
            yield return null;
        }

        ApplyPose(halfPi);
    }

    /// <summary>
    /// theta: 0 — ствол стоит, PI/2 — лежит. fallDir — направление падения НА ЗЕМЛЕ.
    /// Проекция конца ствола на экран (длина ствола = 1):
    ///     x = fallDir.x * sin(theta)
    ///     y = cos(theta) + fallDir.y * depthScale * sin(theta)
    /// Спрайт поворачивается на этот вектор и растягивается по его длине (перспективное сокращение).
    /// </summary>
    void ApplyPose(float theta)
    {
        float s = Mathf.Sin(theta);
        float c = Mathf.Cos(theta);

        float vx = fallDir.x * s;
        float vy = c + fallDir.y * depthScale * s;

        if (Mathf.Abs(fallDir.x) > 0.01f)
        {
            float len = Mathf.Max(0.02f, Mathf.Sqrt(vx * vx + vy * vy));
            float rotZ = Mathf.Atan2(vy, vx) * Mathf.Rad2Deg - 90f;
            trunkPivot.localRotation = Quaternion.Euler(0f, 0f, rotZ);
            trunkPivot.localScale = new Vector3(1f, len, 1f);
        }
        else
        {
            // Строго по вертикали экрана: знак сохраняем (переворот к камере)
            float sy = vy;
            if (Mathf.Abs(sy) < 0.02f) sy = sy < 0f ? -0.02f : 0.02f;
            trunkPivot.localRotation = Quaternion.identity;
            trunkPivot.localScale = new Vector3(1f, sy, 1f);
        }

        if (crownPivot != null)
        {
            crownPivot.localPosition = (Vector2)trunkPivot.localPosition + new Vector2(vx, vy) * trunkLength;
            crownPivot.localScale = Vector3.one * Mathf.Lerp(fallenCrownScale, 1f, c);
        }
    }

    // ---------------------------------------------------------------- после падения

    void OnFallen()
    {
        bool canCut = logs != null && logs.Enabled;

        if (customTrunkCollider != null)
        {
            // Ваш коллайдер: просто включаем в лежащем положении. Is Trigger и прочее — как настроили сами.
            customTrunkCollider.gameObject.SetActive(true);
            customTrunkCollider.enabled = true;
        }
        else if (logBlocksMovement || canCut)
        {
            // Авто-коллайдер по размеру спрайта. Если ствол можно рубить, а проходить сквозь него разрешено —
            // делаем триггер: игрок проходит, но удар по нему всё равно находится.
            var box = trunkSR.gameObject.AddComponent<BoxCollider2D>();
            box.size = trunkBodyLocal.size;              // только тело ствола, без листвы
            box.offset = trunkBodyLocal.center;
            box.isTrigger = !logBlocksMovement;
        }

        if (canCut)
        {
            // Логический отрезок ствола на экране: от нижнего края спрайта до верхнего.
            // LogPiece висит на pivot — тогда по нему находятся и свой, и авто-коллайдер.
            Vector2 a, e;
            TrunkSegment(out a, out e);

            var piece = trunkPivot.gameObject.AddComponent<LogPiece>();
            piece.SetThickness(trunkWidth * Mathf.Abs(transform.lossyScale.x));
            piece.Init(logs, a, e, TrunkTrueLength(), transform.parent, transform.position.z, ConsumeTrunk);
        }
    }

    /// <summary>Отрезок лежащего ствола на экране (по средней линии спрайта).</summary>
    void TrunkSegment(out Vector2 a, out Vector2 e)
    {
        a = trunkPivot.TransformPoint(new Vector3(trunkAxisX, trunkBottom, 0f));
        e = trunkPivot.TransformPoint(new Vector3(trunkAxisX, trunkTop, 0f));
    }

    /// <summary>"Истинная" длина ствола — не зависит от перспективного сокращения при падении.</summary>
    float TrunkTrueLength()
    {
        return (trunkTop - trunkBottom) * Mathf.Abs(transform.lossyScale.y);
    }

    /// <summary>Ствол разрублен: убираем его — отрубленный кусок и остаток уже созданы как брёвна из префабов.</summary>
    void ConsumeTrunk()
    {
        HideAnimatedVisuals();
        if (trunkPivot != null) Destroy(trunkPivot.gameObject);
    }

    void HideAnimatedVisuals()
    {
        if (animRenderers != null)
            foreach (var r in animRenderers)
                if (r != null) r.enabled = false;
        if (standingTree != null) standingTree.enabled = false;
    }

    IEnumerator FadeOutLog(float duration)
    {
        float t = 0f;
        Color tc = trunkSR.color;
        Color cc = crownSR != null ? crownSR.color : Color.white;
        while (t < duration)
        {
            if (trunkSR == null) yield break;     // ствол уже разрублен
            t += Time.deltaTime;
            float a = 1f - t / duration;
            trunkSR.color = new Color(tc.r, tc.g, tc.b, tc.a * a);
            if (crownSR != null) crownSR.color = new Color(cc.r, cc.g, cc.b, cc.a * a);
            yield return null;
        }
        if (trunkPivot != null) Destroy(trunkPivot.gameObject);
        if (crownPivot != null) Destroy(crownPivot.gameObject);
    }
}

/// <summary>Процедурные спрайты-заглушки 1x1 юнит, чтобы всё работало без арта.</summary>
public static class PlaceholderSprites
{
    public static Sprite Circle(Color color)
    {
        const int size = 64;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
        var px = new Color[size * size];
        float r = size * 0.5f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r));
            float a = Mathf.Clamp01(r - d);
            px[y * size + x] = new Color(color.r, color.g, color.b, color.a * a);
        }
        tex.SetPixels(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
    }

    /// <summary>Прямоугольник 1x1 юнит.</summary>
    public static Sprite Bar(Color color)
    {
        const int size = 64;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        var px = new Color[size * size];
        for (int i = 0; i < px.Length; i++) px[i] = color;
        tex.SetPixels(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
    }
}
