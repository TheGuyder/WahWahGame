using UnityEngine;

// Повесить на worldPrefab каждого ItemData (2D-версия — префаб с SpriteRenderer
// и Collider2D). Служит "паспортом" предмета в мире (какой это item и сколько
// штук) и точкой спавна при выбрасывании. Подбор — вручную по E, через
// ItemPickupHandler2D на персонаже.
public class ItemPickup : MonoBehaviour
{
    public ItemData item;
    public int count = 1;

    // Спавнит предмет в мире (например, при выбрасывании из инвентаря) и слегка
    // "бросает" его в сторону, если на префабе есть Rigidbody2D.
    public static GameObject Spawn(ItemData item, int count, Vector2 position, Vector2 throwDirection)
    {
        if (item == null || item.worldPrefab == null) return null;

        GameObject obj = Instantiate(item.worldPrefab, position, Quaternion.identity);

        ItemPickup pickup = obj.GetComponent<ItemPickup>();
        if (pickup != null)
        {
            pickup.item = item;
            pickup.count = count;
        }

        Rigidbody2D rb = obj.GetComponent<Rigidbody2D>();
        if (rb != null)
        {
            rb.AddForce(throwDirection.normalized * 3f, ForceMode2D.Impulse);
        }

        return obj;
    }
}


