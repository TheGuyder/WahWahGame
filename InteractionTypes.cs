using UnityEngine;

// Данные об ударе. Передаются каждому компоненту IHittable на цели.
public struct HitInfo
{
    public Transform attacker;
    [Tooltip("Что было в руках. null — пустая рука")]
    public ItemData weapon;
    public float damage;
    public Vector2 point;
    [Tooltip("Направление от атакующего к цели")]
    public Vector2 direction;
    public InventorySystem inventory;
    [Tooltip("Слот, из которого бьём (-1 — пустая рука)")]
    public int heldSlotIndex;
}

// По объекту можно ударить (ЛКМ): монстр, камень, дерево...
public interface IHittable
{
    void OnHit(HitInfo hit);
}

public struct InteractInfo
{
    public Transform interactor;
    public ItemData heldItem;
    public InventorySystem inventory;
    public int heldSlotIndex;
}

// С объектом можно взаимодействовать (ПКМ): дверь, сундук, рычаг...
public interface IInteractable
{
    void Interact(InteractInfo info);
}
