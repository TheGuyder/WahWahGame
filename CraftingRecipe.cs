using System.Collections.Generic;
using UnityEngine;

// С какой стороны от ПЕРВОГО (основного) ингредиента лежит другой ингредиент.
// Any — сторона не важна.
public enum CraftSide
{
    Any,
    Left,
    Right,
    Above,
    Below
}

// Создаётся через Assets → Create → Inventory → Crafting Recipe.
// Ингредиентов может быть сколько угодно (от 2). Порядок, в котором их кладут, не важен —
// важно только расположение, если у ингредиента задана сторона.
[CreateAssetMenu(fileName = "NewRecipe", menuName = "Inventory/Crafting Recipe")]
public class CraftingRecipe : ScriptableObject
{
    [System.Serializable]
    public class Ingredient
    {
        public ItemData item;

        [Tooltip("С какой стороны от ПЕРВОГО ингредиента в списке должен лежать этот. Any — не важно. Для самого первого ингредиента не используется")]
        public CraftSide side = CraftSide.Any;
    }

    [Tooltip("Минимум 2. Первый ингредиент — основной: стороны остальных считаются относительно него")]
    public List<Ingredient> ingredients = new List<Ingredient>();

    public ItemData result;
    public int resultCount = 1;

    // Старый формат (два ингредиента). Оставлен, чтобы уже созданные рецепты не сломались:
    // они работают как раньше и переносятся в список ingredients при открытии в инспекторе.
    [HideInInspector] public ItemData ingredientA;
    [HideInInspector] public ItemData ingredientB;

    private bool UseLegacy => ingredients.Count == 0 && (ingredientA != null || ingredientB != null);

    public int IngredientCount => UseLegacy ? 2 : ingredients.Count;

    public ItemData GetItem(int index)
    {
        if (UseLegacy) return index == 0 ? ingredientA : ingredientB;
        return ingredients[index].item;
    }

    public CraftSide GetSide(int index)
    {
        return UseLegacy ? CraftSide.Any : ingredients[index].side;
    }

    // Сколько ингредиентов имеют конкретную сторону. Если подходят сразу несколько
    // рецептов на один набор предметов, побеждает тот, где требований к расположению больше.
    public int Specificity
    {
        get
        {
            int count = 0;
            for (int i = 1; i < IngredientCount; i++)
            {
                if (GetSide(i) != CraftSide.Any) count++;
            }
            return count;
        }
    }

    // items и positions — предметы группы и их позиции (в одной системе координат).
    // Подходит, если состав совпадает один в один и расположение удовлетворяет сторонам.
    public bool Matches(IList<ItemData> items, IList<Vector2> positions)
    {
        int n = IngredientCount;
        if (n < 2 || items.Count != n || positions.Count != n) return false;

        for (int i = 0; i < n; i++)
        {
            if (GetItem(i) == null) return false;
        }

        // Пробуем каждый подходящий предмет группы в роли основного ингредиента
        for (int baseIndex = 0; baseIndex < n; baseIndex++)
        {
            if (items[baseIndex] != GetItem(0)) continue;

            bool[] used = new bool[n];
            used[baseIndex] = true;

            if (AssignRemaining(1, baseIndex, items, positions, used))
                return true;
        }

        return false;
    }

    // Раскладывает оставшиеся ингредиенты рецепта по предметам группы (перебор: ингредиентов мало)
    private bool AssignRemaining(int slot, int baseIndex, IList<ItemData> items, IList<Vector2> positions, bool[] used)
    {
        if (slot == IngredientCount) return true;

        for (int i = 0; i < items.Count; i++)
        {
            if (used[i] || items[i] != GetItem(slot)) continue;
            if (!SideMatches(GetSide(slot), positions[i] - positions[baseIndex])) continue;

            used[i] = true;
            if (AssignRemaining(slot + 1, baseIndex, items, positions, used))
                return true;
            used[i] = false;
        }

        return false;
    }

    // Сторона определяется по преобладающей оси смещения от основного ингредиента
    private static bool SideMatches(CraftSide side, Vector2 offset)
    {
        float ax = Mathf.Abs(offset.x);
        float ay = Mathf.Abs(offset.y);

        switch (side)
        {
            case CraftSide.Any: return true;
            case CraftSide.Left: return offset.x < 0f && ax > ay;
            case CraftSide.Right: return offset.x > 0f && ax > ay;
            case CraftSide.Above: return offset.y > 0f && ay >= ax;
            case CraftSide.Below: return offset.y < 0f && ay >= ax;
            default: return true;
        }
    }

#if UNITY_EDITOR
    // Переносит старый рецепт (A + B) в новый список, когда ассет открывают в инспекторе
    void OnValidate()
    {
        if (ingredients.Count == 0 && (ingredientA != null || ingredientB != null))
        {
            ingredients.Add(new Ingredient { item = ingredientA });
            ingredients.Add(new Ingredient { item = ingredientB });
            ingredientA = null;
            ingredientB = null;
            UnityEditor.EditorUtility.SetDirty(this);
        }
    }
#endif
}
