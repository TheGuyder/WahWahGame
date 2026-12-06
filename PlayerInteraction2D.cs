using UnityEngine;
using UnityEngine.EventSystems;

// Повесить на персонажа (2D top-down).
// ЛКМ — удар тем, что в руках (или пустой рукой): ищется ближайший объект с IHittable
//        (Health, HitTarget...) в зоне перед персонажем.
// ПКМ — взаимодействие: ближайший объект с IInteractable (Door2D...).
public class PlayerInteraction2D : MonoBehaviour
{
    [Header("Ссылки")]
    public InventoryUI inventoryUI;
    public Animator animator;
    public string attackTrigger = "Attack";
    public string interactTrigger = "Interact";

    [Header("Куда направлено действие")]
    [Tooltip("Точка перед персонажем (дочерний объект). Если не задана, берётся transform.up * Action Distance")]
    public Transform actionPoint;
    public float actionDistance = 1f;
    [Tooltip("Целиться в сторону курсора мыши, а не в сторону Action Point (нужен свободный курсор)")]
    public bool aimWithMouse = false;

    [Header("Удар (ЛКМ)")]
    public float attackRadius = 0.6f;
    public LayerMask attackLayerMask = ~0;
    [Tooltip("Урон пустой рукой. Для предметов урон берётся из ItemData.attackDamage")]
    public float bareHandDamage = 1f;
    public float attackCooldown = 0.4f;

    [Header("Взаимодействие (ПКМ)")]
    public float interactRadius = 0.7f;
    public LayerMask interactLayerMask = ~0;
    public float interactCooldown = 0.25f;

    [Header("Ввод")]
    [Tooltip("Не реагировать на клики, когда курсор над UI")]
    public bool ignoreWhenPointerOverUI = true;
    [Tooltip("Если призрак предмета примагничен к цели (HitTarget), ПКМ ставит предмет на неё, а не взаимодействует с дверью рядом")]
    public ItemHolder itemHolder;

    private float nextAttackTime;
    private float nextInteractTime;

    void Update()
    {
        // Пока открыт инвентарь, ЛКМ нужна ему (перетаскивание), а не атаке
        if (InventoryUI.IsOpen) return;

        if (ignoreWhenPointerOverUI && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            return;

        if (Input.GetMouseButtonDown(0) && Time.time >= nextAttackTime)
            TryAttack();

        if (Input.GetMouseButtonDown(1) && Time.time >= nextInteractTime
            && (itemHolder == null || !itemHolder.HasPlaceTarget))
            TryInteract();
    }

    // Центр зоны действия и направление от персонажа к ней
    private Vector2 GetActionCenter(out Vector2 direction)
    {
        Vector2 origin = transform.position;

        if (aimWithMouse && Camera.main != null)
        {
            Vector2 mouseWorld = Camera.main.ScreenToWorldPoint(Input.mousePosition);
            Vector2 toMouse = mouseWorld - origin;
            direction = toMouse.sqrMagnitude > 0.0001f ? toMouse.normalized : (Vector2)transform.up;
            return origin + direction * actionDistance;
        }

        if (actionPoint != null)
        {
            Vector2 center = actionPoint.position;
            Vector2 toPoint = center - origin;
            direction = toPoint.sqrMagnitude > 0.0001f ? toPoint.normalized : (Vector2)actionPoint.up;
            return center;
        }

        direction = transform.up;
        return origin + direction * actionDistance;
    }

    private void TryAttack()
    {
        nextAttackTime = Time.time + attackCooldown;

        if (animator != null && !string.IsNullOrEmpty(attackTrigger))
            animator.SetTrigger(attackTrigger);

        Vector2 center = GetActionCenter(out Vector2 direction);

        ItemData weapon = inventoryUI != null ? inventoryUI.HeldItem : null;
        int slotIndex = weapon != null ? inventoryUI.SelectedSlotIndex : -1;
        float damage = weapon != null ? weapon.attackDamage : bareHandDamage;

        // Ищем ближайшую цель, у которой есть хотя бы один IHittable
        Collider2D[] colliders = Physics2D.OverlapCircleAll(center, attackRadius, attackLayerMask);

        IHittable[] bestTargets = null;
        Vector2 bestPoint = center;
        float bestSqr = float.MaxValue;

        foreach (Collider2D col in colliders)
        {
            if (col.transform.IsChildOf(transform)) continue; // не бьём самих себя

            IHittable[] hittables = col.GetComponentsInParent<IHittable>();
            if (hittables.Length == 0) continue;

            Vector2 closest = col.ClosestPoint(center);
            float sqr = (closest - center).sqrMagnitude;

            if (sqr < bestSqr)
            {
                bestSqr = sqr;
                bestPoint = closest;
                bestTargets = hittables;
            }
        }

        if (bestTargets == null) return;

        HitInfo hit = new HitInfo
        {
            attacker = transform,
            weapon = weapon,
            damage = damage,
            point = bestPoint,
            direction = direction,
            inventory = inventoryUI != null ? inventoryUI.inventorySystem : null,
            heldSlotIndex = slotIndex
        };

        foreach (IHittable target in bestTargets)
            target.OnHit(hit);
    }

    private void TryInteract()
    {
        nextInteractTime = Time.time + interactCooldown;

        Vector2 center = GetActionCenter(out _);

        Collider2D[] colliders = Physics2D.OverlapCircleAll(center, interactRadius, interactLayerMask);

        IInteractable bestTarget = null;
        float bestSqr = float.MaxValue;

        foreach (Collider2D col in colliders)
        {
            if (col.transform.IsChildOf(transform)) continue;

            IInteractable interactable = col.GetComponentInParent<IInteractable>();
            if (interactable == null) continue;

            float sqr = ((Vector2)col.ClosestPoint(center) - center).sqrMagnitude;
            if (sqr < bestSqr)
            {
                bestSqr = sqr;
                bestTarget = interactable;
            }
        }

        if (bestTarget == null) return;

        if (animator != null && !string.IsNullOrEmpty(interactTrigger))
            animator.SetTrigger(interactTrigger);

        ItemData held = inventoryUI != null ? inventoryUI.HeldItem : null;

        bestTarget.Interact(new InteractInfo
        {
            interactor = transform,
            heldItem = held,
            inventory = inventoryUI != null ? inventoryUI.inventorySystem : null,
            heldSlotIndex = held != null ? inventoryUI.SelectedSlotIndex : -1
        });
    }

    // Зоны удара (жёлтая) и взаимодействия (голубая) в Scene View
    void OnDrawGizmosSelected()
    {
        Vector2 center = actionPoint != null
            ? (Vector2)actionPoint.position
            : (Vector2)transform.position + (Vector2)transform.up * actionDistance;

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(center, attackRadius);

        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(center, interactRadius);
    }
}
