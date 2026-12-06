using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// Повесить на панель инвентаря (дочерний объект Canvas).
// Требуется: Slots Parent с GridLayoutGroup, префаб слота (InventorySlotUI),
// и отдельный Image "DragIcon" на канвасе поверх всего (для летящей иконки).
public class InventoryUI : MonoBehaviour
{
    [Header("Ссылки")]
    public InventorySystem inventorySystem;
    public Transform slotsParent;
    public GameObject slotPrefab;
    public Image dragIcon;

    [Header("Хотбар (как в Minecraft)")]
    [Tooltip("Родитель нижних ячеек — ДОЛЖЕН быть вне Panel Root, чтобы оставаться видимым при закрытом инвентаре")]
    public Transform hotbarSlotsParent;
    [Tooltip("Сколько первых слотов инвентаря дублируется в хотбаре снизу экрана")]
    public int hotbarSize = 9;
    [Tooltip("UI-объект подписи с названием предмета (будет сам перемещаться над нужной ячейкой)")]
    public RectTransform itemNameLabel;
    public TextMeshProUGUI itemNameText;
    [Tooltip("На сколько пикселей поднять подпись над ячейкой")]
    public float itemNameVerticalOffset = 20f;

    [Header("Открытие/закрытие")]
    public GameObject panelRoot;
    public KeyCode toggleKey = KeyCode.Tab;
    public bool startOpen = false;

    [Header("Крафт")]
    [Tooltip("Зона свободного размещения предметов для крафта (необязательно)")]
    public CraftingAreaUI craftingArea;

    [Header("Выбрасывание в мир")]
    [Tooltip("Точка на персонаже, откуда спавнится и куда (dropPoint.up) летит выброшенный предмет")]
    public Transform dropPoint;
    [Tooltip("Клавиша для выброса предмета, на который сейчас наведён курсор")]
    public KeyCode dropKey = KeyCode.Q;

    private InventorySlotUI[] slotUIs;
    private InventorySlotUI[] hotbarUIs;
    private int hoveredSlotIndex = -1;
    private int selectedSlotIndex = -1;
    private ItemData lastHeldItem = null;

    // Другие скрипты (например, камера) проверяют это, чтобы не реагировать
    // на мышь, пока открыт инвентарь
    public static bool IsOpen { get; private set; }

    // Индекс выделенного слота — нужен ItemHolder, чтобы знать, откуда списывать предмет при установке
    public int SelectedSlotIndex => selectedSlotIndex;

    // Предмет в выделенном слоте хотбара (то, что "в руках"). null — слот пуст или ничего не выбрано
    public ItemData HeldItem => lastHeldItem;

    // Срабатывает, когда меняется ПРЕДМЕТ в выделенном слоте (не срабатывает лишний раз,
    // если содержимое не изменилось) — на это подписывается ItemHolder на персонаже
    public event Action<ItemData> OnHeldItemChanged;

    void Start()
    {
        BuildSlots();
        BuildHotbar();
        inventorySystem.OnInventoryChanged += RefreshAll;
        RefreshAll();

        if (dragIcon != null)
            dragIcon.enabled = false;

        if (itemNameLabel != null)
            itemNameLabel.gameObject.SetActive(false);

        SetOpen(startOpen);
    }

    void Update()
    {
        if (Input.GetKeyDown(toggleKey))
            SetOpen(!panelRoot.activeSelf);

        // Q — выбросить предмет. Если инвентарь открыт и курсор наведён на
        // конкретную ячейку — приоритет у неё. Иначе (в т.ч. с закрытым
        // инвентарём) выбрасываем то, что выделено в хотбаре
        if (Input.GetKeyDown(dropKey))
        {
            if (IsOpen && hoveredSlotIndex >= 0)
            {
                HandleDropOutside(hoveredSlotIndex);
            }
            else if (selectedSlotIndex >= 0)
            {
                HandleDropOutside(selectedSlotIndex);
            }
        }

        HandleHotbarSelectionInput();
    }

    // Цифры 1-9 выбирают слот хотбара напрямую, колесо мыши листает по кругу
    private void HandleHotbarSelectionInput()
    {
        if (hotbarUIs == null || hotbarUIs.Length == 0) return;

        for (int i = 0; i < hotbarUIs.Length && i < 9; i++)
        {
            if (Input.GetKeyDown(KeyCode.Alpha1 + i))
            {
                SelectSlot(i);
                return;
            }
        }

        float scroll = Input.GetAxis("Mouse ScrollWheel");
        if (Mathf.Abs(scroll) > 0.01f)
        {
            int current = (selectedSlotIndex >= 0 && selectedSlotIndex < hotbarUIs.Length) ? selectedSlotIndex : 0;
            int direction = scroll > 0f ? -1 : 1; // прокрутка вверх — предыдущий слот, как в Minecraft
            int next = (current + direction + hotbarUIs.Length) % hotbarUIs.Length;
            SelectSlot(next);
        }
    }

    public void SetHoveredSlot(int index) => hoveredSlotIndex = index;

    public void ClearHoveredSlot(int index)
    {
        if (hoveredSlotIndex == index)
            hoveredSlotIndex = -1;
    }

    // Вызывается при клике на любую ячейку (и в сетке, и в хотбаре).
    // Подсвечивает ВСЕ визуальные копии этого индекса слота сразу.
    public void SelectSlot(int index)
    {
        selectedSlotIndex = index;

        foreach (InventorySlotUI slotUI in slotUIs)
            slotUI.SetSelected(slotUI.SlotIndex == selectedSlotIndex);

        if (hotbarUIs != null)
        {
            foreach (InventorySlotUI slotUI in hotbarUIs)
                slotUI.SetSelected(slotUI.SlotIndex == selectedSlotIndex);
        }

        UpdateItemNameLabel();
        NotifyHeldItemChanged();
    }

    // Сравнивает текущий предмет в выделенном слоте с прошлым разом и,
    // если он реально изменился, оповещает подписчиков (ItemHolder на персонаже)
    private void NotifyHeldItemChanged()
    {
        ItemData current = null;

        if (selectedSlotIndex >= 0)
        {
            InventorySlot data = inventorySystem.GetSlot(selectedSlotIndex);
            if (data != null && !data.IsEmpty)
                current = data.item;
        }

        if (current != lastHeldItem)
        {
            lastHeldItem = current;
            OnHeldItemChanged?.Invoke(current);
        }
    }

    // Ищет визуальную копию выделенного слота ИМЕННО В ХОТБАРЕ (не в общей сетке)
    // и ставит подпись с названием предмета точно над этой ячейкой
    private void UpdateItemNameLabel()
    {
        if (itemNameLabel == null || itemNameText == null) return;

        if (selectedSlotIndex < 0)
        {
            itemNameLabel.gameObject.SetActive(false);
            return;
        }

        InventorySlotUI hotbarSlot = null;
        if (hotbarUIs != null)
        {
            foreach (InventorySlotUI slotUI in hotbarUIs)
            {
                if (slotUI.SlotIndex == selectedSlotIndex)
                {
                    hotbarSlot = slotUI;
                    break;
                }
            }
        }

        InventorySlot data = inventorySystem.GetSlot(selectedSlotIndex);

        if (hotbarSlot == null || data == null || data.IsEmpty)
        {
            itemNameLabel.gameObject.SetActive(false);
            return;
        }

        itemNameLabel.gameObject.SetActive(true);
        itemNameText.text = data.item.itemName;

        RectTransform slotRect = hotbarSlot.GetComponent<RectTransform>();
        PositionAboveSlot(itemNameLabel, slotRect, itemNameVerticalOffset);
    }

    // Универсальный перевод "мировая точка чуть выше слота" → локальные координаты
    // родителя label. Работает при любом Render Mode канваса (как и UpdateDragPosition)
    private void PositionAboveSlot(RectTransform label, RectTransform targetSlot, float verticalOffset)
    {
        Canvas canvas = label.GetComponentInParent<Canvas>();
        if (canvas == null) return;

        Camera cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;

        Vector3 worldPoint = targetSlot.position + targetSlot.up * (targetSlot.rect.height * 0.5f + verticalOffset);
        Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(cam, worldPoint);

        RectTransform labelParent = label.parent as RectTransform;
        if (labelParent != null &&
            RectTransformUtility.ScreenPointToLocalPointInRectangle(labelParent, screenPoint, cam, out Vector2 localPoint))
        {
            label.localPosition = localPoint;
        }
    }

    private void BuildSlots()
    {
        slotUIs = new InventorySlotUI[inventorySystem.SlotCount];

        for (int i = 0; i < inventorySystem.SlotCount; i++)
        {
            GameObject go = Instantiate(slotPrefab, slotsParent);
            InventorySlotUI slotUI = go.GetComponent<InventorySlotUI>();
            slotUI.Init(this, i);
            slotUIs[i] = slotUI;
        }
    }

    // Хотбар — это ОТДЕЛЬНЫЕ визуальные ячейки, но указывающие на ТЕ ЖЕ индексы
    // слотов (0..hotbarSize-1), что и первые ячейки основной сетки. Данные общие —
    // меняешь предмет в хотбаре, он меняется и в инвентаре, и наоборот.
    private void BuildHotbar()
    {
        if (hotbarSlotsParent == null) return;

        int count = Mathf.Min(hotbarSize, inventorySystem.SlotCount);
        hotbarUIs = new InventorySlotUI[count];

        for (int i = 0; i < count; i++)
        {
            GameObject go = Instantiate(slotPrefab, hotbarSlotsParent);
            InventorySlotUI slotUI = go.GetComponent<InventorySlotUI>();
            slotUI.Init(this, i); // тот же индекс, что и в основной сетке!
            hotbarUIs[i] = slotUI;
        }
    }

    private void RefreshAll()
    {
        for (int i = 0; i < slotUIs.Length; i++)
            slotUIs[i].Refresh(inventorySystem.GetSlot(i));

        if (hotbarUIs != null)
        {
            for (int i = 0; i < hotbarUIs.Length; i++)
                hotbarUIs[i].Refresh(inventorySystem.GetSlot(i));
        }

        // Если предмет только что подобрали (AddItem) и он попал именно в уже
        // выделенный слот — подпись должна появиться сразу, без повторного клика
        UpdateItemNameLabel();
        NotifyHeldItemChanged();
    }

    public void SetOpen(bool open)
    {
        if (panelRoot != null)
            panelRoot.SetActive(open);

        IsOpen = open;

        // Пока открыт инвентарь — курсор должен быть свободным для клика по слотам
        Cursor.lockState = open ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = open;
    }

    public InventorySlot GetSlotData(int index) => inventorySystem.GetSlot(index);

    public void BeginDrag(InventorySlot slot)
    {
        if (dragIcon == null) return;
        dragIcon.enabled = true;
        dragIcon.preserveAspect = true;
        dragIcon.sprite = slot.item.icon;
        UpdateDragPosition(Input.mousePosition);
    }

    public void UpdateDragPosition(Vector2 screenPosition)
    {
        if (dragIcon == null) return;

        Canvas canvas = dragIcon.canvas;
        if (canvas == null) return;

        // Важно: конвертируем в координаты РЕАЛЬНОГО родителя иконки, а не канваса —
        // если DragIcon лежит не прямо в корне канваса, а внутри другого объекта
        // (например, InventoryPanel), координаты канваса будут смещены относительно него
        RectTransform parentRect = dragIcon.rectTransform.parent as RectTransform;
        if (parentRect == null) return;

        Camera cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRect, screenPosition, cam, out Vector2 localPoint))
        {
            dragIcon.rectTransform.localPosition = localPoint;
        }
    }

    public void EndDrag()
    {
        if (dragIcon != null)
            dragIcon.enabled = false;
    }

    public void HandleDrop(int fromIndex, int toIndex)
    {
        inventorySystem.MoveOrStack(fromIndex, toIndex);
        SelectSlot(toIndex);
    }

    // Вызывается InventorySlotUI, когда предмет перетащили в зону крафта.
    // Берём по 1 штуке за раз — так удобнее собирать комбинации вручную.
    // Возвращает true, если курсор в момент отпускания был внутри зоны крафта
    // (и предмет туда положен). Проверка геометрическая, без рейкаста.
    public bool TryDropToCrafting(int fromSlotIndex, Vector2 screenPosition)
    {
        if (craftingArea == null || !craftingArea.ContainsScreenPoint(screenPosition))
            return false;

        InventorySlot slot = inventorySystem.GetSlot(fromSlotIndex);
        if (slot == null || slot.IsEmpty) return true; // в зоне, но класть нечего — не выбрасываем

        if (!craftingArea.TryGetAnchoredPoint(screenPosition, out Vector2 anchoredPoint))
            return true;

        craftingArea.PlaceItem(slot.item, 1, anchoredPoint);
        inventorySystem.RemoveItem(fromSlotIndex, 1);
        return true;
    }

    // Вызывается, когда предмет отпустили НЕ над каким-либо UI-элементом —
    // считаем это "выбросить предмет из инвентаря" наружу, в мир.
    // 2D-версия: направление броска — dropPoint.up (в top-down "вперёд" обычно
    // означает локальный up персонажа), а не направление камеры, как было в 3D.
    public void HandleDropOutside(int slotIndex)
    {
        InventorySlot slot = inventorySystem.GetSlot(slotIndex);
        if (slot == null || slot.IsEmpty) return;
        if (slot.item.worldPrefab == null) return; // нечего спавнить — у предмета нет worldPrefab

        if (dropPoint == null)
        {
            Debug.LogWarning("[InventoryUI] Не назначен Drop Point — в 2D-версии он обязателен (привяжи к персонажу).");
            return;
        }

        Vector2 spawnPosition = dropPoint.position;
        Vector2 throwDirection = dropPoint.up;

        ItemPickup.Spawn(slot.item, slot.count, spawnPosition, throwDirection);
        inventorySystem.RemoveItem(slotIndex, slot.count);
    }
}
