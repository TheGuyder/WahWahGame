using UnityEngine;

[RequireComponent(typeof(SpriteRenderer))]
public class YSortable : MonoBehaviour
{
    [Tooltip("Смещение точки сортировки от pivot (обычно к основанию ствола/ног)")]
    public float yOffset = 0f;

    [Tooltip("Для неподвижных объектов: отсортировать один раз и больше не пересчитывать")]
    public bool isStatic = false;

    public SpriteRenderer Sprite { get; private set; }

    private void Awake()
    {
        Sprite = GetComponent<SpriteRenderer>();
    }

    private void OnEnable()
    {
        YSortManager.Register(this);
    }

    private void OnDisable()
    {
        YSortManager.Unregister(this);
    }
}
