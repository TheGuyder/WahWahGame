using UnityEngine;
using System.Collections.Generic;

// Y-сортировка: чем ниже объект на экране, тем он ближе к камере (больше sortingOrder).
// PlaceableObject берёт готовый порядок через OrderForY и добавляет к нему уровень стака,
// поэтому колонна брёвен не может "провалиться" друг под друга.
public class YSortManager : MonoBehaviour
{
    [Tooltip("Во сколько раз умножается Y, чтобы получить sortingOrder. " +
             "Должно быть с большим запасом больше, чем размер объектов по Y")]
    [SerializeField] private float sortingMultiplier = 100f;

    private static readonly List<YSortable> items = new List<YSortable>();
    private static float multiplier = 100f;

    private void Awake()
    {
        multiplier = sortingMultiplier;
    }

    private void Start()
    {
        // Подхватываем всё, что уже есть на сцене, даже если OnEnable
        // отработал раньше менеджера или список был сброшен
        YSortable[] existing = FindObjectsByType<YSortable>(
            FindObjectsInactive.Exclude,
            FindObjectsSortMode.None
        );

        foreach (YSortable s in existing)
            Register(s);
    }

    // sortingOrder для объекта, стоящего в точке с мировым Y = y
    public static int OrderForY(float y)
    {
        return Mathf.RoundToInt(-y * multiplier);
    }

    public static void Register(YSortable s)
    {
        if (!items.Contains(s))
            items.Add(s);
    }

    public static void Unregister(YSortable s)
    {
        items.Remove(s);
    }

    private void LateUpdate()
    {
        for (int i = items.Count - 1; i >= 0; i--)
        {
            YSortable s = items[i];

            if (s == null)
            {
                items.RemoveAt(i);
                continue;
            }

            float y = s.transform.position.y + s.yOffset;
            s.Sprite.sortingOrder = OrderForY(y);

            // Статичные объекты сортируем один раз и убираем из обновления
            if (s.isStatic)
                items.RemoveAt(i);
        }
    }

    private void OnDestroy()
    {
        // На случай отключённого Domain Reload при входе в Play Mode
        items.Clear();
    }
}
