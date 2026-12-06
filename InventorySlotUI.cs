using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

// Повесить на префаб одной ячейки инвентаря.
// Префаб должен содержать: Image (фон, Raycast Target = true) и дочерние
// Image (иконка) + TextMeshProUGUI (счётчик количества).
[RequireComponent(typeof(Image))]
public class InventorySlotUI : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IDropHandler,
    IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    public Image iconImage;
    public TextMeshProUGUI countText;
    [Tooltip("Картинка обводки выделения — дочерний объект, спрайт назначишь сам. По умолчанию должна быть выключена.")]
    public Image outlineImage;

    private InventoryUI inventoryUI;
    public int SlotIndex { get; private set; }

    public void Init(InventoryUI ui, int index)
    {
        inventoryUI = ui;
        SlotIndex = index;
        SetSelected(false);
    }

    public void Refresh(InventorySlot slot)
    {
        if (slot == null || slot.IsEmpty)
        {
            iconImage.enabled = false;
            countText.text = "";
        }
        else
        {
            iconImage.enabled = true;
            iconImage.preserveAspect = true; // спрайт вписывается в ячейку без растягивания
            iconImage.sprite = slot.item.icon;
            iconImage.color = new Color(1f, 1f, 1f, 1f);
            countText.text = slot.count > 1 ? slot.count.ToString() : "";
        }
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        InventorySlot slot = inventoryUI.GetSlotData(SlotIndex);
        if (slot == null || slot.IsEmpty)
        {
            eventData.pointerDrag = null; // нечего тащить — отменяем drag
            return;
        }

        // Слегка гасим иконку в исходном слоте, пока предмет "летит" за курсором
        iconImage.color = new Color(1f, 1f, 1f, 0.4f);
        inventoryUI.BeginDrag(slot);
    }

    public void OnDrag(PointerEventData eventData)
    {
        inventoryUI.UpdateDragPosition(eventData.position);
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        inventoryUI.EndDrag();

        GameObject raycastObj = eventData.pointerCurrentRaycast.gameObject;
        InventorySlotUI targetSlot = raycastObj != null ? raycastObj.GetComponentInParent<InventorySlotUI>() : null;

        if (targetSlot == null)
        {
            // Не слот — сначала проверяем, попал ли курсор в зону крафта
            // (по координатам, а не по рейкасту), и только потом считаем выбросом
            if (!inventoryUI.TryDropToCrafting(SlotIndex, eventData.position))
            {
                inventoryUI.HandleDropOutside(SlotIndex);
            }
        }

        // Refresh покажет актуальные данные — либо без изменений (если просто
        // отменили drag), либо уже пустой слот (если предмет куда-то ушёл)
        Refresh(inventoryUI.GetSlotData(SlotIndex));
    }

    public void OnDrop(PointerEventData eventData)
    {
        if (eventData.pointerDrag == null) return;

        InventorySlotUI fromSlot = eventData.pointerDrag.GetComponent<InventorySlotUI>();
        if (fromSlot == null || fromSlot == this) return;

        inventoryUI.HandleDrop(fromSlot.SlotIndex, SlotIndex);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        inventoryUI.SetHoveredSlot(SlotIndex);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        inventoryUI.ClearHoveredSlot(SlotIndex);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        inventoryUI.SelectSlot(SlotIndex);
    }

    public void SetSelected(bool selected)
    {
        if (outlineImage != null)
            outlineImage.enabled = selected;
    }
}
