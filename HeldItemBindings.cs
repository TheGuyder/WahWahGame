using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

// Повесить на персонажа. Включает и выключает скрипты и объекты на персонаже
// в зависимости от того, какой предмет выделен в хотбаре.
// Пример: связка "Топор" → включить PlayerChopper. Взял топор — скрипт включился,
// выбрал другой слот или пустую руку — выключился.
public class HeldItemBindings : MonoBehaviour
{
    [System.Serializable]
    public class Binding
    {
        [Tooltip("Название для удобства в списке, на логику не влияет")]
        public string label;

        [Tooltip("Любой из этих предметов в руках включает эту связку (например, топор и каменный топор)")]
        public List<ItemData> items = new List<ItemData>();

        [Tooltip("Включать связку и тогда, когда в руках пусто")]
        public bool alsoWhenEmptyHand;

        [Tooltip("Скрипты (и Animator), которые будут включены, пока выбран подходящий предмет, и выключены в остальное время")]
        public List<Behaviour> enableBehaviours = new List<Behaviour>();

        [Tooltip("Объекты, которые будут активны, пока выбран подходящий предмет (например, зона удара или эффект)")]
        public List<GameObject> enableObjects = new List<GameObject>();

        [Tooltip("Срабатывает, когда связка включилась (например, выставить параметр в Animator)")]
        public UnityEvent onEquipped;
        [Tooltip("Срабатывает, когда связка выключилась")]
        public UnityEvent onUnequipped;
    }

    public InventoryUI inventoryUI;
    public List<Binding> bindings = new List<Binding>();

    private bool[] wasActive;

    void OnEnable()
    {
        if (inventoryUI != null)
            inventoryUI.OnHeldItemChanged += Apply;
    }

    void OnDisable()
    {
        if (inventoryUI != null)
            inventoryUI.OnHeldItemChanged -= Apply;
    }

    void Start()
    {
        // Сразу выставляем состояние под то, что в руках на старте (обычно ничего),
        // чтобы PlayerChopper и т.п. не работали, пока топор не взят
        Apply(inventoryUI != null ? inventoryUI.HeldItem : null);
    }

    private void Apply(ItemData held)
    {
        if (wasActive == null || wasActive.Length != bindings.Count)
            wasActive = new bool[bindings.Count];

        bool[] active = new bool[bindings.Count];
        for (int i = 0; i < bindings.Count; i++)
            active[i] = Matches(bindings[i], held);

        // Один и тот же скрипт может быть в нескольких связках: он включён,
        // если подходит хотя бы одна из них
        Dictionary<Behaviour, bool> behaviourState = new Dictionary<Behaviour, bool>();
        Dictionary<GameObject, bool> objectState = new Dictionary<GameObject, bool>();

        for (int i = 0; i < bindings.Count; i++)
        {
            foreach (Behaviour behaviour in bindings[i].enableBehaviours)
            {
                if (behaviour == null) continue;
                behaviourState.TryGetValue(behaviour, out bool current);
                behaviourState[behaviour] = current || active[i];
            }

            foreach (GameObject obj in bindings[i].enableObjects)
            {
                if (obj == null) continue;
                objectState.TryGetValue(obj, out bool current);
                objectState[obj] = current || active[i];
            }
        }

        foreach (KeyValuePair<Behaviour, bool> pair in behaviourState)
            pair.Key.enabled = pair.Value;

        foreach (KeyValuePair<GameObject, bool> pair in objectState)
            pair.Key.SetActive(pair.Value);

        // События только в момент смены состояния
        for (int i = 0; i < bindings.Count; i++)
        {
            if (active[i] && !wasActive[i]) bindings[i].onEquipped?.Invoke();
            else if (!active[i] && wasActive[i]) bindings[i].onUnequipped?.Invoke();

            wasActive[i] = active[i];
        }
    }

    private static bool Matches(Binding binding, ItemData held)
    {
        if (held == null) return binding.alsoWhenEmptyHand;
        return binding.items.Contains(held);
    }
}
