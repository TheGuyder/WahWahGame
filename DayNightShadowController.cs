using UnityEngine;
using UnityEngine.Rendering.Universal;

public class DayNightShadowController : MonoBehaviour
{
    public static DayNightShadowController Instance { get; private set; }

    [Header("Время")]
    [Range(0f, 24f)]
    [SerializeField] private float currentHour = 12f;
    [Range(0f, 24f)]
    [SerializeField] private float sunriseHour = 6f;
    [Range(0f, 24f)]
    [SerializeField] private float sunsetHour = 18f;
    [Range(0f, 24f)]
    [SerializeField] private float fullNightStartHour = 20f;
    [Range(0f, 24f)]
    [SerializeField] private float fullNightEndHour = 4f;
    [Min(1f)]
    [SerializeField] private float secondsPerGameDay = 600f;

    [Header("Профиль освещения")]
    [Tooltip("Цвет глобального света в течение суток. Горизонтальная ось: 0–24 часа.")]
    [SerializeField] private Gradient lightingColor = CreateDefaultLightingGradient();
    [Tooltip("Яркость глобального света в течение суток. Горизонтальная ось: 0–24 часа.")]
    [SerializeField] private AnimationCurve lightingIntensity = CreateDefaultLightingCurve();
    [Tooltip("Непрозрачность синего слоя поверх сцены. Горизонтальная ось: 0–24 часа.")]
    [SerializeField] private AnimationCurve screenDarkness = CreateDefaultDarknessCurve();
    [SerializeField] private Color nightOverlayColor = new Color(0.025f, 0.045f, 0.13f, 1f);
    [Range(0f, 0.9f)]
    [SerializeField] private float maximumNightOpacity = 0.52f;
    [Tooltip("Если не назначен, контроллер найдёт или создаст глобальный 2D-свет.")]
    [SerializeField] private Light2D globalLight;

    [Header("Тени для спрайтов")]
    [Tooltip("Добавлять тени ко всем подходящим SpriteRenderer (кроме фона/земли/UI), включая появившиеся во время игры.")]
    [SerializeField] private bool addShadowsToAllSprites = true;
    [Tooltip("Слои объектов, для которых НЕ нужно генерировать тени (по умолчанию исключён UI и слой фона 6).")]
    [SerializeField] private LayerMask ignoreShadowLayers = (1 << 5) | (1 << 6);
    [Tooltip("Минимальный sortingOrder спрайта, чтобы он мог отбрасывать тень (отсекает фон с sortingOrder = -1000).")]
    [SerializeField] private int minCasterSortingOrder = -500;
    [Tooltip("Максимальный размер спрайта в мировых единицах, чтобы случайно не создать тень для огромного задника.")]
    [SerializeField] private float maxCasterWorldSize = 18f;
    [Min(0.1f)]
    [SerializeField] private float shadowScanInterval = 1f;

    [Header("Сортировка теней на земле")]
    [Tooltip("Класть все тени в один слой на земле (выше фона, но ниже всех объектов), чтобы тени не рисовались поверх персонажей и кустов.")]
    [SerializeField] private bool flattenShadowsOnGround = true;
    [Tooltip("Order in Layer для всех теней на земле (фон в сцене = -1000, поэтому -950 лежит ровно на траве под всеми объектами).")]
    [SerializeField] private int groundShadowSortingOrder = -950;
    [Tooltip("Пустое значение использует sorting layer самого спрайта.")]
    [SerializeField] private string shadowSortingLayer = "";
    [Tooltip("Используется только если выключен Flatten Shadows On Ground.")]
    [SerializeField] private int shadowOrderOffset = -1;

    [Header("Вид и геометрия теней")]
    [SerializeField] private Color dayShadowColor = new Color(0.06f, 0.08f, 0.12f, 1f);
    [Range(0f, 1f)]
    [SerializeField] private float dayShadowOpacity = 0.28f;
    [Tooltip("Ночной цвет теней совпадает с синим оттенком ночного слоя.")]
    [SerializeField] private Color nightShadowColor = new Color(0.025f, 0.045f, 0.13f, 1f);
    [Range(0f, 1f)]
    [SerializeField] private float nightShadowOpacity = 0.12f;
    [Min(0f)]
    [SerializeField] private float noonShadowLength = 0.08f;
    [Min(0f)]
    [SerializeField] private float horizonShadowLength = 2.8f;
    [Min(0f)]
    [SerializeField] private float noonShadowWidth = 0.45f;
    [Min(0f)]
    [SerializeField] private float horizonShadowWidth = 1f;
    [Min(0.01f)]
    [SerializeField] private float shadowLengthCurve = 1f;
    [Min(0f)]
    [SerializeField] private float shadowOffsetPerLength = 0.5f;
    [Min(0f)]
    [SerializeField] private float twilightHours = 1f;
    [Tooltip("Материал с шейдером Shadows/Flat Color Sprite Mask. Создаётся автоматически, если не назначен.")]
    [SerializeField] private Material shadowMaterial;
    [Tooltip("Шаблон шейдера затемнения. Если не назначен, загружается из Resources/NightOverlay.")]
    [SerializeField] private Material nightOverlayTemplate;

    private Camera overlayCamera;
    private SpriteRenderer overlayRenderer;
    private Sprite overlaySprite;
    private Texture2D overlayTexture;
    private Material overlayMaterial;
    private Material generatedShadowMaterial;
    private float shadowScanTimer;
    private float nightBlend;
    private CampfireLight[] campfireLights = new CampfireLight[0];

    private const int MaxCampfireCutouts = 16;
    private static readonly int CampfireCountId = Shader.PropertyToID("_CampfireCount");
    private static readonly int CampfirePositionsId = Shader.PropertyToID("_CampfirePositions");
    private static readonly int CampfireRadiiId = Shader.PropertyToID("_CampfireRadii");
    private readonly Vector4[] campfirePositions = new Vector4[MaxCampfireCutouts];
    private readonly Vector4[] campfireRadii = new Vector4[MaxCampfireCutouts];

    public float CurrentHour => currentHour;
    public float SunriseHour => sunriseHour;
    public float SunsetHour => sunsetHour;
    public float NightBlend => nightBlend;
    public Color NightShadowColor => nightShadowColor;
    public float NightShadowOpacity => nightShadowOpacity;
    public Material ShadowMaterial => shadowMaterial != null ? shadowMaterial : generatedShadowMaterial;
    public float NoonShadowLength => noonShadowLength;
    public float HorizonShadowLength => horizonShadowLength;
    public float NoonShadowWidth => noonShadowWidth;
    public float HorizonShadowWidth => horizonShadowWidth;
    public float ShadowLengthCurve => shadowLengthCurve;
    public float ShadowOffsetPerLength => shadowOffsetPerLength;
    public float TwilightHours => twilightHours;
    public string ShadowSortingLayer => shadowSortingLayer;
    public int ShadowOrderOffset => shadowOrderOffset;
    public bool FlattenShadowsOnGround => flattenShadowsOnGround;
    public int GroundShadowSortingOrder => groundShadowSortingOrder;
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
        ResolveGlobalLight();
        ResolveShadowMaterial();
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
        if (overlaySprite != null)
            Destroy(overlaySprite);
        if (overlayTexture != null)
            Destroy(overlayTexture);
        if (overlayMaterial != null)
            Destroy(overlayMaterial);
        if (generatedShadowMaterial != null)
            Destroy(generatedShadowMaterial);
    }

    private void Update()
    {
        currentHour = (currentHour + Time.deltaTime * 24f / secondsPerGameDay) % 24f;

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
        UpdateOverlaySize();
    }

    /// <summary>
    /// Проверяет, нужно ли игнорировать этот SpriteRenderer при создании тени
    /// (отсекает фон bg, ночной оверлей, старые ручные тени и сами Generated Shadow).
    /// </summary>
    public static bool ShouldSkipRenderer(SpriteRenderer sr)
    {
        if (sr == null)
            return true;

        string objName = sr.gameObject.name;
        if (objName == "Generated Shadow" || objName == "Day Night Screen Overlay")
            return true;

        // В сцене объект травы/фона называется "bg" (или "bg (1)", "bg (2)") и лежит на sortingOrder -1000
        if (objName == "bg" || objName.StartsWith("bg "))
            return true;

        if (Instance != null)
        {
            if (sr == Instance.overlayRenderer)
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
            // Fallback, если DayNightShadow проснулся раньше контроллера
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

    private void ResolveShadowMaterial()
    {
        if (shadowMaterial != null)
            return;

        Shader shader = Shader.Find("Shadows/Flat Color Sprite Mask");
        if (shader != null)
            generatedShadowMaterial = new Material(shader);
        else
            Debug.LogWarning("Не найден шейдер Shadows/Flat Color Sprite Mask для теней.", this);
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
                // Если на фон случайно уже повесили DayNightShadow в сцене — выключаем его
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
        overlayCamera = Camera.main;
        if (overlayCamera == null)
            overlayCamera = FindObjectOfType<Camera>();

        if (overlayCamera == null || !overlayCamera.orthographic)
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

        overlayTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        overlayTexture.SetPixel(0, 0, Color.white);
        overlayTexture.Apply();

        overlaySprite = Sprite.Create(
            overlayTexture,
            new Rect(0f, 0f, 1f, 1f),
            new Vector2(0.5f, 0.5f),
            1f
        );

        overlayMaterial = nightOverlayTemplate != null
            ? new Material(nightOverlayTemplate)
            : new Material(spriteShader);
        GameObject overlayObject = new GameObject("Day Night Screen Overlay");
        overlayObject.transform.SetParent(overlayCamera.transform, false);

        overlayRenderer = overlayObject.AddComponent<SpriteRenderer>();
        overlayRenderer.sprite = overlaySprite;
        overlayRenderer.sharedMaterial = overlayMaterial;
        overlayRenderer.sortingLayerName = GetTopSortingLayerName();
        overlayRenderer.sortingOrder = short.MaxValue;
        UpdateOverlaySize();
    }

    private void UpdateCampfireCutouts()
    {
        if (overlayMaterial == null)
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
            campfireRadii[count] = new Vector4(radius * 0.65f, radius * 1.25f, 0f, 0f);
            count++;
        }

        overlayMaterial.SetInt(CampfireCountId, count);
        overlayMaterial.SetVectorArray(CampfirePositionsId, campfirePositions);
        overlayMaterial.SetVectorArray(CampfireRadiiId, campfireRadii);
    }

    private string GetTopSortingLayerName()
    {
        SortingLayer[] layers = SortingLayer.layers;
        return layers.Length > 0 ? layers[layers.Length - 1].name : "Default";
    }

    private void UpdateOverlaySize()
    {
        if (overlayCamera == null || overlayRenderer == null)
            return;

        Transform overlayTransform = overlayRenderer.transform;
        overlayTransform.localPosition = new Vector3(
            0f,
            0f,
            overlayCamera.nearClipPlane + 0.05f
        );
        overlayTransform.localRotation = Quaternion.identity;
        overlayTransform.localScale = new Vector3(
            overlayCamera.orthographicSize * 2f * overlayCamera.aspect,
            overlayCamera.orthographicSize * 2f,
            1f
        );
    }

    private void UpdateLighting()
    {
        float hour = Mathf.Repeat(currentHour, 24f);
        float timeOfDay = hour / 24f;

        if (globalLight != null)
        {
            globalLight.color = lightingColor.Evaluate(timeOfDay);
            globalLight.intensity = Mathf.Max(0f, lightingIntensity.Evaluate(timeOfDay));
        }

        if (overlayRenderer != null)
        {
            Color overlay = nightOverlayColor;
            overlay.a = Mathf.Clamp01(screenDarkness.Evaluate(timeOfDay) * maximumNightOpacity);
            overlayRenderer.color = overlay;
            overlayRenderer.enabled = overlay.a > 0.001f;
            UpdateCampfireCutouts();
        }

        nightBlend = EvaluateNightBlend(hour);
    }

    private float EvaluateNightBlend(float hour)
    {
        float duskDuration = Mathf.Max(0.01f, Mathf.Repeat(fullNightStartHour - sunsetHour, 24f));
        float dawnDuration = Mathf.Max(0.01f, Mathf.Repeat(sunriseHour - fullNightEndHour, 24f));

        if (hour >= sunsetHour && hour < fullNightStartHour)
            return Mathf.SmoothStep(0f, 1f, (hour - sunsetHour) / duskDuration);

        if (hour >= fullNightStartHour || hour < fullNightEndHour)
            return 1f;

        if (hour >= fullNightEndHour && hour < sunriseHour)
            return 1f - Mathf.SmoothStep(0f, 1f, (hour - fullNightEndHour) / dawnDuration);

        return 0f;
    }

    private static Gradient CreateDefaultLightingGradient()
    {
        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(0.48f, 0.62f, 1f), 0f),
                new GradientColorKey(new Color(0.48f, 0.62f, 1f), 5f / 24f),
                new GradientColorKey(new Color(1f, 0.82f, 0.63f), 6f / 24f),
                new GradientColorKey(new Color(1f, 0.98f, 0.9f), 8f / 24f),
                new GradientColorKey(new Color(1f, 0.92f, 0.78f), 12f / 24f),
                new GradientColorKey(new Color(1f, 0.68f, 0.42f), 16f / 24f),
                new GradientColorKey(new Color(1f, 0.48f, 0.28f), 18f / 24f),
                new GradientColorKey(new Color(0.48f, 0.62f, 1f), 20f / 24f),
                new GradientColorKey(new Color(0.48f, 0.62f, 1f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(1f, 1f)
            }
        );
        return gradient;
    }

    private static AnimationCurve CreateDefaultLightingCurve()
    {
        return new AnimationCurve(
            new Keyframe(0f, 0.24f),
            new Keyframe(5f / 24f, 0.24f),
            new Keyframe(6f / 24f, 0.82f),
            new Keyframe(8f / 24f, 1.15f),
            new Keyframe(12f / 24f, 0.98f),
            new Keyframe(16f / 24f, 0.86f),
            new Keyframe(18f / 24f, 0.72f),
            new Keyframe(20f / 24f, 0.24f),
            new Keyframe(1f, 0.24f)
        );
    }

    private static AnimationCurve CreateDefaultDarknessCurve()
    {
        return new AnimationCurve(
            new Keyframe(0f, 1f),
            new Keyframe(5f / 24f, 1f),
            new Keyframe(6f / 24f, 0.38f),
            new Keyframe(8f / 24f, 0f),
            new Keyframe(12f / 24f, 0f),
            new Keyframe(16f / 24f, 0.08f),
            new Keyframe(18f / 24f, 0.35f),
            new Keyframe(20f / 24f, 1f),
            new Keyframe(1f, 1f)
        );
    }

    // Можно вызывать из другого скрипта, например SetTime(8f).
    public void SetTime(float hour)
    {
        currentHour = Mathf.Repeat(hour, 24f);
        UpdateLighting();
    }
}
