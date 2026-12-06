using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Serialization;

// Повесить на объект в мире (с Collider2D). Каждое правило: "если в руках вот этот предмет —
// произойдёт вот это". Правила бывают двух видов:
//
// 1) Удар (ЛКМ) — правило БЕЗ "Replace Target With":
//    превращает предмет в руке (Result Item) и/или вызывает событие (On Triggered).
//
// 2) Установка (ПКМ) — правило С "Replace Target With":
//    когда игрок подходит с подходящим предметом (его можно ставить, isPlaceable), этот объект
//    подсвечивается зелёным полупрозрачным "призраком" — значит, ПКМ его изменит. ПКМ заменяет
//    объект другим префабом, предмет расходуется (или превращается в Result Item).
public class HitTarget : MonoBehaviour, IHittable
{
    [System.Serializable]
    public class ItemTransformRule
    {
        [Tooltip("Название для удобства в списке, на логику не влияет")]
        public string label;

        [Tooltip("Что должно быть в руках")]
        public ItemData heldItem;

        [Range(0f, 1f)]
        [Tooltip("Шанс срабатывания правила (1 = всегда)")]
        public float chance = 1f;

        [Header("Что произойдёт")]
        [Tooltip("Во что превратится предмет в руке. Пусто — предмет не меняется")]
        public ItemData resultItem;

        [Tooltip("Префаб, которым будет заменён этот объект. Если задан, правило срабатывает по ПКМ, а объект подсвечивается зелёным")]
        public GameObject replaceTargetWith;

        [Tooltip("Только для правил с Replace Target With: расходовать 1 предмет из рук. Не действует, если задан Result Item (тогда предмет превращается)")]
        public bool consumeHeldItem = true;

        [Tooltip("Вызовется при срабатывании правила: сюда можно подключить метод любого скрипта")]
        public UnityEvent onTriggered;
    }

    public List<ItemTransformRule> rules = new List<ItemTransformRule>();

    [Header("Установка предмета на этот объект (правила с Replace Target With)")]
    [FormerlySerializedAs("placeSnapDistance")]
    [Tooltip("Если игрок ближе этого расстояния до объекта, он подсвечивается зелёным и по ПКМ можно применить предмет")]
    public float placeDistance = 1.5f;

    [Header("События")]
    [Tooltip("Срабатывает при любом ударе по этому объекту, независимо от правил (звук, тряска и т.д.)")]
    public UnityEvent onHit;

    // Все активные цели — по этому списку ItemHolder ищет, какую подсветить.
    // Призрак предмета из списка выпадает сам: ItemHolder отключает на нём скрипты.
    public static readonly List<HitTarget> Active = new List<HitTarget>();

    private Collider2D[] colliders;
    private SpriteRenderer[] spriteRenderers;
    private Color[] originalColors;
    private bool isHighlighted;

    void Awake()
    {
        colliders = GetComponentsInChildren<Collider2D>(true);

        spriteRenderers = GetComponentsInChildren<SpriteRenderer>(true);
        originalColors = new Color[spriteRenderers.Length];
        for (int i = 0; i < spriteRenderers.Length; i++)
            originalColors[i] = spriteRenderers[i].color;
    }

    void OnEnable()
    {
        if (!Active.Contains(this))
            Active.Add(this);
    }

    void OnDisable()
    {
        Active.Remove(this);
    }

    // --- ЛКМ: удар ---
    public void OnHit(HitInfo hit)
    {
        onHit?.Invoke();

        if (hit.weapon == null) return; // правила описывают удар предметом

        foreach (ItemTransformRule rule in rules)
        {
            if (rule.replaceTargetWith != null) continue; // это правила установки, они по ПКМ
            if (rule.heldItem != hit.weapon) continue;
            if (Random.value > rule.chance) continue;

            if (rule.resultItem != null && hit.inventory != null && hit.heldSlotIndex >= 0)
                hit.inventory.ReplaceOne(hit.heldSlotIndex, rule.resultItem);

            rule.onTriggered?.Invoke();
            return; // одно правило за удар
        }
    }

    // --- ПКМ: установка ---

    // Правило установки для этого предмета (с Replace Target With) или null
    public ItemTransformRule FindPlaceRule(ItemData held)
    {
        if (held == null) return null;

        foreach (ItemTransformRule rule in rules)
        {
            if (rule.replaceTargetWith != null && rule.heldItem == held)
                return rule;
        }

        return null;
    }

    // Окрашивает все спрайты объекта (зелёный полупрозрачный "призрак") или возвращает
    // исходные цвета. Безопасно вызывать повторно.
    public void SetHighlight(bool on, Color color)
    {
        if (spriteRenderers == null) return;
        if (!on && !isHighlighted) return;

        isHighlighted = on;

        for (int i = 0; i < spriteRenderers.Length; i++)
        {
            if (spriteRenderers[i] == null) continue;
            spriteRenderers[i].color = on ? color : originalColors[i];
        }
    }

    // Границы по коллайдерам, для расчёта расстояния от игрока
    public Bounds GetBounds()
    {
        bool found = false;
        Bounds bounds = new Bounds(transform.position, Vector3.zero);

        if (colliders == null) return bounds;

        foreach (Collider2D col in colliders)
        {
            if (col == null || !col.enabled || !col.gameObject.activeInHierarchy) continue;

            if (!found) { bounds = col.bounds; found = true; }
            else bounds.Encapsulate(col.bounds);
        }

        return bounds;
    }

    // Применяет предмет из рук к этой цели: цель заменяется префабом, предмет расходуется
    // (или превращается в Result Item). Возвращает true, если правило было найдено.
    public bool TryPlace(ItemData held, InventorySystem inventory, int slotIndex)
    {
        ItemTransformRule rule = FindPlaceRule(held);
        if (rule == null) return false;

        if (Random.value > rule.chance) return true; // попытка была, но не сработала

        if (rule.resultItem != null && inventory != null && slotIndex >= 0)
            inventory.ReplaceOne(slotIndex, rule.resultItem);
        else if (rule.consumeHeldItem && inventory != null && slotIndex >= 0)
            inventory.RemoveItem(slotIndex, 1);

        rule.onTriggered?.Invoke();

        Instantiate(rule.replaceTargetWith, transform.position, transform.rotation);
        Destroy(gameObject);
        return true;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(transform.position, placeDistance);
    }
}
