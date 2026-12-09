using System.Collections.Generic;
using UnityEngine;

// 2D top-down. Повесить на персонажа. Подписывается на InventoryUI.OnHeldItemChanged:
// - выбранный в хотбаре предмет показывается в руке (HandItemDisplay);
// - если у предмета isPlaceable, перед персонажем появляется полупрозрачный зелёный
//   "призрак" placedPrefab. R / T переключают вариант (спрайт + коллайдер), E ставит объект.
// - призрак примагничивается к верхней грани ("верх" бревна) или к боку уже стоящих объектов.
//
// Как выбирается, куда встанет призрак:
//   * считается два варианта — "на верх ближайшего бревна" и "рядом с ближайшим бревном";
//     выбирается тот, который ближе к тому месту, куда призрак встал бы без примагничивания.
//     Поэтому "поставить сверху" и "поставить сбоку" больше не путаются.
//   * верх: низ призрака совмещается с верхом нижнего бревна (с учётом Top Overlap).
//   * рядом: если сосед того же направления и игрок стоит сбоку — ровный ряд по высоте
//     (сдвиг только по экрану X); если игрок сверху/снизу — прижим по перпендикуляру;
//     если игрок вдоль бревна — продолжение в торец.
//   * занятые места пропускаются: можно ставить 1-2-3-4 в ряд.
public class ItemHolder : MonoBehaviour
{
    [Header("Ссылки")]
    public InventoryUI inventoryUI;
    [Tooltip("Постоянный объект в руке персонажа (SpriteRenderer) — сам меняет спрайт под текущий предмет")]
    public HandItemDisplay handItemDisplay;
    [Tooltip("Точка перед персонажем — здесь появляется призрак. Если не задана, берётся transform.up * Placement Distance")]
    public Transform placementPoint;

    [Header("Установка")]
    [Tooltip("Префаб бревна (log4) — из него берутся настройки магнита: " +
             "Top/Side Snap Distance, Snap Range Scale, Top Vertical Gap, Side Select Margin. " +
             "Так всё крутится в одном месте — на самом префабе. Можно оставить пустым: " +
             "тогда работают значения из полей ниже")]
    public PlaceableObject snapSettings;
    [Tooltip("Использовать настройки магнита из префаба Snap Settings (иначе — значения полей ниже)")]
    public bool useSnapSettingsFromPrefab = true;

    public float placementDistance = 1.5f;
    public KeyCode placeKey = KeyCode.E;
    [Tooltip("Следующий вариант (поворот)")]
    public KeyCode rotateRightKey = KeyCode.R;
    [Tooltip("Предыдущий вариант (поворот)")]
    public KeyCode rotateLeftKey = KeyCode.T;

    [Header("Куда ставить: сверху или рядом")]
    [Tooltip("Насколько игрок должен выйти за силуэт бревна по экрану, чтобы бревно ставилось РЯДОМ. " +
             "Больше = чаще ставится сверху, меньше = легче поставить рядом")]
    public float sideSelectMargin = 0.15f;

    [Header("Призрак")]
    public Color validColor = new Color(0.2f, 1f, 0.2f, 0.5f);
    public Color blockedColor = new Color(1f, 0.2f, 0.2f, 0.5f);
    [Tooltip("Слои, которые мешают установке (стены, другие постройки). По умолчанию ничего не мешает — призрак всегда зелёный")]
    public LayerMask blockedLayerMask;
    [Tooltip("Цвет, в который окрашивается цель (HitTarget), к которой можно применить предмет по ПКМ")]
    public Color targetHighlightColor = new Color(0.2f, 1f, 0.2f, 0.6f);
    [Tooltip("sortingOrder призрака. Большое число — призрак всегда рисуется поверх поставленных объектов, " +
             "поэтому кажется, что он не 'проваливается под нижние по слоям'")]
    public int ghostSortingOrder = 20000;

    // Настройки магнита: либо с префаба (обычно дефолтный объект-настройка), либо с самого призрака
    private PlaceableObject SnapConfig()
    {
        if (useSnapSettingsFromPrefab && snapSettings != null) return snapSettings;
        return ghostPlaceable;
    }

    private ItemData currentItem;
    private GameObject ghostObject;
    private PlaceableObject ghostPlaceable;
    private SpriteRenderer[] ghostRenderers;
    private int[] ghostOffsets;
    private bool canPlace = true;
    private bool lastCanPlace = true;

    // К какому объекту сейчас примагничен призрак и сверху ли
    private PlaceableObject snapTarget;
    private bool snappedOnTop;

    // Настройки магнита, действующие в этом кадре (из префаба Snap Settings или с призрака)
    private PlaceableObject snapCfg;

    // Цель (HitTarget с правилом установки), которая сейчас подсвечена зелёным
    private HitTarget placeTarget;
    private int placedFrame = -1;

    // Другие скрипты (ItemPickupHandler2D) проверяют это, чтобы E не подбирал предметы,
    // пока игрок целится поставить объект.
    // Когда призрак скрыт из-за подсвеченной цели, E ничего не ставит, поэтому подбор снова разрешён.
    public bool HasActiveGhost => ghostObject != null && ghostObject.activeSelf && !InventoryUI.IsOpen;

    // Какая-то цель (HitTarget) подсвечена зелёным: ПКМ в этот момент применяет к ней предмет.
    // PlayerInteraction2D проверяет это, чтобы тот же ПКМ не открыл заодно дверь рядом.
    // Остаётся true ещё и в кадре установки, независимо от порядка Update у скриптов.
    public bool HasPlaceTarget =>
        (ghostObject != null && placeTarget != null && !InventoryUI.IsOpen) || placedFrame == Time.frameCount;

    void OnEnable()
    {
        if (inventoryUI != null)
            inventoryUI.OnHeldItemChanged += HandleHeldItemChanged;
    }

    void OnDisable()
    {
        if (inventoryUI != null)
            inventoryUI.OnHeldItemChanged -= HandleHeldItemChanged;

        ClearPlaceTarget();
    }

    private void HandleHeldItemChanged(ItemData item)
    {
        currentItem = item;

        if (handItemDisplay != null)
            handItemDisplay.SetItem(item);

        if (ghostObject != null) Destroy(ghostObject);
        ghostObject = null;
        ghostPlaceable = null;
        ghostRenderers = null;
        ghostOffsets = null;
        snapTarget = null;
        snappedOnTop = false;
        ClearPlaceTarget();

        if (item == null || !item.isPlaceable || item.placedPrefab == null) return;

        ghostObject = Instantiate(item.placedPrefab);
        ghostPlaceable = ghostObject.GetComponent<PlaceableObject>(); // до PrepareGhost, который отключит скрипты
        PrepareGhost(ghostObject);
        UpdateGhostTransform();
        ApplyGhostColor(true);
    }

    void Update()
    {
        if (ghostObject == null) return;

        // Повороты — только при закрытом инвентаре. Сначала варианты, потом позиция:
        // размеры нового варианта влияют на примагничивание
        if (!InventoryUI.IsOpen && ghostPlaceable != null && ghostPlaceable.VariantCount > 1)
        {
            if (Input.GetKeyDown(rotateRightKey)) ghostPlaceable.SetVariant(ghostPlaceable.VariantIndex + 1);
            if (Input.GetKeyDown(rotateLeftKey)) ghostPlaceable.SetVariant(ghostPlaceable.VariantIndex - 1);
        }

        UpdateGhostTransform();
        UpdatePlaceTarget();

        // Пока подсвечена цель, призрак самого предмета скрыт: действие идёт на цель, а не на землю
        bool ghostVisible = placeTarget == null;
        if (ghostObject.activeSelf != ghostVisible)
            ghostObject.SetActive(ghostVisible);

        canPlace = !IsBlocked();
        if (canPlace != lastCanPlace)
            ApplyGhostColor(canPlace);

        // Пока открыт инвентарь, призрак виден, но ставить нельзя
        if (InventoryUI.IsOpen) return;

        // ПКМ — применить предмет к подсвеченной цели (она от этого изменится).
        // Не зависит от того, свободно ли место перед игроком для обычной установки по E
        if (placeTarget != null && Input.GetMouseButtonDown(1))
        {
            PlaceOnTarget();
            return;
        }

        if (placeTarget == null && Input.GetKeyDown(placeKey) && canPlace)
            PlaceItem();
    }

    private void UpdateGhostTransform()
    {
        Vector3 basePos = placementPoint != null
            ? placementPoint.position
            : transform.position + transform.up * placementDistance;

        Vector3 pos = basePos;
        snapTarget = null;
        snappedOnTop = false;
        if (ghostPlaceable != null && ghostPlaceable.snapsToOtherObjects)
            TrySnap(basePos, ref pos);

        // Z берём у самого префаба, чтобы не менялась глубина
        pos.z = currentItem.placedPrefab.transform.position.z;
        ghostObject.transform.position = pos;

        // Стоящий сверху рисуется поверх нижнего; рядом — на уровне соседа
        int level = snapTarget != null ? snapTarget.StackLevel + (snappedOnTop ? 1 : 0) : 0;
        if (ghostPlaceable != null && ghostPlaceable.StackLevel != level)
            ghostPlaceable.ApplyStackLevel(level);

        UpdateGhostSorting();
    }

    // Призрак всегда рисуется поверх всех обычных спрайтов: иначе полупрозрачное бревно
    // в руках уходит за уже поставленное, и кажется, что оно "ниже по слоям".
    private void UpdateGhostSorting()
    {
        if (ghostRenderers == null || ghostRenderers.Length == 0) return;

        for (int i = 0; i < ghostRenderers.Length; i++)
            if (ghostRenderers[i] != null)
                ghostRenderers[i].sortingOrder = ghostSortingOrder + (ghostOffsets != null ? ghostOffsets[i] : 0);
    }

    // Ищет ближайший объект, к которому можно примагнититься, и считает расстояние
    // от ИГРОКА до его коллайдера: вплотную — призрак встаёт на верх объекта,
    // чуть дальше — рядом с ним (сбоку, вдоль его длины).
    // Проверка настроек прямо в игре: ПКМ по компоненту ItemHolder в инспекторе
    // (шестерёнка -> Show Current Snap Settings) или из своего кода.
    [ContextMenu("Show Current Snap Settings")]
    public void ShowCurrentSnapSettings()
    {
        PlaceableObject cfg = SnapConfig();
        if (cfg == null)
        {
            Debug.Log("[Магнит] нет ни Snap Settings в ItemHolder, ни призрака — значения берутся из самого бревна");
            return;
        }
        cfg.LogSnapSettings();
    }

    private void TrySnap(Vector3 basePos, ref Vector3 pos)
    {
        Vector2 playerPos = transform.position;
        snapCfg = SnapConfig();

        // Ищем ближайшее бревно, к которому можно примагнититься, отдельно для "сверху" и "рядом"
        // Нижние объекты — только для "рядом", верхние (самый верх колонны) — для "сверху".
        // Раньше для "сверху" тоже брался нижний объект, и наращивание колонны
        // срывалось на соседа, который стоит рядом.
        // Дальность магнита: одна ручка Snap Range Scale + Top/Side Snap Distance
        float topRange = snapCfg != null ? snapCfg.TopSnapRange : 2f;
        float sideRange = snapCfg != null ? snapCfg.SideSnapRange : 2f;

        PlaceableObject bestTopTarget = null, bestSide = null;
        float bestTopDist = float.MaxValue, bestSideDist = float.MaxValue;
        int bestTopLevel = -1;

        foreach (PlaceableObject p in PlaceableObject.Active)
        {
            if (p == null || p == ghostPlaceable) continue;
            if (!p.isActiveAndEnabled) continue;               // призраки и выключенные не участвуют
            if (!p.acceptsTopSnap && !p.acceptsSideSnap) continue;

            // Близость считается до "следа" объекта на земле (центр прижатого прямоугольника),
            // а не до коллайдера в его высоте: так до верха поленницы можно дотянуться, стоя на земле.
            // Дальность задаётся в инспекторе: Top/Side Snap Distance * Snap Range Scale.
            float dist = p.DistanceToFootprint(playerPos);

            // Если на бревне уже что-то стоит — целимся на верх всей поленницы.
            // Из нескольких подходящих берём более высокий уровень: стройка продолжается вверх.
            if (p.acceptsTopSnap)
            {
                PlaceableObject top = p.TopOfColumn;
                int level = top.StackLevel;
                float topDist = top.DistanceToFootprint(playerPos);

                if (topDist <= topRange &&
                    (level > bestTopLevel || (level == bestTopLevel && topDist < bestTopDist)))
                {
                    bestTopTarget = top;
                    bestTopDist = topDist;
                    bestTopLevel = level;
                }
            }

            if (p.acceptsSideSnap && dist <= sideRange && dist < bestSideDist)
            {
                bestSide = p;
                bestSideDist = dist;
            }
        }

        if (bestTopTarget == null && bestSide == null) return;

        // Считаем оба варианта и выбираем тот, который ближе к тому месту, куда призрак
        // встал бы сам. Так "поставить сверху" и "поставить рядом" больше не путаются:
        // если игрок смотрит на верх бревна — ставим на верх, если вбок — рядом.
        Vector3 topPos = Vector3.zero, sidePos = Vector3.zero;
        PlaceableObject sideTarget = null;

        bool hasTop = bestTopTarget != null && ComputeTopPos(bestTopTarget, ref topPos);
        bool hasSide = bestSide != null && ComputeSidePos(bestSide, basePos, ref sidePos, ref sideTarget);

        // "Рядом" — всегда от БЛИЖАЙШЕГО к игроку бревна. Иначе при длинном ряде сосед
        // считался от центра колонны и бревно улетало далеко в сторону.
        if (hasSide) hasSide = RetargetSideToNearest(bestSide, ref sidePos, ref sideTarget);

        if (hasTop && hasSide)
        {
            // Оба варианта возможны. Правило простое и предсказуемое:
            //   * игрок стоит НАД/ПОД бревном или в линию с ним -> ставим СВЕРХУ
            //     (это основное действие, и бревно встаёт ровно на нижнее, без диагонали);
            //   * игрок ЯВНО СБОКУ (вышел за силуэт бревна по экрану X больше чем на Side Select Margin)
            //     и при этом новое бревно не окажется нарисованным ЗА существующими -> ставим РЯДОМ.
            PlaceableObject.Footprint sf = sideTarget.GetFootprint();

            float minX, maxX, minY, maxY;
            PlaceableObject.ScreenBounds(sf, out minX, out maxX, out minY, out maxY);

            float beyondX = Mathf.Max(0f, Mathf.Max(minX - playerPos.x, playerPos.x - maxX));
            bool playerBeside = beyondX > sideSelectMargin;

            int topOrder = bestTopTarget.SortingOrderForLevel(bestTopTarget.StackLevel + 1);
            PlaceableObject sideBelow = sideTarget.Below;
            int sideOrder = sideTarget.SortingOrderForLevel(sideBelow != null ? sideBelow.StackLevel + 1 : 0);

            if (playerBeside && sideOrder >= topOrder) hasTop = false;   // ставим рядом
            else hasSide = false;                                        // ставим сверху
        }

        if (hasTop)
        {
            pos = new Vector3(topPos.x, topPos.y, pos.z);
            snapTarget = bestTopTarget;
            snappedOnTop = true;
            return;
        }

        if (hasSide)
        {
            pos = new Vector3(sidePos.x, sidePos.y, pos.z);
            snapTarget = sideTarget;
            snappedOnTop = false;
        }
    }

    // Верх: низ призрака ставим РОВНО на верх нижнего бревна.
    //   X — центр низа нижнего (никакого сдвига по диагонали),
    //   Y — верх нижнего + Top Overlap + Top Vertical Gap.
    // Отдельная точка задаётся: Top Vertical Gap (вверх/вниз), Top Side Offset (X).
    private bool ComputeTopPos(PlaceableObject target, ref Vector3 pos)
    {
        if (target == null || !target.acceptsTopSnap) return false;

        Vector3 top = target.GetTopPoint();
        Vector2 offset = ghostPlaceable != null ? ghostPlaceable.BottomOffset : Vector2.zero;

        // Толщина берётся у НИЖНЕГО бревна и только из активного вида — иначе
        // горизонтальный вид из префаба добавлял лишнюю высоту
        float thickness = target.GetFootprint().thickness;
        float overlap = Mathf.Clamp01(target.topOverlap) * thickness;

        PlaceableObject cfg = snapCfg != null ? snapCfg : target;
        Vector2 sideOffset = cfg.topSideOffset;

        float x = top.x - offset.x + sideOffset.x;
        float y = top.y + overlap - offset.y + cfg.topVerticalGap + sideOffset.y;

        pos = new Vector3(x, y, pos.z);
        return true;
    }

    // Пересчитывает "рядом" от ближайшего к игроку бревна той цели, что выбрана.
    // Нужно, когда игрок стоит у длинного ряда: считаем от бревна рядом с ним,
    // а не от центра поленницы.
    private bool RetargetSideToNearest(PlaceableObject side, ref Vector3 pos, ref PlaceableObject sideTarget)
    {
        if (side == null || ghostPlaceable == null) return false;

        Vector2 playerPos = transform.position;
        PlaceableObject nearest = null;
        float bestDist = float.MaxValue;

        foreach (PlaceableObject p in PlaceableObject.Active)
        {
            if (p == null || p == ghostPlaceable || !p.isActiveAndEnabled) continue;
            if (!p.acceptsSideSnap) continue;
            if (!p.SameDirectionAs(side, side.sameDirectionAngle)) continue;

            float d = (p.SnapPoint - playerPos).sqrMagnitude;
            if (d < bestDist) { bestDist = d; nearest = p; }
        }

        if (nearest == null || nearest == sideTarget) return true;

        Vector3 basePos = placementPoint != null
            ? placementPoint.position
            : transform.position + transform.up * placementDistance;

        Vector3 newPos = pos;
        PlaceableObject newTarget = null;

        if (!ComputeSidePos(nearest, basePos, ref newPos, ref newTarget)) return true;

        pos = newPos;
        sideTarget = newTarget;
        return true;
    }

    // Рядом с объектом. Правила:
    //
    //  * Игрок стоит СБОКУ (слева/справа) -> сосед того же направления встаёт РОВНО на той же
    //    высоте, сдвиг только по экрану X. Раньше сдвиг считался по перпендикуляру к наклонному
    //    бревну, поэтому бревно "уезжало" вверх по диагонали.
    //  * Игрок стоит СВЕРХУ/СНИЗУ -> сосед прижимается по перпендикуляру к бревну
    //    (для наклонного бревна это аккуратное продолжение по диагонали).
    //  * В ТОРЕЦ — продолжение бревна, если игрок стоит вдоль него.
    //  * Если место уже занято, берётся следующее свободное вдоль того же направления
    //    (так можно ставить 1-2-3-4 подряд).
    private bool ComputeSidePos(PlaceableObject target, Vector3 basePos, ref Vector3 pos, ref PlaceableObject sideTarget)
    {
        PlaceableObject.Footprint tf = target.GetFootprint();
        PlaceableObject.Footprint gf = ghostPlaceable != null ? ghostPlaceable.GetFootprint() : tf;

        bool same = ghostPlaceable != null && ghostPlaceable.SameDirectionAs(target, target.sameDirectionAngle);

        Vector2 reference = new Vector2(basePos.x, basePos.y);
        Vector2 playerPos = transform.position;
        Vector2 toPlayer = playerPos - tf.center;

        // Игрок сбоку: вышел за силуэт бревна по экрану X сильнее, чем по Y
        float minX, maxX, minY, maxY;
        PlaceableObject.ScreenBounds(tf, out minX, out maxX, out minY, out maxY);
        float beyondX = Mathf.Max(0f, Mathf.Max(minX - playerPos.x, playerPos.x - maxX));
        float beyondY = Mathf.Max(0f, Mathf.Max(minY - playerPos.y, playerPos.y - maxY));
        bool playerBeside = beyondX >= beyondY;

        List<Vector2> occupied = new List<Vector2>();
        foreach (PlaceableObject p in PlaceableObject.Active)
        {
            if (p == null || !p.isActiveAndEnabled) continue;
            occupied.Add(p.GetFootprint().center);
        }

        bool found = false;
        Vector2 bestCenter = Vector2.zero;
        float bestSqr = 0f;

        var sides = target.sideSnapSides;

        // --- 1) продолжение в торец (только если игрок стоит вдоль бревна)
        AddPoint(occupied, (sides & PlaceableObject.SnapSides.Right) != 0,
                 tf.center + tf.axis * (tf.length * 0.5f + gf.length * 0.5f + target.sideGap),
                 reference, tf.center, playerPos, 0.55f, ref found, ref bestCenter, ref bestSqr);

        AddPoint(occupied, (sides & PlaceableObject.SnapSides.Left) != 0,
                 tf.center - tf.axis * (tf.length * 0.5f + gf.length * 0.5f + target.sideGap),
                 reference, tf.center, playerPos, 0.55f, ref found, ref bestCenter, ref bestSqr);

        // --- 2) ровный ряд по высоте (сосед того же направления, игрок сбоку)
        bool rowMode = same && target.sameColumnMode == PlaceableObject.SideMode.SameHeight && playerBeside;

        if (rowMode)
        {
            float overlap = Mathf.Clamp(target.sameColumnOverlap, 0f, 0.9f);
            float wTarget = PlaceableObject.ScreenWidth(tf);
            float wGhost = PlaceableObject.ScreenWidth(gf);

            float dx = (wTarget + wGhost) * 0.5f - overlap * Mathf.Min(wTarget, wGhost) + target.sideGap;

            AddPoint(occupied, (sides & PlaceableObject.SnapSides.Right) != 0,
                     new Vector2(tf.center.x + dx, tf.center.y),
                     reference, tf.center, playerPos, 0.2f, ref found, ref bestCenter, ref bestSqr);

            AddPoint(occupied, (sides & PlaceableObject.SnapSides.Left) != 0,
                     new Vector2(tf.center.x - dx, tf.center.y),
                     reference, tf.center, playerPos, 0.2f, ref found, ref bestCenter, ref bestSqr);
        }
        else
        {
            // --- 3) прижимаем по перпендикуляру (и случай "сосед поперёк бревна")
            float shift = same ? target.sideShiftSame : target.sideShiftCross;
            float along = shift > 0f ? Mathf.Min(tf.length, gf.length) * shift : 0f;

            Vector2 sideVec = tf.perp * (tf.thickness * 0.5f + gf.thickness * 0.5f + target.sideGap);

            AddPoint(occupied, (sides & PlaceableObject.SnapSides.Up) != 0,
                     tf.center + sideVec + tf.axis * along,
                     reference, tf.center, playerPos, 0.2f, ref found, ref bestCenter, ref bestSqr);

            AddPoint(occupied, (sides & PlaceableObject.SnapSides.Down) != 0,
                     tf.center - sideVec + tf.axis * along,
                     reference, tf.center, playerPos, 0.2f, ref found, ref bestCenter, ref bestSqr);
        }

        // --- 4) ничего не подошло — просто ближайшая свободная сторона
        if (!found)
        {
            Vector2 sideVec = tf.perp * (tf.thickness * 0.5f + gf.thickness * 0.5f + target.sideGap);

            AddPoint(occupied, (sides & PlaceableObject.SnapSides.Up) != 0,
                     tf.center + sideVec, reference, tf.center, playerPos, -1f, ref found, ref bestCenter, ref bestSqr);

            AddPoint(occupied, (sides & PlaceableObject.SnapSides.Down) != 0,
                     tf.center - sideVec, reference, tf.center, playerPos, -1f, ref found, ref bestCenter, ref bestSqr);
        }

        if (!found) return false;

        Vector2 pivotOffset = gf.center - (Vector2)ghostObject.transform.position;
        Vector2 pivotPos = bestCenter - pivotOffset;
        pos = new Vector3(pivotPos.x, pivotPos.y, pos.z);
        sideTarget = target;
        return true;
    }

    // Ставит точку на рассмотрение. Если она уже занята другим объектом, идём дальше
    // вдоль того же направления (как в настоящей поленнице: 1-2-3-4 в ряд).
    private static void AddPoint(List<Vector2> occupied, bool allowed, Vector2 center, Vector2 reference,
                                 Vector2 objectCenter, Vector2 directionFrom, float minDot,
                                 ref bool found, ref Vector2 bestCenter, ref float bestSqr)
    {
        if (!allowed) return;

        Vector2 step = center - objectCenter;
        if (step.sqrMagnitude < 1e-6f) return;

        const int maxSteps = 8;
        for (int i = 0; i < maxSteps; i++)
        {
            Vector2 p = center + step * i;

            if (!IsOccupied(occupied, p))
            {
                Consider(true, p, reference, objectCenter, directionFrom, minDot, ref found, ref bestCenter, ref bestSqr);
                return;
            }
        }
    }

    private static bool IsOccupied(List<Vector2> occupied, Vector2 p)
    {
        if (occupied == null) return false;

        const float minDist = 0.25f;
        for (int i = 0; i < occupied.Count; i++)
            if ((occupied[i] - p).sqrMagnitude < minDist * minDist) return true;

        return false;
    }

    // Выбирает ближайшую к призраку точку из разрешённых сторон.
    // minDot — минимальное совпадение направления: точка учитывается только если игрок стоит
    // примерно с этой стороны объекта (чтобы "вбок" не превращалось в "сверху" и наоборот).
    private static void Consider(bool allowed, Vector2 candidateCenter, Vector2 reference, Vector2 objectCenter,
                                 Vector2 directionFrom, float minDot,
                                 ref bool found, ref Vector2 bestCenter, ref float bestSqr)
    {
        if (!allowed) return;

        if (minDot > -1f)
        {
            Vector2 dir = candidateCenter - objectCenter;
            Vector2 toRef = directionFrom - objectCenter;

            if (dir.sqrMagnitude > 1e-6f && toRef.sqrMagnitude > 1e-6f)
            {
                float dot = Vector2.Dot(dir.normalized, toRef.normalized);
                if (dot < minDot) return;
            }
        }

        float sqr = (candidateCenter - reference).sqrMagnitude;
        if (!found || sqr < bestSqr)
        {
            found = true;
            bestCenter = candidateCenter;
            bestSqr = sqr;
        }
    }

    // Ищет ближайший HitTarget, у которого есть правило установки для предмета в руках,
    // и если игрок ближе его Place Distance — красит его в зелёный призрак
    private void UpdatePlaceTarget()
    {
        HitTarget newTarget = InventoryUI.IsOpen ? null : FindPlaceTarget();

        if (newTarget == placeTarget) return;

        if (placeTarget != null)
            placeTarget.SetHighlight(false, Color.white);

        if (newTarget != null)
            newTarget.SetHighlight(true, targetHighlightColor);

        placeTarget = newTarget;
    }

    private HitTarget FindPlaceTarget()
    {
        if (currentItem == null) return null;

        Vector2 playerPos = transform.position;
        HitTarget best = null;
        float bestDist = float.MaxValue;

        foreach (HitTarget target in HitTarget.Active)
        {
            if (target.FindPlaceRule(currentItem) == null) continue;

            Bounds bounds = target.GetBounds();
            Vector3 closest = bounds.ClosestPoint(new Vector3(playerPos.x, playerPos.y, bounds.center.z));
            float dist = Vector2.Distance(playerPos, closest);

            if (dist > target.placeDistance || dist >= bestDist) continue;

            best = target;
            bestDist = dist;
        }

        return best;
    }

    private void ClearPlaceTarget()
    {
        if (placeTarget != null)
            placeTarget.SetHighlight(false, Color.white);

        placeTarget = null;
    }

    // ПКМ: "ставим" предмет на цель. Цель заменяется префабом из правила,
    // предмет расходуется (или превращается в Result Item)
    private void PlaceOnTarget()
    {
        int slotIndex = inventoryUI.SelectedSlotIndex;
        placedFrame = Time.frameCount;

        placeTarget.TryPlace(currentItem, inventoryUI.inventorySystem, slotIndex);
        placeTarget = null;
    }

    private void PlaceItem()
    {
        GameObject placed = Instantiate(currentItem.placedPrefab, ghostObject.transform.position, Quaternion.identity);

        PlaceableObject placedPlaceable = placed.GetComponent<PlaceableObject>();
        if (placedPlaceable != null && ghostPlaceable != null)
        {
            placedPlaceable.SetVariant(ghostPlaceable.VariantIndex);

            // Ссылка на нижний объект и уровень стака: вся колонна сортируется согласованно,
            // поэтому верхнее бревно больше не проваливается под нижнее.
            // Поставленное РЯДОМ сортируется обычной Y-сортировкой (уровень 0).
            if (snappedOnTop && snapTarget != null)
                placedPlaceable.SetStack(snapTarget, snapTarget.StackLevel + 1);
            else
                placedPlaceable.SetStack(null, 0);
        }

        int slotIndex = inventoryUI.SelectedSlotIndex;
        if (slotIndex >= 0)
            inventoryUI.inventorySystem.RemoveItem(slotIndex, 1);
        // Если предметы кончились, сработает OnHeldItemChanged(null) и призрак уберётся сам
    }

    private Bounds GetGhostBounds()
    {
        if (ghostPlaceable != null)
            return ghostPlaceable.GetBounds();

        bool found = false;
        Bounds bounds = new Bounds(ghostObject.transform.position, Vector3.zero);

        if (ghostRenderers == null) return bounds;

        foreach (SpriteRenderer sr in ghostRenderers)
        {
            if (sr == null || !sr.gameObject.activeInHierarchy) continue;

            if (!found) { bounds = sr.bounds; found = true; }
            else bounds.Encapsulate(sr.bounds);
        }

        return bounds;
    }

    // Мешает ли что-то установке. Объект, на который мы встаём сверху или рядом с которым
    // ставим, не считается препятствием.
    private bool IsBlocked()
    {
        if (blockedLayerMask.value == 0 || ghostRenderers == null || ghostRenderers.Length == 0)
            return false;

        Bounds bounds = GetGhostBounds();

        // чуть уменьшаем область, чтобы касание краёв не считалось препятствием
        Collider2D[] hits = Physics2D.OverlapBoxAll(bounds.center, bounds.size * 0.9f, 0f, blockedLayerMask);

        foreach (Collider2D hit in hits)
        {
            PlaceableObject owner = hit.GetComponentInParent<PlaceableObject>();
            if (owner != null && owner == snapTarget) continue;
            return true;
        }

        return false;
    }

    // Призрак не должен ни с чем сталкиваться и ничего "делать" — выключаем физику и скрипты.
    // Включая PlaceableObject: он при этом пропадает из PlaceableObject.Active, и к призраку
    // ничего не примагничивается. Методы на отключённом компоненте по-прежнему вызываются.
    private void PrepareGhost(GameObject obj)
    {
        foreach (Collider2D col in obj.GetComponentsInChildren<Collider2D>(true))
            col.enabled = false;

        foreach (Rigidbody2D rb in obj.GetComponentsInChildren<Rigidbody2D>(true))
            rb.simulated = false;

        foreach (MonoBehaviour mb in obj.GetComponentsInChildren<MonoBehaviour>(true))
            mb.enabled = false;

        // includeInactive = true, чтобы при смене варианта покрашены были и ещё выключенные спрайты
        ghostRenderers = obj.GetComponentsInChildren<SpriteRenderer>(true);

        // Взаимный порядок спрайтов внутри префаба (тень под бревном и т.п.)
        ghostOffsets = new int[ghostRenderers.Length];
        int min = int.MaxValue;
        for (int i = 0; i < ghostRenderers.Length; i++)
            if (ghostRenderers[i] != null) min = Mathf.Min(min, ghostRenderers[i].sortingOrder);
        if (min == int.MaxValue) min = 0;
        for (int i = 0; i < ghostRenderers.Length; i++)
            ghostOffsets[i] = ghostRenderers[i] != null ? ghostRenderers[i].sortingOrder - min : 0;
    }

    private void ApplyGhostColor(bool valid)
    {
        lastCanPlace = valid;
        Color color = valid ? validColor : blockedColor;

        foreach (SpriteRenderer sr in ghostRenderers)
            if (sr != null) sr.color = color;
    }
}
