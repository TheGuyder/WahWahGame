using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class DayNightShadowController : MonoBehaviour
{
    public static DayNightShadowController Instance { get; private set; }

    [Header("Время суток")]
    [Range(0f, 24f)]
    [SerializeField] private float currentHour = 10f;
    [Tooltip("Отключите, чтобы остановить время и проверить освещение в заданный Current Hour.")]
    [SerializeField] private bool advanceTime = true;
    [Range(0f, 24f)]
    [SerializeField] private float sunriseHour = 5f;
    [Range(0f, 24f)]
    [SerializeField] private float sunsetHour = 19f;
    [Range(0f, 24f)]
    [SerializeField] private float fullNightStartHour = 21f;
    [Range(0f, 24f)]
    [SerializeField] private float fullNightEndHour = 4f;
    [Min(1f)]
    [SerializeField] private float secondsPerGameDay = 600f;

    [Header("Профиль освещения и ночи")]
    [Tooltip("Цвет глобального света в течение суток. Горизонтальная ось: 0–24 часа.")]
    [SerializeField] private Gradient lightingColor = CreateDefaultLightingGradient();
    [Tooltip("Яркость глобального света в течение суток. Горизонтальная ось: 0–24 часа.")]
    [SerializeField] private AnimationCurve lightingIntensity = CreateDefaultLightingCurve();
    [Tooltip("Непрозрачность ночного слоя поверх сцены. Горизонтальная ось: 0–24 часа.")]
    [SerializeField] private AnimationCurve screenDarkness = CreateDefaultDarknessCurve();
    [Tooltip("Дополнительный множитель темноты глобального света ночью (меньше = темнее ночь).")]
    [Range(0.05f, 1f)]
    [SerializeField] private float nightAmbientLightMultiplier = 0.42f;
    [SerializeField] private Color nightOverlayColor = new Color(0.008f, 0.015f, 0.06f, 1f);
    [Tooltip("Плотность ночного затемнения экрана (0.88–0.96 даёт густую атмосферную ночь).")]
    [Range(0f, 0.98f)]
    [SerializeField] private float maximumNightOpacity = 0.93f;
    [Tooltip("Если не назначен, контроллер найдёт или создаст глобальный 2D-свет.")]
    [SerializeField] private Light2D globalLight;

    [Header("Авто-поиск объектов для теней")]
    [Tooltip("Добавлять тени ко всем подходящим SpriteRenderer (кроме фона/земли/UI), включая созданные во время игры.")]
    [SerializeField] private bool addShadowsToAllSprites = true;
    [Tooltip("Слои объектов, для которых НЕ нужно генерировать тени (5 = UI, 6 = фон bg).")]
    [SerializeField] private LayerMask ignoreShadowLayers = (1 << 5) | (1 << 6);
    [Tooltip("Минимальный sortingOrder спрайта, чтобы он мог отбрасывать тень (отсекает фон с sortingOrder = -1000).")]
    [SerializeField] private int minCasterSortingOrder = -500;
    [Tooltip("Максимальный размер спрайта в мировых единицах, чтобы не создавать тень для задника.")]
    [SerializeField] private float maxCasterWorldSize = 18f;
    [Min(0.1f)]
    [SerializeField] private float shadowScanInterval = 0.75f;

    [Header("Карта теней (RenderTexture — монотонная без наложений)")]
    [Tooltip("Order in Layer для слоя карты теней на земле (фон bg = -1000, поэтому -950 лежит ровно на траве под всеми объектами).")]
    [SerializeField] private int groundShadowSortingOrder = -950;
    [Tooltip("Пустое значение использует Default sorting layer.")]
    [SerializeField] private string shadowSortingLayer = "";
    [Tooltip("Разрешение карты теней относительно экрана (1 = полное качество, 0.75 = быстрее и мягче).")]
    [Range(0.35f, 1.5f)]
    [SerializeField] private float shadowMapResolutionScale = 1f;
    [Tooltip("Запас вокруг экрана в мировых единицах, чтобы длинные тени от деревьев за краем экрана не обрезались.")]
    [Range(1f, 12f)]
    [SerializeField] private float offscreenShadowMargin = 5f;

    [Header("Реалистичное вращение и форма теней")]
    [Tooltip("Азимут солнца на рассвете (в градусах, 95 = восток-юго-восток -> утренняя тень падает налево-вверх).")]
    [SerializeField] private float sunriseAzimuth = 98f;
    [Tooltip("Азимут солнца в полдень (180 = юг/снизу -> короткая тень падает аккуратно вверх).")]
    [SerializeField] private float noonAzimuth = 180f;
    [Tooltip("Азимут солнца на закате (262 = запад-юго-запад -> вечерняя тень падает направо-вверх).")]
    [SerializeField] private float sunsetAzimuth = 262f;
    [Tooltip("Перспективное сжатие по вертикали для top-down камеры (0.68 делает круговую траекторию естественной для вида сверху-сбоку).")]
    [Range(0.3f, 1f)]
    [SerializeField] private float topDownPerspectiveY = 0.68f;
    [Min(0f)]
    [SerializeField] private float noonShadowLength = 0.28f;
    [Min(0f)]
    [SerializeField] private float horizonShadowLength = 2.15f;
    [Min(0f)]
    [SerializeField] private float noonShadowWidth = 0.85f;
    [Min(0f)]
    [SerializeField] private float horizonShadowWidth = 1.05f;
    [Min(0.05f)]
    [SerializeField] private float shadowLengthCurve = 1.35f;
    [Tooltip("Дополнительный сдвиг тени от основания (0 = тень всегда прикреплена ровно к корням/ногам).")]
    [Min(0f)]
    [SerializeField] private float shadowOffsetPerLength = 0f;

    [Header("Динамическое размытие теней (Blur) по времени суток")]
    [Tooltip("Минимальное размытие в полдень, когда солнце высоко и тени максимально чёткие/резкие.")]
    [Range(0f, 4f)]
    [SerializeField] private float noonMinBlur = 0f;
    [Tooltip("Максимальное размытие на рассвете, закате и в сумерках, когда свет рассеянный, а тени длинные и мягкие.")]
    [Range(0f, 20f)]
    [SerializeField] private float horizonMaxBlur = 8f;
    [Tooltip("Размытие мягких лунных теней ночью.")]
    [Range(0f, 20f)]
    [SerializeField] private float nightMoonBlur = 9f;
    [Tooltip("Количество проходов гауссова размытия (2–3 дают очень мягкое естественное размытие).")]
    [Range(1, 4)]
    [SerializeField] private int blurIterations = 2;

    [Header("Цвет теней и плавный переход в ночь")]
    [SerializeField] private Color dayShadowColor = new Color(0.04f, 0.07f, 0.12f, 1f);
    [Range(0f, 1f)]
    [SerializeField] private float dayShadowOpacity = 0.42f;
    [Tooltip("Холодновато-глубокий оттенок длинных теней на закате/рассвете.")]
    [SerializeField] private Color twilightShadowColor = new Color(0.04f, 0.06f, 0.16f, 1f);
    [Tooltip("Ночной цвет мягких лунных теней.")]
    [SerializeField] private Color nightShadowColor = new Color(0.01f, 0.02f, 0.07f, 1f);
    [Tooltip("Непрозрачность лунных теней ночью (плавно переходит из вечерних теней).")]
    [Range(0f, 1f)]
    [SerializeField] private float nightShadowOpacity = 0.16f;
    [Min(0.1f)]
    [SerializeField] private float twilightHours = 1.5f;

    [Header("Шейдеры и материалы (находятся автоматически)")]
    [SerializeField] private Shader shadowMapShader;
    [SerializeField] private Shader shadowCompositeShader;
    [SerializeField] private Material shadowMaterial;
    [SerializeField] private Material nightOverlayTemplate;
    [HideInInspector] [SerializeField] private int shadowOrderOffset = -1;

    private Camera targetCamera;
    private SpriteRenderer overlayRenderer;
    private Sprite unitWhiteSprite;
    private Texture2D unitWhiteTexture;
    private Material overlayMaterial;

    // Ресурсы RenderTexture карты теней
    private RenderTexture shadowMaskRT;
    private RenderTexture shadowBlurTempRT;
    private Material shadowCompositeMaterial;
    private Material shadowCasterMaterial;
    private Sprite shadowMapSprite;
    private SpriteRenderer shadowGroundRenderer;
    private CommandBuffer shadowCommandBuffer;
    private MaterialPropertyBlock casterPropertyBlock;
    private Mesh blurQuad;

    private float shadowScanTimer;
    private float nightBlend;
    private float currentBlurRadius;
    private CampfireLight[] campfireLights = new CampfireLight[0];

    private const int MaxCampfireCutouts = 16;
    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int ShadowMapTexId = Shader.PropertyToID("_ShadowMapTex");
    private static readonly int ShadowColorId = Shader.PropertyToID("_ShadowColor");
    private static readonly int ShadowBlurDirectionId = Shader.PropertyToID("_ShadowBlurDirection");
    private static readonly int ShadowBlurSourceId = Shader.PropertyToID("_ShadowBlurSource");
    private static readonly int ShadowBlurTexelSizeId = Shader.PropertyToID("_ShadowBlurTexelSize");
    private static readonly int ShadowCaptureRectId = Shader.PropertyToID("_ShadowCaptureRect");
    private static readonly int ShadowObjectMatrixId = Shader.PropertyToID("_ShadowObjectMatrix");
    private static readonly int CampfireCountId = Shader.PropertyToID("_CampfireCount");
    private static readonly int CampfirePositionsId = Shader.PropertyToID("_CampfirePositions");
    private static readonly int CampfireRadiiId = Shader.PropertyToID("_CampfireRadii");

    private readonly Vector4[] campfirePositions = new Vector4[MaxCampfireCutouts];
    private readonly Vector4[] campfireRadii = new Vector4[MaxCampfireCutouts];

    public float CurrentHour => currentHour;
    public float SunriseHour => sunriseHour;
    public float SunsetHour => sunsetHour;
    public float NightBlend => nightBlend;
    public float CurrentBlurRadius => currentBlurRadius;
    public Color NightShadowColor => nightShadowColor;
    public float NightShadowOpacity => nightShadowOpacity;
    public Material ShadowMaterial => shadowCasterMaterial;
    public float NoonShadowLength => noonShadowLength;
    public float HorizonShadowLength => horizonShadowLength;
    public float NoonShadowWidth => noonShadowWidth;
    public float HorizonShadowWidth => horizonShadowWidth;
    public float ShadowLengthCurve => shadowLengthCurve;
    public float ShadowOffsetPerLength => shadowOffsetPerLength;
    public float TwilightHours => twilightHours;
    public string ShadowSortingLayer => shadowSortingLayer;
    public int ShadowOrderOffset => shadowOrderOffset;
    public Color DayShadowColor => dayShadowColor;
    public float DayShadowOpacity => dayShadowOpacity;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("В сцене найдено несколько контроллеров времени суток.", this);
            return;
        }

        Instance = this;
        EnsureModernDefaultsOnSceneData();
        ResolveCamera();
        ResolveGlobalLight();
        CreateSharedUnitSprite();
        SetupShadowMapSystem();
        CreateScreenOverlay();
        RefreshSceneShadows();
        UpdateLighting();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;

        if (overlayRenderer != null)
            Destroy(overlayRenderer.gameObject);
        if (shadowGroundRenderer != null)
            Destroy(shadowGroundRenderer.gameObject);
        if (shadowMapSprite != null)
            Destroy(shadowMapSprite);
        if (blurQuad != null)
            Destroy(blurQuad);
        if (unitWhiteSprite != null)
            Destroy(unitWhiteSprite);
        if (unitWhiteTexture != null)
            Destroy(unitWhiteTexture);
        if (overlayMaterial != null)
            Destroy(overlayMaterial);
        if (shadowCompositeMaterial != null)
            Destroy(shadowCompositeMaterial);
        if (shadowCasterMaterial != null)
            Destroy(shadowCasterMaterial);

        ReleaseShadowRenderTextures();

        if (shadowCommandBuffer != null)
        {
            shadowCommandBuffer.Release();
            shadowCommandBuffer = null;
        }

        DayNightShadow.ClearMeshCache();
    }

    /// <summary>
    /// Обновляет устаревшие сериализованные значения из старой сцены:
    /// делает ночь по-настоящему тёмной и привязывает вращающиеся тени ровно к корням/ногам.
    /// </summary>
    private void EnsureModernDefaultsOnSceneData()
    {
        // Делаем ночной фильтр глубоким и плотным
        if (maximumNightOpacity < 0.92f)
            maximumNightOpacity = 0.93f;

        if (nightOverlayColor.b > 0.12f || nightOverlayColor.g > 0.035f)
            nightOverlayColor = new Color(0.008f, 0.015f, 0.06f, 1f);

        // В старой версии shadowOffsetPerLength был равен 0.5, из-за чего при вращении вокруг дерева
        // длинная тень отрывалась бы от ствола. Сбрасываем в 0, чтобы основание стояло ровно у корней.
        if (Mathf.Approximately(shadowOffsetPerLength, 0.5f))
            shadowOffsetPerLength = 0f;

        if (noonShadowLength < 0.15f)
            noonShadowLength = 0.28f;

        if (noonShadowWidth < 0.7f)
            noonShadowWidth = 0.85f;
    }

    private void Update()
    {
        if (advanceTime)
            currentHour = Mathf.Repeat(currentHour + Time.deltaTime * 24f / Mathf.Max(1f, secondsPerGameDay), 24f);

        shadowScanTimer += Time.deltaTime;
        if (shadowScanTimer >= shadowScanInterval)
        {
            shadowScanTimer = 0f;
            campfireLights = FindObjectsOfType<CampfireLight>();
            if (addShadowsToAllSprites)
                RefreshSceneShadows();
        }

        UpdateLighting();
    }

    private void LateUpdate()
    {
        ResolveCamera();
        UpdateOverlaySize();
        RenderUnifiedShadowMap();
    }

    private void ResolveCamera()
    {
        if (targetCamera != null && targetCamera.isActiveAndEnabled)
            return;

        targetCamera = Camera.main;
        if (targetCamera == null)
            targetCamera = FindObjectOfType<Camera>();
    }

    private void CreateSharedUnitSprite()
    {
        unitWhiteTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        Color[] pixels = { Color.white, Color.white, Color.white, Color.white };
        unitWhiteTexture.SetPixels(pixels);
        unitWhiteTexture.Apply();

        unitWhiteSprite = Sprite.Create(
            unitWhiteTexture,
            new Rect(0f, 0f, 2f, 2f),
            new Vector2(0.5f, 0.5f),
            2f
        );
    }

    private void SetupShadowMapSystem()
    {
        // Загружаем заготовленные материалы из Resources/Shadows, чтобы шейдеры гарантированно попадали в билд игры!
        Material resCasterTemplate = Resources.Load<Material>("Shadows/ShadowMapResourcesMat");
        Material resCompositeTemplate = Resources.Load<Material>("Shadows/ShadowMapCompositeMat");

        if (resCasterTemplate != null && resCasterTemplate.shader != null)
            shadowMapShader = resCasterTemplate.shader;
        else if (shadowMapShader == null)
            shadowMapShader = Shader.Find("Shadows/ShadowMapResources");

        if (resCompositeTemplate != null && resCompositeTemplate.shader != null)
            shadowCompositeShader = resCompositeTemplate.shader;
        else if (shadowCompositeShader == null)
            shadowCompositeShader = Shader.Find("Shadows/ShadowMapGroundComposite");

        if (shadowMapShader == null || shadowCompositeShader == null)
        {
            Debug.LogWarning("Не найдены шейдеры карты теней (Shadows/ShadowMapResources или Shadows/ShadowMapGroundComposite).", this);
            return;
        }

        shadowCasterMaterial = resCasterTemplate != null
            ? new Material(resCasterTemplate)
            : new Material(shadowMapShader);
        shadowCasterMaterial.name = "Runtime Shadow Caster & Blur Mat";
        shadowCasterMaterial.hideFlags = HideFlags.HideAndDontSave;

        shadowCompositeMaterial = resCompositeTemplate != null
            ? new Material(resCompositeTemplate)
            : new Material(shadowCompositeShader);
        shadowCompositeMaterial.name = "Runtime Shadow Ground Composite Mat";
        shadowCompositeMaterial.hideFlags = HideFlags.HideAndDontSave;

        shadowCommandBuffer = new CommandBuffer { name = "2D Unified Soft Shadows" };
        casterPropertyBlock = new MaterialPropertyBlock();
        // Geometry already in clip space: independent of camera/URP matrices.
        blurQuad = new Mesh { name = "Shadow blur quad", hideFlags = HideFlags.HideAndDontSave };
        blurQuad.vertices = new[] { new Vector3(-1, -1, 0), new Vector3(1, -1, 0),
                                    new Vector3(-1, 1, 0), new Vector3(1, 1, 0) };
        blurQuad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0),
                              new Vector2(0, 1), new Vector2(1, 1) };
        blurQuad.triangles = new[] { 0, 2, 1, 2, 3, 1 };

        shadowMapSprite = Sprite.Create(
            unitWhiteTexture,
            new Rect(0f, 0f, 2f, 2f),
            new Vector2(0.5f, 0.5f),
            2f
        );

        // Создаём один общий рендерер на земле (между травой -1000 и всеми объектами)
        GameObject groundObj = new GameObject("Unified Ground Shadow Map");
        shadowGroundRenderer = groundObj.AddComponent<SpriteRenderer>();
        shadowGroundRenderer.sprite = shadowMapSprite;
        shadowGroundRenderer.sharedMaterial = shadowCompositeMaterial;
        ApplyShadowGroundSorting();
    }

    private void ApplyShadowGroundSorting()
    {
        if (shadowGroundRenderer == null)
            return;

        if (!string.IsNullOrEmpty(shadowSortingLayer) && SortingLayer.NameToID(shadowSortingLayer) != 0)
            shadowGroundRenderer.sortingLayerName = shadowSortingLayer;
        else
            shadowGroundRenderer.sortingLayerID = 0; // Default

        shadowGroundRenderer.sortingOrder = groundShadowSortingOrder;
    }

    private void EnsureShadowRenderTextures(int width, int height)
    {
        width = Mathf.Clamp(width, 64, 4096);
        height = Mathf.Clamp(height, 64, 4096);

        if (shadowMaskRT != null && shadowMaskRT.width == width && shadowMaskRT.height == height)
            return;

        ReleaseShadowRenderTextures();

        RenderTextureFormat fmt = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.R8)
            ? RenderTextureFormat.R8
            : RenderTextureFormat.ARGB32;

        shadowMaskRT = new RenderTexture(width, height, 0, fmt, RenderTextureReadWrite.Linear)
        {
            name = "ShadowMaskRT",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            useMipMap = false,
            autoGenerateMips = false
        };
        shadowMaskRT.Create();

        shadowBlurTempRT = new RenderTexture(width, height, 0, fmt, RenderTextureReadWrite.Linear)
        {
            name = "ShadowBlurTempRT",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            useMipMap = false,
            autoGenerateMips = false
        };
        shadowBlurTempRT.Create();
    }

    private void ReleaseShadowRenderTextures()
    {
        if (shadowMaskRT != null)
        {
            shadowMaskRT.Release();
            Destroy(shadowMaskRT);
            shadowMaskRT = null;
        }

        if (shadowBlurTempRT != null)
        {
            shadowBlurTempRT.Release();
            Destroy(shadowBlurTempRT);
            shadowBlurTempRT = null;
        }
    }

    /// <summary>
    /// Вычисляет реалистичное небесное положение Солнца (днём) и Луны (ночью),
    /// плавный переход через сумерки, прозрачность, цвет и физически правдоподобное размытие по времени суток.
    /// </summary>
    private void EvaluateCelestialShadowState(
        out Vector2 shadowDir,
        out float elevation01,
        out Color finalShadowColor,
        out float blurRadiusPixels)
    {
        float hour = Mathf.Repeat(currentHour, 24f);
        float dayLen = Mathf.Max(0.1f, sunsetHour - sunriseHour);
        float nightLen = Mathf.Max(0.1f, 24f - dayLen);

        bool isDayPhase = hour >= sunriseHour && hour <= sunsetHour;

        // Положение Солнца от рассвета (0) через полдень (0.5) к закату (1)
        float sunProgress = Mathf.Clamp01((hour - sunriseHour) / dayLen);
        float sunElevation = Mathf.Sin(sunProgress * Mathf.PI); // 0 на рассвете, 1 в пике дня, 0 на закате

        // Солнце проходит плавную дугу с востока через юг на запад -> тени реалистично вращаются вокруг объектов
        float sunAzimuthDeg = sunProgress < 0.5f
            ? Mathf.Lerp(sunriseAzimuth, noonAzimuth, sunProgress * 2f)
            : Mathf.Lerp(noonAzimuth, sunsetAzimuth, (sunProgress - 0.5f) * 2f);

        Vector2 sunShadowDir = AzimuthToShadowDirection(sunAzimuthDeg);

        // Положение Луны ночью от заката (0) через полночь (0.5) к рассвету (1)
        float hoursSinceSunset = Mathf.Repeat(hour - sunsetHour, 24f);
        float moonProgress = Mathf.Clamp01(hoursSinceSunset / nightLen);
        float moonElevation = Mathf.Sin(moonProgress * Mathf.PI) * 0.72f;

        // Continue through north, rather than jumping from sunset to the opposite horizon.
        float moonAzimuthDeg = Mathf.Lerp(sunsetAzimuth, sunriseAzimuth + 360f, moonProgress);
        Vector2 moonShadowDir = AzimuthToShadowDirection(moonAzimuthDeg);

        // Плавное растворение солнечных теней в сумерках и мягкий выход лунных теней ночью (без резких скачков угла!)
        float twilight = Mathf.Max(0.25f, twilightHours);
        float sunFadeIn = Smooth01((hour - (sunriseHour - twilight * 0.35f)) / twilight);
        float sunFadeOut = 1f - Smooth01((hour - (sunsetHour - twilight * 0.65f)) / twilight);
        float sunVisibility = isDayPhase || (hour >= sunriseHour - twilight && hour <= sunsetHour + twilight)
            ? Mathf.Clamp01(sunFadeIn * sunFadeOut)
            : 0f;

        float moonVisibility = Smooth01(nightBlend) * Mathf.Sin(moonProgress * Mathf.PI);

        float totalWeight = sunVisibility + moonVisibility;
        float moonShare = totalWeight > 0.0001f ? moonVisibility / totalWeight : 1f;
        float smoothShare = Smooth01(moonShare);

        shadowDir = Vector2.Lerp(sunShadowDir, moonShadowDir, smoothShare);
        if (shadowDir.sqrMagnitude < 0.0001f)
            shadowDir = Vector2.up;
        else
            shadowDir.Normalize();

        elevation01 = Mathf.Lerp(sunElevation, moonElevation, smoothShare);

        // Цвет и прозрачность тени
        float horizonFactor = 1f - sunElevation; // 0 в полдень, 1 у горизонта
        Color warmCoolDayColor = Color.Lerp(dayShadowColor, twilightShadowColor, Mathf.Pow(horizonFactor, 1.5f));

        float effectiveDayAlpha = dayShadowOpacity * sunVisibility * Mathf.Lerp(0.75f, 1f, sunElevation);
        float effectiveNightAlpha = nightShadowOpacity * moonVisibility;

        float combinedAlpha = Mathf.Max(effectiveDayAlpha, effectiveNightAlpha);
        Color rgb = Color.Lerp(warmCoolDayColor, nightShadowColor, Smooth01(nightBlend));
        finalShadowColor = new Color(rgb.r, rgb.g, rgb.b, combinedAlpha);

        // Реалистичное размытие (Blur) по времени суток:
        // - В разгар дня (sunElevation -> 1): минимальный blur (noonMinBlur) -> тени чёткие и собранные.
        // - На рассвете и закате (sunElevation -> 0): длинные тени мягко размываются (horizonMaxBlur).
        // - В сумерках и ночью: максимальная мягкость и атмосферное рассеивание (nightMoonBlur).
        float dayBlur = Mathf.Lerp(noonMinBlur, horizonMaxBlur, Mathf.Pow(horizonFactor, 1.55f));
        blurRadiusPixels = Mathf.Lerp(dayBlur, nightMoonBlur, Smooth01(nightBlend));
    }

    private Vector2 AzimuthToShadowDirection(float sunAzimuthDeg)
    {
        // Азимут светила: 0 = север (вверх), 90 = восток (справа), 180 = юг (снизу), 270 = запад (слева).
        // Тень падает в сторону, противоположную светилу!
        float rad = sunAzimuthDeg * Mathf.Deg2Rad;
        Vector2 sunDir = new Vector2(Mathf.Sin(rad), Mathf.Cos(rad));
        Vector2 rawShadowDir = -sunDir;

        // Учитываем наклон top-down камеры по оси Y
        rawShadowDir.y *= topDownPerspectiveY;
        return rawShadowDir.sqrMagnitude > 0.0001f ? rawShadowDir.normalized : Vector2.up;
    }

    private void RenderUnifiedShadowMap()
    {
        if (targetCamera == null || !targetCamera.orthographic ||
            shadowCasterMaterial == null || shadowCompositeMaterial == null ||
            shadowGroundRenderer == null || shadowCommandBuffer == null)
        {
            return;
        }

        ApplyShadowGroundSorting();

        EvaluateCelestialShadowState(
            out Vector2 shadowDir,
            out float elevation01,
            out Color shadowColor,
            out float blurRadius
        );
        currentBlurRadius = blurRadius;

        if (shadowColor.a <= 0.002f)
        {
            shadowGroundRenderer.enabled = false;
            return;
        }

        // Захватываем область с запасом вокруг камеры (offscreenShadowMargin),
        // чтобы высокие деревья сразу за границей экрана отбрасывали свои длинные тени внутрь кадра без обрезки!
        float camHalfH = targetCamera.orthographicSize;
        float camHalfW = camHalfH * targetCamera.aspect;

        float captureHalfH = camHalfH + offscreenShadowMargin;
        float captureHalfW = camHalfW + offscreenShadowMargin;

        Vector3 camPos = targetCamera.transform.position;
        Rect captureBounds = new Rect(
            camPos.x - captureHalfW,
            camPos.y - captureHalfH,
            captureHalfW * 2f,
            captureHalfH * 2f
        );

        float expandRatio = captureHalfH / Mathf.Max(0.01f, camHalfH);
        int rtWidth = Mathf.RoundToInt(targetCamera.pixelWidth * shadowMapResolutionScale * Mathf.Min(expandRatio, 1.75f));
        int rtHeight = Mathf.RoundToInt(targetCamera.pixelHeight * shadowMapResolutionScale * Mathf.Min(expandRatio, 1.75f));
        EnsureShadowRenderTextures(rtWidth, rtHeight);
        // EnsureShadowRenderTextures caps the dimensions on large displays.
        rtWidth = shadowMaskRT.width;
        rtHeight = shadowMaskRT.height;

        IReadOnlyList<DayNightShadow> shadows = DayNightShadow.AllActive;
        int renderedCount = 0;
        for (int i = 0; i < shadows.Count; i++)
        {
            DayNightShadow s = shadows[i];
            if (s == null)
                continue;

            s.UpdateShadowProjection(this, shadowDir, elevation01, captureBounds);
            if (s.IsReadyToRender)
                renderedCount++;
        }

        if (renderedCount == 0)
        {
            shadowGroundRenderer.enabled = false;
            return;
        }

        // The mask shader maps world XY to clip space explicitly. URP does not support
        // CommandBuffer.SetViewProjectionMatrices; relying on it can produce an empty or misplaced mask.
        shadowCommandBuffer.Clear();

        // Шаг 1: Рендерим все силуэты теней в единую маску с BlendOp Max (пересечения теней 100% монотонные!)
        shadowCommandBuffer.SetRenderTarget(shadowMaskRT);
        shadowCommandBuffer.ClearRenderTarget(false, true, Color.clear);
        shadowCommandBuffer.SetGlobalVector(ShadowCaptureRectId,
            new Vector4(captureBounds.xMin, captureBounds.yMin, captureBounds.width, captureBounds.height));

        for (int i = 0; i < shadows.Count; i++)
        {
            DayNightShadow s = shadows[i];
            if (s == null || !s.IsReadyToRender)
                continue;

            Sprite spr = s.CurrentSprite;
            if (spr == null || spr.texture == null)
                continue;

            Mesh mesh = DayNightShadow.GetOrCreateSpriteMesh(spr);
            if (mesh == null)
                continue;

            casterPropertyBlock.Clear();
            casterPropertyBlock.SetTexture(MainTexId, spr.texture);
            casterPropertyBlock.SetMatrix(ShadowObjectMatrixId, s.ShadowMatrix);
            shadowCommandBuffer.DrawMesh(mesh, s.ShadowMatrix, shadowCasterMaterial, 0, 0, casterPropertyBlock);
        }

        // Шаг 2: Сепарабельное гауссово размытие (по горизонтали и по вертикали прямо в GPU CommandBuffer!)
        if (blurRadius > 0.03f && blurIterations > 0)
        {
            // Radius is specified in screen pixels; the RT includes an offscreen margin.
            float baseStep = blurRadius * rtHeight / Mathf.Max(1f, targetCamera.pixelHeight * (captureHalfH / camHalfH));
            shadowCommandBuffer.SetGlobalVector(ShadowBlurTexelSizeId,
                new Vector4(1f / rtWidth, 1f / rtHeight, rtWidth, rtHeight));

            for (int iter = 0; iter < blurIterations; iter++)
            {
                float iterRadius = baseStep * (1f + iter * 0.55f);

                // Горизонтальный проход: shadowMaskRT -> shadowBlurTempRT
                shadowCommandBuffer.SetGlobalVector(ShadowBlurDirectionId, new Vector4(iterRadius, 0f, 0f, 0f));
                shadowCommandBuffer.SetGlobalTexture(ShadowBlurSourceId, shadowMaskRT);
                shadowCommandBuffer.SetRenderTarget(shadowBlurTempRT);
                shadowCommandBuffer.DrawMesh(blurQuad, Matrix4x4.identity, shadowCasterMaterial, 0, 1);

                // Вертикальный проход: shadowBlurTempRT -> shadowMaskRT
                shadowCommandBuffer.SetGlobalVector(ShadowBlurDirectionId, new Vector4(0f, iterRadius, 0f, 0f));
                shadowCommandBuffer.SetGlobalTexture(ShadowBlurSourceId, shadowBlurTempRT);
                shadowCommandBuffer.SetRenderTarget(shadowMaskRT);
                shadowCommandBuffer.DrawMesh(blurQuad, Matrix4x4.identity, shadowCasterMaterial, 0, 1);
            }
        }

        Graphics.ExecuteCommandBuffer(shadowCommandBuffer);

        // Шаг 3: Кладём размытую карту теней одним общим слоем на землю под всеми объектами
        Transform groundTf = shadowGroundRenderer.transform;
        groundTf.position = new Vector3(camPos.x, camPos.y, 0f);
        groundTf.rotation = Quaternion.identity;
        groundTf.localScale = new Vector3(captureHalfW * 2f, captureHalfH * 2f, 1f);

        shadowCompositeMaterial.SetTexture(ShadowMapTexId, shadowMaskRT);
        shadowCompositeMaterial.SetColor(ShadowColorId, shadowColor);
        ApplyCampfireCutoutsToMaterial(shadowCompositeMaterial);

        shadowGroundRenderer.enabled = true;
    }

    /// <summary>
    /// Отсекает фон bg, UI, слой карты теней и ночной оверлей от генерации теней.
    /// </summary>
    public static bool ShouldSkipRenderer(SpriteRenderer sr)
    {
        if (sr == null)
            return true;

        string objName = sr.gameObject.name;
        if (objName == "Generated Shadow" ||
            objName == "Day Night Screen Overlay" ||
            objName == "Unified Ground Shadow Map")
        {
            return true;
        }

        if (objName == "bg" || objName.StartsWith("bg "))
            return true;

        if (Instance != null)
        {
            if (sr == Instance.overlayRenderer || sr == Instance.shadowGroundRenderer)
                return true;

            if (((1 << sr.gameObject.layer) & Instance.ignoreShadowLayers.value) != 0)
                return true;

            if (sr.sortingOrder <= Instance.minCasterSortingOrder)
                return true;

            if (sr.sprite != null)
            {
                Bounds b = sr.bounds;
                if (b.size.x > Instance.maxCasterWorldSize || b.size.y > Instance.maxCasterWorldSize)
                    return true;
            }
        }
        else
        {
            if (sr.gameObject.layer == 5 || sr.gameObject.layer == 6)
                return true;
            if (sr.sortingOrder <= -500)
                return true;
            if (sr.sprite != null)
            {
                Bounds b = sr.bounds;
                if (b.size.x > 18f || b.size.y > 18f)
                    return true;
            }
        }

        return false;
    }

    private void ResolveGlobalLight()
    {
        if (globalLight != null && globalLight.lightType == Light2D.LightType.Global)
            return;

        Light2D[] sceneLights = FindObjectsOfType<Light2D>();
        foreach (Light2D sceneLight in sceneLights)
        {
            if (sceneLight.lightType == Light2D.LightType.Global)
            {
                globalLight = sceneLight;
                return;
            }
        }

        GameObject lightObject = new GameObject("Day Night Global Light");
        globalLight = lightObject.AddComponent<Light2D>();
        globalLight.lightType = Light2D.LightType.Global;
    }

    private void RefreshSceneShadows()
    {
        campfireLights = FindObjectsOfType<CampfireLight>();
        SpriteRenderer[] renderers = FindObjectsOfType<SpriteRenderer>();
        foreach (SpriteRenderer spriteRenderer in renderers)
        {
            if (!spriteRenderer.enabled || spriteRenderer.sprite == null)
                continue;

            if (ShouldSkipRenderer(spriteRenderer))
            {
                DayNightShadow existingBgShadow = spriteRenderer.GetComponent<DayNightShadow>();
                if (existingBgShadow != null && existingBgShadow.enabled)
                    existingBgShadow.enabled = false;
                continue;
            }

            if (spriteRenderer.GetComponentInParent<DayNightShadow>() != null)
                continue;
            if (spriteRenderer.GetComponent<DayNightShadow>() == null)
                spriteRenderer.gameObject.AddComponent<DayNightShadow>();
        }
    }

    private void CreateScreenOverlay()
    {
        if (targetCamera == null || !targetCamera.orthographic)
        {
            Debug.LogWarning("Для ночного затемнения нужна ортографическая камера.", this);
            return;
        }

        if (nightOverlayTemplate == null)
            nightOverlayTemplate = Resources.Load<Material>("NightOverlay");

        Shader spriteShader = nightOverlayTemplate != null
            ? nightOverlayTemplate.shader
            : Shader.Find("WahWah/2D Night Overlay With Campfire Cutouts");
        if (spriteShader == null)
        {
            Debug.LogWarning("Не найден материал или шейдер ночного затемнения.", this);
            return;
        }

        overlayMaterial = nightOverlayTemplate != null
            ? new Material(nightOverlayTemplate)
            : new Material(spriteShader);

        // В Resources/NightOverlay.mat по умолчанию стоял _Color.a = 0.52, который в шейдере умножался на alpha рендерера,
        // из-за чего ночь урезалась почти вдвое по темноте! Ставим базовый цвет материала в (1,1,1,1),
        // чтобы управлять цветом и плотностью ночи напрямую через nightOverlayColor и maximumNightOpacity.
        overlayMaterial.color = Color.white;

        GameObject overlayObject = new GameObject("Day Night Screen Overlay");
        overlayObject.transform.SetParent(targetCamera.transform, false);

        overlayRenderer = overlayObject.AddComponent<SpriteRenderer>();
        overlayRenderer.sprite = unitWhiteSprite;
        overlayRenderer.sharedMaterial = overlayMaterial;
        overlayRenderer.sortingLayerName = GetTopSortingLayerName();
        overlayRenderer.sortingOrder = short.MaxValue;
        UpdateOverlaySize();
    }

    private void ApplyCampfireCutoutsToMaterial(Material mat)
    {
        if (mat == null)
            return;

        int count = 0;
        for (int i = 0; i < MaxCampfireCutouts; i++)
        {
            campfirePositions[i] = Vector4.zero;
            campfireRadii[i] = Vector4.zero;
        }

        foreach (CampfireLight campfire in campfireLights)
        {
            if (count >= MaxCampfireCutouts)
                break;
            if (campfire == null || !campfire.isActiveAndEnabled)
                continue;

            float radius = Mathf.Max(0.1f, campfire.LightRadius);
            Vector3 position = campfire.LightWorldPosition;
            campfirePositions[count] = new Vector4(position.x, position.y, position.z, 1f);
            campfireRadii[count] = new Vector4(radius * 0.65f, radius * 1.35f, 0f, 0f);
            count++;
        }

        mat.SetInt(CampfireCountId, count);
        mat.SetVectorArray(CampfirePositionsId, campfirePositions);
        mat.SetVectorArray(CampfireRadiiId, campfireRadii);
    }

    private string GetTopSortingLayerName()
    {
        SortingLayer[] layers = SortingLayer.layers;
        return layers.Length > 0 ? layers[layers.Length - 1].name : "Default";
    }

    private void UpdateOverlaySize()
    {
        if (targetCamera == null || overlayRenderer == null)
            return;

        Transform overlayTransform = overlayRenderer.transform;
        overlayTransform.localPosition = new Vector3(
            0f,
            0f,
            targetCamera.nearClipPlane + 0.05f
        );
        overlayTransform.localRotation = Quaternion.identity;
        overlayTransform.localScale = new Vector3(
            targetCamera.orthographicSize * 2f * targetCamera.aspect + 0.5f,
            targetCamera.orthographicSize * 2f + 0.5f,
            1f
        );
    }

    private void UpdateLighting()
    {
        float hour = Mathf.Repeat(currentHour, 24f);
        float timeOfDay = hour / 24f;
        nightBlend = EvaluateNightBlend(hour);

        if (globalLight != null)
        {
            // Приглушаем и охлаждаем глобальный 2D-свет ночью, чтобы ночь была глубокой и тёмной, а костры — контрастными
            Color baseLightColor = lightingColor.Evaluate(timeOfDay);
            Color deepNightTint = new Color(0.26f, 0.36f, 0.66f, 1f);
            globalLight.color = Color.Lerp(baseLightColor, baseLightColor * deepNightTint, nightBlend);

            float rawIntensity = Mathf.Max(0f, lightingIntensity.Evaluate(timeOfDay));
            float nightFactor = Mathf.Lerp(1f, nightAmbientLightMultiplier, nightBlend);
            globalLight.intensity = rawIntensity * nightFactor;
        }

        if (overlayRenderer != null)
        {
            float curveDarkness = Mathf.Clamp01(screenDarkness.Evaluate(timeOfDay));
            float finalDarkness = Mathf.Max(curveDarkness, nightBlend * 0.96f) * maximumNightOpacity;

            // A light atmospheric wash also tints unlit sprites; Light2D only affects lit materials.
            float dawnWarmth = Smooth01((hour - 4.5f) / 0.75f) * (1f - Smooth01((hour - 6.5f) / 2f));
            float eveningWarmth = Smooth01((hour - 15f) / 2f) * (1f - Smooth01((hour - 19f) / 1.5f));
            float warmth = Mathf.Max(dawnWarmth, eveningWarmth) * (1f - nightBlend);
            float warmAlpha = warmth * 0.12f;
            Color overlay = Color.Lerp(new Color(1f, 0.54f, 0.18f, 1f), nightOverlayColor,
                finalDarkness / Mathf.Max(0.0001f, finalDarkness + warmAlpha));
            overlay.a = Mathf.Clamp01(finalDarkness + warmAlpha * (1f - finalDarkness));
            overlayRenderer.color = overlay;
            overlayRenderer.enabled = overlay.a > 0.001f;
            ApplyCampfireCutoutsToMaterial(overlayMaterial);
        }
    }

    private float EvaluateNightBlend(float hour)
    {
        float duskDuration = Mathf.Max(0.01f, Mathf.Repeat(fullNightStartHour - sunsetHour, 24f));
        float dawnDuration = Mathf.Max(0.01f, Mathf.Repeat(sunriseHour - fullNightEndHour, 24f));

        if (hour >= sunsetHour && hour < fullNightStartHour)
            return Smooth01((hour - sunsetHour) / duskDuration);

        if (hour >= fullNightStartHour || hour < fullNightEndHour)
            return 1f;

        if (hour >= fullNightEndHour && hour < sunriseHour)
            return 1f - Smooth01((hour - fullNightEndHour) / dawnDuration);

        return 0f;
    }

    private static float Smooth01(float value)
    {
        return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(value));
    }

    private static Gradient CreateDefaultLightingGradient()
    {
        Gradient gradient = new Gradient();
        gradient.SetKeys(new[]
        {
            new GradientColorKey(new Color(0.30f, 0.38f, 0.72f), 0f),
            new GradientColorKey(new Color(0.46f, 0.40f, 0.72f), 4f / 24f),
            new GradientColorKey(new Color(1f, 0.57f, 0.28f), 5.5f / 24f),
            new GradientColorKey(new Color(1f, 0.91f, 0.75f), 8f / 24f),
            new GradientColorKey(new Color(1f, 0.98f, 0.92f), 12.5f / 24f),
            new GradientColorKey(new Color(1f, 0.84f, 0.59f), 16f / 24f),
            new GradientColorKey(new Color(1f, 0.53f, 0.22f), 18.5f / 24f),
            new GradientColorKey(new Color(0.30f, 0.38f, 0.72f), 21f / 24f)
        }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        return gradient;
    }

    private static AnimationCurve CreateDefaultLightingCurve()
    {
        return new AnimationCurve(
            new Keyframe(0f, 0.24f), new Keyframe(4f / 24f, 0.24f),
            new Keyframe(5f / 24f, 0.45f), new Keyframe(7f / 24f, 0.9f),
            new Keyframe(10f / 24f, 1.05f), new Keyframe(12.5f / 24f, 1.15f),
            new Keyframe(15f / 24f, 1.05f), new Keyframe(17f / 24f, 0.85f),
            new Keyframe(19f / 24f, 0.5f), new Keyframe(21f / 24f, 0.24f),
            new Keyframe(1f, 0.24f));
    }

    private static AnimationCurve CreateDefaultDarknessCurve()
    {
        return new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(4f / 24f, 1f),
            new Keyframe(5f / 24f, 0.55f), new Keyframe(6f / 24f, 0.28f),
            new Keyframe(7f / 24f, 0.08f), new Keyframe(8f / 24f, 0f),
            new Keyframe(16f / 24f, 0f), new Keyframe(18f / 24f, 0.08f),
            new Keyframe(19f / 24f, 0.32f), new Keyframe(20f / 24f, 0.7f),
            new Keyframe(21f / 24f, 1f), new Keyframe(1f, 1f));
    }

    // Можно вызывать из другого скрипта, например SetTime(8f).
    public void SetTime(float hour)
    {
        currentHour = Mathf.Repeat(hour, 24f);
        UpdateLighting();
    }
}
