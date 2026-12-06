using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Повесь на игрока. По нажатию кнопки пинает все RollingObject рядом.
/// Использует новый Input System.
/// </summary>
public class BallKicker : MonoBehaviour
{
    [Header("Пинок")]
    [SerializeField] private float kickRadius = 1.2f;
    [SerializeField] private float kickSpeed = 14f;
    [Tooltip("Пинать в сторону курсора мыши (иначе — от игрока к мячу)")]
    [SerializeField] private bool aimWithMouse = false;
    [SerializeField] private LayerMask kickableLayers = ~0;

    [Header("Зарядка удара (удерживай кнопку)")]
    [SerializeField] private bool chargeKick = true;
    [SerializeField] private float minSpeedMultiplier = 0.4f;
    [SerializeField] private float chargeTime = 0.8f;

    private float chargeStart = -1f;
    private Camera cam;

    private void Awake()
    {
        cam = Camera.main;
    }

    private void Update()
    {
        var kb = Keyboard.current;
        if (kb == null) return;

        if (!chargeKick)
        {
            if (kb.spaceKey.wasPressedThisFrame) Kick(1f);
            return;
        }

        if (kb.spaceKey.wasPressedThisFrame)
            chargeStart = Time.time;

        if (kb.spaceKey.wasReleasedThisFrame && chargeStart >= 0f)
        {
            float t = Mathf.Clamp01((Time.time - chargeStart) / chargeTime);
            Kick(Mathf.Lerp(minSpeedMultiplier, 1f, t));
            chargeStart = -1f;
        }
    }

    private void Kick(float power)
    {
        Vector2 origin = transform.position;
        var hits = Physics2D.OverlapCircleAll(origin, kickRadius, kickableLayers);

        foreach (var hit in hits)
        {
            var ball = hit.GetComponentInParent<RollingObject>();
            if (ball == null) continue;

            Vector2 dir;
            if (aimWithMouse && cam != null && Mouse.current != null)
            {
                Vector2 mouseWorld = cam.ScreenToWorldPoint(Mouse.current.position.ReadValue());
                dir = mouseWorld - origin;
            }
            else
            {
                dir = (Vector2)ball.transform.position - origin;
            }

            if (dir.sqrMagnitude < 0.0001f) dir = Vector2.down;
            ball.Kick(dir, kickSpeed * power);
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, kickRadius);
    }
}
