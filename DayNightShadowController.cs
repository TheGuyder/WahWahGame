using UnityEngine;
using UnityEngine.Rendering.Universal;

public class DayNightShadowController : MonoBehaviour
{
    public static DayNightShadowController Instance { get; private set; }

    [Header("Время")]
    [Range(0f, 24f)]
    [SerializeField] private float currentHour = 12f;
    [SerializeField] private float sunriseHour = 6f;
    [SerializeField] private float sunsetHour = 18f;
    [Min(1f)]
    [SerializeField] private float secondsPerGameDay = 600f;

    [Header("Освещение")]
    [Tooltip("Если не назначен, контроллер найдёт или создаст глобальный 2D-свет.")]
    [SerializeField] private Light2D globalLight;
    [Tooltip("Сила синего затемнения экрана ночью. Поверхность сцены останется различимой.")]
    [Range(0f, 0.85f)]
    [SerializeField] private float nightOverlayOpacity = 0.52f;

    private static readonly float[] LightingHours =
    {
        0f, 5f, 6f, 8f, 12f, 16f, 18f, 20f, 24f
    };

    private static readonly Color[] LightingColors =
    {
        new Color(0.48f, 0.62f, 1f),
        new Color(0.48f, 0.62f, 1f),
        new Color(1f, 0.82f, 0.63f),
        new Color(1f, 0.98f, 0.9f),
        new Color(1f, 0.92f, 0.78f),
        new Color(1f, 0.68f, 0.42f),
        new Color(1f, 0.48f, 0.28f),
        new Color(0.48f, 0.62f, 1f),
        new Color(0.48f, 0.62f, 1f)
    };

    private static readonly float[] LightingIntensities =
    {
        0.24f, 0.24f, 0.82f, 1.15f, 0.98f, 0.86f, 0.72f, 0.24f, 0.24f
    };

    private static readonly float[] OverlayOpacities =
    {
        0.52f, 0.52f, 0.2f, 0f, 0f, 0.04f, 0.18f, 0.52f, 0.52f
    };

    private static readonly Color NightOverlayColor = new Color(0.025f, 0.045f, 0.13f, 1f);

    private Camera overlayCamera;
    private SpriteRenderer overlayRenderer;
    private Sprite overlaySprite;
    private Texture2D overlayTexture;
    private Material overlayMaterial;

    public float CurrentHour => currentHour;
    public float SunriseHour => sunriseHour;
    public float SunsetHour => sunsetHour;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("В сцене найдено несколько контроллеров времени суток.", this);
            return;
        }

        Instance = this;
        ResolveGlobalLight();
        CreateScreenOverlay();
        UpdateLighting();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;

        if (overlaySprite != null)
            Destroy(overlaySprite);
        if (overlayTexture != null)
            Destroy(overlayTexture);
        if (overlayMaterial != null)
            Destroy(overlayMaterial);
    }

    private void Update()
    {
        currentHour = (currentHour + Time.deltaTime * 24f / secondsPerGameDay) % 24f;
        UpdateLighting();
    }

    private void LateUpdate()
    {
        UpdateOverlaySize();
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

        Shader spriteShader = Shader.Find("Sprites/Default");
        if (spriteShader == null)
        {
            Debug.LogWarning("Не найден шейдер Sprites/Default для ночного затемнения.", this);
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

        overlayMaterial = new Material(spriteShader);
        GameObject overlayObject = new GameObject("Day Night Screen Overlay");
        overlayObject.transform.SetParent(overlayCamera.transform, false);

        overlayRenderer = overlayObject.AddComponent<SpriteRenderer>();
        overlayRenderer.sprite = overlaySprite;
        overlayRenderer.sharedMaterial = overlayMaterial;
        overlayRenderer.sortingLayerName = GetTopSortingLayerName();
        overlayRenderer.sortingOrder = short.MaxValue;
        UpdateOverlaySize();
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
        int nextIndex = 1;

        while (nextIndex < LightingHours.Length - 1 && hour >= LightingHours[nextIndex])
            nextIndex++;

        int previousIndex = nextIndex - 1;
        float segment = Mathf.InverseLerp(
            LightingHours[previousIndex],
            LightingHours[nextIndex],
            hour
        );
        segment = Mathf.SmoothStep(0f, 1f, segment);

        if (globalLight != null)
        {
            globalLight.color = Color.Lerp(
                LightingColors[previousIndex],
                LightingColors[nextIndex],
                segment
            );
            globalLight.intensity = Mathf.Lerp(
                LightingIntensities[previousIndex],
                LightingIntensities[nextIndex],
                segment
            );
        }

        if (overlayRenderer != null)
        {
            float opacity = Mathf.Lerp(
                OverlayOpacities[previousIndex],
                OverlayOpacities[nextIndex],
                segment
            ) * nightOverlayOpacity / 0.52f;

            Color overlayColor = NightOverlayColor;
            overlayColor.a = Mathf.Clamp01(opacity);
            overlayRenderer.color = overlayColor;
            overlayRenderer.enabled = overlayColor.a > 0.001f;
        }
    }

    // Можно вызывать из другого скрипта, например SetTime(8f).
    public void SetTime(float hour)
    {
        currentHour = Mathf.Repeat(hour, 24f);
        UpdateLighting();
    }
}