using UnityEngine;
using UnityEngine.Events;

// Дверь. По ПКМ открывается/закрывается. Состояния — два дочерних объекта
// (каждый со своим спрайтом и коллайдером), включается один из них.
public class Door2D : MonoBehaviour, IInteractable
{
    [Header("Состояния (спрайт + коллайдер)")]
    [Tooltip("Закрытая дверь: спрайт и коллайдер, который не пускает")]
    public GameObject closedState;
    [Tooltip("Открытая дверь: другой спрайт и, как правило, без коллайдера (или с проходимым)")]
    public GameObject openState;
    public bool startsOpen = false;

    [Header("Замок (необязательно)")]
    [Tooltip("Что должно быть в руках, чтобы открыть. Пусто — открывается чем угодно, в том числе пустой рукой")]
    public ItemData requiredHeldItem;
    [Tooltip("Забирать ли 1 штуку этого предмета при первом открытии (ключ расходуется)")]
    public bool consumeRequiredItem = false;

    [Header("События")]
    public UnityEvent onOpened;
    public UnityEvent onClosed;
    [Tooltip("Попытались открыть без нужного предмета")]
    public UnityEvent onLocked;

    public bool IsOpen { get; private set; }

    private bool unlocked;

    void Awake()
    {
        SetOpen(startsOpen);
    }

    public void Interact(InteractInfo info)
    {
        if (requiredHeldItem != null && !unlocked)
        {
            if (info.heldItem != requiredHeldItem)
            {
                onLocked?.Invoke();
                return;
            }

            unlocked = true; // после первого открытия дверь больше не запирается

            if (consumeRequiredItem && info.inventory != null && info.heldSlotIndex >= 0)
                info.inventory.RemoveItem(info.heldSlotIndex, 1);
        }

        SetOpen(!IsOpen);

        if (IsOpen) onOpened?.Invoke();
        else onClosed?.Invoke();
    }

    private void SetOpen(bool open)
    {
        IsOpen = open;

        if (closedState != null) closedState.SetActive(!open);
        if (openState != null) openState.SetActive(open);
    }
}
