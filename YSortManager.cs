using UnityEngine;
using System.Collections.Generic;

public class YSortManager : MonoBehaviour
{
    [SerializeField] private float sortingMultiplier = 100f;

    private static readonly List<YSortable> items = new List<YSortable>();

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
        Debug.Log($"YSort items: {items.Count}");
        for (int i = items.Count - 1; i >= 0; i--)
        {
            YSortable s = items[i];

            if (s == null)
            {
                items.RemoveAt(i);
                continue;
            }

            float y = s.transform.position.y + s.yOffset;
            s.Sprite.sortingOrder = Mathf.RoundToInt(-y * sortingMultiplier);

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
