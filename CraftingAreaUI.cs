using System.Collections.Generic;
using UnityEngine;

// Повесить на UI-панель внутри инвентаря (с Image). Предметы сюда не привязываются к сетке —
// остаются ровно там, куда их бросили. Предметы, лежащие близко друг к другу (цепочкой),
// образуют группу. Если группа подходит под рецепт, над ней появляется облако с результатом;
// когда его забирают, ингредиенты исчезают, а результат достаётся игроку.
[RequireComponent(typeof(RectTransform))]
public class CraftingAreaUI : MonoBehaviour
{
    [Header("Ссылки")]
    public InventoryUI inventoryUI;
    [Tooltip("Префаб одного плавающего предмета (Image + FloatingCraftItem)")]
    public GameObject floatingItemPrefab;
    [Tooltip("Префаб облака с результатом (Image + CraftResultCloud)")]
    public GameObject resultCloudPrefab;
    public List<CraftingRecipe> recipes;

    [Header("Настройки")]
    [Tooltip("Предметы ближе этого расстояния (в пикселях UI) считаются одной группой. Группа цепочкой: A рядом с B, B рядом с C")]
    public float mergeDistance = 80f;
    [Tooltip("На сколько пикселей облако выше самого верхнего ингредиента")]
    public float cloudVerticalOffset = 80f;

    private struct Match
    {
        public CraftingRecipe recipe;
        public List<FloatingCraftItem> items;
        public Vector2 position;
    }

    private readonly List<FloatingCraftItem> floatingItems = new List<FloatingCraftItem>();
    private readonly List<CraftResultCloud> clouds = new List<CraftResultCloud>();
    private FloatingCraftItem draggingItem;
    private bool warnedNoCloudPrefab;

    private Camera GetCanvasCamera()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay) return null;
        return canvas.worldCamera;
    }

    // Попадает ли точка экрана в прямоугольник зоны. Не зависит от рейкаста.
    public bool ContainsScreenPoint(Vector2 screenPoint)
    {
        if (!gameObject.activeInHierarchy) return false;
        return RectTransformUtility.RectangleContainsScreenPoint((RectTransform)transform, screenPoint, GetCanvasCamera());
    }

    // Переводит точку экрана в координаты для anchoredPosition (относительно центра зоны,
    // т.к. у предметов и облаков якоря выставлены в центр)
    public bool TryGetAnchoredPoint(Vector2 screenPoint, out Vector2 anchoredPoint)
    {
        RectTransform rt = (RectTransform)transform;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, screenPoint, GetCanvasCamera(), out Vector2 local))
        {
            anchoredPoint = local - rt.rect.center;
            return true;
        }

        anchoredPoint = Vector2.zero;
        return false;
    }

    // Создаёт новый плавающий предмет в точке localPosition (anchoredPosition относительно центра зоны)
    public void PlaceItem(ItemData item, int count, Vector2 localPosition)
    {
        GameObject obj = Instantiate(floatingItemPrefab, transform);
        RectTransform rt = obj.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = localPosition;

        FloatingCraftItem floatingItem = obj.GetComponent<FloatingCraftItem>();
        floatingItem.Init(this, item, count);
        floatingItems.Add(floatingItem);

        RefreshClouds();
    }

    // Предмет взяли в руку: облака, которые на нём держались, пропадают, пока его несут
    public void NotifyDragStarted(FloatingCraftItem item)
    {
        draggingItem = item;
        RefreshClouds();
    }

    // Предмет отпустили внутри зоны — пересчитываем группы и облака
    public void NotifyMoved(FloatingCraftItem item)
    {
        draggingItem = null;
        RefreshClouds();
    }

    // Предмет перетащили за пределы зоны — возвращаем в инвентарь. Если там нет места,
    // то, что не влезло, остаётся в зоне.
    public void ReturnToInventory(FloatingCraftItem item)
    {
        draggingItem = null;

        int leftover = inventoryUI.inventorySystem.AddItem(item.Item, item.Count);

        if (leftover <= 0)
        {
            floatingItems.Remove(item);
            Destroy(item.gameObject);
        }
        else
        {
            item.SetCount(leftover);
            ClampInside(item);
        }

        RefreshClouds();
    }

    private void ClampInside(FloatingCraftItem item)
    {
        RectTransform areaRect = (RectTransform)transform;
        RectTransform rt = item.GetComponent<RectTransform>();

        Vector2 half = areaRect.rect.size * 0.5f;
        Vector2 p = rt.anchoredPosition;
        rt.anchoredPosition = new Vector2(Mathf.Clamp(p.x, -half.x, half.x), Mathf.Clamp(p.y, -half.y, half.y));
    }

    // Завершает крафт, когда облако забрали. Ингредиенты исчезают.
    // placeInArea = true — результат ложится в зону как плавающий предмет в areaPosition,
    // иначе уходит в инвентарь (что не влезло — остаётся в зоне на месте облака).
    public void CompleteCraft(CraftResultCloud cloud, bool placeInArea, Vector2 areaPosition)
    {
        // Пока облако несли, ингредиентов могли убрать — тогда просто пересчитываем
        foreach (FloatingCraftItem ingredient in cloud.Ingredients)
        {
            if (ingredient == null)
            {
                RefreshClouds();
                return;
            }
        }

        CraftingRecipe recipe = cloud.Recipe;
        Vector2 cloudPosition = cloud.GetComponent<RectTransform>().anchoredPosition;

        foreach (FloatingCraftItem ingredient in cloud.Ingredients)
        {
            floatingItems.Remove(ingredient);
            Destroy(ingredient.gameObject);
        }

        clouds.Remove(cloud);
        Destroy(cloud.gameObject);

        if (placeInArea)
        {
            PlaceItem(recipe.result, recipe.resultCount, areaPosition);
            return;
        }

        int leftover = inventoryUI.inventorySystem.AddItem(recipe.result, recipe.resultCount);

        if (leftover > 0)
            PlaceItem(recipe.result, leftover, cloudPosition);
        else
            RefreshClouds();
    }

    // Пересчитывает группы предметов и приводит облака в соответствие.
    // Пока облако несут, ничего не трогаем, чтобы оно не "прыгало" под рукой.
    private void RefreshClouds()
    {
        foreach (CraftResultCloud cloud in clouds)
        {
            if (cloud != null && cloud.IsDragging) return;
        }

        List<Match> matches = FindMatches();

        for (int i = 0; i < matches.Count; i++)
        {
            CraftResultCloud cloud;

            if (i < clouds.Count)
            {
                cloud = clouds[i];
            }
            else
            {
                cloud = CreateCloud();
                if (cloud == null) break;
                clouds.Add(cloud);
            }

            cloud.Show(matches[i].recipe, matches[i].items, matches[i].position);
            cloud.transform.SetAsLastSibling(); // поверх предметов
        }

        for (int i = clouds.Count - 1; i >= matches.Count; i--)
        {
            Destroy(clouds[i].gameObject);
            clouds.RemoveAt(i);
        }
    }

    private CraftResultCloud CreateCloud()
    {
        if (resultCloudPrefab == null)
        {
            if (!warnedNoCloudPrefab)
            {
                warnedNoCloudPrefab = true;
                Debug.LogWarning("[CraftingAreaUI] Не назначен Result Cloud Prefab — облако с результатом показать нечем.", this);
            }
            return null;
        }

        GameObject obj = Instantiate(resultCloudPrefab, transform);
        CraftResultCloud cloud = obj.GetComponent<CraftResultCloud>();
        cloud.Init(this);
        return cloud;
    }

    // Делит предметы на группы (близкие друг к другу цепочкой) и для каждой ищет подходящий рецепт
    private List<Match> FindMatches()
    {
        List<Match> matches = new List<Match>();

        List<FloatingCraftItem> pool = new List<FloatingCraftItem>();
        foreach (FloatingCraftItem item in floatingItems)
        {
            if (item != null && item != draggingItem)
                pool.Add(item);
        }

        bool[] visited = new bool[pool.Count];

        for (int start = 0; start < pool.Count; start++)
        {
            if (visited[start]) continue;

            List<FloatingCraftItem> cluster = new List<FloatingCraftItem>();
            Queue<int> queue = new Queue<int>();
            queue.Enqueue(start);
            visited[start] = true;

            while (queue.Count > 0)
            {
                int current = queue.Dequeue();
                cluster.Add(pool[current]);
                Vector2 currentPosition = pool[current].Position;

                for (int other = 0; other < pool.Count; other++)
                {
                    if (visited[other]) continue;
                    if (Vector2.Distance(currentPosition, pool[other].Position) > mergeDistance) continue;

                    visited[other] = true;
                    queue.Enqueue(other);
                }
            }

            if (cluster.Count < 2) continue;

            CraftingRecipe recipe = FindRecipe(cluster);
            if (recipe == null) continue;

            // Облако — над самым верхним предметом группы, по центру по горизонтали
            float sumX = 0f;
            float maxY = float.MinValue;
            foreach (FloatingCraftItem item in cluster)
            {
                Vector2 p = item.Position;
                sumX += p.x;
                if (p.y > maxY) maxY = p.y;
            }

            matches.Add(new Match
            {
                recipe = recipe,
                items = cluster,
                position = new Vector2(sumX / cluster.Count, maxY + cloudVerticalOffset)
            });
        }

        return matches;
    }

    // Из подходящих рецептов выбирает тот, где больше требований к расположению;
    // при равенстве — тот, что выше в списке
    private CraftingRecipe FindRecipe(List<FloatingCraftItem> cluster)
    {
        List<ItemData> items = new List<ItemData>();
        List<Vector2> positions = new List<Vector2>();

        foreach (FloatingCraftItem item in cluster)
        {
            items.Add(item.Item);
            positions.Add(item.Position);
        }

        CraftingRecipe best = null;
        int bestSpecificity = -1;

        foreach (CraftingRecipe recipe in recipes)
        {
            if (recipe == null || recipe.result == null) continue;
            if (recipe.IngredientCount != cluster.Count) continue;
            if (!recipe.Matches(items, positions)) continue;

            int specificity = recipe.Specificity;
            if (specificity > bestSpecificity)
            {
                best = recipe;
                bestSpecificity = specificity;
            }
        }

        return best;
    }
}
