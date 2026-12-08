using System.Collections.Generic;
using UnityEngine;

// 2D top-down. Повесить на персонажа. Подписывается на InventoryUI.OnHeldItemChanged:
// - выбранный в хотбаре предмет показывается в руке (HandItemDisplay);
// - если у предмета isPlaceable, перед персонажем появляется полупрозрачный зелёный
//   "призрак" placedPrefab. R / T переключают вариант (спрайт + коллайдер), E ставит объект.
// - призрак примагничивается к верхней грани ("верх" бревна) или к боку уже стоящих объектов.
//
// Что исправлено по сравнению с прошлой версией:
//   1) Примагничивание вплотную. Размеры считаются по ПРИЖАТОМУ прямоугольнику коллайдера,
//      а низ верхнего объекта совмещается с верхом нижнего. Наклон спрайта и пустое место
//      в текстуре больше ничего не сдвигают.
//   2) Стак выше двух. К первому бревну нельзя поставить второе, если на нём уже кто-то
//      стоит (иначе третье бревно "прилипало" бы к первому и строительство ломалось).
//      Рядом с бревном призрак всегда сдвигается вдоль его длины (кладка в перевязку),
//      поэтому сбоку от первого бревна можно ставить сколько угодно, без наложений.
//   3) Отрисовка. Сам призрак рисуется поверх всего, а поставленный объект получает
//      уровень стака и сортируется вместе с колонной (см. PlaceableObject).
public class ItemHolder : MonoBehaviour
{
    [Header("Ссылки")]
    public InventoryUI inventoryUI;
    [Tooltip("Постоянный объект в руке персонажа (SpriteRenderer) — сам меняет спрайт под текущий предмет")]
    public HandItemDisplay handItemDisplay;
    [Tooltip("Точка перед персонажем — здесь появляется призрак. Если не задана, берётся transform.up * Placement Distance")]
    public Transform placementPoint;

    [Header("Установка")]
    public float placementDistance = 1.5f;
    public KeyCode placeKey = KeyCode.E;
    [Tooltip("Следующий вариант (поворот)")]
    public KeyCode rotateRightKey = KeyCode.R;
    [Tooltip("Предыдущий вариант (поворот)")]
    public KeyCode rotateLeftKey = KeyCode.T;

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
    private void TrySnap(Vector3 basePos, ref Vector3 pos)
    {
        Vector2 playerPos = transform.position;

        // Два прохода: сначала ищем, на что можно встать СВЕРХУ, и только если такого нет — РЯДОМ.
        // Целимся в любое бревно поленницы — ставим на самый верх этой поленницы.
        // Раньше выбирался просто ближайший объект, и если у нижнего бревна верх был занят,
        // призрак примагничивался к его ТОРЦУ — бревно "прилипало" в стороне.
        PlaceableObject bestTop = null;
        float bestTopDist = float.MaxValue;

        PlaceableObject bestSide = null;
        float bestSideDist = float.MaxValue;

        foreach (PlaceableObject p in PlaceableObject.Active)
        {
            if (p == null || p == ghostPlaceable) continue;
            // призраки и выключенные объекты не участвуют
            if (!p.isActiveAndEnabled) continue;
            if (!p.acceptsTopSnap && !p.acceptsSideSnap) continue;

            // Расстояние до следа объекта на земле, а не до коллайдера в его высоте:
            // так до верхних брёвен поленницы можно дотянуться, стоя на земле
            float dist = p.DistanceToFootprint(playerPos);

            // Если на этом бревне уже что-то стоит — целимся на верх всей поленницы
            if (p.acceptsTopSnap && dist <= p.topSnapDistance && dist < bestTopDist)
            {
                bestTop = p.TopOfColumn;
                bestTopDist = dist;
            }

            if (p.acceptsSideSnap && dist <= p.sideSnapDistance && dist < bestSideDist)
            {
                bestSide = p;
                bestSideDist = dist;
            }
        }

        if (bestTop != null)
        {
            SnapOnTop(bestTop, ref pos);
            return;
        }

        if (bestSide != null)
            SnapBeside(bestSide, basePos, ref pos);
    }

    // Верх: НИЗ призрака ставим в ВЕРХ цели (с учётом "утопления" topOverlap)
    private void SnapOnTop(PlaceableObject target, ref Vector3 pos)
    {
        Vector3 top = target.GetTopPoint();
        Vector2 offset = ghostPlaceable != null ? ghostPlaceable.BottomOffset : Vector2.zero;

        float overlap = Mathf.Clamp01(target.topOverlap) * target.GetFootprint().thickness;

        pos = new Vector3(top.x - offset.x, top.y + overlap - offset.y, pos.z);
        snapTarget = target;
        snappedOnTop = true;
    }

    // Рядом: центр прижатого прямоугольника смещаем на длину соседа вдоль его оси плюс
    // пол-толщины (если бревно кладут поперёк) плюс зазор. Сторона выбирается по нормали
    // соседа: Up/Down — поперёк (выше/ниже на экране), Left/Right — с торцов.
    private void SnapBeside(PlaceableObject target, Vector3 basePos, ref Vector3 pos)
    {
        PlaceableObject.Footprint tf = target.GetFootprint();
        PlaceableObject.Footprint gf = ghostPlaceable != null ? ghostPlaceable.GetFootprint() : tf;

        Vector2 ghAxis = Mathf.Abs(Vector2.Dot(gf.axis, tf.axis)) > 0.95f ? tf.axis : gf.axis;
        // "Вверх" по экрану — так же, как у соседа (у призрака нормаль уже смотрит вверх)
        Vector2 reference = new Vector2(basePos.x, basePos.y);

        bool found = false;
        Vector2 bestCenter = Vector2.zero;
        float bestSqr = 0f;

        var sides = target.sideSnapSides;

        // Поперёк бревна (на экране выше / ниже)
        Consider((sides & PlaceableObject.SnapSides.Up) != 0,
                 tf.center + tf.perp * (tf.thickness * 0.5f + gf.thickness * 0.5f + target.sideGap)
                             + ghAxis * (target.sideShift * tf.length),
                 reference, ref found, ref bestCenter, ref bestSqr);

        Consider((sides & PlaceableObject.SnapSides.Down) != 0,
                 tf.center - tf.perp * (tf.thickness * 0.5f + gf.thickness * 0.5f + target.sideGap)
                             - ghAxis * (target.sideShift * tf.length),
                 reference, ref found, ref bestCenter, ref bestSqr);

        // С торцов (левее / правее)
        Consider((sides & PlaceableObject.SnapSides.Right) != 0,
                 tf.center + tf.axis * (tf.length * 0.5f + gf.length * 0.5f + target.sideGap),
                 reference, ref found, ref bestCenter, ref bestSqr);

        Consider((sides & PlaceableObject.SnapSides.Left) != 0,
                 tf.center - tf.axis * (tf.length * 0.5f + gf.length * 0.5f + target.sideGap),
                 reference, ref found, ref bestCenter, ref bestSqr);

        if (!found) return;

        Vector2 pivotOffset = gf.center - (Vector2)ghostObject.transform.position;
        Vector2 pivotPos = bestCenter - pivotOffset;
        pos = new Vector3(pivotPos.x, pivotPos.y, pos.z);
        snapTarget = target;
        snappedOnTop = false;
    }

    private static void Consider(bool allowed, Vector2 candidateCenter, Vector2 reference,
                                 ref bool found, ref Vector2 bestCenter, ref float bestSqr)
    {
        if (!allowed) return;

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
