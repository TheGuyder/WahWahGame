using UnityEngine;

// Создаётся через Assets → Create → Inventory → Item.
// Один ассет = один тип предмета (например "Полено", "Топор", "Ягоды").
[CreateAssetMenu(fileName = "NewItem", menuName = "Inventory/Item")]
public class ItemData : ScriptableObject
{
    public string itemName;
    public Sprite icon;
    [Tooltip("Сколько штук этого предмета помещается в один стак")]
    public int maxStackSize = 99;
    [Tooltip("Префаб, который появляется в мире при выбрасывании предмета из инвентаря (с компонентом ItemPickup)")]
    public GameObject worldPrefab;

    [Header("В руках у персонажа")]
    [Tooltip("Спрайт, который показывается в руке персонажа, когда этот предмет выбран в хотбаре")]
    public Sprite handSprite;

    [Header("Установка в мир")]
    [Tooltip("Можно ли ставить этот предмет на землю (кнопкой E)")]
    public bool isPlaceable = false;
    [Tooltip("Настоящий объект, который появится в мире при установке (нужен только если isPlaceable = true)")]
    public GameObject placedPrefab;
    [Tooltip("Является ли это бревном для системы примагничивания при строительстве (нужен PlacedLog на placedPrefab)")]
    public bool isLog = false;

    [Header("Бой")]
    [Tooltip("Урон, когда бьёшь этим предметом по объекту с Health (ЛКМ). Пустая рука бьёт с уроном из PlayerInteraction2D")]
    public float attackDamage = 1f;

    [TextArea]
    public string description;
}
