using UnityEngine;

public enum RollMode
{
    Heavy, // тяжёлый предмет: еле катится, быстро останавливается
    Ball   // мячик: легко разгоняется, долго катится, отскакивает от стен
}

/// <summary>
/// Катящийся предмет (top-down 2D) с двумя режимами: тяжёлый и мячик.
/// Направление движения передаётся в Animator (MoveX / MoveY),
/// скорость анимации зависит от скорости качения.
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public class RollingObject : MonoBehaviour
{
    [SerializeField] private RollMode mode = RollMode.Ball;

    [Header("Режим: Heavy (тяжёлый)")]
    [SerializeField] private float heavyMass = 1f;
    [SerializeField] private float heavyFriction = 2f;
    [SerializeField] private float heavyMaxSpeed = 6f;
    [SerializeField] private float heavyBounciness = 0f;

    [Header("Режим: Ball (мячик)")]
    [SerializeField] private float ballMass = 0.4f;
    [Tooltip("Маленькое трение = катится долго")]
    [SerializeField] private float ballFriction = 0.5f;
    [SerializeField] private float ballMaxSpeed = 18f;
    [Tooltip("0 = не отскакивает, 1 = отскакивает без потери скорости")]
    [Range(0f, 1f)] [SerializeField] private float ballBounciness = 0.75f;

    [Header("Собственный толчок (только если игрок двигается через transform)")]
    [SerializeField] private bool applyOwnPush = false;
    [SerializeField] private string pusherTag = "Player";
    [SerializeField] private float pushForce = 8f;

    [Header("Анимация")]
    [SerializeField] private Animator animator;
    [Tooltip("true — 4 направления, false — 8 направлений")]
    [SerializeField] private bool fourDirections = true;
    [SerializeField] private float stopThreshold = 0.1f;
    [SerializeField] private float animSpeedMultiplier = 0.6f;
    [SerializeField] private float maxAnimSpeed = 4f;

    private static readonly int MoveXHash = Animator.StringToHash("MoveX");
    private static readonly int MoveYHash = Animator.StringToHash("MoveY");

    private Rigidbody2D rb;
    private PhysicsMaterial2D material;
    private Vector2 lastDirection = Vector2.down;
    private float currentMaxSpeed;

    public RollMode Mode => mode;

    private Vector2 Velocity
    {
#if UNITY_6000_0_OR_NEWER
        get => rb.linearVelocity;
        set => rb.linearVelocity = value;
#else
        get => rb.velocity;
        set => rb.velocity = value;
#endif
    }

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        if (animator == null) animator = GetComponentInChildren<Animator>();

        rb.bodyType = RigidbodyType2D.Dynamic;
        rb.gravityScale = 0f;
        rb.freezeRotation = true;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;

        material = new PhysicsMaterial2D("RollingObjectMaterial") { friction = 0f };
        rb.sharedMaterial = material;

        ApplyMode();
    }

    /// <summary>Переключить режим в рантайме.</summary>
    public void SetMode(RollMode newMode)
    {
        mode = newMode;
        ApplyMode();
    }

    private void ApplyMode()
    {
        bool ball = mode == RollMode.Ball;

        rb.mass = ball ? ballMass : heavyMass;
        currentMaxSpeed = ball ? ballMaxSpeed : heavyMaxSpeed;
        material.bounciness = ball ? ballBounciness : heavyBounciness;
        rb.sharedMaterial = material; // пересоздаём привязку, чтобы физика подхватила изменение

        float damping = ball ? ballFriction : heavyFriction;
#if UNITY_6000_0_OR_NEWER
        rb.linearDamping = damping;
#else
        rb.drag = damping;
#endif
    }

    private void FixedUpdate()
    {
        Vector2 v = Velocity;

        if (v.sqrMagnitude > currentMaxSpeed * currentMaxSpeed)
            Velocity = v.normalized * currentMaxSpeed;

        // добиваем остановку, чтобы не «ползал» бесконечно
        if (v.magnitude < stopThreshold * 0.5f)
            Velocity = Vector2.zero;
    }

    private void Update()
    {
        UpdateAnimation();
    }

    private void UpdateAnimation()
    {
        if (animator == null) return;

        Vector2 v = Velocity;
        float speed = v.magnitude;

        if (speed > stopThreshold)
        {
            lastDirection = SnapDirection(v);
            animator.speed = Mathf.Clamp(speed * animSpeedMultiplier, 0.1f, maxAnimSpeed);
        }
        else
        {
            animator.speed = 0f; // остановился — замираем на последнем кадре
        }

        animator.SetFloat(MoveXHash, lastDirection.x);
        animator.SetFloat(MoveYHash, lastDirection.y);
    }

    private Vector2 SnapDirection(Vector2 v)
    {
        if (fourDirections)
        {
            return Mathf.Abs(v.x) > Mathf.Abs(v.y)
                ? new Vector2(Mathf.Sign(v.x), 0f)
                : new Vector2(0f, Mathf.Sign(v.y));
        }

        float angle = Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;
        float snapped = Mathf.Round(angle / 45f) * 45f * Mathf.Deg2Rad;
        return new Vector2(Mathf.Round(Mathf.Cos(snapped)), Mathf.Round(Mathf.Sin(snapped)));
    }

    private void OnCollisionStay2D(Collision2D col)
    {
        if (!applyOwnPush || !col.gameObject.CompareTag(pusherTag)) return;

        Vector2 dir = ((Vector2)transform.position - (Vector2)col.transform.position).normalized;
        rb.AddForce(dir * pushForce, ForceMode2D.Force);
    }

    /// <summary>Плавный толчок импульсом (учитывает массу).</summary>
    public void Push(Vector2 direction, float impulse)
    {
        rb.AddForce(direction.normalized * impulse, ForceMode2D.Impulse);
    }

    /// <summary>Пинок: мгновенно задаёт скорость в заданном направлении (не зависит от массы).</summary>
    public void Kick(Vector2 direction, float speed)
    {
        Velocity = direction.normalized * Mathf.Min(speed, currentMaxSpeed);
    }
}
