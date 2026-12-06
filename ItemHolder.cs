using UnityEngine;

// 2D top-down. Повесить на персонажа. Подписывается на InventoryUI.OnHeldItemChanged:
// - выбранный в хотбаре предмет показывается в руке (HandItemDisplay);
// - если у предмета isPlaceable, перед персонажем появляется полупрозрачный зелёный
//   "призрак" placedPrefab. R / T переключают вариант (спрайт + коллайдер), E ставит объект.
// - если на placedPrefab есть PlaceableObject с нужными настройками, призрак может
//   примагничиваться к верху или бокам уже стоящих объектов.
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

    private ItemData currentItem;
    private GameObject ghostObject;
    private PlaceableObject ghostPlaceable;
    private SpriteRenderer[] ghostRenderers;
    private bool canPlace = true;
    private bool lastCanPlace = true;

    // К какому объекту сейчас примагничен призрак и сверху ли
    private PlaceableObject snapTarget;
    private bool snappedOnTop;

    // Цель (HitTarget с правилом установки), которая сейчас подсвечена зелёным
    private HitTarget placeTarget;
    private int placedFrame = -1;

    // Другие скрипты (ItemPickupHandler2D) проверяют это, чтобы E не подбирал предметы,
    // пока игрок целится поставить объект
    // Когда призрак скрыт из-за подсвеченной цели, E ничего не ставит, поэтому подбор снова разрешён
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

        // Стоящий сверху рисуется поверх нижнего; рядом — на том же уровне
        if (ghostPlaceable != null)
        {
            int level = snapTarget != null ? snapTarget.StackLevel + (snappedOnTop ? 1 : 0) : 0;
            if (ghostPlaceable.StackLevel != level)
                ghostPlaceable.ApplyStackLevel(level);
        }
    }

    // Ищет ближайший объект, который принимает примагничивание, и считает расстояние
    // от ИГРОКА до его края: вплотную — призрак встаёт на верх объекта,
    // чуть дальше — к его боку (к ближайшей к призраку из разрешённых сторон).
    private void TrySnap(Vector3 basePos, ref Vector3 pos)
    {
        Vector2 playerPos = transform.position;

        PlaceableObject best = null;
        float bestDist = float.MaxValue;

        foreach (PlaceableObject p in PlaceableObject.Active)
        {
            if (p == ghostPlaceable) continue;
            if (!p.acceptsTopSnap && !p.acceptsSideSnap) continue;

            Bounds b = p.GetBounds();
            Vector3 closest = b.ClosestPoint(new Vector3(playerPos.x, playerPos.y, b.center.z));
            float dist = Vector2.Distance(playerPos, closest);

            float reach = Mathf.Max(
                p.acceptsTopSnap ? p.topSnapDistance : 0f,
                p.acceptsSideSnap ? p.sideSnapDistance : 0f);

            if (dist > reach || dist >= bestDist) continue;

            best = p;
            bestDist = dist;
        }

        if (best == null) return;

        if (best.acceptsTopSnap && bestDist <= best.topSnapDistance)
        {
            pos = best.GetTopSnapPosition();
            snapTarget = best;
            snappedOnTop = true;
            return;
        }

        if (best.acceptsSideSnap && bestDist <= best.sideSnapDistance)
        {
            // Смещение pivot призрака от центра его коллайдера, чтобы края коллайдеров совпали точно
            Bounds ghostBounds = ghostPlaceable.GetBounds();
            Vector2 pivotOffset = (Vector2)ghostBounds.center - (Vector2)ghostObject.transform.position;
            Vector2 ge = ghostBounds.extents;

            Bounds tb = best.GetBounds();
            Vector2 c = tb.center;
            Vector2 e = tb.extents;
            float gap = best.sideGap;

            Vector2 reference = (Vector2)basePos + pivotOffset; // где призрак был бы без примагничивания
            bool found = false;
            Vector2 bestCenter = Vector2.zero;
            float bestSqr = 0f;

            var sides = best.sideSnapSides;
            Consider((sides & PlaceableObject.SnapSides.Right) != 0, new Vector2(c.x + e.x + ge.x + gap, c.y), reference, ref found, ref bestCenter, ref bestSqr);
            Consider((sides & PlaceableObject.SnapSides.Left) != 0, new Vector2(c.x - e.x - ge.x - gap, c.y), reference, ref found, ref bestCenter, ref bestSqr);
            Consider((sides & PlaceableObject.SnapSides.Up) != 0, new Vector2(c.x, c.y + e.y + ge.y + gap), reference, ref found, ref bestCenter, ref bestSqr);
            Consider((sides & PlaceableObject.SnapSides.Down) != 0, new Vector2(c.x, c.y - e.y - ge.y - gap), reference, ref found, ref bestCenter, ref bestSqr);

            if (found)
            {
                Vector2 pivotPos = bestCenter - pivotOffset;
                pos = new Vector3(pivotPos.x, pivotPos.y, pos.z);
                snapTarget = best;
                snappedOnTop = false;
            }
        }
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
            placedPlaceable.ApplyStackLevel(ghostPlaceable.StackLevel);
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

        foreach (SpriteRenderer sr in ghostRenderers)
        {
            if (!sr.gameObject.activeInHierarchy) continue;

            if (!found) { bounds = sr.bounds; found = true; }
            else bounds.Encapsulate(sr.bounds);
        }

        return bounds;
    }

    // Мешает ли что-то установке. Объект, на который мы встаём сверху, не считается препятствием.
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
            if (snappedOnTop && owner != null && owner == snapTarget) continue;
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
    }

    private void ApplyGhostColor(bool valid)
    {
        lastCanPlace = valid;
        Color color = valid ? validColor : blockedColor;

        foreach (SpriteRenderer sr in ghostRenderers)
            sr.color = color;
    }
}
