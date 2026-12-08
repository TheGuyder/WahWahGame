using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Top-down 2D контроллер:
///  - ходьба: WASD / стрелки
///  - ускорение: Shift (удерживать)
///  - прыжок: Space
///  - торможение со скольжением после спринта
///
/// Прыжок в top-down — "псевдо-3D": физическое тело остаётся на земле,
/// а дочерний спрайт (visual) поднимается вверх по Y, тень уменьшается.
///
/// Работает и со старым Input Manager, и с новым Input System
/// (никаких Input Actions настраивать не нужно).
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public class TopDownController2D : MonoBehaviour
{
    [Header("Движение")]
    [SerializeField] private float walkSpeed = 4f;
    [SerializeField] private float sprintSpeed = 7f;
    [Tooltip("Как быстро набирается скорость (юниты/сек²)")]
    [SerializeField] private float acceleration = 40f;
    [Tooltip("Как быстро персонаж тормозит на малой/обычной скорости, когда клавиши отпущены")]
    [SerializeField] private float deceleration = 50f;

    [Header("Разгон (реалистичное ускорение)")]
    [Tooltip("За сколько секунд с момента начала движения скорость дорастает до максимума. " +
             "Чем больше значение, тем дольше ощущается \"раскачка\" в начале бега")]
    [SerializeField] private float accelerationTime = 0.7f;
    [Tooltip("Форма разгона: по оси X — доля времени разгона (0..1), по оси Y — доля от максимальной " +
             "скорости (0..1). По умолчанию плавный старт: медленно в начале, быстрее в середине, " +
             "мягко выходит на максимум. Можно отредактировать прямо в инспекторе, перетаскивая кривую")]
    [SerializeField] private AnimationCurve accelerationCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [Tooltip("За сколько секунд после зажатия Shift скорость дорастает от обычной до спринт-скорости. " +
             "Считается отдельно от общего разгона, поэтому переход бег -> спринт тоже плавный, " +
             "а не мгновенный скачок скорости")]
    [SerializeField] private float sprintRampTime = 0.4f;
    [Tooltip("Форма разгона при переходе на спринт")]
    [SerializeField] private AnimationCurve sprintRampCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Header("Скольжение")]
    [Tooltip("Трение при торможении на полной скорости (спринт). Чем меньше значение, тем длиннее скольжение")]
    [SerializeField] private float slideDeceleration = 8f;
    [Tooltip("Доля от спринт-скорости, начиная с которой торможение начинает переходить в скольжение")]
    [Range(0f, 1f)]
    [SerializeField] private float slideSpeedThreshold = 0.5f;

    [Header("Прыжок")]
    [Tooltip("Максимальная высота прыжка (в юнитах)")]
    [SerializeField] private float jumpHeight = 1f;
    [Tooltip("Время подъёма до верхней точки (сек). Весь прыжок ≈ 2× это значение")]
    [SerializeField] private float timeToApex = 0.3f;
    [Tooltip("Управляемость в воздухе: 0 — сохраняется инерция, 1 — как на земле")]
    [Range(0f, 1f)]
    [SerializeField] private float airControl = 0.6f;

    [Header("Визуал (нужен для отображения прыжка)")]
    [Tooltip("Дочерний объект со спрайтом персонажа. Он будет подпрыгивать")]
    [SerializeField] private Transform visual;
    [Tooltip("Необязательно: тень. Должна быть дочерним объектом корня, а НЕ visual")]
    [SerializeField] private Transform shadow;
    [Range(0.1f, 1f)]
    [SerializeField] private float shadowMinScale = 0.6f;
    [Tooltip("Отражать персонажа по X при движении влево/вправо")]
    [SerializeField] private bool flipByMoveDirection = true;
    [Tooltip("Порог по X, ниже которого направление считается \"нет ввода\" (чтобы не дёргалось при около-нулевых значениях)")]
    [SerializeField] private float flipDeadzone = 0.05f;

    [Header("Перепрыгивание препятствий (необязательно)")]
    [Tooltip("Слои, через которые можно перепрыгнуть (например, низкие заборы). " +
             "Слой игрока должен отличаться от этих слоёв.")]
    [SerializeField] private LayerMask jumpOverLayers;

    [Header("Анимация")]
    [Tooltip("Если не назначен — контроллер попробует найти Animator на visual, затем на себе/детях.")]
    [SerializeField] private Animator animator;
    [Tooltip("Скорость сглаживания параметров Speed/MoveX/MoveY в аниматоре")]
    [SerializeField] private float animatorDampTime = 0.08f;
    [Tooltip("Порог по Y, ниже которого персонаж считается идущим НАЗАД (вниз, лицом к камере). " +
             "Аниматор: состояние GoBackwards.")]
    [SerializeField] private float backwardsThreshold = 0.5f;

    // Имена/хэши параметров аниматора.
    // Ожидаемые параметры (создайте их в Animator Controller, если используете):
    //   Speed      (Float) — нормализованная скорость 0..1 (0..1 ходьба, 1 = sprintSpeed)
    //   MoveX      (Float) — X компонент направления движения (-1..1)
    //   MoveY      (Float) — Y компонент направления движения (-1..1)
    //   LastMoveX  (Float) — X последнего ненулевого направления (для Idle с ориентацией)
    //   LastMoveY  (Float) — Y последнего ненулевого направления (для Idle с ориентацией)
    //   IsMoving   (Bool)  — есть ли ввод движения
    //   IsSprinting(Bool)  — зажат ли спринт
    //   IsGrounded (Bool)  — стоит ли персонаж на земле
    //   IsSliding  (Bool)  — скользит ли персонаж при торможении (необязательный параметр)
    //   Jump       (Trigger) — момент прыжка
    private static readonly int AnimSpeed = Animator.StringToHash("Speed");
    private static readonly int AnimMoveX = Animator.StringToHash("MoveX");
    private static readonly int AnimMoveY = Animator.StringToHash("MoveY");
    private static readonly int AnimLastMoveX = Animator.StringToHash("LastMoveX");
    private static readonly int AnimLastMoveY = Animator.StringToHash("LastMoveY");
    private static readonly int AnimIsMoving = Animator.StringToHash("IsMoving");
    private static readonly int AnimGoBack = Animator.StringToHash("GoBack");
    private static readonly int AnimIsSprinting = Animator.StringToHash("IsSprinting");
    private static readonly int AnimIsGrounded = Animator.StringToHash("IsGrounded");
    private static readonly int AnimIsSliding = Animator.StringToHash("IsSliding");
    private static readonly int AnimJump = Animator.StringToHash("Jump");

    private Vector2 lastMoveDir = Vector2.down; // по умолчанию смотрим "вниз", как в большинстве top-down игр

    // --- Публичное состояние (удобно для Animator и т.п.) ---
    public bool IsGrounded => isGrounded;
    public bool IsSprinting => sprintHeld && moveInput.sqrMagnitude > 0.01f;
    public bool IsSliding => isSliding;
    public float Height => height;
    public Vector2 MoveInput => moveInput;

    private Rigidbody2D rb;

    private Vector2 moveInput;
    private bool sprintHeld;
    private bool jumpPressed;

    private bool isGrounded = true;
    private bool isSliding;
    private float moveTimer;   // сколько секунд подряд удерживается ввод движения (сбрасывается при остановке)
    private float sprintTimer; // сколько секунд подряд удерживается Shift во время движения (сбрасывается при отпускании Shift или остановке)
    private float height;            // текущая "высота" над землёй
    private float verticalVelocity;  // вертикальная скорость прыжка

    private Vector3 visualBaseLocalPos;
    private Vector3 shadowBaseScale = Vector3.one;
    private float visualBaseAbsScaleX = 1f; // модуль исходного X-масштаба, чтобы флип не терял исходный размер

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        rb.gravityScale = 0f;
        rb.freezeRotation = true;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;

        if (visual != null)
        {
            visualBaseLocalPos = visual.localPosition;
            visualBaseAbsScaleX = Mathf.Abs(visual.localScale.x);
            if (visualBaseAbsScaleX < 0.0001f) visualBaseAbsScaleX = 1f;
        }
        else
        {
            Debug.LogWarning($"{name}: не назначен Visual — прыжок не будет виден на экране.", this);
        }

        if (shadow != null) shadowBaseScale = shadow.localScale;

        if (animator == null)
        {
            if (visual != null) animator = visual.GetComponentInChildren<Animator>(includeInactive: true);
            if (animator == null) animator = GetComponentInChildren<Animator>(includeInactive: true);
            if (animator == null) Debug.LogWarning($"{name}: Animator не найден — анимация обновляться не будет.", this);
        }
    }

    private void OnDisable()
    {
        // Если отключили в воздухе — вернуть столкновения обратно
        if (!isGrounded) SetIgnoreJumpables(false);
    }

    private void Update()
    {
        bool wasGrounded = isGrounded;

        ReadInput();
        HandleJump();
        UpdateFacing();
        UpdateVisual();
        UpdateAnimator(wasGrounded);
    }

    private void FixedUpdate()
    {
        Vector2 currentVelocity = GetVelocity();
        bool isBraking = moveInput.sqrMagnitude < 0.01f;

        // Таймер разгона с места: копится, пока игрок удерживает движение, и сбрасывается
        // при полной остановке — поэтому каждый новый старт с места снова идёт "от нуля".
        if (isBraking)
        {
            moveTimer = 0f;
            sprintTimer = 0f;
        }
        else
        {
            moveTimer += Time.fixedDeltaTime;
            // Таймер разгона спринта: копится, только пока зажат Shift, и сразу сбрасывается,
            // как только Shift отпустили — следующий спринт снова начнётся с плавного разгона.
            sprintTimer = sprintHeld ? sprintTimer + Time.fixedDeltaTime : 0f;
        }

        float rampT = accelerationTime > 0f ? Mathf.Clamp01(moveTimer / accelerationTime) : 1f;
        float rampFraction = accelerationCurve.Evaluate(rampT);

        // Потолок скорости — это не просто walkSpeed/sprintSpeed, а плавный переход между ними:
        // 0 секунд спринта = обычная скорость бега, sprintRampTime секунд = полная скорость спринта.
        float sprintT = sprintRampTime > 0f ? Mathf.Clamp01(sprintTimer / sprintRampTime) : 1f;
        float sprintFraction = sprintHeld ? sprintRampCurve.Evaluate(sprintT) : 0f;
        float maxSpeed = Mathf.Lerp(walkSpeed, sprintSpeed, sprintFraction);

        float targetSpeed = maxSpeed * rampFraction;
        Vector2 targetVelocity = moveInput * targetSpeed;

        float rate;
        if (isBraking)
        {
            // Чем выше текущая скорость в момент отпускания клавиш, тем медленнее
            // трение и тем длиннее скольжение. На обычной ходьбе эффекта почти нет,
            // после спринта персонаж заметно "едет" по инерции.
            float speedRatio = sprintSpeed > 0f ? currentVelocity.magnitude / sprintSpeed : 0f;
            float slideT = Mathf.InverseLerp(slideSpeedThreshold, 1f, speedRatio);
            rate = Mathf.Lerp(deceleration, slideDeceleration, slideT);
            isSliding = slideT > 0.01f && currentVelocity.sqrMagnitude > 0.01f;
        }
        else
        {
            rate = acceleration;
            isSliding = false;
        }

        if (!isGrounded) rate *= airControl;

        Vector2 newVelocity = Vector2.MoveTowards(currentVelocity, targetVelocity, rate * Time.fixedDeltaTime);
        SetVelocity(newVelocity);
    }

    // ------------------------------------------------------------------
    // Ввод
    // ------------------------------------------------------------------
    private void ReadInput()
    {
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb == null)
        {
            moveInput = Vector2.zero;
            sprintHeld = false;
            jumpPressed = false;
            return;
        }

        float x = (kb.dKey.isPressed || kb.rightArrowKey.isPressed ? 1f : 0f)
                - (kb.aKey.isPressed || kb.leftArrowKey.isPressed ? 1f : 0f);
        float y = (kb.wKey.isPressed || kb.upArrowKey.isPressed ? 1f : 0f)
                - (kb.sKey.isPressed || kb.downArrowKey.isPressed ? 1f : 0f);

        moveInput = new Vector2(x, y);
        sprintHeld = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
        jumpPressed = kb.spaceKey.wasPressedThisFrame;
#else
        moveInput = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
        sprintHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        jumpPressed = Input.GetKeyDown(KeyCode.Space);
#endif

        // Чтобы по диагонали не бегать быстрее
        if (moveInput.sqrMagnitude > 1f) moveInput.Normalize();
    }

    // ------------------------------------------------------------------
    // Прыжок
    // ------------------------------------------------------------------
    private void HandleJump()
    {
        float apex = Mathf.Max(0.05f, timeToApex);
        float gravity = 2f * jumpHeight / (apex * apex);

        if (isGrounded && jumpPressed)
        {
            verticalVelocity = gravity * apex; // = 2 * h / t
            isGrounded = false;
            SetIgnoreJumpables(true);
        }

        if (!isGrounded)
        {
            verticalVelocity -= gravity * Time.deltaTime;
            height += verticalVelocity * Time.deltaTime;

            if (height <= 0f)
            {
                height = 0f;
                verticalVelocity = 0f;
                isGrounded = true;
                SetIgnoreJumpables(false);
            }
        }
    }

    // ------------------------------------------------------------------
    // Отзеркаливание по горизонтали
    // ------------------------------------------------------------------
    private void UpdateFacing()
    {
        if (!flipByMoveDirection) return;
        if (Mathf.Abs(moveInput.x) <= flipDeadzone) return; // движемся строго по Y или стоим — не трогаем текущее направление

        Transform t = visual != null ? visual : transform;
        Vector3 s = t.localScale;
        s.x = visualBaseAbsScaleX * Mathf.Sign(moveInput.x);
        t.localScale = s;
    }

    private void UpdateVisual()
    {
        if (visual != null)
            visual.localPosition = visualBaseLocalPos + Vector3.up * height;

        if (shadow != null)
        {
            float t = jumpHeight > 0f ? Mathf.Clamp01(height / jumpHeight) : 0f;
            shadow.localScale = shadowBaseScale * Mathf.Lerp(1f, shadowMinScale, t);
        }
    }

    // ------------------------------------------------------------------
    // Анимация
    // ------------------------------------------------------------------
    private void UpdateAnimator(bool wasGrounded)
    {
        if (animator == null) return;

        bool isMoving = moveInput.sqrMagnitude > 0.01f;

        // Нормализуем текущую скорость тела относительно sprintSpeed,
        // чтобы 0..1 плавно отражало ходьбу/бег для Blend Tree.
        float normalizedSpeed = sprintSpeed > 0f
            ? Mathf.Clamp01(GetVelocity().magnitude / sprintSpeed)
            : (isMoving ? 1f : 0f);

        if (isMoving) lastMoveDir = moveInput.normalized;

        // animator.SetFloat(AnimSpeed, normalizedSpeed, animatorDampTime, Time.deltaTime);
        // animator.SetFloat(AnimMoveX, moveInput.x, animatorDampTime, Time.deltaTime);
        // animator.SetFloat(AnimMoveY, moveInput.y, animatorDampTime, Time.deltaTime);
        animator.SetFloat(AnimLastMoveX, lastMoveDir.x);
        animator.SetFloat(AnimLastMoveY, lastMoveDir.y);
        // animator.SetBool(AnimIsMoving, isMoving);

        // 1 — идём вниз (назад, лицом к камере), 0 — обычное движение.
        // Переходы в состояние GoBackwards в Guyder.controller висят на этом параметре.
        animator.SetFloat(AnimGoBack, (isMoving && moveInput.y < -backwardsThreshold) ? 1f : 0f);
        // animator.SetBool(AnimIsSprinting, IsSprinting);
        // animator.SetBool(AnimIsGrounded, isGrounded);
        // animator.SetBool(AnimIsSliding, isSliding);

        // Триггерим Jump в момент отрыва от земли (переход wasGrounded -> !isGrounded)
        if (wasGrounded && !isGrounded)
            animator.SetTrigger(AnimJump);
    }

    /// <summary>
    /// Включает/выключает столкновения игрока со слоями из jumpOverLayers.
    /// Это глобальная настройка физики для пары слоёв — для одного игрока это нормально.
    /// </summary>
    private void SetIgnoreJumpables(bool ignore)
    {
        if (jumpOverLayers.value == 0) return;

        int myLayer = gameObject.layer;
        for (int i = 0; i < 32; i++)
        {
            if ((jumpOverLayers.value & (1 << i)) != 0)
                Physics2D.IgnoreLayerCollision(myLayer, i, ignore);
        }
    }

    // ------------------------------------------------------------------
    // Совместимость: в Unity 6 velocity переименовали в linearVelocity
    // ------------------------------------------------------------------
    private Vector2 GetVelocity()
    {
#if UNITY_6000_0_OR_NEWER
        return rb.linearVelocity;
#else
        return rb.velocity;
#endif
    }

    private void SetVelocity(Vector2 v)
    {
#if UNITY_6000_0_OR_NEWER
        rb.linearVelocity = v;
#else
        rb.velocity = v;
#endif
    }
}
