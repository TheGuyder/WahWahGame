using UnityEngine;

/// <summary>
/// Рубка по ЛКМ: деревья, упавшие стволы и брёвна (всё, что реализует IChoppable).
/// Бьёт ближайшую цель в радиусе chopRange.
/// Когда игрок стоит у бревна/ствола, на нём показывается отметка: где и какого размера кусок
/// отрубится, если ударить прямо сейчас.
/// </summary>
public class PlayerChopper : MonoBehaviour
{
    [SerializeField] float chopRange = 1.3f;
    [SerializeField] float chopCooldown = 0.45f;
    [SerializeField] LayerMask chopMask = ~0;

    [Header("Отметка разруба")]
    [SerializeField] bool showCutPreview = true;
    [Tooltip("Необязательно. Если пусто — создастся автоматически с настройками по умолчанию.")]
    [SerializeField] LogCutMarker marker;

    float nextChopTime;

    void Awake()
    {
        if (showCutPreview && marker == null)
            marker = new GameObject("LogCutMarker").AddComponent<LogCutMarker>();
    }

    void Update()
    {
        Vector2 hitPoint;
        IChoppable target = FindNearest(out hitPoint);

        UpdatePreview(target, hitPoint);

        if (target == null || !GameInput.ChopHeld() || Time.time < nextChopTime) return;

        nextChopTime = Time.time + chopCooldown;
        target.Hit(transform.position, hitPoint);
    }

    void UpdatePreview(IChoppable target, Vector2 hitPoint)
    {
        if (marker == null) return;

        var previewable = target as ICutPreviewable;
        CutPreview data;
        if (showCutPreview && previewable != null && previewable.TryGetCutPreview(transform.position, hitPoint, out data))
            marker.Show(data);
        else
            marker.Hide();
    }

    IChoppable FindNearest(out Vector2 hitPoint)
    {
        Vector2 pos = transform.position;
        Collider2D[] hits = Physics2D.OverlapCircleAll(pos, chopRange, chopMask);

        IChoppable best = null;
        float bestDist = float.MaxValue;
        hitPoint = pos;

        foreach (Collider2D h in hits)
        {
            // Для коллайдера ствола вернётся LogPiece, для пня — ChoppableTree (но он уже не рубится)
            IChoppable target = h.GetComponentInParent<IChoppable>();
            if (target == null || !target.CanBeChopped) continue;

            Vector2 closest = h.ClosestPoint(pos);
            float d = Vector2.Distance(pos, closest);
            if (d < bestDist)
            {
                bestDist = d;
                best = target;
                hitPoint = closest;
            }
        }
        return best;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, chopRange);
    }
}
