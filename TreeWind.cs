using System.Collections;
using UnityEngine;

/// <summary>
/// Вешается на объект с SpriteRenderer, у которого материал Custom/SpriteWind.
/// Передаёт шейдеру границы спрайта и индивидуальные параметры дерева.
///
/// Оптимизация: если onlySwayWhenFullyVisible включён, раскачивание
/// включается только когда дерево ПОЛНОСТЬЮ в кадре камеры, и плавно
/// выключается, когда дерево частично или полностью уходит за край экрана.
/// Пока дерево вообще не видно рендереру — никакой код не выполняется:
/// используются штатные колбэки Unity OnBecameVisible/OnBecameInvisible,
/// которые сами по себе почти бесплатны (Unity и так уже проверяет это
/// каждый кадр для culling, мы просто подписываемся на результат).
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(SpriteRenderer))]
public class TreeWind : MonoBehaviour
{
    [Header("Ветер")]
    [Tooltip("Множитель силы ветра для этого дерева")]
    [Range(0f, 3f)] public float strengthMultiplier = 1f;

    [Tooltip("Сдвиг фазы, чтобы деревья качались несинхронно")]
    public float phaseOffset;

    [Header("Оптимизация видимости")]
    [Tooltip("Раскачивать только когда дерево полностью в кадре камеры")]
    public bool onlySwayWhenFullyVisible = true;

    [Tooltip("Камера для проверки. Если не задано — Camera.main")]
    public Camera targetCamera;

    [Tooltip("Запас от края экрана (в долях viewport), чтобы не мигало ровно на границе")]
    [Range(0f, 0.2f)] public float viewportMargin = 0.02f;

    [Tooltip("Как часто (сек) проверять полную видимость, пока дерево хоть немного в кадре")]
    [Range(0.05f, 1f)] public float checkInterval = 0.2f;

    [Tooltip("Время плавного включения/выключения раскачивания, сек")]
    [Range(0f, 2f)] public float blendTime = 0.4f;

    static readonly int LocalRectId = Shader.PropertyToID("_LocalRect");
    static readonly int UVRectId = Shader.PropertyToID("_UVRect");
    static readonly int PhaseId = Shader.PropertyToID("_PhaseOffset");
    static readonly int StrengthId = Shader.PropertyToID("_StrengthMul");

    SpriteRenderer sr;
    MaterialPropertyBlock mpb;

    // Границы спрайта без padding — то, что реально видно глазом,
    // используется для проверки "полностью в кадре".
    Vector2 spriteMin, spriteMax;

    Coroutine visibilityRoutine;
    float currentFactor = 1f; // текущий множитель раскачивания (0..1), плавно меняется

    void Reset()
    {
        phaseOffset = Random.Range(0f, 100f);
    }

    void OnEnable()
    {
        Apply();
        // Если сейчас не видно совсем — сразу стоим неподвижно и ждём OnBecameVisible.
        // Если видно — запускаем проверку "полностью ли в кадре".
        if (Application.isPlaying && onlySwayWhenFullyVisible)
        {
            currentFactor = sr.isVisible ? currentFactor : 0f;
            PushStrength(currentFactor);
            if (sr.isVisible) StartVisibilityLoop();
        }
    }

    void OnDisable()
    {
        StopVisibilityLoop();
    }

    void OnValidate() => Apply();

    // Вызывается Unity автоматически, когда рендерер входит в зону видимости
    // хотя бы одной камеры. Почти бесплатно — это часть штатного culling.
    void OnBecameVisible()
    {
        if (!Application.isPlaying || !onlySwayWhenFullyVisible) return;
        StartVisibilityLoop();
    }

    // Вызывается, когда рендерер полностью пропадает из вида всех камер.
    void OnBecameInvisible()
    {
        StopVisibilityLoop();
        currentFactor = 0f;
        PushStrength(0f);
    }

    void StartVisibilityLoop()
    {
        if (visibilityRoutine == null)
            visibilityRoutine = StartCoroutine(VisibilityLoop());
    }

    void StopVisibilityLoop()
    {
        if (visibilityRoutine != null)
        {
            StopCoroutine(visibilityRoutine);
            visibilityRoutine = null;
        }
    }

    IEnumerator VisibilityLoop()
    {
        var wait = new WaitForSeconds(checkInterval);
        while (true)
        {
            float target = IsFullyInView() ? 1f : 0f;
            yield return StartCoroutine(BlendTo(target));
            yield return wait;
        }
    }

    IEnumerator BlendTo(float target)
    {
        if (blendTime <= 0f)
        {
            currentFactor = target;
            PushStrength(currentFactor);
            yield break;
        }

        while (!Mathf.Approximately(currentFactor, target))
        {
            currentFactor = Mathf.MoveTowards(currentFactor, target, Time.deltaTime / blendTime);
            PushStrength(currentFactor);
            yield return null;
        }
    }

    bool IsFullyInView()
    {
        Camera cam = targetCamera != null ? targetCamera : Camera.main;
        if (cam == null) return true; // нет камеры для проверки — не блокируем анимацию

        Vector2 c = (spriteMin + spriteMax) * 0.5f;
        Vector2 e = (spriteMax - spriteMin) * 0.5f;

        Vector3 p0 = transform.TransformPoint(new Vector3(c.x - e.x, c.y - e.y, 0f));
        Vector3 p1 = transform.TransformPoint(new Vector3(c.x + e.x, c.y - e.y, 0f));
        Vector3 p2 = transform.TransformPoint(new Vector3(c.x - e.x, c.y + e.y, 0f));
        Vector3 p3 = transform.TransformPoint(new Vector3(c.x + e.x, c.y + e.y, 0f));

        return InViewport(cam, p0) && InViewport(cam, p1) && InViewport(cam, p2) && InViewport(cam, p3);
    }

    bool InViewport(Camera cam, Vector3 worldPos)
    {
        Vector3 vp = cam.WorldToViewportPoint(worldPos);
        if (vp.z < 0f) return false; // за спиной камеры
        return vp.x >= viewportMargin && vp.x <= 1f - viewportMargin
            && vp.y >= viewportMargin && vp.y <= 1f - viewportMargin;
    }

    void PushStrength(float factor)
    {
        if (sr == null || mpb == null) return;
        sr.GetPropertyBlock(mpb);
        mpb.SetFloat(StrengthId, strengthMultiplier * factor);
        sr.SetPropertyBlock(mpb);
    }

    /// <summary>Вызови, если меняешь спрайт из кода.</summary>
    public void Apply()
    {
        if (sr == null) sr = GetComponent<SpriteRenderer>();
        if (sr.sprite == null) return;
        if (mpb == null) mpb = new MaterialPropertyBlock();

        Sprite s = sr.sprite;
        Vector2[] verts = s.vertices;
        Vector2[] uvs = s.uv;

        Vector2 vMin = verts[0], vMax = verts[0];
        Vector2 uMin = uvs[0], uMax = uvs[0];
        for (int i = 1; i < verts.Length; i++)
        {
            vMin = Vector2.Min(vMin, verts[i]);
            vMax = Vector2.Max(vMax, verts[i]);
            uMin = Vector2.Min(uMin, uvs[i]);
            uMax = Vector2.Max(uMax, uvs[i]);
        }
        spriteMin = vMin;
        spriteMax = vMax;

        sr.GetPropertyBlock(mpb);
        mpb.SetVector(LocalRectId, new Vector4(vMin.x, vMin.y, vMax.x - vMin.x, vMax.y - vMin.y));
        mpb.SetVector(UVRectId, new Vector4(uMin.x, uMin.y, uMax.x, uMax.y));
        mpb.SetFloat(PhaseId, phaseOffset);

        // Если проверка видимости выключена (или мы в редакторе не в Play Mode) —
        // раскачиваем как обычно, без учёта видимости.
        float startFactor = onlySwayWhenFullyVisible && Application.isPlaying ? currentFactor : 1f;
        mpb.SetFloat(StrengthId, strengthMultiplier * startFactor);
        sr.SetPropertyBlock(mpb);

        ExpandBoundsForShaderDeformation(vMin, vMax);
    }

    /// <summary>
    /// Шейдер сдвигает вершины/пиксели на GPU (padding + раскачивание ветром),
    /// но Unity по умолчанию считает границы объекта (для frustum culling)
    /// по исходному, недеформированному спрайту. Из-за этого дерево может
    /// резко пропадать или странно обрезаться у края экрана камеры.
    /// Явно расширяем localBounds, чтобы это учесть.
    /// </summary>
    void ExpandBoundsForShaderDeformation(Vector2 vMin, Vector2 vMax)
    {
        Material mat = sr.sharedMaterial;
        if (mat == null) return;

        float width = vMax.x - vMin.x;
        float height = vMax.y - vMin.y;

        float pad = mat.HasProperty("_Pad") ? mat.GetFloat("_Pad") : 0f;
        float windStrength = mat.HasProperty("_WindStrength") ? mat.GetFloat("_WindStrength") : 0f;
        float lean = mat.HasProperty("_Lean") ? Mathf.Abs(mat.GetFloat("_Lean")) : 0f;
        float flutter = mat.HasProperty("_Flutter") ? mat.GetFloat("_Flutter") : 0f;

        // Максимально возможный горизонтальный сдвиг картинки в долях ширины
        float maxSway = pad + windStrength * strengthMultiplier + lean + flutter;
        float extraX = width * maxSway * 1.2f; // небольшой запас

        Bounds b = new Bounds(
            new Vector3(vMin.x + width * 0.5f, vMin.y + height * 0.5f, 0f),
            new Vector3(width + extraX * 2f, height, 0.01f));

        sr.localBounds = b;
    }
}
