using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

// Повесить на префаб облака: корневой Image (спрайт облака, Raycast Target включён)
// и дочерний Image для иконки результата (+ необязательно текст количества).
// Появляется над ингредиентами, когда они образуют рецепт. Ингредиенты при этом остаются
// на месте, пока результат не заберут:
// - клик — результат уходит в инвентарь;
// - перетащить в зону крафта — результат ляжет туда плавающим предметом;
// - перетащить за пределы зоны — результат уходит в инвентарь.
public class CraftResultCloud : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    [Tooltip("Иконка результата внутри облака")]
    public Image iconImage;
    [Tooltip("Необязательно: сюда пишется количество, если результата больше одного")]
    public TextMeshProUGUI countText;

    public CraftingRecipe Recipe { get; private set; }
    public List<FloatingCraftItem> Ingredients { get; } = new List<FloatingCraftItem>();
    public bool IsDragging { get; private set; }

    private CraftingAreaUI area;
    private RectTransform rectTransform;

    public void Init(CraftingAreaUI owner)
    {
        area = owner;
        rectTransform = GetComponent<RectTransform>();
        rectTransform.anchorMin = rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
    }

    public void Show(CraftingRecipe recipe, List<FloatingCraftItem> ingredients, Vector2 anchoredPosition)
    {
        Recipe = recipe;

        Ingredients.Clear();
        Ingredients.AddRange(ingredients);

        if (iconImage != null)
        {
            iconImage.preserveAspect = true;
            iconImage.sprite = recipe.result.icon;
        }

        if (countText != null)
            countText.text = recipe.resultCount > 1 ? recipe.resultCount.ToString() : "";

        rectTransform.anchoredPosition = anchoredPosition;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;

        area.CompleteCraft(this, false, Vector2.zero);
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;

        IsDragging = true;
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!IsDragging) return;

        if (area.TryGetAnchoredPoint(eventData.position, out Vector2 anchoredPoint))
            rectTransform.anchoredPosition = anchoredPoint;
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (!IsDragging) return;

        IsDragging = false;

        if (area.ContainsScreenPoint(eventData.position) &&
            area.TryGetAnchoredPoint(eventData.position, out Vector2 anchoredPoint))
        {
            area.CompleteCraft(this, true, anchoredPoint);
        }
        else
        {
            area.CompleteCraft(this, false, Vector2.zero);
        }
    }
}
