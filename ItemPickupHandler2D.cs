using UnityEngine;

// Повесить на персонажа в 2D top-down проекте. Ищет ближайший ItemPickup
// в радиусе (Physics2D) и добавляет его в инвентарь по клавише E.
public class ItemPickupHandler2D : MonoBehaviour
{
    [Header("Подбор предметов")]
    [Tooltip("Радиус, в котором персонаж может подобрать предмет клавишей E")]
    public float pickupRadius = 1.5f;
    [Tooltip("Слой(и), на которых находятся коллайдеры предметов (ItemPickup, Collider2D)")]
    public LayerMask itemLayerMask;
    [Tooltip("Инвентарь, в который добавляются подобранные предметы")]
    public InventorySystem inventorySystem;
    public KeyCode pickupKey = KeyCode.E;
    [Tooltip("Если игрок держит предмет для установки, E ставит его, а не подбирает что-то рядом")]
    public ItemHolder itemHolder;

    void Update()
    {
        if (Input.GetKeyDown(pickupKey) && (itemHolder == null || !itemHolder.HasActiveGhost))
        {
            TryPickup();
        }
    }

    // Ищет ближайший предмет в радиусе pickupRadius и добавляет его в инвентарь
    private void TryPickup()
    {
        Collider2D[] hits = Physics2D.OverlapCircleAll(transform.position, pickupRadius, itemLayerMask);
        if (hits.Length == 0)
        {
            Debug.Log("[ItemPickupHandler2D] Рядом нет предметов для подбора.");
            return;
        }

        ItemPickup closest = null;
        float closestDist = float.MaxValue;

        foreach (Collider2D col in hits)
        {
            ItemPickup pickup = col.GetComponentInParent<ItemPickup>();
            if (pickup == null) continue;

            float dist = Vector2.Distance(transform.position, pickup.transform.position);
            if (dist < closestDist)
            {
                closestDist = dist;
                closest = pickup;
            }
        }

        if (closest == null)
        {
            Debug.LogWarning("[ItemPickupHandler2D] Коллайдеры в радиусе найдены, но ни на одном нет ItemPickup.");
            return;
        }

        if (inventorySystem == null)
        {
            Debug.LogWarning("[ItemPickupHandler2D] Не назначен Inventory System — некуда добавлять предметы.");
            return;
        }

        int leftover = inventorySystem.AddItem(closest.item, closest.count);

        if (leftover <= 0)
        {
            Destroy(closest.gameObject); // всё поместилось в инвентарь
        }
        else
        {
            closest.count = leftover; // инвентарь полон — часть остаётся лежать
            Debug.Log("[ItemPickupHandler2D] Инвентарь полон — часть предмета осталась на земле.");
        }
    }

    // Визуализация радиуса подбора в редакторе
    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, pickupRadius);
    }
}
