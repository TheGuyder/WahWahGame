using System;

// Данные одной ячейки инвентаря. Обычный класс, не MonoBehaviour —
// используется как элемент массива внутри InventorySystem.
[Serializable]
public class InventorySlot
{
    public ItemData item;
    public int count;

    public bool IsEmpty => item == null || count <= 0;

    public void Clear()
    {
        item = null;
        count = 0;
    }
}
