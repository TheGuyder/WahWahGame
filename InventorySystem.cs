using System;
using UnityEngine;

// Чистая логика данных инвентаря, без UI. Повесить на игрока или на отдельный
// GameObject "Inventory" в сцене.
public class InventorySystem : MonoBehaviour
{
    public int slotCount = 20;
    private InventorySlot[] slots;

    // UI подписывается на это событие, чтобы перерисовать себя при любом изменении
    public event Action OnInventoryChanged;

    public int SlotCount => slotCount;

    void Awake()
    {
        slots = new InventorySlot[slotCount];
        for (int i = 0; i < slotCount; i++)
            slots[i] = new InventorySlot();
    }

    public InventorySlot GetSlot(int index) => slots[index];

    // Добавляет предмет: сначала дозаполняет уже существующие неполные стаки
    // этого же предмета, затем занимает пустые слоты.
    // Возвращает количество, которое НЕ поместилось (0, если влезло всё).
    public int AddItem(ItemData item, int amount)
    {
        if (item == null || amount <= 0) return amount;

        for (int i = 0; i < slots.Length && amount > 0; i++)
        {
            if (slots[i].item == item && slots[i].count < item.maxStackSize)
            {
                int space = item.maxStackSize - slots[i].count;
                int toAdd = Mathf.Min(space, amount);
                slots[i].count += toAdd;
                amount -= toAdd;
            }
        }

        for (int i = 0; i < slots.Length && amount > 0; i++)
        {
            if (slots[i].IsEmpty)
            {
                int toAdd = Mathf.Min(item.maxStackSize, amount);
                slots[i].item = item;
                slots[i].count = toAdd;
                amount -= toAdd;
            }
        }

        OnInventoryChanged?.Invoke();
        return amount;
    }

    // Превращает ОДНУ штуку предмета в слоте в другой предмет (камень → обточенный камень).
    // Если в слоте один предмет — он просто заменяется на месте. Если стак — одна штука
    // отнимается, а новый предмет добавляется в инвентарь. Если места для нового нет,
    // ничего не меняется и возвращается false.
    public bool ReplaceOne(int slotIndex, ItemData newItem)
    {
        if (newItem == null || slotIndex < 0 || slotIndex >= slots.Length) return false;

        InventorySlot slot = slots[slotIndex];
        if (slot.IsEmpty || slot.item == newItem) return false;

        if (slot.count == 1)
        {
            slot.item = newItem;
            OnInventoryChanged?.Invoke();
            return true;
        }

        slot.count -= 1;
        int leftover = AddItem(newItem, 1);

        if (leftover > 0)
        {
            slot.count += 1; // места нет — возвращаем как было
            OnInventoryChanged?.Invoke();
            return false;
        }

        return true;
    }

    public void RemoveItem(int index, int amount)
    {
        if (index < 0 || index >= slots.Length) return;

        slots[index].count -= amount;
        if (slots[index].count <= 0)
            slots[index].Clear();

        OnInventoryChanged?.Invoke();
    }

    // Основная логика drag&drop между двумя слотами:
    // - если целевой слот пуст — просто переносим предмет туда
    // - если там тот же предмет — стакуем (с учётом maxStackSize, остаток не перетекает)
    // - если предмет другой — меняем слоты местами
    public void MoveOrStack(int fromIndex, int toIndex)
    {
        if (fromIndex == toIndex) return;
        if (fromIndex < 0 || fromIndex >= slots.Length) return;
        if (toIndex < 0 || toIndex >= slots.Length) return;

        InventorySlot from = slots[fromIndex];
        InventorySlot to = slots[toIndex];

        if (from.IsEmpty) return;

        if (to.IsEmpty)
        {
            to.item = from.item;
            to.count = from.count;
            from.Clear();
        }
        else if (to.item == from.item)
        {
            int space = to.item.maxStackSize - to.count;
            int moveAmount = Mathf.Min(space, from.count);

            to.count += moveAmount;
            from.count -= moveAmount;

            if (from.count <= 0)
                from.Clear();
            // если from.count всё ещё > 0 — целевой стак заполнен до предела,
            // остаток так и остаётся в исходном слоте
        }
        else
        {
            ItemData tempItem = to.item;
            int tempCount = to.count;

            to.item = from.item;
            to.count = from.count;

            from.item = tempItem;
            from.count = tempCount;
        }

        OnInventoryChanged?.Invoke();
    }
}
