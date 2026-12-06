using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
public class ZigzagNpc : MonoBehaviour
{
    [Header("Скорость")]
    public float walkSpeed = 2f;
    public float fleeSpeed = 4.5f;

    [Header("Зигзаг")]
    [Tooltip("Длина шага вверх / вниз")]
    public float verticalDistance = 3f;

    [Tooltip("Шаг вправо (вперёд): случайно от Min до Max")]
    public float forwardStepMin = 0.5f;
    public float forwardStepMax = 1.5f;

    [Tooltip("Шаг влево (назад): случайно от Min до Max")]
    public float backwardStepMin = 0.5f;
    public float backwardStepMax = 1.5f;

    [Tooltip("Сколько полных циклов (вверх-вправо-вниз-вправо) пройти, прежде чем развернуться")]
    public int cyclesBeforeReverse = 3;

    [Header("Удар / побег")]
    [Tooltip("Тег триггера атаки игрока. Тег должен существовать в проекте. Оставь пустым, если вызываешь Hit() сам")]
    public string hitTag = "PlayerAttack";
    [Tooltip("Если пусто, найдётся объект с тегом Player")]
    public Transform player;
    [Tooltip("Сколько секунд убегать. 0 = убегать бесконечно")]
    public float fleeDuration = 0f;

    [Header("Анимация (необязательно)")]
    public Animator animator; // параметры float MoveX / MoveY

    private enum State { Patrol, Flee }

    private Rigidbody2D rb;
    private State state = State.Patrol;

    private int legIndex;            // 0 вверх, 1 вбок, 2 вниз, 3 вбок
    private int cyclesDone;
    private bool movingForward = true;
    private Vector2 target;

    private float fleeTimer;
    private Vector2 lastPos;
    private float stuckTimer;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
    }

    private void Start()
    {
        if (player == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) player = p.transform;
        }

        lastPos = rb.position;
        StartLeg();
    }

    private void FixedUpdate()
    {
        if (state == State.Flee) FleeStep();
        else PatrolStep();
    }

    // ---------- Патруль ----------

    private void PatrolStep()
    {
        float dt = Time.fixedDeltaTime;
        Vector2 pos = rb.position;

        // если упёрся в препятствие и не двигается — переходим к следующему отрезку
        float moved = (pos - lastPos).magnitude;
        stuckTimer = moved < walkSpeed * dt * 0.2f ? stuckTimer + dt : 0f;
        lastPos = pos;
        if (stuckTimer > 0.5f)
        {
            stuckTimer = 0f;
            NextLeg();
            return;
        }

        Vector2 next = Vector2.MoveTowards(pos, target, walkSpeed * dt);
        rb.MovePosition(next);
        Animate((next - pos) / dt);

        if ((next - target).sqrMagnitude < 0.0001f)
            NextLeg();
    }

    private void NextLeg()
    {
        legIndex = (legIndex + 1) % 4;

        if (legIndex == 0)
        {
            cyclesDone++;
            if (cyclesDone >= cyclesBeforeReverse)
            {
                cyclesDone = 0;
                movingForward = !movingForward;
            }
        }

        StartLeg();
    }

    private void StartLeg()
    {
        Vector2 dir;
        float length;

        switch (legIndex)
        {
            case 0:
                dir = Vector2.up;
                length = verticalDistance;
                break;
            case 2:
                dir = Vector2.down;
                length = verticalDistance;
                break;
            default:
                dir = movingForward ? Vector2.right : Vector2.left;
                length = movingForward
                    ? Random.Range(forwardStepMin, forwardStepMax)
                    : Random.Range(backwardStepMin, backwardStepMax);
                break;
        }

        target = rb.position + dir * length;
        stuckTimer = 0f;
    }

    // ---------- Удар и побег ----------

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!string.IsNullOrEmpty(hitTag) && other.CompareTag(hitTag))
            Hit();
    }

    /// <summary>Вызывай из атаки игрока: npc.Hit();</summary>
    public void Hit()
    {
        if (state == State.Flee) return;
        state = State.Flee;
        fleeTimer = fleeDuration;
    }

    private void FleeStep()
    {
        float dt = Time.fixedDeltaTime;

        if (fleeDuration > 0f)
        {
            fleeTimer -= dt;
            if (fleeTimer <= 0f)
            {
                state = State.Patrol;
                StartLeg();
                return;
            }
        }

        Vector2 away = Vector2.up;
        if (player != null)
        {
            Vector2 diff = rb.position - (Vector2)player.position;
            if (diff.sqrMagnitude > 0.0001f) away = diff.normalized;
        }

        rb.MovePosition(rb.position + away * fleeSpeed * dt);
        Animate(away * fleeSpeed);
    }

    // ---------- Анимация ----------

    private void Animate(Vector2 velocity)
    {
        if (animator == null) return;
        animator.SetFloat("MoveX", velocity.x);
        animator.SetFloat("MoveY", velocity.y);
    }
}