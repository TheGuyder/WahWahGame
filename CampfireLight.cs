using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Делает костёр светящимся: тёплый мерцающий Light2D + мягкое свечение,
/// которое рисуется поверх ночного затемнения (оно использует unlit-шейдер,
/// поэтому обычный Light2D его не пробивает).
/// Всё создаётся автоматически при старте, ничего настраивать вручную не нужно.
/// </summary>
public class CampfireLight : MonoBehaviour
{
    [Header("Расположение")]
    [Tooltip("Смещение источника света от центра префаба (в мировых единицах).")]
    [SerializeField] private Vector2 lightOffset = new Vector2(0f, 0.15f);

    [Header("Свет (Light2D)")]
    [SerializeField] private Color lightColor = new Color(1f, 0.6f, 0.25f, 1f);
    [Min(0.1f)] [SerializeField] private float outerRadius = 5f;
    [Min(0f)] [SerializeField] private float innerRadius = 0.5f;
    [Min(0f)] [SerializeField] private float baseIntensity = 1.1f;
    [Range(0f, 1f)] [SerializeField] private float falloff = 0.6f;

    [Header("Мерцание")]
    [Range(0f, 1f)] [SerializeField] private float flickerAmount = 0.2f;
    [Min(0.1f)] [SerializeField] private float flickerSpeed = 7f;
    [Range(0f, 0.5f)] [SerializeField] private float radiusFlicker = 0.08f;

    [Header("Свечение поверх ночи")]
    [SerializeField] private bool glowAboveNightOverlay = true;
    [Min(0.1f)] [SerializeField] private float glowRadius = 3.2f;
    [Range(0f, 1f)] [SerializeField] private float glowMaxAlpha = 0.55f;
    [Tooltip("Свечение днём почти не видно, ночью — на полную.")]
    [Range(0f, 1f)] [SerializeField] private float daytimeGlowFactor = 0.08f;

    private Light2D fireLight;
    private SpriteRenderer glowRenderer;
    private Texture2D glowTexture;
    private Sprite glowSprite;
    private Material glowMaterial;
    private float seed;

    private void Awake()
    {
        seed = Random.value * 100f;
        CreateLight();
        if (glowAboveNightOverlay)
            CreateGlow();
    }

    private void OnDestroy()
    {
        if (glowSprite != null) Destroy(glowSprite);
        if (glowTexture != null) Destroy(glowTexture);
        if (glowMaterial != null) Destroy(glowMaterial);
    }

    private void Update()
    {
        float t = Time.time * flickerSpeed + seed;
        // Два слоя шума дают живое, неравномерное мерцание.
        float noise = Mathf.PerlinNoise(t, 0.3f) * 0.65f + Mathf.PerlinNoise(t * 2.3f, 7.1f) * 0.35f;
        float flicker = 1f + (noise - 0.5f) * 2f * flickerAmount;

        if (fireLight != null)
        {
            fireLight.intensity = baseIntensity * flicker;
            fireLight.pointLightOuterRadius = outerRadius * (1f + (noise - 0.5f) * 2f * radiusFlicker);
        }

        if (glowRenderer != null)
        {
            float night = 1f;
            if (DayNightShadowController.Instance != null)
                night = Mathf.Lerp(daytimeGlowFactor, 1f, DayNightShadowController.Instance.NightBlend);

            Color c = glowRenderer.color;
            c.a = glowMaxAlpha * night * Mathf.Clamp01(flicker);
            glowRenderer.color = c;
        }
    }

    private void CreateLight()
    {
        GameObject lightObject = new GameObject("Fire Light 2D");
        lightObject.transform.SetParent(transform, false);
        lightObject.transform.localPosition = WorldToLocalOffset(lightOffset);
        lightObject.transform.localScale = InverseScale();

        fireLight = lightObject.AddComponent<Light2D>();
        fireLight.lightType = Light2D.LightType.Point;
        fireLight.color = lightColor;
        fireLight.intensity = baseIntensity;
        fireLight.pointLightOuterRadius = outerRadius;
        fireLight.pointLightInnerRadius = innerRadius;
        fireLight.falloffIntensity = falloff;
        fireLight.shadowsEnabled = false;
    }

    private void CreateGlow()
    {
        const int size = 128;
        glowTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        glowTexture.wrapMode = TextureWrapMode.Clamp;
        glowTexture.filterMode = FilterMode.Bilinear;

        Vector2 center = new Vector2((size - 1) * 0.5f, (size - 1) * 0.5f);
        float maxDist = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), center) / maxDist;
                float a = Mathf.Clamp01(1f - d);
                a = a * a * a; // мягкий спад к краям
                glowTexture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        glowTexture.Apply();

        // 100 пикселей на единицу -> спрайт размером size/100 единиц, дальше масштабируем под нужный радиус.
        glowSprite = Sprite.Create(glowTexture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null)
            return;
        glowMaterial = new Material(shader);

        GameObject glowObject = new GameObject("Fire Glow");
        glowObject.transform.SetParent(transform, false);
        glowObject.transform.localPosition = WorldToLocalOffset(lightOffset);
        Vector3 inv = InverseScale();
        float diameter = glowRadius * 2f;
        glowObject.transform.localScale = new Vector3(inv.x * diameter, inv.y * diameter, 1f);

        glowRenderer = glowObject.AddComponent<SpriteRenderer>();
        glowRenderer.sprite = glowSprite;
        glowRenderer.sharedMaterial = glowMaterial;
        glowRenderer.color = new Color(lightColor.r, lightColor.g, lightColor.b, 0f);

        // Верхний sorting layer, порядок выше ночного слоя (у него short.MaxValue),
        // поэтому в DayNightShadowController ночной слой опущен на 1.
        SortingLayer[] layers = SortingLayer.layers;
        glowRenderer.sortingLayerID = layers[layers.Length - 1].id;
        glowRenderer.sortingOrder = short.MaxValue;
    }

    private Vector3 InverseScale()
    {
        Vector3 s = transform.lossyScale;
        return new Vector3(
            Mathf.Approximately(s.x, 0f) ? 1f : 1f / s.x,
            Mathf.Approximately(s.y, 0f) ? 1f : 1f / s.y,
            1f);
    }

    private Vector3 WorldToLocalOffset(Vector2 offset)
    {
        Vector3 inv = InverseScale();
        return new Vector3(offset.x * inv.x, offset.y * inv.y, 0f);
    }
}
