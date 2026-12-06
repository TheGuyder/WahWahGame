using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Повесить на префаб "плавающего" предмета внутри зоны крафта — просто Image
// без привязки к сетке. Перетаскивается свободно внутри области; если отпустить
// за её пределами — предмет возвращается в инвентарь.
[RequireComponent(typeof(Image))]
public class FloatingCraftItem : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    public Image iconImage;

    private CraftingAreaUI area;
    private RectTransform rectTransform;

    public ItemData Item { get; private set; }
    public int Count { get; private set; }

    // Позиция внутри зоны крафта: по ней зона считает группы предметов и стороны
    public Vector2 Position => rectTransform != null ? rectTransform.anchoredPosition : Vector2.zero;

    // Нужен, когда в инвентаре не хватило места и часть предметов осталась в зоне
    public void SetCount(int count)
    {
        Count = count;
    }

    public void Init(CraftingAreaUI area, ItemData item, int count)
    {
        this.area = area;
        Item = item;
        Count = count;

        rectTransform = GetComponent<RectTransform>();
        if (iconImage != null)
        {
            iconImage.preserveAspect = true;
            iconImage.sprite = item.icon;
        }
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        area.NotifyDragStarted(this);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (area.TryGetAnchoredPoint(eventData.position, out Vector2 anchoredPoint))
        {
            rectTransform.anchoredPosition = anchoredPoint;
        }
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        // Если отпустили НЕ внутри зоны крафта — возвращаем предмет в инвентарь
        if (!area.ContainsScreenPoint(eventData.position))
        {
            area.ReturnToInventory(this);
        }
        else
        {
            area.NotifyMoved(this); // переместили внутри зоны — проверяем, не объединится ли с соседом
        }
    }
}
