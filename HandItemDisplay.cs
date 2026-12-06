using UnityEngine;

// Повесить на ОДИН постоянный объект в руке персонажа (с SpriteRenderer).
// Этот объект не пересоздаётся под каждый предмет — ItemHolder просто
// вызывает SetItem(), и здесь подменяется спрайт в зависимости от ItemData.
[RequireComponent(typeof(SpriteRenderer))]
public class HandItemDisplay : MonoBehaviour
{
    private SpriteRenderer spriteRenderer;

    void Awake()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();
    }

    // Вызывается из ItemHolder при смене выбранного предмета в хотбаре.
    // item == null (или без handSprite) — прячем руку с предметом.
    public void SetItem(ItemData item)
    {
        if (item == null || item.handSprite == null)
        {
            spriteRenderer.enabled = false;
            spriteRenderer.sprite = null;
            return;
        }

        spriteRenderer.sprite = item.handSprite;
        spriteRenderer.enabled = true;
    }
}
